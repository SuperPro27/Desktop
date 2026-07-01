#include "TaskbarTapCommon.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <mutex>
#include <string>
#include <string_view>
#include <thread>
#include <vector>

#include <inspectable.h>
#include <ocidl.h>
#include <xamlOM.h>
#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.UI.h>
#include <winrt/Windows.UI.Core.h>
#include <winrt/Windows.UI.Xaml.h>
#include <winrt/Windows.UI.Xaml.Media.h>
#include <winrt/Windows.UI.Xaml.Shapes.h>

using InitializeXamlDiagnosticsExFn = HRESULT (WINAPI*)(
    LPCWSTR endPointName,
    DWORD pid,
    LPCWSTR wszDllXamlDiagnostics,
    LPCWSTR wszTAPDllName,
    CLSID tapClsid,
    LPCWSTR wszInitializationData);

EXTERN_C const IID IID_IVisualTreeServiceCallback = {
    0xaa7a8931,
    0x80e4,
    0x4fec,
    {0x8f, 0x3b, 0x55, 0x3f, 0x87, 0xb4, 0x96, 0x6e}
};

EXTERN_C const IID IID_IVisualTreeServiceCallback2 = {
    0xbad9eb88,
    0xae77,
    0x4397,
    {0xb9, 0x48, 0x5f, 0xa2, 0xdb, 0x0a, 0x19, 0xea}
};

namespace
{
    namespace wuc = winrt::Windows::UI::Core;
    namespace wux = winrt::Windows::UI::Xaml;
    namespace wuxm = winrt::Windows::UI::Xaml::Media;
    namespace wuxs = winrt::Windows::UI::Xaml::Shapes;

    HINSTANCE g_module = nullptr;
    std::atomic<bool> g_diagnosticsStarted{false};
    std::atomic<bool> g_pipeStarted{false};
    std::atomic<bool> g_clearRequested{false};
    std::atomic<bool> g_solidRequested{false};
    std::atomic<bool> g_acrylicRequested{false};
    std::atomic<bool> g_showLineRequested{false};
    std::atomic<DWORD> g_watchedPid{0};
    std::atomic<unsigned int> g_solidColor{0};
    std::atomic<unsigned int> g_acrylicColor{0};
    std::atomic<double> g_acrylicBlurRadius{56.0};
    std::atomic<double> g_acrylicLuminosityOpacity{0.42};
    std::atomic<unsigned int> g_strokeColor{0x57FFFFFF};
    std::mutex g_mutex;
    IXamlDiagnostics* g_diagnostics = nullptr;
    IVisualTreeService3* g_visualTree = nullptr;

    struct RegisteredBackground
    {
        InstanceHandle Handle = 0;
        wuxs::Rectangle Rectangle{nullptr};
        wuxm::Brush OriginalFill{nullptr};
        bool OriginalCaptured = false;
    };

    struct RegisteredBorder
    {
        InstanceHandle Handle = 0;
        wuxs::Rectangle Rectangle{nullptr};
        wuxm::Brush OriginalFill{nullptr};
        wuxm::Brush OriginalStroke{nullptr};
        double OriginalOpacity = 1.0;
        double OriginalStrokeThickness = 0.0;
        bool OriginalCaptured = false;
    };

    std::vector<RegisteredBackground> g_backgrounds;
    std::vector<RegisteredBorder> g_borders;

