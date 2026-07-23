# Native Windows 模块规范

## DesktopFenceTap 成员视图租约

- `DesktopFenceTap` 的 `members`、`reconcile` 与 `status` 协议必须返回 Explorer 实例代次、成员 generation 和 `ViewEpoch`。相同 identity 集合不等于当前视图已接管，Host 不得以缓存伪造成功。
- Host 对 `status ...` 的成功探测响应必须与 `ok` 命令响应同样视为成功；不得因响应前缀不同把已经连接的 Explorer 错判为不可用。升级期间发现旧协议时只能进入显式 `Legacy` 兼容状态，不能伪造 `ViewEpoch` 租约。
- `reconcile` 只允许重施当前 `SysListView32` 的成员移除和身份核验；禁止调用 `IShellView::Refresh` 或以验证为名制造第二次刷新。
- `status` 与成员事务响应必须包含 Tap 协议构建号、租约 nonce、请求成员数、已移除数和 `VisibleMemberCount`。缓存中的身份集合、进程 ID 或旧 `ViewEpoch` 均不能单独证明当前视图已经排除成员。
- 应用与 Tap 构建号不一致时必须拒绝接管并 fail-open；Explorer 固定加载旧 DLL 时不得将旧协议降级为可显示代理的兼容模式。
- 成员加入和跨分区转移不得调用 `IShellView::Refresh`。拖出成员优先通过 `SHChangeNotify` 恢复单个 Shell 项目；若必须完整恢复，必须先撤销租约、屏蔽重绘和输入，并在重新核验后才允许代理恢复。
- 视图重建消息必须在默认处理前建立短时重绘/输入屏障；静默 60ms 后重施成员移除，最长 1 秒。成功后恢复重绘并发布新的 `ViewEpoch`；失败后发布 `Failed`，由上层 fail-open。
- 刷新屏障的入口必须覆盖 `SHELLDLL_DefView` 的 Shell View 刷新命令以及 `SysListView32` 的 `VK_F5`，不能只依赖刷新后是否转发 ListView 插入或清空消息；否则会出现状态仍为 `Ready`、原生成员却已重新出现的漏洞。
- `ListView_DeleteItem` 前后必须按 Shell parsing identity 二次核验并逆序删除。`NM_CUSTOMDRAW`、`CDRF_SKIPDEFAULT`、显示名称、坐标和临时索引不得作为成员隐藏或命中隔离的正式方案。

本文是根目录 `AGENTS.md` 授权的 Windows 底层能力细则，用于指导 Win32、Explorer、Hook、TaskbarTap 和 C++ host 相关开发。

## 适用范围

- P/Invoke、`user32.dll`、`kernel32.dll`、注册表、Explorer 窗口层级、Shell 菜单、全局 Hook、任务栏外观、`TaskbarTap`、`DesktopFenceTap` 和 C++ host。
- 任何会受 Windows 版本、Explorer 重启、DPI、多显示器、权限策略或杀软影响的能力。

## 封装要求

- Native 调用必须集中封装在明确的 Service 或 Native Gateway 中。
- WPF 层和 ViewModel 不直接持有 Win32 常量、窗口类名、结构体布局、Hook 句柄或 C++ host 命令细节。
- 对外接口使用业务语义命名，例如 `ApplyTaskbarAppearance`、`RestoreDesktopIcons`、`ShowShellContextMenu`。
- C++ host 的命令协议必须有集中构造和测试，不能在多个位置手写字符串命令。
- 上层只能通过 `INativeDesktopGateway`、外观应用器或等价语义接口调用 native 能力；Native 层不得修改分区成员事实、用户几何或配置。

## 失败策略

- 找不到 Explorer/Taskbar 窗口时，应该返回失败结果或降级，不应抛出未处理异常导致主程序退出。
- DLL 被占用、native 进程启动失败、权限不足、Hook 安装失败时，主程序应保持可用。
- 对会影响系统状态的操作，应尽量提供恢复动作，例如退出时恢复桌面图标或任务栏状态。
- Native 失败不能静默吞掉关键信息；需要在诊断日志或交付说明中保留可定位线索。
- `DesktopFenceTap` 失败时必须 fail-open：恢复 Explorer 原生项目、停用不可信代理呈现，并保留分区成员配置等待重连。

## Host 协议与生命周期

- `TaskbarTapHost` 只负责任务栏外观命令和进程退出恢复；产品状态优先级由 C# 层解析，host 不读取或改写用户配置。
- `DesktopFenceTapHost` 只负责 Explorer identity、视图成员和布局协议；它不得决定分区归属、排序模式、几何或保存原因。
- 命令构造、协议版本、generation、identity 归一化和返回值解析必须集中管理并有测试。旧 generation、重复 identity、版本不匹配或不完整确认必须拒绝应用。
- 启动、连接、心跳、重连、关闭和恢复必须是幂等操作。Explorer 进程变化后，旧句柄、旧 ready 状态和旧 generation 全部失效。
- 外部进程调用必须有超时和无窗口运行策略；超时后停止等待或终止受控子进程，不能阻塞 WPF UI 或应用退出。
- 连续失败必须进入有界重试或熔断冷却。半开探测成功后才能恢复增强；不得使用高频无限拉起掩盖协议或权限错误。

## C++ 与生成文件

- `native/TaskbarTap` 与 `native/DesktopFenceTap` 下的 C++、头文件、IDL、RC、DEF 和构建脚本是源码。
- `bin/`、生成的 `.dll`、`.exe`、`.obj`、`.exp`、`.lib`、`.res`、`.tlb` 默认是构建产物，不应作为普通源码提交。
- 如果某个生成文件必须提交，必须在交付说明中写明原因和再生成方式。

## 测试与手工验收

- 可测试的策略、命令构造、窗口筛选、状态解析必须有单元测试。
- 两个 host 的协议需要覆盖命令构造、版本/generation 校验、重复 identity、超时、重连、熔断和恢复策略。
- 真实 Explorer、任务栏、多显示器、DPI、开机自启、Hook 和 Shell 菜单行为必须列入手工验证。
- 涉及 native 变更时，至少验证主程序启动、退出恢复、Explorer 重启后可用性和发布脚本。
