# Shell 项目交互规范

本文由根目录 `AGENTS.md` 授权，定义 WPF 项目代理的 Shell identity、默认命令、原生右键菜单、重命名和跨应用拖放边界。

## Shell identity

- 每个代理保存 `ShellItemIdentity`，其中 parsing name 是稳定身份，文件系统路径是可选载体。
- PIDL 只在当前 COM 操作期间解析，通过安全句柄释放；不得把裸指针写入配置。
- Explorer 列表索引、显示名称、屏幕坐标和图标缓存键都不是稳定 identity。
- 旧配置缺少 identity 时由迁移器从保留路径回填，不得丢弃原路径或覆盖用户布局。

## 命令与菜单

- 默认打开通过 PIDL 和 Shell 默认命令执行；解析失败时，文件系统项目可以降级到现有路径启动。
- 重命名输入由 WPF 窗口收集，真实操作通过 `IShellFolder.SetNameOf` 提交；成功后才更新 identity、路径、显示名称和布局。
- `.lnk` 与 `.url` 在 UI 中隐藏扩展名时，重命名仍必须保留真实扩展名。
- 项目右键优先显示真实 `IContextMenu`，并转发 `IContextMenu2/3` 所需菜单消息以支持第三方扩展。
- 原生菜单创建失败时允许显示最小降级菜单；失败不得伪装成 Shell 命令成功。

## 拖放

- 松散项目向外拖放使用 `SHCreateDataObject` 创建 Shell `IDataObject`，通过原生 `DoDragDrop` 和 `IDropSource` 进入系统拖放循环。
- Shell 数据对象通过 inner data object 保留 DesktopBeautifier 私有格式，使同一操作仍能在虚拟桌面内重新定位或加入分区。
- 首轮只迁移单个松散项目向 Explorer 拖出；分区成员向外拖放、批量拖放和虚拟命名空间项目留待后续切片。
- 拖放取消或目标拒绝时不得改变成员关系、文件事实或配置。

## 失败策略与验收

- 单个 identity 解析失败时保留代理；全局项目层无法安全呈现时切回原生图标安全模式。
- 自动化测试覆盖 schema 迁移、PIDL 解析与释放、快捷方式重命名、私有拖放格式和菜单策略。
- 手工验证覆盖文件、文件夹、`.lnk`、`.url`、第三方右键扩展、右键取消、重命名以及拖到 Explorer。