    void Log(std::wstring_view message)
    {
        wchar_t tempPath[MAX_PATH]{};
        if (!GetTempPathW(static_cast<DWORD>(std::size(tempPath)), tempPath))
        {
            return;
        }

        std::wstring path = tempPath;
        path += kTapLogFileName;

        HANDLE file = CreateFileW(
            path.c_str(),
            FILE_APPEND_DATA,
            FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
            nullptr,
            OPEN_ALWAYS,
            FILE_ATTRIBUTE_NORMAL,
            nullptr);
        if (file == INVALID_HANDLE_VALUE)
        {
            return;
        }

        SYSTEMTIME now{};
        GetLocalTime(&now);
        wchar_t prefix[64]{};
        swprintf_s(prefix, L"[%02u:%02u:%02u.%03u] ", now.wHour, now.wMinute, now.wSecond, now.wMilliseconds);

        DWORD written = 0;
        WriteFile(file, prefix, static_cast<DWORD>(wcslen(prefix) * sizeof(wchar_t)), &written, nullptr);
        WriteFile(file, message.data(), static_cast<DWORD>(message.size() * sizeof(wchar_t)), &written, nullptr);
        constexpr wchar_t newline[] = L"\r\n";
        WriteFile(file, newline, static_cast<DWORD>((std::size(newline) - 1) * sizeof(wchar_t)), &written, nullptr);
        CloseHandle(file);
    }

    void LogHResult(std::wstring_view message, HRESULT hr)
    {
        wchar_t buffer[256]{};
        swprintf_s(buffer, L"%.*s hr=0x%08X", static_cast<int>(message.size()), message.data(), static_cast<unsigned int>(hr));
        Log(buffer);
    }

    bool IsExplorerProcess()
    {
        wchar_t path[MAX_PATH]{};
        if (!GetModuleFileNameW(nullptr, path, static_cast<DWORD>(std::size(path))))
        {
            return false;
        }

        std::wstring_view value(path);
        const auto slash = value.find_last_of(L"\\/");
        if (slash != std::wstring_view::npos)
        {
            value.remove_prefix(slash + 1);
        }

        return _wcsicmp(std::wstring(value).c_str(), L"explorer.exe") == 0;
    }

    std::wstring GetDllPath()
    {
        std::wstring path(MAX_PATH, L'\0');
        DWORD length = GetModuleFileNameW(g_module, path.data(), static_cast<DWORD>(path.size()));
        while (length == path.size())
        {
            path.resize(path.size() * 2);
            length = GetModuleFileNameW(g_module, path.data(), static_cast<DWORD>(path.size()));
        }

        path.resize(length);
        return path;
    }

    template<typename T>
    T FromHandle(InstanceHandle handle)
    {
        winrt::com_ptr<IInspectable> inspectable;
        winrt::check_hresult(g_diagnostics->GetIInspectableFromHandle(handle, inspectable.put()));
        return inspectable.as<T>();
    }

    wux::FrameworkElement FindParentByName(std::wstring_view name, wux::FrameworkElement element)
    {
        while (element)
        {
            auto parent = wuxm::VisualTreeHelper::GetParent(element).try_as<wux::FrameworkElement>();
            if (!parent)
            {
                return nullptr;
            }

            if (parent.Name() == name)
            {
                return parent;
            }

            element = parent;
        }

        return nullptr;
    }

    winrt::Windows::UI::Color ToColor(unsigned int value)
    {
        winrt::Windows::UI::Color color{};
        color.A = static_cast<uint8_t>((value >> 24) & 0xFF);
        color.R = static_cast<uint8_t>((value >> 16) & 0xFF);
        color.G = static_cast<uint8_t>((value >> 8) & 0xFF);
        color.B = static_cast<uint8_t>(value & 0xFF);
        return color;
    }

    double ColorAlphaToOpacity(unsigned int value)
    {
        return static_cast<double>((value >> 24) & 0xFF) / 255.0;
    }

    std::wstring ToHexColor(unsigned int value)
    {
        wchar_t buffer[9]{};
        swprintf_s(buffer, L"%08X", value);
        return buffer;
    }

