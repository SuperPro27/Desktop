#include "DesktopFenceTapCommon.h"

#include <commctrl.h>
#include <exdisp.h>
#include <servprov.h>
#include <shlobj.h>
#include <shlwapi.h>

#include <algorithm>
#include <atomic>
#include <fstream>
#include <mutex>
#include <string>
#include <unordered_set>
#include <vector>

namespace
{
    HINSTANCE g_module = nullptr;
    HWND g_defView = nullptr;
    HWND g_listView = nullptr;
    std::once_flag g_initializeOnce;
    std::mutex g_stateMutex;
    std::unordered_set<std::wstring> g_hiddenIdentities;
    std::unordered_set<int> g_hiddenIndexes;
    std::atomic<DWORD> g_ownerProcessId{0};
    HMODULE g_selfReference = nullptr;
    HANDLE g_unsubscribedEvent = nullptr;

    std::wstring Normalize(std::wstring value)
    {
        std::replace(value.begin(), value.end(), L'/', L'\\');
        while (value.size() > 3 && value.back() == L'\\')
        {
            value.pop_back();
        }

        if (!value.empty())
        {
            CharLowerBuffW(value.data(), static_cast<DWORD>(value.size()));
        }

        return value;
    }

    HWND FindDesktopDefView()
    {
        HWND progman = FindWindowW(L"Progman", nullptr);
        if (progman)
        {
            HWND view = FindWindowExW(progman, nullptr, L"SHELLDLL_DefView", nullptr);
            if (view)
            {
                return view;
            }
        }

        HWND result = nullptr;
        EnumWindows([](HWND window, LPARAM parameter) -> BOOL
        {
            HWND view = FindWindowExW(window, nullptr, L"SHELLDLL_DefView", nullptr);
            if (view)
            {
                *reinterpret_cast<HWND*>(parameter) = view;
                return FALSE;
            }

            return TRUE;
        }, reinterpret_cast<LPARAM>(&result));
        return result;
    }

    bool ReadUtf8Lines(const std::wstring& path, std::unordered_set<std::wstring>& values)
    {
        std::ifstream stream(path, std::ios::binary);
        if (!stream)
        {
            return false;
        }

        std::string bytes((std::istreambuf_iterator<char>(stream)), std::istreambuf_iterator<char>());
        if (bytes.size() >= 3 &&
            static_cast<unsigned char>(bytes[0]) == 0xEF &&
            static_cast<unsigned char>(bytes[1]) == 0xBB &&
            static_cast<unsigned char>(bytes[2]) == 0xBF)
        {
            bytes.erase(0, 3);
        }

        if (bytes.empty())
        {
            return true;
        }

        int length = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, bytes.data(), static_cast<int>(bytes.size()), nullptr, 0);
        if (length <= 0)
        {
            return false;
        }

