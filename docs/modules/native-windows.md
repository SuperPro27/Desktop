# Native Windows 模块规范

本文是根目录 `AGENTS.md` 授权的 Windows 底层能力细则，用于指导 Win32、Explorer、Hook、TaskbarTap 和 C++ host 相关开发。

## 适用范围

- P/Invoke、`user32.dll`、`kernel32.dll`、注册表、Explorer 窗口层级、Shell 菜单、全局 Hook、任务栏外观、TaskbarTap 和 C++ host。
- 任何会受 Windows 版本、Explorer 重启、DPI、多显示器、权限策略或杀软影响的能力。

## 封装要求

- Native 调用必须集中封装在明确的 Service 或 Native Gateway 中。
- WPF 层和 ViewModel 不直接持有 Win32 常量、窗口类名、结构体布局、Hook 句柄或 C++ host 命令细节。
- 对外接口使用业务语义命名，例如 `ApplyTaskbarAppearance`、`RestoreDesktopIcons`、`ShowShellContextMenu`。
- C++ host 的命令协议必须有集中构造和测试，不能在多个位置手写字符串命令。

## 失败策略

- 找不到 Explorer/Taskbar 窗口时，应该返回失败结果或降级，不应抛出未处理异常导致主程序退出。
- DLL 被占用、native 进程启动失败、权限不足、Hook 安装失败时，主程序应保持可用。
- 对会影响系统状态的操作，应尽量提供恢复动作，例如退出时恢复桌面图标或任务栏状态。
- Native 失败不能静默吞掉关键信息；需要在诊断日志或交付说明中保留可定位线索。

## C++ 与生成文件

- `native/TaskbarTap` 下的 C++、IDL、RC、DEF 和构建脚本是源码。
- `bin/`、生成的 `.dll`、`.exe`、`.obj`、`.exp`、`.lib`、`.res`、`.tlb` 默认是构建产物，不应作为普通源码提交。
- 如果某个生成文件必须提交，必须在交付说明中写明原因和再生成方式。

## 测试与手工验收

- 可测试的策略、命令构造、窗口筛选、状态解析必须有单元测试。
- 真实 Explorer、任务栏、多显示器、DPI、开机自启、Hook 和 Shell 菜单行为必须列入手工验证。
- 涉及 native 变更时，至少验证主程序启动、退出恢复、Explorer 重启后可用性和发布脚本。
