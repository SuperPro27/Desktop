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
    std::unordered_map<std::wstring, int> g_fullViewIdentityIndexes;
    std::unordered_set<int> g_removedOriginalIndexes;
    int g_fullViewItemCount = 0;
    std::unordered_map<std::wstring, POINT> g_originalMemberPositions;
    std::atomic<DWORD> g_ownerProcessId{0};
    constexpr UINT_PTR kReapplyTimer = 0xDB51;
    constexpr UINT_PTR kMemberOperationTimer = 0xDB52;
    // Explorer Shell View 的“刷新”命令。必须在默认处理前进入成员视图屏障，
    // 不能只依赖随后是否恰好转发 ListView 的重建消息。
    constexpr WORD kShellViewRefreshCommand = 0x7103;
    bool g_applyingState = false;
    long long g_memberGeneration = 0;
    long long g_pendingMemberGeneration = 0;
    std::unordered_set<std::wstring> g_pendingMemberIdentities;
    bool g_pendingMemberIndexRebuild = false;
    std::wstring g_memberReply = L"error";
    std::wstring g_pendingRestoreIdentity;
    POINT g_pendingRestorePosition{};
    std::wstring g_restoreReply = L"error";
    std::atomic<int> g_reconcileFailures{0};
    std::atomic<bool> g_memberViewRebuildPending{false};
    std::atomic<bool> g_memberViewReconciling{false};
    std::atomic<long long> g_memberViewEpoch{0};
    std::atomic<long long> g_memberViewLeaseNonce{0};
    std::atomic<bool> g_memberViewLeaseValid{false};
    constexpr int kMemberViewProtocolBuild = 60;
    bool g_memberViewRedrawSuspended = false;
    ULONGLONG g_memberViewBarrierStartedAt = 0;
    ULONGLONG g_memberViewLastMutationAt = 0;
    constexpr ULONGLONG kMemberViewQuietPeriodMilliseconds = 60;
    constexpr ULONGLONG kMemberViewBarrierTimeoutMilliseconds = 1000;
    HANDLE g_memberOperationEvent = nullptr;
    enum class MemberOperation { None, Apply, Restore };
    std::atomic<MemberOperation> g_memberOperation{MemberOperation::None};
    std::atomic<bool> g_memberRequestInFlight{false};
    const long long g_explorerGeneration =
        (static_cast<long long>(GetCurrentProcessId()) << 32) ^ static_cast<long long>(GetTickCount64());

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

    bool ReadMemberState(
        const std::wstring& path,
        long long& generation,
        std::unordered_set<std::wstring>& identities)
    {
        std::ifstream stream(path, std::ios::binary);
        if (!stream) return false;
        std::string bytes((std::istreambuf_iterator<char>(stream)), std::istreambuf_iterator<char>());
        if (bytes.size() >= 3 && static_cast<unsigned char>(bytes[0]) == 0xEF &&
            static_cast<unsigned char>(bytes[1]) == 0xBB && static_cast<unsigned char>(bytes[2]) == 0xBF)
        {
            bytes.erase(0, 3);
        }
        int length = MultiByteToWideChar(
            CP_UTF8,
            MB_ERR_INVALID_CHARS,
            bytes.data(),
            static_cast<int>(bytes.size()),
            nullptr,
            0);
        if (length <= 0) return false;
        std::wstring text(static_cast<size_t>(length), L'\0');
        MultiByteToWideChar(
            CP_UTF8,
            MB_ERR_INVALID_CHARS,
            bytes.data(),
            static_cast<int>(bytes.size()),
            text.data(),
            length);

        long long parsedGeneration = 0;
        std::unordered_set<std::wstring> parsedIdentities;
        std::wstringstream lines(text);
        std::wstring line;
        while (std::getline(lines, line))
        {
            if (!line.empty() && line.back() == L'\r') line.pop_back();
            if (line.rfind(L"V\t4\t", 0) == 0)
            {
                parsedGeneration = _wtoi64(line.c_str() + 4);
                continue;
            }
            if (line.rfind(L"I\t", 0) == 0)
            {
                std::wstring identity;
                if (!DecodeBase64(line.substr(2), identity)) return false;
                identity = Normalize(std::move(identity));
                if (identity.empty() || !parsedIdentities.insert(std::move(identity)).second) return false;
            }
        }
        if (parsedGeneration <= 0) return false;
        generation = parsedGeneration;
        identities = std::move(parsedIdentities);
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

    bool NotifyIdentityAvailable(const std::wstring& identity)
    {
        PIDLIST_ABSOLUTE pidl = nullptr;
        SFGAOF attributes = 0;
        if (FAILED(SHParseDisplayName(identity.c_str(), nullptr, &pidl, 0, &attributes)) || !pidl)
        {
            return false;
        }

        SHChangeNotify(
            SHCNE_CREATE,
            SHCNF_IDLIST | SHCNF_FLUSH,
            pidl,
            nullptr);
        CoTaskMemFree(pidl);
        return true;
    }

    void NotifyIdentitiesAvailable(const std::unordered_set<std::wstring>& identities)
    {
        for (const auto& identity : identities) NotifyIdentityAvailable(identity);
    }

    int VisibleMemberCount()
    {
        std::scoped_lock lock(g_stateMutex);
        if (!g_memberViewLeaseValid.load() || g_hiddenIdentities.empty() || !g_listView || g_fullViewItemCount <= 0)
        {
            return g_hiddenIdentities.empty() ? 0 : static_cast<int>(g_hiddenIdentities.size());
        }

        const int expectedVisibleItems = g_fullViewItemCount - static_cast<int>(g_hiddenIdentities.size());
        return std::clamp(
            ListView_GetItemCount(g_listView) - expectedVisibleItems,
            0,
            static_cast<int>(g_hiddenIdentities.size()));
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
                g_fullViewIdentityIndexes.clear();
                g_removedOriginalIndexes.clear();
                g_fullViewItemCount = 0;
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

    bool WaitForIdentitiesVisible(
        const std::unordered_set<std::wstring>& identities,
        DWORD timeoutMilliseconds)
    {
        const ULONGLONG deadline = GetTickCount64() + timeoutMilliseconds;
        do
        {
            bool complete = true;
            for (const auto& identity : identities)
            {
                POINT position{};
                if (!TryGetMemberPosition(identity, position))
                {
                    complete = false;
                    break;
                }
            }
            if (complete) return true;
            Sleep(25);
        }
        while (GetTickCount64() < deadline);
        return false;
    }

    bool WaitForFullDesktopView(DWORD timeoutMilliseconds)
    {
        const ULONGLONG deadline = GetTickCount64() + timeoutMilliseconds;
        do
        {
            g_listView = g_defView
                ? FindWindowExW(g_defView, nullptr, L"SysListView32", nullptr)
                : nullptr;
            IFolderView* view = nullptr;
            int fullCount = -1;
            if (g_listView && SUCCEEDED(GetDesktopFolderView(&view)) && view)
            {
                if (SUCCEEDED(view->ItemCount(SVGIO_ALLVIEW, &fullCount)) &&
                    ListView_GetItemCount(g_listView) == fullCount)
                {
                    view->Release();
                    return true;
                }
                view->Release();
            }
            Sleep(25);
        }
        while (GetTickCount64() < deadline);
        return false;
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

    std::wstring BuildMemberReply(
        bool succeeded,
        long long generation,
        int requested,
        int matched,
        int removed,
        const std::vector<std::wstring>& missing)
    {
        if (succeeded)
        {
            return L"ok " + std::to_wstring(generation) + L" " +
                std::to_wstring(requested) + L" " + std::to_wstring(matched) + L" " +
                std::to_wstring(removed) + L" " + std::to_wstring(g_explorerGeneration) + L" " +
                std::to_wstring(g_memberViewEpoch.load()) + L" " +
                std::to_wstring(g_memberViewLeaseNonce.load()) + L" " +
                std::to_wstring(VisibleMemberCount()) + L" " +
                std::to_wstring(kMemberViewProtocolBuild);
        }

        std::wstring reply = L"error members " + std::to_wstring(generation) + L" " +
            std::to_wstring(requested) + L" " + std::to_wstring(matched) + L" " +
            std::to_wstring(removed);
        if (!missing.empty())
        {
            reply += L" missing";
            for (const auto& identity : missing) reply += L" " + EncodeHexUtf8(identity);
        }
        return reply;
    }

    bool PositionDesktopIdentity(const std::wstring& requestedIdentity, POINT position)
    {
        IFolderView* view = nullptr;
        if (FAILED(GetDesktopFolderView(&view)) || !view) return false;
        IShellFolder* folder = nullptr;
        if (FAILED(view->GetFolder(IID_PPV_ARGS(&folder))) || !folder)
        {
            view->Release();
            return false;
        }

        PITEMID_CHILD target = nullptr;
        int count = 0;
        if (SUCCEEDED(view->ItemCount(SVGIO_ALLVIEW, &count)))
        {
            for (int index = 0; index < count; ++index)
            {
                PITEMID_CHILD pidl = nullptr;
                if (FAILED(view->Item(index, &pidl)) || !pidl) continue;
                std::wstring identity;
                if (TryGetIdentityForPidl(folder, pidl, identity) && identity == requestedIdentity)
                {
                    target = pidl;
                    break;
                }
                CoTaskMemFree(pidl);
            }
        }

        bool succeeded = false;
        if (target)
        {
            PCUITEMID_CHILD items[] = { target };
            POINT points[] = { position };
            succeeded = SUCCEEDED(view->SelectAndPositionItems(1, items, points, SVSI_POSITIONITEM));
            POINT actual{};
            succeeded = succeeded && SUCCEEDED(view->GetItemPosition(target, &actual)) &&
                std::abs(actual.x - position.x) <= 1 && std::abs(actual.y - position.y) <= 1;
            CoTaskMemFree(target);
        }
        folder->Release();
        view->Release();
        return succeeded;
    }

    struct MemberViewTarget
    {
        int index = -1;
        std::wstring identity;
        PITEMID_CHILD pidl = nullptr;
        POINT originalPosition{};
        POINT parkingPosition{};
    };

    bool EnsureManualDesktopPositioning(IFolderView* view)
    {
        IFolderView2* view2 = nullptr;
        if (FAILED(view->QueryInterface(IID_PPV_ARGS(&view2))) || !view2) return false;
        if (!g_haveOriginalFolderFlags)
        {
            DWORD currentFlags = 0;
            if (SUCCEEDED(view2->GetCurrentFolderFlags(&currentFlags)))
            {
                g_originalFolderFlags = static_cast<FOLDERFLAGS>(currentFlags);
                g_haveOriginalFolderFlags = true;
            }
        }
        const HRESULT result = view2->SetCurrentFolderFlags(
            static_cast<FOLDERFLAGS>(FWF_AUTOARRANGE | FWF_SNAPTOGRID),
            static_cast<FOLDERFLAGS>(0));
        view2->Release();
        return SUCCEEDED(result);
    }

    bool RestoreOriginalMemberPositions(const std::unordered_set<std::wstring>& identities)
    {
        if (identities.empty()) return true;
        IFolderView* view = nullptr;
        if (FAILED(GetDesktopFolderView(&view)) || !view) return false;
        IShellFolder* folder = nullptr;
        if (FAILED(view->GetFolder(IID_PPV_ARGS(&folder))) || !folder)
        {
            view->Release();
            return false;
        }

        std::unordered_map<std::wstring, POINT> originalPositions;
        {
            std::scoped_lock lock(g_stateMutex);
            originalPositions = g_originalMemberPositions;
        }
        POINT spacing{96, 96};
        view->GetSpacing(&spacing);
        std::vector<PCUITEMID_CHILD> pidls;
        std::vector<PITEMID_CHILD> allocatedPidls;
        std::vector<POINT> points;
        std::vector<std::wstring> restoredIdentities;
        int fallbackIndex = 0;
        const LONG fallbackSpacingX = spacing.x > 48 ? spacing.x : 48;
        const LONG fallbackSpacingY = spacing.y > 48 ? spacing.y : 48;
        int count = 0;
        if (SUCCEEDED(view->ItemCount(SVGIO_ALLVIEW, &count)))
        {
            for (int index = 0; index < count; ++index)
            {
                PITEMID_CHILD pidl = nullptr;
                if (FAILED(view->Item(index, &pidl)) || !pidl) continue;
                std::wstring identity;
                if (!TryGetIdentityForPidl(folder, pidl, identity) || !identities.contains(identity))
                {
                    CoTaskMemFree(pidl);
                    continue;
                }
                auto position = originalPositions.find(identity);
                POINT target = position != originalPositions.end()
                    ? position->second
                    : POINT{
                        12 + (fallbackIndex / 10) * fallbackSpacingX,
                        12 + (fallbackIndex % 10) * fallbackSpacingY };
                ++fallbackIndex;
                allocatedPidls.push_back(pidl);
                pidls.push_back(pidl);
                points.push_back(target);
                restoredIdentities.push_back(identity);
            }
        }

        const bool succeeded = restoredIdentities.size() == identities.size() &&
            EnsureManualDesktopPositioning(view) &&
            SUCCEEDED(view->SelectAndPositionItems(
                static_cast<UINT>(pidls.size()),
                pidls.data(),
                points.data(),
                SVSI_POSITIONITEM));
        for (auto pidl : allocatedPidls) CoTaskMemFree(pidl);
        folder->Release();
        view->Release();
        if (succeeded)
        {
            std::scoped_lock lock(g_stateMutex);
            for (const auto& identity : restoredIdentities)
            {
                g_originalMemberPositions.erase(identity);
            }
        }
        return succeeded;
    }

    bool ApplyMemberViewState(
        long long generation,
        const std::unordered_set<std::wstring>& identities,
        bool,
        int& matched,
        int& removed,
        std::vector<std::wstring>& missing)
    {
        matched = 0;
        removed = 0;
        missing.clear();
        if (generation < g_memberGeneration || !g_defView) return false;

        std::unordered_set<std::wstring> previousHidden;
        std::unordered_set<std::wstring> identitiesToRestore;
        {
            std::scoped_lock lock(g_stateMutex);
            previousHidden = g_hiddenIdentities;
            for (const auto& previous : g_hiddenIdentities)
            {
                if (!identities.contains(previous)) identitiesToRestore.insert(previous);
            }
        }
        g_applyingState = true;
        if (g_listView) SendMessageW(g_listView, WM_SETREDRAW, FALSE, 0);

        bool succeeded = RestoreOriginalMemberPositions(identitiesToRestore);
        g_listView = g_defView ? FindWindowExW(g_defView, nullptr, L"SysListView32", nullptr) : nullptr;
        if (!g_listView) succeeded = false;

        IFolderView* view = nullptr;
        IShellFolder* folder = nullptr;
        std::vector<MemberViewTarget> targets;
        std::unordered_map<std::wstring, int> visibleIdentityIndexes;
        int listViewCountBefore = g_listView ? ListView_GetItemCount(g_listView) : -1;
        if (succeeded && (FAILED(GetDesktopFolderView(&view)) || !view)) succeeded = false;
        if (succeeded && (FAILED(view->GetFolder(IID_PPV_ARGS(&folder))) || !folder)) succeeded = false;
        if (succeeded)
        {
            int count = 0;
            if (succeeded && FAILED(view->ItemCount(SVGIO_ALLVIEW, &count))) succeeded = false;
            for (int index = 0; succeeded && index < count; ++index)
            {
                PITEMID_CHILD pidl = nullptr;
                if (FAILED(view->Item(index, &pidl)) || !pidl) continue;
                std::wstring identity;
                if (!TryGetIdentityForPidl(folder, pidl, identity))
                {
                    CoTaskMemFree(pidl);
                    continue;
                }
                visibleIdentityIndexes[identity] = index;
                if (!identities.contains(identity))
                {
                    CoTaskMemFree(pidl);
                    continue;
                }
                POINT original{};
                if (FAILED(view->GetItemPosition(pidl, &original)))
                {
                    CoTaskMemFree(pidl);
                    succeeded = false;
                    break;
                }
                targets.push_back({ index, identity, pidl, original, {} });
            }
            if (succeeded)
            {
                std::unordered_set<std::wstring> found;
                for (const auto& target : targets) found.insert(target.identity);
                for (const auto& identity : identities)
                {
                    if (!found.contains(identity) && !previousHidden.contains(identity))
                    {
                        missing.push_back(identity);
                    }
                }
                succeeded = missing.empty();
                matched = succeeded ? static_cast<int>(identities.size()) : static_cast<int>(found.size());
            }
        }

        if (succeeded)
        {
            std::sort(targets.begin(), targets.end(), [](const auto& left, const auto& right)
            {
                return left.index > right.index;
            });
            for (const auto& target : targets)
            {
                std::wstring verifiedIdentity;
                if (!TryGetIdentityAt(view, folder, target.index, verifiedIdentity) ||
                    verifiedIdentity != target.identity ||
                    !ListView_DeleteItem(g_listView, target.index))
                {
                    succeeded = false;
                    break;
                }
            }
            if (succeeded && listViewCountBefore >= 0)
            {
                // Windows 11 会暂时在 IFolderView 中保留已移除项目的 Shell 后台对象，
                // 当前可见视图以 SysListView32 的项目数量为准。
                succeeded = ListView_GetItemCount(g_listView) ==
                    listViewCountBefore - static_cast<int>(targets.size());
            }
        }

        if (succeeded)
        {
            removed = static_cast<int>(identities.size());
            std::scoped_lock lock(g_stateMutex);
            g_hiddenIdentities = identities;
            for (const auto& target : targets)
            {
                if (!g_originalMemberPositions.contains(target.identity))
                {
                    g_originalMemberPositions.emplace(target.identity, target.originalPosition);
                }
            }
            if (g_fullViewIdentityIndexes.empty())
            {
                g_fullViewIdentityIndexes = visibleIdentityIndexes;
            }
            else
            {
                for (const auto& [identity, index] : visibleIdentityIndexes)
                {
                    g_fullViewIdentityIndexes[identity] = index;
                }
            }
            g_removedOriginalIndexes.clear();
            // 当前 ListView 已移除成员；保存刷新前的完整项目数，供租约心跳
            // 检测成员是否因 Explorer 重建重新出现。
            g_fullViewItemCount = ListView_GetItemCount(g_listView) + static_cast<int>(identities.size());
            g_memberGeneration = generation;
            g_memberViewEpoch.fetch_add(1);
            g_memberViewLeaseNonce.fetch_add(1);
            g_memberViewLeaseValid.store(true);
            g_appliedLayout = {};
        }
        else
        {
            // 失败不能把旧租约伪装成成功，也不能先清空恢复所需的身份集合。
            // 上层收到 Failed 后会执行一次受控 fail-open。
            g_memberViewLeaseValid.store(false);
            g_memberViewLeaseNonce.fetch_add(1);
        }

        for (auto& target : targets)
        {
            if (target.pidl) CoTaskMemFree(target.pidl);
        }
        if (folder) folder->Release();
        if (view) view->Release();

        g_listView = g_defView ? FindWindowExW(g_defView, nullptr, L"SysListView32", nullptr) : nullptr;
        if (g_listView)
        {
            SendMessageW(g_listView, WM_SETREDRAW, TRUE, 0);
            RedrawWindow(
                g_listView,
                nullptr,
                nullptr,
                RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN | RDW_UPDATENOW);
        }
        g_applyingState = false;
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

        return refreshed;
    }

    bool HasActiveMemberView()
    {
        std::scoped_lock lock(g_stateMutex);
        return g_memberGeneration > 0 && !g_hiddenIdentities.empty();
    }

    void SuspendMemberViewRedraw()
    {
        if (!g_memberViewRedrawSuspended && g_listView)
        {
            SendMessageW(g_listView, WM_SETREDRAW, FALSE, 0);
            g_memberViewRedrawSuspended = true;
        }
    }

    void ResumeMemberViewRedraw()
    {
        if (g_memberViewRedrawSuspended && g_listView)
        {
            SendMessageW(g_listView, WM_SETREDRAW, TRUE, 0);
            RedrawWindow(g_listView, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN | RDW_UPDATENOW);
        }
        g_memberViewRedrawSuspended = false;
    }

    void BeginMemberViewRefreshBarrier(HWND window)
    {
        if (g_applyingState || !HasActiveMemberView()) return;

        const auto now = GetTickCount64();
        if (!g_memberViewReconciling.exchange(true))
        {
            g_memberViewBarrierStartedAt = now;
            g_memberViewLeaseValid.store(false);
            g_memberViewLeaseNonce.fetch_add(1);
            SuspendMemberViewRedraw();
        }
        g_memberViewRebuildPending.store(true);
        g_memberViewLastMutationAt = now;
        SetTimer(window, kReapplyTimer, static_cast<UINT>(kMemberViewQuietPeriodMilliseconds), nullptr);
    }

    void FinishMemberViewRefreshBarrier(HWND window, bool succeeded)
    {
        KillTimer(window, kReapplyTimer);
        g_memberViewRebuildPending.store(false);
        g_memberViewReconciling.store(false);
        g_memberViewBarrierStartedAt = 0;
        g_memberViewLastMutationAt = 0;
        if (succeeded)
        {
            g_reconcileFailures.store(0);
        }
        else
        {
            g_reconcileFailures.store(g_reconcileFailures.load() + 1);
            g_memberViewLeaseValid.store(false);
        }
        ResumeMemberViewRedraw();
    }

    void ProcessMemberViewRefreshBarrier(HWND window)
    {
        if (!g_memberViewReconciling.load()) return;

        const auto now = GetTickCount64();
        const auto quietFor = now - g_memberViewLastMutationAt;
        const auto activeFor = now - g_memberViewBarrierStartedAt;
        if (quietFor < kMemberViewQuietPeriodMilliseconds && activeFor < kMemberViewBarrierTimeoutMilliseconds)
        {
            SetTimer(window, kReapplyTimer, static_cast<UINT>(kMemberViewQuietPeriodMilliseconds - quietFor), nullptr);
            return;
        }

        if (g_memberRequestInFlight.exchange(true))
        {
            if (activeFor >= kMemberViewBarrierTimeoutMilliseconds)
            {
                FinishMemberViewRefreshBarrier(window, false);
                return;
            }
            SetTimer(window, kReapplyTimer, static_cast<UINT>(kMemberViewQuietPeriodMilliseconds), nullptr);
            return;
        }

        g_memberOperation.store(MemberOperation::Apply);
        long long generation = 0;
        std::unordered_set<std::wstring> identities;
        {
            std::scoped_lock lock(g_stateMutex);
            generation = g_memberGeneration;
            identities = g_hiddenIdentities;
        }

        int matched = 0;
        int removed = 0;
        std::vector<std::wstring> missing;
        const bool succeeded = generation > 0 && !identities.empty() &&
            ApplyMemberViewState(generation, identities, true, matched, removed, missing);
        g_memberOperation.store(MemberOperation::None);
        g_memberRequestInFlight.store(false);
        FinishMemberViewRefreshBarrier(window, succeeded);
    }

    LRESULT CALLBACK ListViewSubclassProc(
        HWND window,
        UINT message,
        WPARAM wParam,
        LPARAM lParam,
        UINT_PTR,
        DWORD_PTR)
    {
        const bool rebuildMessage =
            message == LVM_INSERTITEMA || message == LVM_INSERTITEMW ||
            message == LVM_DELETEALLITEMS || message == LVM_SETITEMCOUNT ||
            message == WM_SIZE || message == WM_DISPLAYCHANGE;
        const bool refreshKey = message == WM_KEYDOWN && wParam == VK_F5;
        if (!g_applyingState && (rebuildMessage || refreshKey))
        {
            // 在 Explorer 处理视图重建前冻结重绘，避免成员原图标抢先出现。
            BeginMemberViewRefreshBarrier(g_defView);
        }

        if (g_memberViewReconciling.load() &&
            (message == WM_LBUTTONDOWN || message == WM_LBUTTONDBLCLK ||
             message == WM_RBUTTONDOWN || message == WM_MBUTTONDOWN))
        {
            // 屏障尚未确认成员已退出视图时，不允许底层项目接受输入。
            return 0;
        }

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
        if (!g_applyingState && rebuildMessage)
        {
            BeginMemberViewRefreshBarrier(g_defView);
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
        if (!g_applyingState &&
            message == WM_COMMAND &&
            LOWORD(wParam) == kShellViewRefreshCommand)
        {
            // F5 和“刷新”菜单会先到达 Shell View；此时冻结成员视图，避免
            // Explorer 重建 ListView 的短窗口内与 WPF 代理同时呈现。
            BeginMemberViewRefreshBarrier(window);
        }

        if (message == kDesktopFenceTapApplyMessage)
        {
            if (wParam == 1)
            {
                KillTimer(window, kReapplyTimer);
                KillTimer(window, kMemberOperationTimer);
                std::unordered_set<std::wstring> restored;
                {
                    std::scoped_lock lock(g_stateMutex);
                    restored = g_hiddenIdentities;
                }
                g_applyingState = true;
                if (g_listView) SendMessageW(g_listView, WM_SETREDRAW, FALSE, 0);
                RestoreOriginalMemberPositions(restored);
                {
                    std::scoped_lock lock(g_stateMutex);
                    g_hiddenIdentities.clear();
                    g_fullViewIdentityIndexes.clear();
                    g_removedOriginalIndexes.clear();
                    g_fullViewItemCount = 0;
                    g_memberGeneration = 0;
                    g_reconcileFailures.store(0);
                }
                if (g_listView)
                {
                    SendMessageW(g_listView, WM_SETREDRAW, TRUE, 0);
                    RedrawWindow(g_listView, nullptr, nullptr, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN);
                }
                g_applyingState = false;
                return 0;
            }

            if (wParam == 4)
            {
                long long generation = 0;
                std::unordered_set<std::wstring> identities;
                bool rebuildIdentityIndex = false;
                {
                    std::scoped_lock lock(g_stateMutex);
                    generation = g_pendingMemberGeneration;
                    identities = g_pendingMemberIdentities;
                    rebuildIdentityIndex = g_pendingMemberIndexRebuild;
                }
                int matched = 0;
                int removed = 0;
                std::vector<std::wstring> missing;
                const bool succeeded = ApplyMemberViewState(
                    generation,
                    identities,
                    rebuildIdentityIndex,
                    matched,
                    removed,
                    missing);
                g_reconcileFailures.store(succeeded ? 0 : 1);
                g_memberReply = BuildMemberReply(
                    succeeded,
                    generation,
                    static_cast<int>(identities.size()),
                    matched,
                    removed,
                    missing);
                g_memberOperation.store(MemberOperation::None);
                g_memberRequestInFlight.store(false);
                if (g_memberOperationEvent) SetEvent(g_memberOperationEvent);
                return succeeded ? 1 : 0;
            }

            if (wParam == 5)
            {
                long long generation = 0;
                std::unordered_set<std::wstring> identities;
                {
                    std::scoped_lock lock(g_stateMutex);
                    generation = g_memberGeneration;
                    identities = g_hiddenIdentities;
                }
                int matched = 0;
                int removed = 0;
                std::vector<std::wstring> missing;
                const bool succeeded = ApplyMemberViewState(
                    generation,
                    identities,
                    false,
                    matched,
                    removed,
                    missing);
                g_reconcileFailures.store(succeeded ? 0 : g_reconcileFailures.load() + 1);
                g_memberReply = BuildMemberReply(
                    succeeded,
                    generation,
                    static_cast<int>(identities.size()),
                    matched,
                    removed,
                    missing);
                return succeeded ? 1 : 0;
            }

            if (wParam == 6)
            {
                std::unordered_set<std::wstring> previous;
                long long generation = 0;
                std::wstring identity;
                POINT position{};
                {
                    std::scoped_lock lock(g_stateMutex);
                    previous = g_hiddenIdentities;
                    generation = g_memberGeneration;
                    identity = g_pendingRestoreIdentity;
                    position = g_pendingRestorePosition;
                }
                auto remaining = previous;
                const bool wasMember = remaining.erase(identity) == 1;
                if (!wasMember)
                {
                    g_restoreReply = L"error restoremember identity";
                    g_memberOperation.store(MemberOperation::None);
                    g_memberRequestInFlight.store(false);
                    if (g_memberOperationEvent) SetEvent(g_memberOperationEvent);
                    return 0;
                }
                {
                    std::scoped_lock lock(g_stateMutex);
                    g_pendingMemberGeneration = generation;
                    g_pendingMemberIdentities = remaining;
                }
                int matched = 0;
                int removed = 0;
                std::vector<std::wstring> missing;
                bool succeeded = ApplyMemberViewState(
                    generation,
                    remaining,
                    true,
                    matched,
                    removed,
                    missing);
                succeeded = succeeded && PositionDesktopIdentity(identity, position);
                if (succeeded)
                {
                    std::scoped_lock lock(g_stateMutex);
                    g_originalMemberPositions.erase(identity);
                }
                if (!succeeded)
                {
                    std::scoped_lock lock(g_stateMutex);
                    g_hiddenIdentities.clear();
                    g_fullViewIdentityIndexes.clear();
                    g_removedOriginalIndexes.clear();
                    g_fullViewItemCount = 0;
                    g_memberGeneration = 0;
                }
                g_restoreReply = succeeded ? L"ok" : L"error restoremember";
                g_memberOperation.store(MemberOperation::None);
                g_memberRequestInFlight.store(false);
                if (g_memberOperationEvent) SetEvent(g_memberOperationEvent);
                return succeeded ? 1 : 0;
            }

            if (wParam == 7)
            {
                // 刷新前取消旧状态遗留的重同步。否则旧定时器可能在完整视图
                // 刚恢复后抢先删除成员，使随后的新事务读取到过期索引表。
                KillTimer(window, kReapplyTimer);
                KillTimer(window, kMemberOperationTimer);
                g_memberViewRebuildPending.store(false);
                g_applyingState = true;
                if (g_listView) SendMessageW(g_listView, WM_SETREDRAW, FALSE, 0);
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
            ProcessMemberViewRefreshBarrier(window);
            return 0;
        }

        if (message == WM_TIMER && wParam == kMemberOperationTimer)
        {
            KillTimer(window, kMemberOperationTimer);
            if (g_applyingState) return 0;
            long long generation = 0;
            std::unordered_set<std::wstring> identities;
            {
                std::scoped_lock lock(g_stateMutex);
                generation = g_pendingMemberGeneration;
                identities = g_pendingMemberIdentities;
            }
            int matched = 0;
            int removed = 0;
            std::vector<std::wstring> missing;
            bool succeeded = ApplyMemberViewState(
                generation,
                identities,
                false,
                matched,
                removed,
                missing);
            if (g_memberOperation.load() == MemberOperation::Restore)
            {
                std::wstring identity;
                POINT position{};
                {
                    std::scoped_lock lock(g_stateMutex);
                    identity = g_pendingRestoreIdentity;
                    position = g_pendingRestorePosition;
                }
                succeeded = succeeded && PositionDesktopIdentity(identity, position);
                if (succeeded)
                {
                    std::scoped_lock lock(g_stateMutex);
                    g_originalMemberPositions.erase(identity);
                }
                if (!succeeded)
                {
                    std::scoped_lock lock(g_stateMutex);
                    g_hiddenIdentities.clear();
                    g_fullViewIdentityIndexes.clear();
                    g_removedOriginalIndexes.clear();
                    g_fullViewItemCount = 0;
                    g_memberGeneration = 0;
                }
                g_restoreReply = succeeded ? L"ok" : L"error restoremember";
            }
            else
            {
                g_memberReply = BuildMemberReply(
                    succeeded,
                    generation,
                    static_cast<int>(identities.size()),
                    matched,
                    removed,
                    missing);
            }
            g_memberOperation.store(MemberOperation::None);
            g_memberRequestInFlight.store(false);
            g_reconcileFailures.store(succeeded ? 0 : g_reconcileFailures.load() + 1);
            if (g_memberOperationEvent) SetEvent(g_memberOperationEvent);
            return 0;
        }

        if (message == WM_NOTIFY && lParam && !g_applyingState)
        {
            auto* header = reinterpret_cast<NMHDR*>(lParam);
            if (header->hwndFrom == g_listView &&
                (header->code == LVN_INSERTITEM || header->code == LVN_DELETEALLITEMS))
            {
                BeginMemberViewRefreshBarrier(window);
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

        const HRESULT comResult = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
        if (g_defView)
        {
            std::unordered_set<std::wstring> restoredIdentities;
            {
                std::scoped_lock lock(g_stateMutex);
                restoredIdentities = g_hiddenIdentities;
            }
            SendMessageW(g_defView, kDesktopFenceTapApplyMessage, 7, 0);
            if (!restoredIdentities.empty())
            {
                RefreshDesktopView();
                WaitForIdentitiesVisible(restoredIdentities, 3000);
            }
            SendMessageW(g_defView, kDesktopFenceTapApplyMessage, 1, 0);
            g_memberOperation.store(MemberOperation::None);
            g_memberRequestInFlight.store(false);
            RestoreNativeLayoutState();
        }
        if (SUCCEEDED(comResult)) CoUninitialize();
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
                    else if (command.rfind(L"members ", 0) == 0)
                    {
                        long long generation = 0;
                        std::unordered_set<std::wstring> identities;
                        if (!ReadMemberState(command.substr(8), generation, identities))
                        {
                            reply = L"error parse members";
                        }
                        else if (g_memberRequestInFlight.exchange(true))
                        {
                            reply = L"error busy members";
                        }
                        else
                        {
                            g_memberOperation.store(MemberOperation::Apply);
                            std::unordered_set<std::wstring> identitiesToRestore;
                            std::unordered_set<std::wstring> pendingIdentities;
                            {
                                std::scoped_lock lock(g_stateMutex);
                                for (const auto& identity : g_hiddenIdentities)
                                {
                                    if (!identities.contains(identity)) identitiesToRestore.insert(identity);
                                }
                                g_pendingMemberGeneration = generation;
                                g_pendingMemberIdentities = std::move(identities);
                                g_pendingMemberIndexRebuild = g_hiddenIdentities.empty();
                                pendingIdentities = g_pendingMemberIdentities;
                            }
                            // 成员加入是当前视图中的增量移除，禁止用整桌 Refresh。
                            // 成员拖出优先通过 Shell 通知只恢复目标项目；若 Explorer
                            // 不接受该通知才进入后续 fail-open，而不是猜测成功。
                            bool restoreReady = true;
                            if (!identitiesToRestore.empty())
                            {
                                NotifyIdentitiesAvailable(identitiesToRestore);
                                if (!WaitForIdentitiesVisible(identitiesToRestore, 1200))
                                {
                                    reply = L"error restore notification";
                                    g_memberOperation.store(MemberOperation::None);
                                    g_memberRequestInFlight.store(false);
                                    g_memberViewLeaseValid.store(false);
                                    restoreReady = false;
                                }
                            }
                            if (restoreReady && g_applyingState)
                            {
                                reply = L"error members busy";
                                g_memberOperation.store(MemberOperation::None);
                                g_memberRequestInFlight.store(false);
                            }
                            else if (restoreReady)
                            {
                                ResetEvent(g_memberOperationEvent);
                                if (PostMessageW(g_defView, kDesktopFenceTapApplyMessage, 4, 0))
                                {
                                    reply = WaitForSingleObject(g_memberOperationEvent, 5000) == WAIT_OBJECT_0
                                        ? g_memberReply
                                        : L"error timeout members";
                                }
                                else
                                {
                                    g_memberOperation.store(MemberOperation::None);
                                    g_memberRequestInFlight.store(false);
                                    reply = L"error post members";
                                }
                            }
                        }
                    }
                    else if (command == L"reconcile")
                    {
                        if (g_memberRequestInFlight.exchange(true))
                        {
                            reply = L"error busy reconcile";
                        }
                        else
                        {
                            g_memberOperation.store(MemberOperation::Apply);
                            {
                                std::scoped_lock lock(g_stateMutex);
                                g_pendingMemberGeneration = g_memberGeneration;
                                g_pendingMemberIdentities = g_hiddenIdentities;
                                g_pendingMemberIndexRebuild = true;
                            }
                            ResetEvent(g_memberOperationEvent);
                            if (PostMessageW(g_defView, kDesktopFenceTapApplyMessage, 4, 0))
                            {
                                reply = WaitForSingleObject(g_memberOperationEvent, 5000) == WAIT_OBJECT_0
                                    ? g_memberReply
                                    : L"error timeout reconcile";
                            }
                            else
                            {
                                g_memberOperation.store(MemberOperation::None);
                                g_memberRequestInFlight.store(false);
                                reply = L"error post reconcile";
                            }
                        }
                    }
                    else if (command.rfind(L"restoremember ", 0) == 0)
                    {
                        std::wistringstream fields(command.substr(14));
                        std::wstring encodedIdentity;
                        int x = 0;
                        int y = 0;
                        std::wstring identity;
                        if (fields >> encodedIdentity >> x >> y && DecodeBase64(encodedIdentity, identity))
                        {
                            if (g_memberRequestInFlight.exchange(true))
                            {
                                reply = L"error busy restoremember";
                            }
                            else
                            {
                                g_memberOperation.store(MemberOperation::Restore);
                                {
                                    std::scoped_lock lock(g_stateMutex);
                                    g_pendingRestoreIdentity = Normalize(std::move(identity));
                                    g_pendingRestorePosition = { x, y };
                                }
                                std::unordered_set<std::wstring> identityToRestore{ g_pendingRestoreIdentity };
                                NotifyIdentitiesAvailable(identityToRestore);
                                if (!WaitForIdentitiesVisible(identityToRestore, 1200))
                                {
                                    reply = L"error restore notification";
                                    g_memberOperation.store(MemberOperation::None);
                                    g_memberRequestInFlight.store(false);
                                    g_memberViewLeaseValid.store(false);
                                }
                                else
                                {
                                    ResetEvent(g_memberOperationEvent);
                                    if (PostMessageW(g_defView, kDesktopFenceTapApplyMessage, 6, 0))
                                    {
                                        reply = WaitForSingleObject(g_memberOperationEvent, 5000) == WAIT_OBJECT_0
                                            ? g_restoreReply
                                            : L"error timeout restoremember";
                                    }
                                    else
                                    {
                                        g_memberOperation.store(MemberOperation::None);
                                        g_memberRequestInFlight.store(false);
                                        reply = L"error post restoremember";
                                    }
                                }
                            }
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
                        std::unordered_set<std::wstring> restoredIdentities;
                        {
                            std::scoped_lock lock(g_stateMutex);
                            restoredIdentities = g_hiddenIdentities;
                        }
                        SendMessageW(g_defView, kDesktopFenceTapApplyMessage, 7, 0);
                        const bool refreshed = restoredIdentities.empty() ||
                            (RefreshDesktopView() && WaitForIdentitiesVisible(restoredIdentities, 3000));
                        SendMessageW(g_defView, kDesktopFenceTapApplyMessage, 1, 0);
                        g_memberOperation.store(MemberOperation::None);
                        g_memberRequestInFlight.store(false);
                        RestoreNativeLayoutState();
                        reply = refreshed ? L"ok" : L"error restore timeout";
                    }
                    else if (command == L"status")
                    {
                        const int visibleMemberCount = VisibleMemberCount();
                        const auto status = g_memberViewReconciling.load()
                            ? L"reconciling"
                            : g_reconcileFailures.load() > 0 || !g_memberViewLeaseValid.load()
                                ? L"failed"
                                : L"ready";
                        long long generation = 0;
                        int memberCount = 0;
                        {
                            std::scoped_lock lock(g_stateMutex);
                            generation = g_memberGeneration;
                            memberCount = static_cast<int>(g_hiddenIdentities.size());
                        }
                        reply = L"status " + std::wstring(status) + L" " +
                            std::to_wstring(g_explorerGeneration) + L" " +
                            std::to_wstring(g_memberViewEpoch.load()) + L" " +
                            std::to_wstring(generation) + L" " + std::to_wstring(memberCount) + L" " +
                            std::to_wstring(g_memberViewLeaseNonce.load()) + L" " +
                            std::to_wstring(visibleMemberCount) + L" " +
                            std::to_wstring(kMemberViewProtocolBuild);
                    }
                    else if (command == L"stop")
                    {
                        std::unordered_set<std::wstring> restoredIdentities;
                        {
                            std::scoped_lock lock(g_stateMutex);
                            restoredIdentities = g_hiddenIdentities;
                        }
                        SendMessageW(g_defView, kDesktopFenceTapApplyMessage, 7, 0);
                        const bool refreshed = restoredIdentities.empty() ||
                            (RefreshDesktopView() && WaitForIdentitiesVisible(restoredIdentities, 3000));
                        SendMessageW(g_defView, kDesktopFenceTapApplyMessage, 1, 0);
                        g_memberOperation.store(MemberOperation::None);
                        g_memberRequestInFlight.store(false);
                        RestoreNativeLayoutState();
                        reply = refreshed ? L"ok" : L"error stop restore";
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
        }
    }

    void Initialize()
    {
        g_memberOperationEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        HMODULE pinnedModule = nullptr;
        GetModuleHandleExW(
            GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
            reinterpret_cast<LPCWSTR>(&g_module),
            &pinnedModule);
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
