#pragma once

#include <windows.h>

inline constexpr wchar_t kDesktopFenceTapReadyEvent[] = L"Local\\DesktopBeautifier.DesktopFenceTap.Ready";
inline constexpr wchar_t kDesktopFenceTapPipe[] = L"\\\\.\\pipe\\DesktopBeautifier.DesktopFenceTap";
inline constexpr UINT kDesktopFenceTapApplyMessage = WM_APP + 0x5A1;

