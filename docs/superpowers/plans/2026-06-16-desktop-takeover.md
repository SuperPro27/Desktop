# 桌面接管基础能力实现计划

> **给智能代理执行者：** 必需子技能：使用 `superpowers:subagent-driven-development`（推荐）或 `superpowers:executing-plans` 按任务逐项实现。步骤使用复选框语法跟踪。

**目标：** 实现启动同步桌面图标、隐藏/恢复原生桌面图标、分区内手动排序。

**架构：** 使用现有 `DesktopScanner` 负责枚举桌面文件，新增同步服务把扫描结果并入配置。新增 Win32 服务只控制 Explorer 桌面图标列表视图可见性，不移动文件。分区内排序放在 `FenceViewModel`，UI 只负责传递拖拽来源和目标位置。

**技术栈：** `.NET 8`、`WPF`、`xUnit`、Win32 P/Invoke。

---

## 任务 1：启动桌面同步

**文件：**

- 新建：`src/DesktopBeautifier.App/Services/DesktopSyncService.cs`
- 修改：`src/DesktopBeautifier.App/App.xaml.cs`
- 修改：`tests/DesktopBeautifier.Tests/MainViewModelTests.cs`

- [ ] **步骤 1：编写失败测试**

新增测试，证明缺失的桌面项目会被追加，已有路径不会重复添加。

- [ ] **步骤 2：运行测试并确认失败**

运行：`dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter FullyQualifiedName~MainViewModelTests`

- [ ] **步骤 3：实现同步服务**

创建 `DesktopSyncService.SyncIntoDefaultFence(AppConfig config, IEnumerable<FenceItemConfig> desktopItems)`，并在配置加载后的启动流程中调用。

- [ ] **步骤 4：验证**

运行：`dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter FullyQualifiedName~MainViewModelTests`

## 任务 2：隐藏和恢复桌面原生图标

**文件：**

- 新建：`src/DesktopBeautifier.App/Services/DesktopIconVisibilityService.cs`
- 修改：`src/DesktopBeautifier.App/Models/AppConfig.cs`
- 修改：`src/DesktopBeautifier.App/App.xaml.cs`
- 验证：构建检查

- [ ] **步骤 1：新增配置状态**

在 `AppConfig` 中新增 `HideNativeDesktopIcons`。

- [ ] **步骤 2：实现 Win32 可见性服务**

在 `Progman` 或 `WorkerW` 下找到桌面 `SysListView32`，然后调用 `ShowWindow` 切换可见性。

- [ ] **步骤 3：接入托盘菜单**

新增托盘勾选项“隐藏桌面图标”。切换时应用可见性并保存配置。

- [ ] **步骤 4：退出时恢复**

应用退出时调用服务恢复原生桌面图标显示。

- [ ] **步骤 5：验证**

运行：`dotnet build src/DesktopBeautifier.App/DesktopBeautifier.App.csproj`

## 任务 3：分区内手动排序

**文件：**

- 修改：`src/DesktopBeautifier.App/ViewModels/FenceViewModel.cs`
- 修改：`src/DesktopBeautifier.App/Views/FenceControl.xaml`
- 修改：`src/DesktopBeautifier.App/Views/FenceControl.xaml.cs`
- 修改：`tests/DesktopBeautifier.Tests/FenceViewModelTests.cs`

- [ ] **步骤 1：编写失败测试**

新增测试，覆盖手动模式下把项目移动到另一个项目之前，以及自动排序模式下忽略手动重排。

- [ ] **步骤 2：运行测试并确认失败**

运行：`dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter FullyQualifiedName~FenceViewModelTests`

- [ ] **步骤 3：实现 ViewModel 重排**

新增 `MoveItemBefore(string itemId, string? beforeItemId)`。

- [ ] **步骤 4：接入 UI 拖放**

允许项目容器接收 drop。同分区 drop 调用 `MoveItemBefore`，跨分区 drop 保持已有移动行为。

- [ ] **步骤 5：验证**

先运行目标测试，再运行完整测试套件。

## 任务 4：最终验证和提交

**文件：**

- 本轮所有修改文件

- [ ] **步骤 1：构建**

运行：`dotnet build src/DesktopBeautifier.App/DesktopBeautifier.App.csproj`

- [ ] **步骤 2：测试**

运行：`dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj`

- [ ] **步骤 3：检查差异**

运行：`git status --short`、`git diff --check` 和 `git diff --stat`。

- [ ] **步骤 4：提交**

提交信息：`feat: add desktop takeover basics`。