    void ApplyCurrentStateOnUiThread()
    {
        const bool clear = g_clearRequested.load();
        const bool solid = g_solidRequested.load();
        const bool acrylic = g_acrylicRequested.load();
        const bool showLine = g_showLineRequested.load();
        const unsigned int solidColor = g_solidColor.load();
        const unsigned int acrylicColor = g_acrylicColor.load();
        const double acrylicBlurRadius = g_acrylicBlurRadius.load();
        const double acrylicLuminosityOpacity = g_acrylicLuminosityOpacity.load();
        const unsigned int strokeColor = g_strokeColor.load();
        std::scoped_lock lock(g_mutex);

        auto transparentBrush = wuxm::SolidColorBrush(winrt::Windows::UI::Colors::Transparent());
        wuxm::SolidColorBrush solidBrush{nullptr};
        if (solid)
        {
            solidBrush = wuxm::SolidColorBrush(ToColor(solidColor));
        }

        wuxm::AcrylicBrush acrylicBrush{nullptr};
        if (acrylic)
        {
            const auto color = ToColor(acrylicColor);
            acrylicBrush = wuxm::AcrylicBrush();
            acrylicBrush.BackgroundSource(wuxm::AcrylicBackgroundSource::Backdrop);
            acrylicBrush.TintColor(color);
            acrylicBrush.FallbackColor(color);
            acrylicBrush.TintOpacity(ColorAlphaToOpacity(acrylicColor));
            acrylicBrush.TintLuminosityOpacity(winrt::box_value(std::clamp(acrylicLuminosityOpacity, 0.0, 1.0)).as<winrt::Windows::Foundation::IReference<double>>());

            (void)acrylicBlurRadius;
        }

        auto strokeBrush = wuxm::SolidColorBrush(ToColor(strokeColor));

        for (auto& item : g_backgrounds)
        {
            if (!item.Rectangle)
            {
                continue;
            }

            if (!item.OriginalCaptured)
            {
                item.OriginalFill = item.Rectangle.Fill();
                item.OriginalCaptured = true;
            }

            if (clear)
            {
                item.Rectangle.Fill(transparentBrush);
            }
            else if (solid)
            {
                item.Rectangle.Fill(solidBrush);
            }
            else if (acrylic)
            {
                item.Rectangle.Fill(acrylicBrush);
            }
            else
            {
                item.Rectangle.Fill(item.OriginalFill);
            }
        }

        for (auto& item : g_borders)
        {
            if (!item.Rectangle)
            {
                continue;
            }

            if (!item.OriginalCaptured)
            {
                item.OriginalFill = item.Rectangle.Fill();
                item.OriginalStroke = item.Rectangle.Stroke();
                item.OriginalOpacity = item.Rectangle.Opacity();
                item.OriginalStrokeThickness = item.Rectangle.StrokeThickness();
                item.OriginalCaptured = true;
            }

            if ((clear || solid || acrylic) && showLine)
            {
                item.Rectangle.Fill(transparentBrush);
                item.Rectangle.Stroke(strokeBrush);
                item.Rectangle.StrokeThickness(2.0);
                item.Rectangle.Opacity(1.0);
            }
            else if (clear || solid || acrylic)
            {
                item.Rectangle.Opacity(0.0);
            }
            else
            {
                item.Rectangle.Fill(item.OriginalFill);
                item.Rectangle.Stroke(item.OriginalStroke);
                item.Rectangle.StrokeThickness(item.OriginalStrokeThickness);
                item.Rectangle.Opacity(item.OriginalOpacity);
            }
        }
    }

    bool CommandRequestsLine(const std::wstring& command)
    {
        constexpr std::wstring_view suffix = L" line";
        return command.size() >= suffix.size()
            && command.compare(command.size() - suffix.size(), suffix.size(), suffix) == 0;
    }

    double ParseDoubleOption(const std::wstring& command, std::wstring_view option, double fallback)
    {
        const auto marker = std::wstring(L" ") + std::wstring(option) + L" ";
        const auto index = command.find(marker);
        if (index == std::wstring::npos)
        {
            return fallback;
        }

        wchar_t* end = nullptr;
        const wchar_t* start = command.c_str() + index + marker.size();
        const auto value = wcstod(start, &end);
        return end != start ? value : fallback;
    }