        std::wstring text(static_cast<size_t>(length), L'\0');
        MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, bytes.data(), static_cast<int>(bytes.size()), text.data(), length);
        size_t start = 0;
        while (start <= text.size())
        {
            size_t end = text.find_first_of(L"\r\n", start);
            std::wstring line = text.substr(start, end == std::wstring::npos ? std::wstring::npos : end - start);
            if (!line.empty())
            {
                values.insert(Normalize(std::move(line)));
            }

            if (end == std::wstring::npos)
            {
                break;
            }

            start = end + 1;
            while (start < text.size() && (text[start] == L'\r' || text[start] == L'\n'))
            {
                ++start;
            }
        }

        return true;
    }

    HRESULT GetDesktopFolderView(IFolderView** folderView)
    {
        *folderView = nullptr;
        IShellWindows* shellWindows = nullptr;
        HRESULT result = CoCreateInstance(CLSID_ShellWindows, nullptr, CLSCTX_LOCAL_SERVER, IID_PPV_ARGS(&shellWindows));
        if (FAILED(result))
        {
            return result;
        }

        VARIANT location{};
        VARIANT root{};
        VariantInit(&location);
        VariantInit(&root);
        long windowHandle = 0;
        IDispatch* dispatch = nullptr;
        result = shellWindows->FindWindowSW(&location, &root, SWC_DESKTOP, &windowHandle, SWFO_NEEDDISPATCH, &dispatch);
        shellWindows->Release();
        if (FAILED(result) || !dispatch)
        {
            return FAILED(result) ? result : E_NOINTERFACE;
        }

        IServiceProvider* provider = nullptr;
        result = dispatch->QueryInterface(IID_PPV_ARGS(&provider));
        dispatch->Release();
        if (FAILED(result))
        {
            return result;
        }

        IShellBrowser* browser = nullptr;
        result = provider->QueryService(SID_STopLevelBrowser, IID_PPV_ARGS(&browser));
        provider->Release();
        if (FAILED(result))
        {
            return result;
        }

        IShellView* shellView = nullptr;
        result = browser->QueryActiveShellView(&shellView);
        browser->Release();
        if (FAILED(result))
        {
            return result;
        }

        result = shellView->QueryInterface(IID_PPV_ARGS(folderView));
        shellView->Release();
        return result;
    }

    void RebuildHiddenIndexes()
    {
        std::unordered_set<std::wstring> identities;
        {
            std::scoped_lock lock(g_stateMutex);
            identities = g_hiddenIdentities;
        }

        std::unordered_set<int> indexes;
        if (!identities.empty())
        {
            IFolderView* view = nullptr;
            if (SUCCEEDED(GetDesktopFolderView(&view)) && view)
            {
                IShellFolder* folder = nullptr;
                if (SUCCEEDED(view->GetFolder(IID_PPV_ARGS(&folder))) && folder)
                {
                    int count = 0;
                    if (SUCCEEDED(view->ItemCount(SVGIO_ALLVIEW, &count)))
                    {
                        for (int index = 0; index < count; ++index)
                        {
                            PITEMID_CHILD pidl = nullptr;
                            if (FAILED(view->Item(index, &pidl)) || !pidl)
                            {
                                continue;
                            }

                            STRRET value{};
                            wchar_t buffer[32768]{};
                            if (SUCCEEDED(folder->GetDisplayNameOf(pidl, SHGDN_FORPARSING, &value)) &&
                                SUCCEEDED(StrRetToBufW(&value, pidl, buffer, static_cast<UINT>(std::size(buffer)))) &&
                                identities.contains(Normalize(buffer)))
                            {
                                indexes.insert(index);
                            }

                            CoTaskMemFree(pidl);
                        }
                    }

                    folder->Release();
                }

                view->Release();
            }
        }

        {
            std::scoped_lock lock(g_stateMutex);
            g_hiddenIndexes = std::move(indexes);
        }

        if (g_listView)
        {
            InvalidateRect(g_listView, nullptr, TRUE);
            UpdateWindow(g_listView);
        }
    }

    LRESULT CALLBACK DefViewSubclassProc(
        HWND window,
        UINT message,
        WPARAM wParam,
        LPARAM lParam,
        UINT_PTR,
        DWORD_PTR)
    {
        if (message == kDesktopFenceTapApplyMessage)
        {
            if (wParam == 1)
            {
                {
                    std::scoped_lock lock(g_stateMutex);
                    g_hiddenIdentities.clear();
                    g_hiddenIndexes.clear();
                }
                if (g_listView)
                {
                    InvalidateRect(g_listView, nullptr, TRUE);
                    UpdateWindow(g_listView);
                }
                RemoveWindowSubclass(window, DefViewSubclassProc, 1);
                if (g_unsubscribedEvent)
                {
                    SetEvent(g_unsubscribedEvent);
                }
                return 0;
            }

            RebuildHiddenIndexes();
            return 0;
        }

        if (message == WM_NOTIFY && lParam)
        {
            auto* header = reinterpret_cast<NMHDR*>(lParam);
            if (header->hwndFrom == g_listView && header->code == NM_CUSTOMDRAW)
            {
                auto* draw = reinterpret_cast<NMLVCUSTOMDRAW*>(lParam);
                if (draw->nmcd.dwDrawStage == CDDS_PREPAINT)
                {
                    LRESULT original = DefSubclassProc(window, message, wParam, lParam);
                    return original | CDRF_NOTIFYITEMDRAW;
                }

                if (draw->nmcd.dwDrawStage == CDDS_ITEMPREPAINT)
                {
                    const int index = static_cast<int>(draw->nmcd.dwItemSpec);
                    std::scoped_lock lock(g_stateMutex);
                    if (g_hiddenIndexes.contains(index))
                    {
                        return CDRF_SKIPDEFAULT;
                    }
                }
            }
        }

        return DefSubclassProc(window, message, wParam, lParam);
    }

    void RestoreWhenOwnerExits(DWORD processId)
    {
        HANDLE process = OpenProcess(SYNCHRONIZE, FALSE, processId);
        if (!process)
        {
            return;
        }

        WaitForSingleObject(process, INFINITE);
        CloseHandle(process);
        {
            std::scoped_lock lock(g_stateMutex);
            g_hiddenIdentities.clear();
        }

        if (g_defView)
        {
            PostMessageW(g_defView, kDesktopFenceTapApplyMessage, 0, 0);
        }
    }

    DWORD WINAPI PipeThread(void*)
    {
        while (true)
        {
            HANDLE pipe = CreateNamedPipeW(
                kDesktopFenceTapPipe,
                PIPE_ACCESS_DUPLEX,
                PIPE_TYPE_MESSAGE | PIPE_READMODE_MESSAGE | PIPE_WAIT,
                1,
                4096,
                65536,
                0,
                nullptr);
            if (pipe == INVALID_HANDLE_VALUE)
            {
                return 1;
            }

            BOOL connected = ConnectNamedPipe(pipe, nullptr) || GetLastError() == ERROR_PIPE_CONNECTED;
            std::wstring reply = L"error";
            if (connected)
            {
                std::vector<wchar_t> buffer(32768);
                DWORD bytesRead = 0;
                if (ReadFile(pipe, buffer.data(), static_cast<DWORD>(buffer.size() * sizeof(wchar_t)), &bytesRead, nullptr))
                {
                    std::wstring command(buffer.data(), bytesRead / sizeof(wchar_t));
                    if (command.rfind(L"apply ", 0) == 0)
                    {
                        std::unordered_set<std::wstring> identities;
                        if (ReadUtf8Lines(command.substr(6), identities))
                        {
                            {
                                std::scoped_lock lock(g_stateMutex);
                                g_hiddenIdentities = std::move(identities);
                            }
                            PostMessageW(g_defView, kDesktopFenceTapApplyMessage, 0, 0);
                            reply = L"ok";
                        }
                    }
                    else if (command == L"restore")
                    {
                        {
                            std::scoped_lock lock(g_stateMutex);
                            g_hiddenIdentities.clear();
                        }
                        PostMessageW(g_defView, kDesktopFenceTapApplyMessage, 0, 0);
                        reply = L"ok";
                    }
                    else if (command == L"status")
                    {
                        reply = L"ok";
                    }
                    else if (command == L"stop")
                    {
                        ResetEvent(g_unsubscribedEvent);
                        PostMessageW(g_defView, kDesktopFenceTapApplyMessage, 1, 0);
                        reply = WaitForSingleObject(g_unsubscribedEvent, 3000) == WAIT_OBJECT_0
                            ? L"ok"
                            : L"error";
                    }
                    else if (command.rfind(L"watchpid ", 0) == 0)
                    {
                        DWORD processId = static_cast<DWORD>(_wtoi(command.c_str() + 9));
                        if (processId > 0 && g_ownerProcessId.exchange(processId) != processId)
                        {
                            HANDLE thread = CreateThread(nullptr, 0, [](void* value) -> DWORD
                            {
                                RestoreWhenOwnerExits(static_cast<DWORD>(reinterpret_cast<ULONG_PTR>(value)));
                                return 0;
                            }, reinterpret_cast<void*>(static_cast<ULONG_PTR>(processId)), 0, nullptr);
                            if (thread)
                            {
                                CloseHandle(thread);
                                reply = L"ok";
                            }
                        }
                        else
                        {
                            reply = L"ok";
                        }
                    }
                }
            }

            DWORD written = 0;
            WriteFile(pipe, reply.data(), static_cast<DWORD>(reply.size() * sizeof(wchar_t)), &written, nullptr);
            FlushFileBuffers(pipe);
            DisconnectNamedPipe(pipe);
            CloseHandle(pipe);
            if (reply == L"ok" && connected && g_unsubscribedEvent &&
                WaitForSingleObject(g_unsubscribedEvent, 0) == WAIT_OBJECT_0)
            {
                CloseHandle(g_unsubscribedEvent);
                g_unsubscribedEvent = nullptr;
                FreeLibraryAndExitThread(g_selfReference, 0);
            }
        }
    }

    void Initialize()
    {
        g_unsubscribedEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        GetModuleHandleExW(
            GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS,
            reinterpret_cast<LPCWSTR>(&g_module),
            &g_selfReference);
        g_defView = FindDesktopDefView();
        g_listView = g_defView ? FindWindowExW(g_defView, nullptr, L"SysListView32", nullptr) : nullptr;
        if (!g_defView || !g_listView || !SetWindowSubclass(g_defView, DefViewSubclassProc, 1, 0))
        {
            return;
        }

        HANDLE thread = CreateThread(nullptr, 0, PipeThread, nullptr, 0, nullptr);
        if (thread)
        {
            CloseHandle(thread);
        }

        HANDLE ready = OpenEventW(EVENT_MODIFY_STATE, FALSE, kDesktopFenceTapReadyEvent);
        if (ready)
        {
            SetEvent(ready);
            CloseHandle(ready);
        }
    }
}

extern "C" __declspec(dllexport) LRESULT CALLBACK DesktopBeautifierDesktopFenceHookProc(
    int code,
    WPARAM wParam,
    LPARAM lParam)
{
    if (code >= 0)
    {
        std::call_once(g_initializeOnce, Initialize);
    }

    return CallNextHookEx(nullptr, code, wParam, lParam);
}

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, void*)
{
    if (reason == DLL_PROCESS_ATTACH)
    {
        g_module = instance;
        DisableThreadLibraryCalls(instance);
    }

    return TRUE;
}
