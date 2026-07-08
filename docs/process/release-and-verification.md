# 测试、发布与仓库卫生规范

本文是根目录 `AGENTS.md` 授权的流程细则，用于指导测试、版本号、发布产物和仓库卫生。

## 测试分层

- 纯逻辑、配置迁移、策略判断、命令构造和 ViewModel 行为优先使用 xUnit 单元测试。
- WPF 视觉、托盘、Explorer、任务栏、多显示器、DPI、Hook 和开机自启需要手工验收说明。
- 修复 bug 时应先补能复现问题的测试；无法自动化时，在交付说明中写明手工复现和验证步骤。

## 验证命令

- 常规代码改动后运行 `dotnet test`。
- 发布前运行 `dotnet build` 和完整测试。
- 已单独测试通过后，默认发布命令为 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Publish-DesktopBeautifierInstaller.ps1 -SkipTests`。
- 只修改文档、计划或规范时，不需要运行发布脚本，不需要更新版本号。

## 版本号

- 产品版本只从 `Directory.Build.props` 读取。
- 会影响发布产物的功能、bug 修复或行为变化，需要评估版本号递增。
- 文档、规范、注释、只读分析和不影响发布产物的仓库说明改动，不更新版本号。
- 版本号变化必须在交付说明中写出修改前后版本，并询问用户是否正确。

## 发布产物

- 发布产物由脚本生成，默认输出到 `publish\DesktopBeautifier-win-x64` 和 `publish\installer`。
- workflow、Release notes、artifact 名称说明、日志说明和其他用户可见的发布流程文本默认使用中文；技术标识、action 名称、命令、路径、参数和第三方专有名词保持原文。
- 发布动作不代表创建 Git tag、推送远端、切换分支或正式对外发布。
- 发布失败时应保留错误信息，并说明是否影响源码改动。

## 仓库卫生

- 不提交 `publish/`、`bin/`、`obj/`、`.exe`、`.dll`、`.pdb`、`.obj`、`.exp`、`.lib`、`.res`、`.tlb` 等构建产物。
- 如果发现构建产物已被 Git 跟踪，应在当前任务相关时清理；无关时至少在交付说明中提示。
- `.gitignore` 只能防止新文件被误加入，已经被跟踪的产物需要单独从 Git 索引移除。
- 新增生成步骤时必须说明产物位置、是否可复现、是否应该忽略。
