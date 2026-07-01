#pragma once

#include <windows.h>

inline constexpr wchar_t kTapReadyEventName[] = L"Local\\DesktopBeautifier.TaskbarTap.Ready";
inline constexpr wchar_t kTapPipeName[] = L"\\\\.\\pipe\\DesktopBeautifier.TaskbarTap";
inline constexpr wchar_t kTapLogFileName[] = L"DesktopBeautifier.TaskbarTap.log";

inline constexpr CLSID CLSID_DesktopBeautifierTapSite = {
    0x5fdb1511,
    0x4db1,
    0x4a6a,
    {0x91, 0x8f, 0x48, 0xe0, 0x70, 0x11, 0x0d, 0xb7}
};
