# Desktop Takeover Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 实现启动同步桌面图标、隐藏/恢复原生桌面图标、分区内手动排序。

**Architecture:** 使用现有 `DesktopScanner` 负责枚举桌面文件，新增同步服务把扫描结果并入配置。新增 Win32 服务只控制 Explorer 桌面图标列表视图可见性，不移动文件。分区内排序放在 `FenceViewModel`，UI 只负责传递拖拽来源和目标位置。

**Tech Stack:** .NET 8, WPF, xUnit, Win32 P/Invoke.

---

### Task 1: 启动桌面同步

**Files:**
- Create: `src/DesktopBeautifier.App/Services/DesktopSyncService.cs`
- Modify: `src/DesktopBeautifier.App/App.xaml.cs`
- Modify: `tests/DesktopBeautifier.Tests/MainViewModelTests.cs`

- [ ] **Step 1: Write failing tests**

Add tests proving missing desktop items are appended and existing paths are not duplicated.

- [ ] **Step 2: Run tests to verify failure**

Run: `dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter FullyQualifiedName~MainViewModelTests`

- [ ] **Step 3: Implement sync service**

Create `DesktopSyncService.SyncIntoDefaultFence(AppConfig config, IEnumerable<FenceItemConfig> desktopItems)` and call it from startup after config load.

- [ ] **Step 4: Verify**

Run: `dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter FullyQualifiedName~MainViewModelTests`

### Task 2: 隐藏和恢复桌面原生图标

**Files:**
- Create: `src/DesktopBeautifier.App/Services/DesktopIconVisibilityService.cs`
- Modify: `src/DesktopBeautifier.App/Models/AppConfig.cs`
- Modify: `src/DesktopBeautifier.App/App.xaml.cs`
- Test: build verification

- [ ] **Step 1: Add config state**

Add `HideNativeDesktopIcons` to `AppConfig`.

- [ ] **Step 2: Implement Win32 visibility service**

Find the desktop `SysListView32` under `Progman` or `WorkerW`, then call `ShowWindow`.

- [ ] **Step 3: Wire tray menu**

Add tray check item “隐藏桌面图标”. On toggle, apply visibility and save config.

- [ ] **Step 4: Restore on exit**

On application exit, call service to show native desktop icons.

- [ ] **Step 5: Verify**

Run: `dotnet build src/DesktopBeautifier.App/DesktopBeautifier.App.csproj`.

### Task 3: 分区内手动排序

**Files:**
- Modify: `src/DesktopBeautifier.App/ViewModels/FenceViewModel.cs`
- Modify: `src/DesktopBeautifier.App/Views/FenceControl.xaml`
- Modify: `src/DesktopBeautifier.App/Views/FenceControl.xaml.cs`
- Modify: `tests/DesktopBeautifier.Tests/FenceViewModelTests.cs`

- [ ] **Step 1: Write failing tests**

Add tests for moving an item before another item in manual mode and ignoring manual reorder in automatic sort mode.

- [ ] **Step 2: Run tests to verify failure**

Run: `dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter FullyQualifiedName~FenceViewModelTests`

- [ ] **Step 3: Implement ViewModel reorder**

Add `MoveItemBefore(string itemId, string? beforeItemId)`.

- [ ] **Step 4: Wire UI drag/drop**

Set item containers to allow drop. Same-fence drop calls `MoveItemBefore`; cross-fence drop keeps existing move behavior.

- [ ] **Step 5: Verify**

Run targeted tests, then full test suite.

### Task 4: Final verification and commit

**Files:**
- All modified files

- [ ] **Step 1: Build**

Run: `dotnet build src/DesktopBeautifier.App/DesktopBeautifier.App.csproj`

- [ ] **Step 2: Test**

Run: `dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj`

- [ ] **Step 3: Inspect diff**

Run: `git status --short`, `git diff --check`, and `git diff --stat`.

- [ ] **Step 4: Commit**

Commit with message: `feat: add desktop takeover basics`.
