#include "DesktopFenceTapCommon.h"

#include <filesystem>
#include <iostream>
#include <string>

namespace
{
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

    HWND FindDesktopDefView()
    {
        HWND progman = FindWindowW(L"Progman", nullptr);
        if (progman)
        {
            HWND view = FindWindowExW(progman, nullptr, L"SHELLDLL_DefView", nullptr);
            if (view) return view;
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

    bool WaitForPipe(DWORD timeout)
    {
        return WaitNamedPipeW(kDesktopFenceTapPipe, timeout) != FALSE;
    }

    int Inject()
    {
        if (WaitForPipe(100)) return 0;
        HWND defView = FindDesktopDefView();
        if (!defView) return 10;
        DWORD processId = 0;
        DWORD threadId = GetWindowThreadProcessId(defView, &processId);
        if (!threadId) return 11;

        auto dllPath = GetExecutableDirectory() / L"DesktopFenceTap.dll";
        HMODULE module = LoadLibraryW(dllPath.c_str());
        if (!module) return 12;
        auto hookProc = reinterpret_cast<HOOKPROC>(GetProcAddress(module, "DesktopBeautifierDesktopFenceHookProc"));
        if (!hookProc) return 13;

        HANDLE ready = CreateEventW(nullptr, TRUE, FALSE, kDesktopFenceTapReadyEvent);
        if (!ready) return 14;
        ResetEvent(ready);
        HHOOK hook = SetWindowsHookExW(WH_CALLWNDPROC, hookProc, module, threadId);
        if (!hook)
        {
            CloseHandle(ready);
            return 15;
        }

        SendMessageW(defView, WM_NULL, 0, 0);
        DWORD wait = WaitForSingleObject(ready, 5000);
        UnhookWindowsHookEx(hook);
        CloseHandle(ready);
        FreeLibrary(module);
        return wait == WAIT_OBJECT_0 ? 0 : 16;
    }

    int SendCommand(const std::wstring& command)
    {
        int injectResult = Inject();
        if (injectResult != 0) return injectResult;
        if (!WaitForPipe(5000)) return 20;

        HANDLE pipe = CreateFileW(kDesktopFenceTapPipe, GENERIC_READ | GENERIC_WRITE, 0, nullptr, OPEN_EXISTING, 0, nullptr);
        if (pipe == INVALID_HANDLE_VALUE) return 21;
        DWORD written = 0;
        if (!WriteFile(pipe, command.data(), static_cast<DWORD>(command.size() * sizeof(wchar_t)), &written, nullptr))
        {
            CloseHandle(pipe);
            return 22;
        }

        wchar_t reply[4096]{};
        DWORD read = 0;
        bool success = false;
        if (ReadFile(pipe, reply, sizeof(reply) - sizeof(wchar_t), &read, nullptr) != FALSE)
        {
            const std::wstring response(reply, read / sizeof(wchar_t));
            std::wcout << response;
            // `status` 是成功的只读探测响应，不以 `ok` 开头。
            // 不能把它误判为注入失败，否则主程序会一直停留在“正在连接”。
            success = response == L"ok" ||
                response.rfind(L"ok ", 0) == 0 ||
                response.rfind(L"status ", 0) == 0;
        }
        CloseHandle(pipe);
        return success ? 0 : 23;
    }
}

int wmain(int argc, wchar_t** argv)
{
    if (argc < 2) return 2;
    std::wstring command = argv[1];
    for (int index = 2; index < argc; ++index)
    {
        command += L" ";
        command += argv[index];
    }
    return SendCommand(command);
}
