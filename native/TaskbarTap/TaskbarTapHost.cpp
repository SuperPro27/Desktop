#include "TaskbarTapCommon.h"

#include <filesystem>
#include <iostream>
#include <string>

namespace
{
    enum class TaskbarBrush
    {
        Acrylic = 0,
        SolidColor = 1
    };

    struct __declspec(uuid("5bcf9150-c28a-4ef2-913c-4c3ea2f5ead0")) ITaskbarAppearanceService : IUnknown
    {
        virtual HRESULT STDMETHODCALLTYPE SetTaskbarAppearance(HWND taskbar, TaskbarBrush brush, UINT color) = 0;
        virtual HRESULT STDMETHODCALLTYPE SetTaskbarBlur(HWND taskbar, UINT color, FLOAT blurAmount) = 0;
        virtual HRESULT STDMETHODCALLTYPE ReturnTaskbarToDefaultAppearance(HWND taskbar) = 0;
        virtual HRESULT STDMETHODCALLTYPE SetTaskbarBorderVisibility(HWND taskbar, BOOL visible) = 0;
        virtual HRESULT STDMETHODCALLTYPE RestoreAllTaskbarsToDefault() = 0;
        virtual HRESULT STDMETHODCALLTYPE RestoreAllTaskbarsToDefaultWhenProcessDies(DWORD pid) = 0;
        virtual HRESULT STDMETHODCALLTYPE KillExplorerWhenPackageUninstalls(LPCWSTR packageFullName) = 0;
    };

    using InjectExplorerTapFn = HRESULT (WINAPI*)(HWND window, REFIID riid, void** object);

    std::filesystem::path GetExecutableDirectory()
    {
        std::wstring path(MAX_PATH, L'\0');
        DWORD length = GetModuleFileNameW(nullptr, path.data(), static_cast<DWORD>(path.size()));
        while (length == path.size())
        {
            path.resize(path.size() * 2);
            length = GetModuleFileNameW(nullptr, path.data(), static_cast<DWORD>(path.size()));
        }

        path.resize(length);
        return std::filesystem::path(path).parent_path();
    }

    bool WaitForPipe(DWORD timeoutMs)
    {
        const DWORD start = GetTickCount();
        while (GetTickCount() - start < timeoutMs)
        {
            if (WaitNamedPipeW(kTapPipeName, 250))
            {
                return true;
            }

            if (GetLastError() == ERROR_FILE_NOT_FOUND)
            {
                Sleep(250);
            }
        }

        return false;
    }

    int SendCommand(std::wstring_view command)
    {
        if (!WaitForPipe(15000))
        {
            std::wcerr << L"pipe not ready\n";
            return 2;
        }

        HANDLE pipe = CreateFileW(
            kTapPipeName,
            GENERIC_READ | GENERIC_WRITE,
            0,
            nullptr,
            OPEN_EXISTING,
            0,
            nullptr);
        if (pipe == INVALID_HANDLE_VALUE)
        {
            std::wcerr << L"open pipe failed: " << GetLastError() << L"\n";
            return 3;
        }

        DWORD written = 0;
        if (!WriteFile(pipe, command.data(), static_cast<DWORD>(command.size() * sizeof(wchar_t)), &written, nullptr))
        {
            std::wcerr << L"write pipe failed: " << GetLastError() << L"\n";
            CloseHandle(pipe);
            return 4;
        }

        wchar_t buffer[256]{};
        DWORD read = 0;
        if (ReadFile(pipe, buffer, sizeof(buffer) - sizeof(wchar_t), &read, nullptr))
        {
            std::wcout << std::wstring(buffer, read / sizeof(wchar_t)) << L"\n";
        }

        CloseHandle(pipe);
        return 0;
    }

    HWND FindMainTaskbar()
    {
        return FindWindowW(L"Shell_TrayWnd", nullptr);
    }

    int Inject()
    {
        if (WaitForPipe(500))
        {
            std::wcout << L"already injected\n";
            return 0;
        }

        HWND taskbar = FindMainTaskbar();
        if (!taskbar)
        {
            std::wcerr << L"Shell_TrayWnd not found\n";
            return 10;
        }

        DWORD pid = 0;
        DWORD threadId = GetWindowThreadProcessId(taskbar, &pid);
        if (!threadId)
        {
            std::wcerr << L"taskbar thread not found\n";
            return 11;
        }

        auto dllPath = GetExecutableDirectory() / L"TaskbarTap.dll";
        HMODULE module = LoadLibraryW(dllPath.c_str());
        if (!module)
        {
            std::wcerr << L"load dll failed: " << GetLastError() << L"\n";
            return 12;
        }

        auto hookProc = reinterpret_cast<HOOKPROC>(GetProcAddress(module, "DesktopBeautifierHookProc"));
        if (!hookProc)
        {
            std::wcerr << L"hook proc not found\n";
            return 13;
        }

        HANDLE ready = CreateEventW(nullptr, TRUE, FALSE, kTapReadyEventName);
        if (ready)
        {
            ResetEvent(ready);
        }

        HHOOK hook = SetWindowsHookExW(WH_CALLWNDPROC, hookProc, module, threadId);
        if (!hook)
        {
            std::wcerr << L"SetWindowsHookEx failed: " << GetLastError() << L"\n";
            if (ready) CloseHandle(ready);
            return 14;
        }

        SendMessageW(taskbar, WM_NULL, 0, 0);

        DWORD waitResult = ready ? WaitForSingleObject(ready, 35000) : WAIT_FAILED;
        UnhookWindowsHookEx(hook);
        if (ready)
        {
            CloseHandle(ready);
        }

        if (waitResult != WAIT_OBJECT_0)
        {
            std::wcerr << L"tap ready wait failed: " << waitResult << L"\n";
            return 15;
        }

        std::wcout << L"injected\n";
        return 0;
    }