    unsigned int ParseColorOption(const std::wstring& command, std::wstring_view option, unsigned int fallback)
    {
        const auto marker = std::wstring(L" ") + std::wstring(option) + L" ";
        const auto index = command.find(marker);
        if (index == std::wstring::npos)
        {
            return fallback;
        }

        wchar_t* end = nullptr;
        const wchar_t* start = command.c_str() + index + marker.size();
        if (*start == L'#')
        {
            start++;
        }

        const auto value = wcstoul(start, &end, 16);
        return end != start ? static_cast<unsigned int>(value) : fallback;
    }

    void DispatchApply()
    {
        try
        {
            if (!g_diagnostics)
            {
                return;
            }

            winrt::com_ptr<IInspectable> dispatcherObject;
            winrt::check_hresult(g_diagnostics->GetDispatcher(dispatcherObject.put()));
            auto dispatcher = dispatcherObject.as<wuc::CoreDispatcher>();
            dispatcher.RunAsync(wuc::CoreDispatcherPriority::Normal, []()
            {
                ApplyCurrentStateOnUiThread();
            });
        }
        catch (...)
        {
            try
            {
                ApplyCurrentStateOnUiThread();
            }
            catch (...)
            {
                Log(L"apply failed");
            }
        }
    }

    void RestoreFromWatchdog(DWORD pid)
    {
        if (g_watchedPid.load() != pid)
        {
            return;
        }

        g_clearRequested.store(false);
        g_solidRequested.store(false);
        g_acrylicRequested.store(false);
        g_showLineRequested.store(false);
        DispatchApply();
        Log(L"watchdog restored taskbar");
    }

    bool WatchProcess(DWORD pid)
    {
        if (pid == 0)
        {
            return false;
        }

        if (g_watchedPid.exchange(pid) == pid)
        {
            return true;
        }

        HANDLE process = OpenProcess(SYNCHRONIZE, FALSE, pid);
        if (!process)
        {
            Log(L"watchpid OpenProcess failed");
            return false;
        }

        std::thread([process, pid]()
        {
            const DWORD waitResult = WaitForSingleObject(process, INFINITE);
            CloseHandle(process);
            if (waitResult == WAIT_OBJECT_0)
            {
                RestoreFromWatchdog(pid);
            }
        }).detach();

        Log(L"watchpid registered");
        return true;
    }

    void RegisterBackground(InstanceHandle handle)
    {
        try
        {
            auto rect = FromHandle<wuxs::Rectangle>(handle);
            std::scoped_lock lock(g_mutex);
            for (const auto& item : g_backgrounds)
            {
                if (item.Handle == handle)
                {
                    return;
                }
            }

            RegisteredBackground item;
            item.Handle = handle;
            item.Rectangle = rect;
            g_backgrounds.push_back(std::move(item));
            Log(L"registered BackgroundFill");
        }
        catch (...)
        {
            Log(L"register BackgroundFill failed");
        }

        if (g_clearRequested.load() || g_solidRequested.load() || g_acrylicRequested.load())
        {
            ApplyCurrentStateOnUiThread();
        }
    }

    void RegisterBorder(InstanceHandle handle)
    {
        try
        {
            auto rect = FromHandle<wuxs::Rectangle>(handle);
            std::scoped_lock lock(g_mutex);
            for (const auto& item : g_borders)
            {
                if (item.Handle == handle)
                {
                    return;
                }
            }

            RegisteredBorder item;
            item.Handle = handle;
            item.Rectangle = rect;
            g_borders.push_back(std::move(item));
            Log(L"registered BackgroundStroke");
        }
        catch (...)
        {
            Log(L"register BackgroundStroke failed");
        }

        if (g_clearRequested.load() || g_solidRequested.load() || g_acrylicRequested.load())
        {
            ApplyCurrentStateOnUiThread();
        }
    }

    void UnregisterHandle(InstanceHandle handle)
    {
        std::scoped_lock lock(g_mutex);
        std::erase_if(g_backgrounds, [handle](const RegisteredBackground& item) { return item.Handle == handle; });
        std::erase_if(g_borders, [handle](const RegisteredBorder& item) { return item.Handle == handle; });
    }

