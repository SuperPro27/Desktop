#include "DesktopFenceTapCommon.h"

#include <commctrl.h>
#include <exdisp.h>
#include <servprov.h>
#include <shlobj.h>
#include <shlwapi.h>

#include <algorithm>
#include <atomic>
#include <cstdlib>
#include <fstream>
#include <mutex>
#include <sstream>
#include <string>
#include <unordered_map>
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
    constexpr UINT_PTR kReapplyTimer = 0xDB51;
    bool g_applyingState = false;

    struct MemberPlacement
    {
        std::wstring identity;
        std::wstring fenceId;
        int order = 0;
        POINT position{};
        RECT slot{};
    };

    struct ContentBounds
    {
        std::wstring fenceId;
        RECT bounds{};
    };

    struct LoosePlacement
    {
        std::wstring identity;
        POINT position{};
    };

    struct LayoutState
    {
        long long generation = 0;
        std::vector<ContentBounds> fences;
        std::vector<MemberPlacement> members;
        std::vector<LoosePlacement> looseItems;
    };

    size_t PlacementCount(const LayoutState& layout)
    {
        return layout.members.size() + layout.looseItems.size();
    }

    LayoutState g_pendingLayout;
    LayoutState g_appliedLayout;
    std::wstring g_layoutReply = L"error";
    int g_layoutParseError = 0;
    FOLDERFLAGS g_originalFolderFlags = static_cast<FOLDERFLAGS>(0);
    bool g_haveOriginalFolderFlags = false;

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

    bool DecodeBase64(const std::wstring& encoded, std::wstring& value)
    {
        if (encoded.empty() || encoded.size() % 2 != 0) return false;
        std::vector<BYTE> bytes;
        bytes.reserve(encoded.size() / 2);
        auto digit = [](wchar_t character) -> int
        {
            if (character >= L'0' && character <= L'9') return character - L'0';
            if (character >= L'A' && character <= L'F') return character - L'A' + 10;
            if (character >= L'a' && character <= L'f') return character - L'a' + 10;
            return -1;
        };
        for (size_t index = 0; index < encoded.size(); index += 2)
        {
            const int high = digit(encoded[index]);
            const int low = digit(encoded[index + 1]);
            if (high < 0 || low < 0) return false;
            bytes.push_back(static_cast<BYTE>((high << 4) | low));
        }
        int length = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS,
            reinterpret_cast<char*>(bytes.data()), static_cast<int>(bytes.size()), nullptr, 0);
        if (length <= 0) return false;
        value.assign(static_cast<size_t>(length), L'\0');
        MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS,
            reinterpret_cast<char*>(bytes.data()), static_cast<int>(bytes.size()), value.data(), length);
        return true;
    }

    bool ReadLayoutState(const std::wstring& path, LayoutState& state)
    {
        g_layoutParseError = 0;
        std::ifstream stream(path, std::ios::binary);
        if (!stream)
        {
            g_layoutParseError = 1;
            return false;
        }
        std::string bytes((std::istreambuf_iterator<char>(stream)), std::istreambuf_iterator<char>());
        if (bytes.size() >= 3 && static_cast<unsigned char>(bytes[0]) == 0xEF &&
            static_cast<unsigned char>(bytes[1]) == 0xBB && static_cast<unsigned char>(bytes[2]) == 0xBF)
        {
            bytes.erase(0, 3);
        }
        int length = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, bytes.data(), static_cast<int>(bytes.size()), nullptr, 0);
        if (length <= 0)
        {
            g_layoutParseError = 2;
            return false;
        }
        std::wstring text(static_cast<size_t>(length), L'\0');
        MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, bytes.data(), static_cast<int>(bytes.size()), text.data(), length);
        LayoutState parsed;
        std::wstringstream lines(text);
        std::wstring line;
        while (std::getline(lines, line))
        {
            if (!line.empty() && line.back() == L'\r') line.pop_back();
            std::vector<std::wstring> fields;
            size_t start = 0;
            while (start <= line.size())
            {
                size_t end = line.find(L'\t', start);
                fields.push_back(line.substr(start, end == std::wstring::npos ? std::wstring::npos : end - start));
                if (end == std::wstring::npos) break;
                start = end + 1;
            }
            if (fields.size() >= 3 && fields[0] == L"V")
            {
                if (fields[1] != L"3") { g_layoutParseError = 3; return false; }
                parsed.generation = _wtoi64(fields[2].c_str());
            }
            else if (fields.size() >= 6 && fields[0] == L"F")
            {
                ContentBounds fence;
                if (!DecodeBase64(fields[1], fence.fenceId)) { g_layoutParseError = 4; return false; }
                fence.bounds.left = _wtoi(fields[2].c_str());
                fence.bounds.top = _wtoi(fields[3].c_str());
                fence.bounds.right = _wtoi(fields[4].c_str());
                fence.bounds.bottom = _wtoi(fields[5].c_str());
                if (fence.fenceId.empty() || fence.bounds.right <= fence.bounds.left ||
                    fence.bounds.bottom <= fence.bounds.top) { g_layoutParseError = 5; return false; }
                parsed.fences.push_back(std::move(fence));
            }
            else if (fields.size() >= 10 && fields[0] == L"M")
            {
                MemberPlacement member;
                if (!DecodeBase64(fields[1], member.identity) ||
                    !DecodeBase64(fields[2], member.fenceId)) { g_layoutParseError = 6; return false; }
                member.identity = Normalize(std::move(member.identity));
                member.order = _wtoi(fields[3].c_str());
                member.position.x = _wtoi(fields[4].c_str());
                member.position.y = _wtoi(fields[5].c_str());
                member.slot.left = _wtoi(fields[6].c_str());
                member.slot.top = _wtoi(fields[7].c_str());
                member.slot.right = _wtoi(fields[8].c_str());
                member.slot.bottom = _wtoi(fields[9].c_str());
                if (member.identity.empty() || member.fenceId.empty() ||
                    member.slot.right <= member.slot.left || member.slot.bottom <= member.slot.top)
                {
                    g_layoutParseError = 7;
                    return false;
                }
                parsed.members.push_back(std::move(member));
            }
            else if (fields.size() >= 4 && fields[0] == L"L")
            {
                LoosePlacement item;
                if (!DecodeBase64(fields[1], item.identity)) { g_layoutParseError = 8; return false; }
                item.identity = Normalize(std::move(item.identity));
                item.position.x = _wtoi(fields[2].c_str());
                item.position.y = _wtoi(fields[3].c_str());
                if (item.identity.empty()) { g_layoutParseError = 9; return false; }
                parsed.looseItems.push_back(std::move(item));
            }
        }
        if (parsed.generation <= 0) { g_layoutParseError = 10; return false; }
        state = std::move(parsed);
        return true;
    }

    bool ValidateLayoutState(const LayoutState& layout)
    {
        if (PlacementCount(layout) == 0) return true;
        if (!g_listView || (!layout.members.empty() && layout.fences.empty())) return false;
        POINT viewOrigin{};
        if (!ClientToScreen(g_listView, &viewOrigin)) return false;

        std::unordered_set<std::wstring> identities;

        for (const auto& member : layout.members)
        {
            if (!identities.insert(member.identity).second) return false;
            auto fence = std::find_if(layout.fences.begin(), layout.fences.end(),
                [&member](const ContentBounds& candidate)
                {
                    return candidate.fenceId == member.fenceId;
                });
            if (fence == layout.fences.end() ||
                member.slot.left < fence->bounds.left || member.slot.top < fence->bounds.top ||
                member.slot.right > fence->bounds.right || member.slot.bottom > fence->bounds.bottom ||
                viewOrigin.x + member.position.x != member.slot.left ||
                viewOrigin.y + member.position.y != member.slot.top)
            {
                return false;
            }
        }
        for (const auto& item : layout.looseItems)
        {
            if (!identities.insert(item.identity).second) return false;
        }
        return true;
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

    HRESULT GetDesktopShellView(IShellView** shellView)
    {
        *shellView = nullptr;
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

        result = browser->QueryActiveShellView(shellView);
        browser->Release();
        return result;
    }

    HRESULT GetDesktopFolderView(IFolderView** folderView)
    {
        *folderView = nullptr;
        IShellView* shellView = nullptr;
        HRESULT result = GetDesktopShellView(&shellView);
        if (FAILED(result) || !shellView)
        {
            return FAILED(result) ? result : E_NOINTERFACE;
        }

        result = shellView->QueryInterface(IID_PPV_ARGS(folderView));
        shellView->Release();
        return result;
    }

    bool TryGetIdentityForPidl(IShellFolder* folder, PCUITEMID_CHILD pidl, std::wstring& identity)
    {
        identity.clear();
        STRRET value{};
        wchar_t buffer[32768]{};
        const bool success =
            SUCCEEDED(folder->GetDisplayNameOf(pidl, SHGDN_FORPARSING, &value)) &&
            SUCCEEDED(StrRetToBufW(&value, pidl, buffer, static_cast<UINT>(std::size(buffer))));
        if (success)
        {
            identity = Normalize(buffer);
        }
        return success;
    }

    bool TryGetIdentityAt(IFolderView* view, IShellFolder* folder, int index, std::wstring& identity)
    {
        PITEMID_CHILD pidl = nullptr;
        if (FAILED(view->Item(index, &pidl)) || !pidl) return false;
        const bool success = TryGetIdentityForPidl(folder, pidl, identity);
        CoTaskMemFree(pidl);
        return success;
    }

    bool RefreshDesktopView()
    {
        IShellView* shellView = nullptr;
        if (FAILED(GetDesktopShellView(&shellView)) || !shellView)
        {
            return false;
        }

        const HRESULT result = shellView->Refresh();
        shellView->Release();
        return SUCCEEDED(result);
    }

    bool ApplyMemberLayout(const LayoutState& layout, int& matched, int& positioned)
    {
        matched = 0;
        positioned = 0;
        if (layout.generation < g_appliedLayout.generation)
        {
            return false;
        }

        if (!ValidateLayoutState(layout))
        {
            return false;
        }

        if (PlacementCount(layout) == 0)
        {
            g_appliedLayout = layout;
            return true;
        }

        IFolderView* view = nullptr;
        if (FAILED(GetDesktopFolderView(&view)) || !view)
        {
            return false;
        }
        IShellFolder* folder = nullptr;
        if (FAILED(view->GetFolder(IID_PPV_ARGS(&folder))) || !folder)
        {
            view->Release();
            return false;
        }

        std::unordered_map<std::wstring, PITEMID_CHILD> desktopItems;
        int count = 0;
        if (SUCCEEDED(view->ItemCount(SVGIO_ALLVIEW, &count)))
        {
            for (int index = 0; index < count; ++index)
            {
                PITEMID_CHILD pidl = nullptr;
                if (FAILED(view->Item(index, &pidl)) || !pidl) continue;
                std::wstring identity;
                if (TryGetIdentityForPidl(folder, pidl, identity) && !identity.empty())
                {
                    auto [_, inserted] = desktopItems.emplace(std::move(identity), pidl);
                    if (inserted) continue;
                }
                CoTaskMemFree(pidl);
            }
        }

        std::vector<PCUITEMID_CHILD> pidls;
        std::vector<POINT> points;
        std::vector<PCUITEMID_CHILD> changedPidls;
        std::vector<POINT> changedPoints;
        auto appendPlacement = [&](const std::wstring& identity, POINT position)
        {
            auto item = desktopItems.find(identity);
            if (item == desktopItems.end()) return;
            ++matched;
            pidls.push_back(item->second);
            points.push_back(position);
            POINT actual{};
            if (FAILED(view->GetItemPosition(item->second, &actual)) ||
                std::abs(actual.x - position.x) > 1 ||
                std::abs(actual.y - position.y) > 1)
            {
                changedPidls.push_back(item->second);
                changedPoints.push_back(position);
            }
        };
        for (const auto& member : layout.members)
        {
            appendPlacement(member.identity, member.position);
        }
        for (const auto& item : layout.looseItems)
        {
            appendPlacement(item.identity, item.position);
        }

        bool succeeded = matched == static_cast<int>(PlacementCount(layout));
        if (succeeded)
        {
            IFolderView2* view2 = nullptr;
            if (SUCCEEDED(view->QueryInterface(IID_PPV_ARGS(&view2))) && view2)
            {
                if (!g_haveOriginalFolderFlags)
                {
                    DWORD currentFlags = 0;
                    if (SUCCEEDED(view2->GetCurrentFolderFlags(&currentFlags)))
                    {
                        g_originalFolderFlags = static_cast<FOLDERFLAGS>(currentFlags);
                        g_haveOriginalFolderFlags = true;
                    }
                }
                view2->SetCurrentFolderFlags(
                    static_cast<FOLDERFLAGS>(FWF_AUTOARRANGE | FWF_SNAPTOGRID),
                    static_cast<FOLDERFLAGS>(0));
                view2->Release();
            }
            g_applyingState = true;
            if (g_listView && !changedPidls.empty()) SendMessageW(g_listView, WM_SETREDRAW, FALSE, 0);
            const HRESULT result = changedPidls.empty()
                ? S_OK
                : view->SelectAndPositionItems(
                    static_cast<UINT>(changedPidls.size()),
                    changedPidls.data(),
                    changedPoints.data(),
                    SVSI_POSITIONITEM);
            if (g_listView && !changedPidls.empty()) SendMessageW(g_listView, WM_SETREDRAW, TRUE, 0);
            g_applyingState = false;
            succeeded = SUCCEEDED(result);
            if (succeeded)
            {
                for (size_t index = 0; index < pidls.size(); ++index)
                {
                    POINT actual{};
                    if (SUCCEEDED(view->GetItemPosition(pidls[index], &actual)) &&
                        std::abs(actual.x - points[index].x) <= 1 &&
                        std::abs(actual.y - points[index].y) <= 1)
                    {
                        ++positioned;
                    }
                }
                succeeded = positioned == matched;
            }
        }

        for (const auto& [_, pidl] : desktopItems)
        {
            CoTaskMemFree(pidl);
        }
        folder->Release();
        view->Release();

        if (succeeded)
        {
            {
                std::scoped_lock lock(g_stateMutex);
                g_hiddenIdentities.clear();
                g_hiddenIndexes.clear();
                g_appliedLayout = layout;
            }
            if (g_listView)
            {
                RedrawWindow(g_listView, nullptr, nullptr, RDW_INVALIDATE | RDW_ALLCHILDREN | RDW_UPDATENOW);
            }
        }
        return succeeded;
    }

    void RestoreNativeLayoutState()
    {
        FOLDERFLAGS originalFlags{};
        bool restoreFlags = false;
        {
            std::scoped_lock lock(g_stateMutex);
            g_pendingLayout = {};
            g_appliedLayout = {};
            restoreFlags = g_haveOriginalFolderFlags;
            originalFlags = g_originalFolderFlags;
            g_haveOriginalFolderFlags = false;
        }

        if (!restoreFlags)
        {
            return;
        }

        IFolderView* view = nullptr;
        if (FAILED(GetDesktopFolderView(&view)) || !view)
        {
            return;
        }
        IFolderView2* view2 = nullptr;
        if (SUCCEEDED(view->QueryInterface(IID_PPV_ARGS(&view2))) && view2)
        {
            const auto mask = static_cast<FOLDERFLAGS>(FWF_AUTOARRANGE | FWF_SNAPTOGRID);
            view2->SetCurrentFolderFlags(mask, static_cast<FOLDERFLAGS>(originalFlags & mask));
            view2->Release();
        }
        view->Release();
    }

    bool TryGetMemberPosition(const std::wstring& requestedIdentity, POINT& position)
    {
        IFolderView* view = nullptr;
        if (FAILED(GetDesktopFolderView(&view)) || !view) return false;
        IShellFolder* folder = nullptr;
        if (FAILED(view->GetFolder(IID_PPV_ARGS(&folder))) || !folder)
        {
            view->Release();
            return false;
        }
        bool found = false;
        int count = 0;
        if (SUCCEEDED(view->ItemCount(SVGIO_ALLVIEW, &count)))
        {
            for (int index = 0; index < count && !found; ++index)
            {
                PITEMID_CHILD pidl = nullptr;
                if (FAILED(view->Item(index, &pidl)) || !pidl) continue;
                std::wstring identity;
                if (TryGetIdentityForPidl(folder, pidl, identity) && identity == requestedIdentity)
                {
                    found = SUCCEEDED(view->GetItemPosition(pidl, &position));
                }
                CoTaskMemFree(pidl);
            }
        }
        folder->Release();
        view->Release();
        return found;
    }

    std::wstring EncodeHexUtf8(const std::wstring& value)
    {
        int length = WideCharToMultiByte(CP_UTF8, 0, value.data(), static_cast<int>(value.size()), nullptr, 0, nullptr, nullptr);
        std::string bytes(static_cast<size_t>(length), '\0');
        WideCharToMultiByte(CP_UTF8, 0, value.data(), static_cast<int>(value.size()), bytes.data(), length, nullptr, nullptr);
        static constexpr wchar_t digits[] = L"0123456789ABCDEF";
        std::wstring encoded;
        encoded.reserve(bytes.size() * 2);
        for (unsigned char byte : bytes)
        {
            encoded.push_back(digits[byte >> 4]);
            encoded.push_back(digits[byte & 0x0F]);
        }
        return encoded;
    }

    bool TryFindIdentityByDisplayName(const std::wstring& requestedName, std::wstring& identity)
    {
        IFolderView* view = nullptr;
        if (FAILED(GetDesktopFolderView(&view)) || !view) return false;
        IShellFolder* folder = nullptr;
        if (FAILED(view->GetFolder(IID_PPV_ARGS(&folder))) || !folder)
        {
            view->Release();
            return false;
        }
        bool found = false;
        int count = 0;
        if (SUCCEEDED(view->ItemCount(SVGIO_ALLVIEW, &count)))
        {
            for (int index = 0; index < count && !found; ++index)
            {
                PITEMID_CHILD pidl = nullptr;
                if (FAILED(view->Item(index, &pidl)) || !pidl) continue;
                STRRET display{};
                wchar_t buffer[32768]{};
                if (SUCCEEDED(folder->GetDisplayNameOf(pidl, SHGDN_NORMAL, &display)) &&
                    SUCCEEDED(StrRetToBufW(&display, pidl, buffer, static_cast<UINT>(std::size(buffer)))) &&
                    requestedName == buffer)
                {
                    found = TryGetIdentityForPidl(folder, pidl, identity);
                }
                CoTaskMemFree(pidl);
            }
        }
        folder->Release();
        view->Release();
        return found;
    }

    bool RebuildHiddenIndexes()
    {
        std::unordered_set<std::wstring> identities;
        {
            std::scoped_lock lock(g_stateMutex);
            identities = g_hiddenIdentities;
        }

        std::unordered_set<int> indexes;
        bool succeeded = true;
        if (!identities.empty())
        {
            IFolderView* view = nullptr;
            if (FAILED(GetDesktopFolderView(&view)) || !view)
            {
                succeeded = false;
            }
            else
            {
                IShellFolder* folder = nullptr;
                if (FAILED(view->GetFolder(IID_PPV_ARGS(&folder))) || !folder)
                {
                    succeeded = false;
                }
                else
                {
                    int count = 0;
                    if (SUCCEEDED(view->ItemCount(SVGIO_ALLVIEW, &count)))
                    {
                        for (int index = 0; index < count; ++index)
                        {
                            std::wstring identity;
                            if (TryGetIdentityAt(view, folder, index, identity) && identities.contains(identity))
                            {
                                indexes.insert(index);
                            }
                        }
                    }
                    else
                    {
                        succeeded = false;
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
            RedrawWindow(g_listView, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN | RDW_UPDATENOW);
        }
        return succeeded;
    }

    bool ApplyHiddenState(bool refreshFirst)
    {
        bool refreshed = true;
        if (refreshFirst)
        {
            g_applyingState = true;
            if (g_listView)
            {
                SendMessageW(g_listView, WM_SETREDRAW, FALSE, 0);
            }
            refreshed = RefreshDesktopView();
            g_listView = g_defView
                ? FindWindowExW(g_defView, nullptr, L"SysListView32", nullptr)
                : nullptr;
            if (g_listView)
            {
                SendMessageW(g_listView, WM_SETREDRAW, TRUE, 0);
            }
            g_applyingState = false;
        }

        return refreshed && RebuildHiddenIndexes();
    }

    LRESULT CALLBACK ListViewSubclassProc(
        HWND window,
        UINT message,
        WPARAM wParam,
        LPARAM lParam,
        UINT_PTR,
        DWORD_PTR)
    {
        if (!g_applyingState && message == LVM_ARRANGE)
        {
            LayoutState layout;
            {
                std::scoped_lock lock(g_stateMutex);
                layout = g_appliedLayout;
            }
            if (PlacementCount(layout) > 0)
            {
                KillTimer(g_defView, kReapplyTimer);
                SetTimer(g_defView, kReapplyTimer, 1, nullptr);
                return TRUE;
            }
        }

        const LRESULT result = DefSubclassProc(window, message, wParam, lParam);
        if (!g_applyingState &&
            (message == WM_SIZE || message == WM_DISPLAYCHANGE))
        {
            KillTimer(g_defView, kReapplyTimer);
            SetTimer(g_defView, kReapplyTimer, 180, nullptr);
        }
        return result;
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
                KillTimer(window, kReapplyTimer);
                {
                    std::scoped_lock lock(g_stateMutex);
                    g_hiddenIdentities.clear();
                }
                ApplyHiddenState(true);
                if (g_listView)
                {
                    RemoveWindowSubclass(g_listView, ListViewSubclassProc, 2);
                }
                RemoveWindowSubclass(window, DefViewSubclassProc, 1);
                if (g_unsubscribedEvent)
                {
                    SetEvent(g_unsubscribedEvent);
                }
                return 0;
            }

            if (wParam == 3)
            {
                LayoutState layout;
                {
                    std::scoped_lock lock(g_stateMutex);
                    layout = g_pendingLayout;
                }
                int matched = 0;
                int positioned = 0;
                const bool succeeded = ApplyMemberLayout(layout, matched, positioned);
                g_layoutReply = succeeded
                    ? L"ok " + std::to_wstring(layout.generation) + L" " +
                        std::to_wstring(PlacementCount(layout)) + L" " +
                        std::to_wstring(matched) + L" " + std::to_wstring(positioned)
                    : L"error layout " + std::to_wstring(layout.generation) + L" " +
                        std::to_wstring(PlacementCount(layout)) + L" " + std::to_wstring(matched) +
                        (layout.members.empty() ? L"" : L" " + layout.members.front().identity);
                return succeeded ? 1 : 0;
            }

            ApplyHiddenState(wParam == 2);
            return 0;
        }

        if (message == WM_TIMER && wParam == kReapplyTimer)
        {
            KillTimer(window, kReapplyTimer);
            LayoutState layout;
            {
                std::scoped_lock lock(g_stateMutex);
                layout = g_appliedLayout;
            }
            if (layout.generation > 0)
            {
                int matched = 0;
                int positioned = 0;
                ApplyMemberLayout(layout, matched, positioned);
            }
            else
            {
                ApplyHiddenState(false);
            }
            return 0;
        }

        if (message == WM_NOTIFY && lParam && !g_applyingState)
        {
            auto* header = reinterpret_cast<NMHDR*>(lParam);
            if (header->hwndFrom == g_listView && header->code == NM_CUSTOMDRAW)
            {
                auto* draw = reinterpret_cast<NMLVCUSTOMDRAW*>(lParam);
                if (draw->nmcd.dwDrawStage == CDDS_PREPAINT)
                {
                    return DefSubclassProc(window, message, wParam, lParam) | CDRF_NOTIFYITEMDRAW;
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

            if (header->hwndFrom == g_listView &&
                (header->code == LVN_INSERTITEM || header->code == LVN_DELETEALLITEMS))
            {
                KillTimer(window, kReapplyTimer);
                SetTimer(window, kReapplyTimer, 180, nullptr);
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
        DWORD expectedOwner = processId;
        if (!g_ownerProcessId.compare_exchange_strong(expectedOwner, 0))
        {
            return;
        }

        {
            std::scoped_lock lock(g_stateMutex);
            g_hiddenIdentities.clear();
        }

        const HRESULT comResult = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
        RestoreNativeLayoutState();
        if (SUCCEEDED(comResult)) CoUninitialize();

        if (g_defView)
        {
            PostMessageW(g_defView, kDesktopFenceTapApplyMessage, 2, 0);
        }
    }

    DWORD WINAPI PipeThread(void*)
    {
        const HRESULT comResult = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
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
                            bool requiresRefresh = false;
                            {
                                std::scoped_lock lock(g_stateMutex);
                                requiresRefresh = std::any_of(
                                    g_hiddenIdentities.begin(),
                                    g_hiddenIdentities.end(),
                                    [&identities](const std::wstring& identity)
                                    {
                                        return !identities.contains(identity);
                                    });
                                g_hiddenIdentities = std::move(identities);
                            }
                            SendMessageW(g_defView, kDesktopFenceTapApplyMessage, requiresRefresh ? 2 : 0, 0);
                            reply = L"ok";
                        }
                    }
                    else if (command.rfind(L"layout ", 0) == 0)
                    {
                        LayoutState layout;
                        if (ReadLayoutState(command.substr(7), layout))
                        {
                            int matched = 0;
                            int positioned = 0;
                            const bool succeeded = ApplyMemberLayout(layout, matched, positioned);
                            reply = succeeded
                                ? L"ok " + std::to_wstring(layout.generation) + L" " +
                                    std::to_wstring(PlacementCount(layout)) + L" " +
                                    std::to_wstring(matched) + L" " + std::to_wstring(positioned)
                                : L"error layout " + std::to_wstring(layout.generation) + L" " +
                                    std::to_wstring(PlacementCount(layout)) + L" " + std::to_wstring(matched) +
                                    (layout.members.empty() ? L"" : L" " + layout.members.front().identity);
                        }
                        else
                        {
                            reply = L"error parse " + std::to_wstring(g_layoutParseError);
                        }
                    }
                    else if (command.rfind(L"position ", 0) == 0)
                    {
                        std::wstring identity;
                        POINT position{};
                        if (DecodeBase64(command.substr(9), identity) &&
                            TryGetMemberPosition(Normalize(std::move(identity)), position))
                        {
                            reply = L"ok " + std::to_wstring(position.x) + L" " + std::to_wstring(position.y);
                        }
                    }
                    else if (command.rfind(L"identity ", 0) == 0)
                    {
                        std::wstring displayName;
                        std::wstring identity;
                        if (DecodeBase64(command.substr(9), displayName) &&
                            TryFindIdentityByDisplayName(displayName, identity))
                        {
                            reply = L"ok " + EncodeHexUtf8(identity);
                        }
                    }
                    else if (command == L"origin")
                    {
                        POINT origin{};
                        if (g_listView && ClientToScreen(g_listView, &origin))
                        {
                            reply = L"ok " + std::to_wstring(origin.x) + L" " + std::to_wstring(origin.y);
                        }
                    }
                    else if (command == L"restore")
                    {
                        {
                            std::scoped_lock lock(g_stateMutex);
                            g_hiddenIdentities.clear();
                        }
                        RestoreNativeLayoutState();
                        SendMessageW(g_defView, kDesktopFenceTapApplyMessage, 2, 0);
                        reply = L"ok";
                    }
                    else if (command == L"status")
                    {
                        reply = L"ok";
                    }
                    else if (command == L"stop")
                    {
                        RestoreNativeLayoutState();
                        ResetEvent(g_unsubscribedEvent);
                        SendMessageW(g_defView, kDesktopFenceTapApplyMessage, 1, 0);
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
                            }
                        }
                        reply = L"ok";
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
                if (SUCCEEDED(comResult)) CoUninitialize();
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
        if (!g_defView || !g_listView ||
            !SetWindowSubclass(g_defView, DefViewSubclassProc, 1, 0) ||
            !SetWindowSubclass(g_listView, ListViewSubclassProc, 2, 0))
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
