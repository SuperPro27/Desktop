# WPF UI 模块规范

本文是根目录 `AGENTS.md` 授权的 WPF/XAML 细则，用于指导 `Views`、`ViewModels`、`Converters` 和 code-behind 的开发。

本文是横向 UI 约束，不定义产品域事实。桌面工作区、分区、Shell 项目、任务栏效果和显示器坐标应分别遵守对应产品域主规范；发生重叠时，产品行为由更具体的域规范定义，UI 分层和 code-behind 红线仍以本文为准。

## XAML

- XAML 负责布局、样式、资源绑定和控件树。
- 复杂样式应优先沉淀为资源或局部控件，避免在单个窗口中无限堆叠。
- 新增 UI 文本默认使用中文；技术名词、配置键和专有名词保持原文。
- UI 元素命名应表达职责，避免只按视觉位置命名。

## Code-behind

- `*.xaml.cs` 只做 WPF 事件转发、窗口生命周期、控件定位、焦点处理、弹窗打开和必要的 UI 胶水。
- 不在 code-behind 中新增配置迁移、文件扫描、排序规则、Native 细节、发布逻辑或复杂业务状态机。
- 如果一个事件处理方法开始包含多分支业务规则，应把规则移动到 Service、Policy、Controller 或 ViewModel。
- `MainWindow.xaml.cs` 和 `App.xaml.cs` 是重点控制对象；新增功能不得默认塞入这两个文件。

## 窗口激活与初始焦点

- 所有用户主动打开的应用窗口、模态弹窗、消息框和文件选择框必须通过 `PrimaryDialogPresenter` 展示；不得在各调用点自行创建临时 owner 或依赖桌面层窗口获得前台。
- 临时 owner 必须不可见、不出现在任务栏且能够激活；实际窗口须在 owner 建立后显示，并在 `ContentRendered` 后的输入调度阶段取得前台。
- 不得在窗口构造阶段假定控件已能获得键盘焦点。需要首焦点的窗口实现 `IInitialDialogFocusTarget`，由 Presenter 在窗口可交互后调用。
- 文本编辑弹窗默认全选原始文本，让用户可以立即输入替换；若需要保留光标位置或不全选，必须在需求和实现中明确说明原因。
- Shell 原生右键菜单等依赖指针位置的系统菜单可使用独立激活宿主，但不得复用为普通应用弹窗入口。

## ViewModel

- ViewModel 负责界面状态、可观察集合、用户命令和可测试的交互逻辑。
- ViewModel 不直接调用 P/Invoke、Explorer、TaskbarTap 或 Shell 菜单等底层能力。
- ViewModel 可以依赖语义化 Service，但不应知道 native 实现细节。
- 修改集合顺序、选中状态、拖拽状态等行为时，应补充或更新单元测试。

## Converter

- Converter 只处理绑定层格式转换，例如布尔值到可见性、路径到图标、数值到 UI 尺寸。
- Converter 不读取或写入配置，不启动进程，不访问 native 能力。
- Converter 中的复杂规则应抽到可测试 Service。

## UI 验收

- 涉及窗口、菜单、托盘、拖拽、键盘、DPI 或多显示器时，交付说明必须列出手工验证项。
- 每次新增或修改窗口展示路径时，至少验证首次打开、重复激活、Enter、Escape、初始焦点和多显示器位置。
- 纯逻辑部分必须尽量通过 xUnit 覆盖。
- UI 改动不得破坏低资源模式和现有配置默认值。