    class VisualTreeCallback final : public IVisualTreeServiceCallback2
    {
    public:
        HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** object) override
        {
            if (!object)
            {
                return E_POINTER;
            }

            *object = nullptr;
            if (riid == IID_IUnknown || riid == IID_IVisualTreeServiceCallback || riid == IID_IVisualTreeServiceCallback2)
            {
                *object = static_cast<IVisualTreeServiceCallback2*>(this);
                AddRef();
                return S_OK;
            }

            return E_NOINTERFACE;
        }

        ULONG STDMETHODCALLTYPE AddRef() override
        {
            return ++m_refs;
        }

        ULONG STDMETHODCALLTYPE Release() override
        {
            const ULONG refs = --m_refs;
            if (refs == 0)
            {
                delete this;
            }

            return refs;
        }

        HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation relation, VisualElement element, VisualMutationType mutationType) override
        {
            try
            {
                if (mutationType == Remove)
                {
                    UnregisterHandle(element.Handle);
                    return S_OK;
                }

                if (mutationType != Add || !element.Type)
                {
                    return S_OK;
                }

                std::wstring_view type(element.Type, SysStringLen(element.Type));
                if (type != L"Windows.UI.Xaml.Shapes.Rectangle")
                {
                    return S_OK;
                }

                std::wstring_view name(element.Name ? element.Name : L"", element.Name ? SysStringLen(element.Name) : 0);
                const bool isFill = name == L"BackgroundFill";
                const bool isStroke = name == L"BackgroundStroke";
                if (!isFill && !isStroke)
                {
                    return S_OK;
                }

                auto parent = FromHandle<wux::FrameworkElement>(relation.Parent);
                if (!FindParentByName(L"TaskbarFrame", parent))
                {
                    return S_OK;
                }

                if (isFill)
                {
                    RegisterBackground(element.Handle);
                }
                else
                {
                    RegisterBorder(element.Handle);
                }
            }
            catch (...)
            {
                Log(L"OnVisualTreeChange failed");
            }

            return S_OK;
        }

        HRESULT STDMETHODCALLTYPE OnElementStateChanged(InstanceHandle, VisualElementState, LPCWSTR) override
        {
            return S_OK;
        }

    private:
        std::atomic<ULONG> m_refs{1};
    };

    VisualTreeCallback* g_callback = nullptr;

    class TapSite final : public IObjectWithSite
    {
    public:
        HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** object) override
        {
            if (!object)
            {
                return E_POINTER;
            }

            *object = nullptr;
            if (riid == IID_IUnknown || riid == IID_IObjectWithSite)
            {
                *object = static_cast<IObjectWithSite*>(this);
                AddRef();
                return S_OK;
            }

            return E_NOINTERFACE;
        }

        ULONG STDMETHODCALLTYPE AddRef() override
        {
            return ++m_refs;
        }

        ULONG STDMETHODCALLTYPE Release() override
        {
            const ULONG refs = --m_refs;
            if (refs == 0)
            {
                delete this;
            }

            return refs;
        }

        HRESULT STDMETHODCALLTYPE SetSite(IUnknown* site) override
        {
            try
            {
                if (!site)
                {
                    return S_OK;
                }

                auto diagnostics = winrt::com_ptr<IXamlDiagnostics>();
                winrt::check_hresult(site->QueryInterface(IID_PPV_ARGS(diagnostics.put())));

                auto visualTree = diagnostics.as<IVisualTreeService3>();

                {
                    std::scoped_lock lock(g_mutex);
                    if (!g_diagnostics)
                    {
                        diagnostics.copy_to(&g_diagnostics);
                    }
                    if (!g_visualTree)
                    {
                        visualTree.copy_to(&g_visualTree);
                    }
                    if (!g_callback)
                    {
                        g_callback = new VisualTreeCallback();
                    }
                }

                auto visualTreeForThread = visualTree;
                auto callback = g_callback;
                callback->AddRef();
                std::thread([visualTreeForThread, callback]()
                {
                    const HRESULT hr = visualTreeForThread->AdviseVisualTreeChange(callback);
                    Log(SUCCEEDED(hr) ? L"AdviseVisualTreeChange succeeded" : L"AdviseVisualTreeChange failed");
                    callback->Release();

                    HANDLE ready = CreateEventW(nullptr, TRUE, FALSE, kTapReadyEventName);
                    if (ready)
                    {
                        SetEvent(ready);
                        CloseHandle(ready);
                    }
                }).detach();

                return S_OK;
            }
            catch (...)
            {
                Log(L"SetSite failed");
                HANDLE ready = CreateEventW(nullptr, TRUE, FALSE, kTapReadyEventName);
                if (ready)
                {
                    SetEvent(ready);
                    CloseHandle(ready);
                }
                return winrt::to_hresult();
            }
        }

        HRESULT STDMETHODCALLTYPE GetSite(REFIID riid, void** object) override
        {
            if (!object)
            {
                return E_POINTER;
            }

            *object = nullptr;
            return E_NOINTERFACE;
        }

    private:
        std::atomic<ULONG> m_refs{1};
    };

    class ClassFactory final : public IClassFactory
    {
    public:
        HRESULT STDMETHODCALLTYPE QueryInterface(REFIID riid, void** object) override
        {
            if (!object)
            {
                return E_POINTER;
            }

            *object = nullptr;
            if (riid == IID_IUnknown || riid == IID_IClassFactory)
            {
                *object = static_cast<IClassFactory*>(this);
                AddRef();
                return S_OK;
            }

            return E_NOINTERFACE;
        }

        ULONG STDMETHODCALLTYPE AddRef() override
        {
            return ++m_refs;
        }

        ULONG STDMETHODCALLTYPE Release() override
        {
            const ULONG refs = --m_refs;
            if (refs == 0)
            {
                delete this;
            }

            return refs;
        }

        HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* outer, REFIID riid, void** object) override
        {
            if (outer)
            {
                return CLASS_E_NOAGGREGATION;
            }

            auto site = new TapSite();
            const HRESULT hr = site->QueryInterface(riid, object);
            site->Release();
            return hr;
        }

        HRESULT STDMETHODCALLTYPE LockServer(BOOL) override
        {
            return S_OK;
        }

    private:
        std::atomic<ULONG> m_refs{1};
    };

    DWORD WINAPI PipeThread(void*)
    {
        Log(L"pipe thread started");

        for (;;)
        {
            HANDLE pipe = CreateNamedPipeW(
                kTapPipeName,
                PIPE_ACCESS_DUPLEX,
                PIPE_TYPE_MESSAGE | PIPE_READMODE_MESSAGE | PIPE_WAIT,
                1,
                1024,
                1024,
                0,
                nullptr);

            if (pipe == INVALID_HANDLE_VALUE)
            {
                Sleep(1000);
                continue;
            }

            const BOOL connected = ConnectNamedPipe(pipe, nullptr) ? TRUE : (GetLastError() == ERROR_PIPE_CONNECTED);
            if (connected)
            {
                wchar_t buffer[128]{};
                DWORD read = 0;
                if (ReadFile(pipe, buffer, sizeof(buffer) - sizeof(wchar_t), &read, nullptr))
                {
                    const std::wstring command(buffer, read / sizeof(wchar_t));
                    std::wstring response = L"ok";

                    if (command.rfind(L"clear", 0) == 0)
                    {
                        g_strokeColor.store(ParseColorOption(command, L"stroke", 0x57FFFFFF));
                        g_clearRequested.store(true);
                        g_solidRequested.store(false);
                        g_acrylicRequested.store(false);
                        g_showLineRequested.store(CommandRequestsLine(command));
                        DispatchApply();
                        Log(L"command clear");
                    }
                    else if (command.rfind(L"solid ", 0) == 0)
                    {
                        wchar_t* end = nullptr;
                        const wchar_t* start = command.c_str() + 6;
                        if (*start == L'#')
                        {
                            start++;
                        }

                        const auto color = wcstoul(start, &end, 16);
                        if (end != start)
                        {
                            g_solidColor.store(static_cast<unsigned int>(color));
                            g_strokeColor.store(ParseColorOption(command, L"stroke", 0x57FFFFFF));
                            g_solidRequested.store(true);
                            g_clearRequested.store(false);
                            g_acrylicRequested.store(false);
                            g_showLineRequested.store(CommandRequestsLine(command));
                            DispatchApply();
                            Log(L"command solid");
                        }
                        else
                        {
                            response = L"invalid";
                        }
                    }
                    else if (command.rfind(L"acrylic ", 0) == 0)
                    {
                        wchar_t* end = nullptr;
                        const wchar_t* start = command.c_str() + 8;
                        if (*start == L'#')
                        {
                            start++;
                        }

                        const auto color = wcstoul(start, &end, 16);
                        if (end != start)
                        {
                            g_acrylicColor.store(static_cast<unsigned int>(color));
                            g_acrylicBlurRadius.store(std::clamp(ParseDoubleOption(command, L"blur", 56.0), 0.0, 100.0));
                            g_acrylicLuminosityOpacity.store(std::clamp(ParseDoubleOption(command, L"lum", 0.42), 0.0, 1.0));
                            g_strokeColor.store(ParseColorOption(command, L"stroke", 0x57FFFFFF));
                            g_acrylicRequested.store(true);
                            g_solidRequested.store(false);
                            g_clearRequested.store(false);
                            g_showLineRequested.store(CommandRequestsLine(command));
                            DispatchApply();
                            Log(L"command acrylic");
                        }
                        else
                        {
                            response = L"invalid";
                        }
                    }
                    else if (command.rfind(L"restore", 0) == 0)
                    {
                        g_clearRequested.store(false);
                        g_solidRequested.store(false);
                        g_acrylicRequested.store(false);
                        g_showLineRequested.store(false);
                        g_acrylicBlurRadius.store(56.0);
                        g_acrylicLuminosityOpacity.store(0.42);
                        g_strokeColor.store(0x57FFFFFF);
                        DispatchApply();
                        Log(L"command restore");
                    }
                    else if (command.rfind(L"watchpid ", 0) == 0)
                    {
                        wchar_t* end = nullptr;
                        const wchar_t* start = command.c_str() + 9;
                        const auto pid = wcstoul(start, &end, 10);
                        if (end != start && WatchProcess(static_cast<DWORD>(pid)))
                        {
                            Log(L"command watchpid");
                        }
                        else
                        {
                            response = L"watch failed";
                        }
                    }
                    else if (command.rfind(L"status", 0) == 0)
                    {
                        std::scoped_lock lock(g_mutex);
                        response = L"backgrounds=" + std::to_wstring(g_backgrounds.size()) +
                            L";borders=" + std::to_wstring(g_borders.size()) +
                            L";clear=" + (g_clearRequested.load() ? std::wstring(L"1") : std::wstring(L"0")) +
                            L";solid=" + (g_solidRequested.load() ? std::wstring(L"1") : std::wstring(L"0")) +
                            L";acrylic=" + (g_acrylicRequested.load() ? std::wstring(L"1") : std::wstring(L"0")) +
                            L";line=" + (g_showLineRequested.load() ? std::wstring(L"1") : std::wstring(L"0")) +
                            L";blur=" + std::to_wstring(static_cast<int>(std::round(g_acrylicBlurRadius.load()))) +
                            L";lum=" + std::to_wstring(g_acrylicLuminosityOpacity.load()) +
                            L";stroke=#" + ToHexColor(g_strokeColor.load()) +
                            L";watchedPid=" + std::to_wstring(g_watchedPid.load());
                    }
                    else
                    {
                        response = L"unknown";
                    }

                    DWORD written = 0;
                    WriteFile(pipe, response.data(), static_cast<DWORD>(response.size() * sizeof(wchar_t)), &written, nullptr);
                }
            }

            DisconnectNamedPipe(pipe);
            CloseHandle(pipe);
        }
    }

    DWORD WINAPI DiagnosticsThread(void*)
    {
        Log(L"diagnostics thread started");

        HANDLE ready = CreateEventW(nullptr, TRUE, FALSE, kTapReadyEventName);
        if (ready)
        {
            ResetEvent(ready);
        }

        HMODULE xaml = LoadLibraryExW(L"Windows.UI.Xaml.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (!xaml)
        {
            Log(L"LoadLibraryEx Windows.UI.Xaml.dll failed");
            if (ready) CloseHandle(ready);
            return 1;
        }

        auto initialize = reinterpret_cast<InitializeXamlDiagnosticsExFn>(GetProcAddress(xaml, "InitializeXamlDiagnosticsEx"));
        if (!initialize)
        {
            Log(L"InitializeXamlDiagnosticsEx not found");
            if (ready) CloseHandle(ready);
            return 1;
        }

        const auto dllPath = GetDllPath();
        const DWORD pid = GetCurrentProcessId();

        HRESULT hr = E_FAIL;
        for (int attempt = 1; attempt <= 60; ++attempt)
        {
            const std::wstring endpoint = L"VisualDiagConnection" + std::to_wstring(attempt);
            std::thread([&]()
            {
                hr = initialize(endpoint.c_str(), pid, nullptr, dllPath.c_str(), CLSID_DesktopBeautifierTapSite, nullptr);
            }).join();

            if (SUCCEEDED(hr))
            {
                Log(L"InitializeXamlDiagnosticsEx succeeded");
                break;
            }

            LogHResult(L"InitializeXamlDiagnosticsEx attempt failed", hr);
            Sleep(500);
        }

        if (FAILED(hr))
        {
            LogHResult(L"InitializeXamlDiagnosticsEx failed", hr);
            if (ready)
            {
                SetEvent(ready);
            }
        }

        if (ready)
        {
            CloseHandle(ready);
        }

        return SUCCEEDED(hr) ? 0 : 1;
    }

    void StartExplorerWorkers()
    {
        if (!g_pipeStarted.exchange(true))
        {
            HANDLE thread = CreateThread(nullptr, 0, PipeThread, nullptr, 0, nullptr);
            if (thread) CloseHandle(thread);
        }

        if (!g_diagnosticsStarted.exchange(true))
        {
            HANDLE thread = CreateThread(nullptr, 0, DiagnosticsThread, nullptr, 0, nullptr);
            if (thread) CloseHandle(thread);
        }
    }
}

extern "C" __declspec(dllexport) LRESULT CALLBACK DesktopBeautifierHookProc(int code, WPARAM wParam, LPARAM lParam)
{
    return CallNextHookEx(nullptr, code, wParam, lParam);
}

STDAPI DllGetClassObject(REFCLSID clsid, REFIID riid, void** object)
{
    Log(L"DllGetClassObject called");
    if (!object)
    {
        return E_POINTER;
    }

    *object = nullptr;
    if (clsid != CLSID_DesktopBeautifierTapSite)
    {
        Log(L"DllGetClassObject class unavailable");
        return CLASS_E_CLASSNOTAVAILABLE;
    }

    auto factory = new ClassFactory();
    const HRESULT hr = factory->QueryInterface(riid, object);
    factory->Release();
    return hr;
}

STDAPI DllCanUnloadNow()
{
    return S_FALSE;
}

BOOL APIENTRY DllMain(HINSTANCE instance, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_module = instance;
        DisableThreadLibraryCalls(instance);

        if (IsExplorerProcess())
        {
            StartExplorerWorkers();
        }
    }

    return TRUE;
}
