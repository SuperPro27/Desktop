# 分区右键菜单实现计划

> **给 agentic workers:** 必需子技能：使用 `superpowers:subagent-driven-development`（推荐）或 `superpowers:executing-plans` 按任务逐项实现。步骤使用复选框语法跟踪。

**目标：** 实现分区右键菜单、图标显示设置、排序方式、分区新建/重命名/删除，并让图标右键尽量调用 Windows 原生 Shell 菜单。

**架构：** 分区配置字段扩展放在 `FenceConfig`，可测试交互逻辑放在 `FenceViewModel` 和 `MainViewModel`，WPF 只负责菜单展示和事件转发。Windows 原生图标右键菜单封装在独立服务中，失败时用小型降级菜单。

**技术栈：** `.NET 8`、`WPF`、`System.Text.Json`、Win32 Shell API、xUnit。

---

## 文件结构

```text
src/DesktopBeautifier.App/Models/FenceConfig.cs
src/DesktopBeautifier.App/ViewModels/FenceViewModel.cs
src/DesktopBeautifier.App/ViewModels/MainViewModel.cs
src/DesktopBeautifier.App/Services/FileLauncher.cs
src/DesktopBeautifier.App/Services/ShellContextMenuService.cs
src/DesktopBeautifier.App/Views/FenceControl.xaml
src/DesktopBeautifier.App/Views/FenceControl.xaml.cs
src/DesktopBeautifier.App/Windows/RenameFenceWindow.xaml
src/DesktopBeautifier.App/Windows/RenameFenceWindow.xaml.cs
tests/DesktopBeautifier.Tests/FenceViewModelTests.cs
tests/DesktopBeautifier.Tests/MainViewModelTests.cs
```

## 任务 1：分区显示和排序模型

- [ ] 在 `FenceConfig` 增加 `ShowLabels` 和 `SortMode` 字段。
- [ ] 在 `FenceViewModelTests` 添加测试：图标大小、显示名称、按名称排序会写回配置。
- [ ] 在 `FenceViewModel` 增加 `IconSize`、`ShowLabels`、`SortMode`、`IconPixels`、`ItemWidth`、`LabelVisibility`，并实现 `ApplySort`。
- [ ] 运行 `dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter FenceViewModelTests`，确认新增测试通过。
- [ ] 提交 `feat: add fence display options`。

## 任务 2：分区新建、删除、重命名逻辑

- [ ] 新建 `MainViewModelTests`，测试新建分区会增加配置引用，删除分区不会删除磁盘文件。
- [ ] 在 `MainViewModel` 增加 `RemoveFence(FenceViewModel fence)`，并保证删除只移除配置和集合引用。
- [ ] 在 `FenceViewModel` 增加 `Rename(string title)`，空标题不覆盖原标题。
- [ ] 运行 `dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter \"MainViewModelTests|FenceViewModelTests\"`。
- [ ] 提交 `feat: add fence management actions`。

## 任务 3：WPF 分区右键菜单和重命名窗口

- [ ] 新建 `RenameFenceWindow`，用于轻量输入分区名称。
- [ ] 在 `FenceControl.xaml` 增加分区级 `ContextMenu`：重命名、图标显示、排序方式、新建分区、删除分区。
- [ ] 在 `FenceControl.xaml` 绑定图标尺寸和名称可见性。
- [ ] 在 `FenceControl.xaml.cs` 实现菜单事件，调用 ViewModel 并触发 `MainWindow.RequestSave()`。
- [ ] 删除分区前显示确认弹窗，确认后只移除分区引用。
- [ ] 运行 `dotnet build DesktopBeautifier.sln` 和 `dotnet test DesktopBeautifier.sln`。
- [ ] 提交 `feat: add fence context menu`。

## 任务 4：图标原生右键菜单

- [ ] 新建 `ShellContextMenuService`，封装 Windows 原生 Shell 右键菜单调用。
- [ ] 在 `FenceControl.xaml` 为图标项增加右键事件。
- [ ] 在 `FenceControl.xaml.cs` 中右键图标时调用 `ShellContextMenuService.ShowContextMenu`。
- [ ] 如果 Shell 菜单失败，显示降级菜单：打开、打开所在位置、属性。
- [ ] 运行 `dotnet build DesktopBeautifier.sln` 和 `dotnet test DesktopBeautifier.sln`。
- [ ] 提交 `feat: use shell context menu for fence items`。

## 任务 5：最终验证

- [ ] 运行 `dotnet build DesktopBeautifier.sln`，预期 0 警告 0 错误。
- [ ] 运行 `dotnet test DesktopBeautifier.sln`，预期所有测试通过。
- [ ] 短暂启动应用，手工检查分区右键菜单、图标大小、显示名称、排序、重命名、新建、删除和图标右键菜单。
- [ ] 合并回 `main`。

## 自查

规格覆盖：

- 分区右键菜单项已覆盖。
- 图标显示和排序持久化已覆盖。
- 图标右键走原生 Shell 菜单，并有降级方案。
- 删除分区不删除真实文件。

占位检查：

- 文档没有未定占位标记。
- 每个任务都有明确文件和验证命令。

类型一致性：

- `iconSize`、`showLabels`、`sortMode` 对应 `FenceConfig`、`FenceViewModel` 和 XAML 绑定。