    int RunGoldenCommand(std::wstring_view command, const std::filesystem::path& officialDirectory)
    {
        const auto absoluteDirectory = std::filesystem::absolute(officialDirectory);
        SetDllDirectoryW(absoluteDirectory.c_str());
        const auto dllPath = absoluteDirectory / L"ExplorerTAP.dll";
        HMODULE module = LoadLibraryExW(dllPath.c_str(), nullptr, LOAD_WITH_ALTERED_SEARCH_PATH);
        if (!module)
        {
            std::wcerr << L"load official ExplorerTAP.dll failed: " << GetLastError() << L"\n";
            return 30;
        }

        auto inject = reinterpret_cast<InjectExplorerTapFn>(GetProcAddress(module, "InjectExplorerTAP"));
        if (!inject)
        {
            std::wcerr << L"official InjectExplorerTAP not found\n";
            return 31;
        }

        HWND taskbar = FindMainTaskbar();
        if (!taskbar)
        {
            std::wcerr << L"Shell_TrayWnd not found\n";
            return 32;
        }

        HRESULT hr = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
        const bool uninitialize = SUCCEEDED(hr);
        if (FAILED(hr) && hr != RPC_E_CHANGED_MODE)
        {
            std::wcerr << L"CoInitializeEx failed: 0x" << std::hex << hr << L"\n";
            return 33;
        }

        ITaskbarAppearanceService* service = nullptr;
        hr = inject(taskbar, __uuidof(ITaskbarAppearanceService), reinterpret_cast<void**>(&service));
        if (FAILED(hr))
        {
            std::wcerr << L"official InjectExplorerTAP failed: 0x" << std::hex << hr << L"\n";
            if (uninitialize)
            {
                CoUninitialize();
            }
            return 34;
        }

        std::wcout << L"official injected\n";
        if (command == L"golden-clear")
        {
            hr = service->SetTaskbarAppearance(taskbar, TaskbarBrush::SolidColor, 0x00000000);
            if (SUCCEEDED(hr))
            {
                hr = service->SetTaskbarBorderVisibility(taskbar, FALSE);
            }
        }
        else if (command == L"golden-restore")
        {
            hr = service->RestoreAllTaskbarsToDefault();
        }

        service->Release();
        if (uninitialize)
        {
            CoUninitialize();
        }

        if (FAILED(hr))
        {
            std::wcerr << L"official command failed: 0x" << std::hex << hr << L"\n";
            return 35;
        }

        std::wcout << L"ok\n";
        return 0;
    }
}

int wmain(int argc, wchar_t** argv)
{
    std::wstring command = argc > 1 ? argv[1] : L"status";
    if (command == L"clear" || command == L"restore" || command == L"solid" || command == L"acrylic" || command == L"watchpid")
    {
        for (int index = 2; index < argc; index++)
        {
            command += L" ";
            command += argv[index];
        }
    }

    if (command == L"inject")
    {
        return Inject();
    }

    if (command == L"clear" || command.rfind(L"clear ", 0) == 0 || command == L"restore" || command.rfind(L"restore ", 0) == 0 || command == L"status" || command.rfind(L"solid ", 0) == 0 || command.rfind(L"acrylic ", 0) == 0 || command.rfind(L"watchpid ", 0) == 0)
    {
        int injectResult = Inject();
        if (injectResult != 0 && command != L"status")
        {
            return injectResult;
        }

        return SendCommand(command);
    }

    if (command == L"golden-status" || command == L"golden-clear" || command == L"golden-restore")
    {
        const std::filesystem::path officialDirectory = argc > 2 ? argv[2] : GetExecutableDirectory();
        return RunGoldenCommand(command, officialDirectory);
    }

    std::wcerr << L"usage: TaskbarTapHost.exe inject|clear [stroke #AARRGGBB line|noline]|restore|status|solid #AARRGGBB [stroke #AARRGGBB line|noline]|acrylic #AARRGGBB [blur N lum N stroke #AARRGGBB line|noline]|watchpid PID|golden-status|golden-clear|golden-restore [official-dir]\n";
    return 1;
}
