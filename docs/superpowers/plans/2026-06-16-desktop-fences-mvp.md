# 桌面分区 MVP 实现计划

> **给 agentic workers:** 必需子技能：使用 `superpowers:subagent-driven-development`（推荐）或 `superpowers:executing-plans` 按任务逐项实现。步骤使用复选框语法跟踪。

**目标：** 构建一个低占用的 Windows WPF 桌面分区整理工具 MVP，支持透明分区、拖放文件、打开项目、布局保存和基础低占用模式。

**架构：** 采用 `.NET 8 + WPF`，把核心模型、存储、性能节流、桌面扫描与 WPF 界面分开。第一版不接管 Explorer 真实桌面图标，不实现任务栏透明和 Rainmeter 小组件，只预留未来扩展边界。

**技术栈：** `.NET 8`、`WPF`、`System.Text.Json`、`FileSystemWatcher`、`xUnit`、Windows Shell 默认打开机制。

---

## 文件结构

```text
DesktopBeautifier.sln
src/DesktopBeautifier.App/DesktopBeautifier.App.csproj
src/DesktopBeautifier.App/App.xaml
src/DesktopBeautifier.App/App.xaml.cs
src/DesktopBeautifier.App/MainWindow.xaml
src/DesktopBeautifier.App/MainWindow.xaml.cs
src/DesktopBeautifier.App/Models/AppConfig.cs
src/DesktopBeautifier.App/Models/FenceConfig.cs
src/DesktopBeautifier.App/Models/FenceItemConfig.cs
src/DesktopBeautifier.App/Models/ThemeConfig.cs
src/DesktopBeautifier.App/Services/ConfigStore.cs
src/DesktopBeautifier.App/Services/DebouncedAction.cs
src/DesktopBeautifier.App/Services/DesktopScanner.cs
src/DesktopBeautifier.App/Services/FileLauncher.cs
src/DesktopBeautifier.App/Services/ResourceModeService.cs
src/DesktopBeautifier.App/ViewModels/FenceViewModel.cs
src/DesktopBeautifier.App/ViewModels/MainViewModel.cs
src/DesktopBeautifier.App/Views/FenceControl.xaml
src/DesktopBeautifier.App/Views/FenceControl.xaml.cs
tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj
tests/DesktopBeautifier.Tests/ConfigStoreTests.cs
tests/DesktopBeautifier.Tests/DebouncedActionTests.cs
tests/DesktopBeautifier.Tests/DesktopScannerTests.cs
tests/DesktopBeautifier.Tests/FenceViewModelTests.cs
```

职责划分：

- `Models` 只保存可序列化数据结构。
- `Services` 处理文件存储、节流、防抖、桌面扫描、打开文件和低占用模式。
- `ViewModels` 保存界面状态和可测试交互逻辑。
- `Views` 只负责 WPF 展示、拖放、窗口移动和控件事件转发。
- `tests` 覆盖配置读写、事件防抖、桌面扫描和分区状态逻辑。

## 任务 1：创建解决方案和测试骨架

**文件：**

- 新建：`DesktopBeautifier.sln`
- 新建：`src/DesktopBeautifier.App/DesktopBeautifier.App.csproj`
- 新建：`tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj`

- [ ] **步骤 1：创建项目骨架**

运行：

```powershell
dotnet new sln -n DesktopBeautifier
dotnet new wpf -n DesktopBeautifier.App -o src/DesktopBeautifier.App -f net8.0-windows
dotnet new xunit -n DesktopBeautifier.Tests -o tests/DesktopBeautifier.Tests -f net8.0
dotnet sln DesktopBeautifier.sln add src/DesktopBeautifier.App/DesktopBeautifier.App.csproj
dotnet sln DesktopBeautifier.sln add tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj
dotnet add tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj reference src/DesktopBeautifier.App/DesktopBeautifier.App.csproj
```

预期：生成一个 WPF 应用和一个 xUnit 测试项目，解决方案包含两个项目。

- [ ] **步骤 2：调整应用项目属性**

修改 `src/DesktopBeautifier.App/DesktopBeautifier.App.csproj`：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <UseWPF>true</UseWPF>
    <AssemblyName>DesktopBeautifier</AssemblyName>
    <RootNamespace>DesktopBeautifier</RootNamespace>
  </PropertyGroup>
</Project>
```

- [ ] **步骤 3：调整测试项目属性**

修改 `tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj`：

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <IsPackable>false</IsPackable>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="coverlet.collector" Version="6.0.0" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.8.0" />
    <PackageReference Include="xunit" Version="2.5.3" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.5.3" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\src\DesktopBeautifier.App\DesktopBeautifier.App.csproj" />
  </ItemGroup>
</Project>
```

- [ ] **步骤 4：运行初始验证**

运行：

```powershell
dotnet build DesktopBeautifier.sln
dotnet test DesktopBeautifier.sln
```

预期：`Build succeeded`，测试项目通过默认测试。

- [ ] **步骤 5：提交**

```powershell
git add DesktopBeautifier.sln src tests
git commit -m "chore: scaffold desktop beautifier solution"
```

## 任务 2：实现配置模型和 JSON 存储

**文件：**

- 新建：`src/DesktopBeautifier.App/Models/AppConfig.cs`
- 新建：`src/DesktopBeautifier.App/Models/FenceConfig.cs`
- 新建：`src/DesktopBeautifier.App/Models/FenceItemConfig.cs`
- 新建：`src/DesktopBeautifier.App/Models/ThemeConfig.cs`
- 新建：`src/DesktopBeautifier.App/Services/ConfigStore.cs`
- 新建：`tests/DesktopBeautifier.Tests/ConfigStoreTests.cs`

- [ ] **步骤 1：写失败测试**

创建 `tests/DesktopBeautifier.Tests/ConfigStoreTests.cs`：

```csharp
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class ConfigStoreTests
{
    [Fact]
    public async Task LoadAsync_WhenFileMissing_CreatesDefaultConfig()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new ConfigStore(Path.Combine(directory, "config.json"));

        var config = await store.LoadAsync();

        Assert.Equal(1, config.Version);
        Assert.Single(config.Fences);
        Assert.Equal("默认分区", config.Fences[0].Title);
        Assert.True(File.Exists(Path.Combine(directory, "config.json")));
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RestoresFenceLayout()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "config.json");
        var store = new ConfigStore(path);
        var config = AppConfig.CreateDefault();
        config.Fences[0].X = 128;
        config.Fences[0].Y = 96;
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            Id = "item-1",
            Kind = "file",
            Path = "C:/Temp/readme.txt",
            DisplayName = "readme.txt"
        });

        await store.SaveAsync(config);
        var restored = await store.LoadAsync();

        Assert.Equal(128, restored.Fences[0].X);
        Assert.Equal(96, restored.Fences[0].Y);
        Assert.Equal("readme.txt", restored.Fences[0].Items[0].DisplayName);
    }
}
```

运行：

```powershell
dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter ConfigStoreTests
```

预期：测试失败，提示 `ConfigStore` 或模型不存在。

- [ ] **步骤 2：实现模型**

创建 `src/DesktopBeautifier.App/Models/ThemeConfig.cs`：

```csharp
namespace DesktopBeautifier.Models;

public sealed class ThemeConfig
{
    public double Opacity { get; set; } = 0.72;
    public bool BlurEnabled { get; set; } = true;
    public double CornerRadius { get; set; } = 12;
    public string DefaultIconSize { get; set; } = "medium";
    public bool LowResourceMode { get; set; }
}
```

创建 `src/DesktopBeautifier.App/Models/FenceItemConfig.cs`：

```csharp
namespace DesktopBeautifier.Models;

public sealed class FenceItemConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Kind { get; set; } = "file";
    public string Path { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? CoverImagePath { get; set; }
}
```

创建 `src/DesktopBeautifier.App/Models/FenceConfig.cs`：

```csharp
namespace DesktopBeautifier.Models;

public sealed class FenceConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "默认分区";
    public string MonitorId { get; set; } = "primary";
    public double X { get; set; } = 80;
    public double Y { get; set; } = 80;
    public double Width { get; set; } = 360;
    public double Height { get; set; } = 240;
    public bool Collapsed { get; set; }
    public string ViewMode { get; set; } = "grid";
    public string IconSize { get; set; } = "medium";
    public List<FenceItemConfig> Items { get; set; } = [];
}
```

创建 `src/DesktopBeautifier.App/Models/AppConfig.cs`：

```csharp
namespace DesktopBeautifier.Models;

public sealed class AppConfig
{
    public int Version { get; set; } = 1;
    public ThemeConfig Theme { get; set; } = new();
    public List<FenceConfig> Fences { get; set; } = [];

    public static AppConfig CreateDefault()
    {
        return new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "default",
                    Title = "默认分区"
                }
            ]
        };
    }
}
```

- [ ] **步骤 3：实现配置存储**

创建 `src/DesktopBeautifier.App/Services/ConfigStore.cs`：

```csharp
using System.Text.Json;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed class ConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _configPath;

    public ConfigStore(string configPath)
    {
        _configPath = configPath;
    }

    public static ConfigStore CreateDefault()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new ConfigStore(Path.Combine(appData, "DesktopBeautifier", "config.json"));
    }

    public async Task<AppConfig> LoadAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);

        if (!File.Exists(_configPath))
        {
            var defaultConfig = AppConfig.CreateDefault();
            await SaveAsync(defaultConfig, cancellationToken);
            return defaultConfig;
        }

        await using var stream = File.OpenRead(_configPath);
        var config = await JsonSerializer.DeserializeAsync<AppConfig>(stream, JsonOptions, cancellationToken);
        return config ?? AppConfig.CreateDefault();
    }

    public async Task SaveAsync(AppConfig config, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        var tempPath = _configPath + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, config, JsonOptions, cancellationToken);
        }

        File.Copy(tempPath, _configPath, overwrite: true);
        File.Delete(tempPath);
    }
}
```

- [ ] **步骤 4：运行测试**

```powershell
dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter ConfigStoreTests
```

预期：`ConfigStoreTests` 全部通过。

- [ ] **步骤 5：提交**

```powershell
git add src/DesktopBeautifier.App/Models src/DesktopBeautifier.App/Services/ConfigStore.cs tests/DesktopBeautifier.Tests/ConfigStoreTests.cs
git commit -m "feat: add persistent layout config"
```

## 任务 3：实现低占用防抖和资源模式

**文件：**

- 新建：`src/DesktopBeautifier.App/Services/DebouncedAction.cs`
- 新建：`src/DesktopBeautifier.App/Services/ResourceModeService.cs`
- 新建：`tests/DesktopBeautifier.Tests/DebouncedActionTests.cs`

- [ ] **步骤 1：写失败测试**

创建 `tests/DesktopBeautifier.Tests/DebouncedActionTests.cs`：

```csharp
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DebouncedActionTests
{
    [Fact]
    public async Task TriggerAsync_MergesRapidCalls()
    {
        var count = 0;
        var debounced = new DebouncedAction(TimeSpan.FromMilliseconds(40), () =>
        {
            Interlocked.Increment(ref count);
            return Task.CompletedTask;
        });

        debounced.Trigger();
        debounced.Trigger();
        debounced.Trigger();
        await Task.Delay(150);

        Assert.Equal(1, count);
    }
}
```

运行：

```powershell
dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter DebouncedActionTests
```

预期：测试失败，提示 `DebouncedAction` 不存在。

- [ ] **步骤 2：实现防抖服务**

创建 `src/DesktopBeautifier.App/Services/DebouncedAction.cs`：

```csharp
namespace DesktopBeautifier.Services;

public sealed class DebouncedAction : IDisposable
{
    private readonly TimeSpan _delay;
    private readonly Func<Task> _action;
    private readonly object _gate = new();
    private CancellationTokenSource? _pending;

    public DebouncedAction(TimeSpan delay, Func<Task> action)
    {
        _delay = delay;
        _action = action;
    }

    public void Trigger()
    {
        CancellationTokenSource current;
        lock (_gate)
        {
            _pending?.Cancel();
            _pending?.Dispose();
            _pending = new CancellationTokenSource();
            current = _pending;
        }

        _ = RunAsync(current);
    }

    private async Task RunAsync(CancellationTokenSource source)
    {
        try
        {
            await Task.Delay(_delay, source.Token);
            await _action();
        }
        catch (OperationCanceledException)
        {
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _pending?.Cancel();
            _pending?.Dispose();
            _pending = null;
        }
    }
}
```

- [ ] **步骤 3：实现资源模式服务**

创建 `src/DesktopBeautifier.App/Services/ResourceModeService.cs`：

```csharp
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed class ResourceModeService
{
    public void ApplyLowResourceMode(ThemeConfig theme)
    {
        theme.LowResourceMode = true;
        theme.BlurEnabled = false;
        theme.Opacity = Math.Max(theme.Opacity, 0.82);
        theme.CornerRadius = Math.Min(theme.CornerRadius, 10);
    }
}
```

- [ ] **步骤 4：运行测试**

```powershell
dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter DebouncedActionTests
```

预期：测试通过。

- [ ] **步骤 5：提交**

```powershell
git add src/DesktopBeautifier.App/Services/DebouncedAction.cs src/DesktopBeautifier.App/Services/ResourceModeService.cs tests/DesktopBeautifier.Tests/DebouncedActionTests.cs
git commit -m "feat: add low resource throttling services"
```

## 任务 4：实现桌面扫描和文件监听入口

**文件：**

- 新建：`src/DesktopBeautifier.App/Services/DesktopScanner.cs`
- 新建：`tests/DesktopBeautifier.Tests/DesktopScannerTests.cs`

- [ ] **步骤 1：写失败测试**

创建 `tests/DesktopBeautifier.Tests/DesktopScannerTests.cs`：

```csharp
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopScannerTests
{
    [Fact]
    public void Scan_ReturnsFilesAndDirectoriesWithoutMovingThem()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "a.txt"), "hello");
        Directory.CreateDirectory(Path.Combine(directory, "folder"));
        var scanner = new DesktopScanner([directory]);

        var items = scanner.Scan().ToList();

        Assert.Contains(items, item => item.DisplayName == "a.txt" && item.Kind == "file");
        Assert.Contains(items, item => item.DisplayName == "folder" && item.Kind == "folder");
        Assert.True(File.Exists(Path.Combine(directory, "a.txt")));
    }
}
```

运行：

```powershell
dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter DesktopScannerTests
```

预期：测试失败，提示 `DesktopScanner` 不存在。

- [ ] **步骤 2：实现桌面扫描**

创建 `src/DesktopBeautifier.App/Services/DesktopScanner.cs`：

```csharp
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed class DesktopScanner
{
    private readonly IReadOnlyList<string> _directories;

    public DesktopScanner(IReadOnlyList<string> directories)
    {
        _directories = directories;
    }

    public static DesktopScanner CreateDefault()
    {
        var userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var publicDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        return new DesktopScanner([userDesktop, publicDesktop]);
    }

    public IEnumerable<FenceItemConfig> Scan()
    {
        foreach (var directory in _directories.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                yield return new FenceItemConfig
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Kind = Directory.Exists(path) ? "folder" : "file",
                    Path = path,
                    DisplayName = Path.GetFileName(path)
                };
            }
        }
    }
}
```

- [ ] **步骤 3：运行测试**

```powershell
dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter DesktopScannerTests
```

预期：测试通过。

- [ ] **步骤 4：提交**

```powershell
git add src/DesktopBeautifier.App/Services/DesktopScanner.cs tests/DesktopBeautifier.Tests/DesktopScannerTests.cs
git commit -m "feat: add desktop item scanner"
```

## 任务 5：实现分区 ViewModel 和打开文件服务

**文件：**

- 新建：`src/DesktopBeautifier.App/Services/FileLauncher.cs`
- 新建：`src/DesktopBeautifier.App/ViewModels/FenceViewModel.cs`
- 新建：`src/DesktopBeautifier.App/ViewModels/MainViewModel.cs`
- 新建：`tests/DesktopBeautifier.Tests/FenceViewModelTests.cs`

- [ ] **步骤 1：写失败测试**

创建 `tests/DesktopBeautifier.Tests/FenceViewModelTests.cs`：

```csharp
using DesktopBeautifier.Models;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Tests;

public sealed class FenceViewModelTests
{
    [Fact]
    public void ToggleCollapsed_UpdatesBackingConfig()
    {
        var config = new FenceConfig { Collapsed = false };
        var vm = new FenceViewModel(config);

        vm.ToggleCollapsed();

        Assert.True(config.Collapsed);
        Assert.True(vm.Collapsed);
    }

    [Fact]
    public void AddItem_DoesNotDuplicateSamePath()
    {
        var config = new FenceConfig();
        var vm = new FenceViewModel(config);
        var path = Path.Combine(Path.GetTempPath(), "same.txt");

        vm.AddItem(path);
        vm.AddItem(path);

        Assert.Single(config.Items);
    }
}
```

运行：

```powershell
dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter FenceViewModelTests
```

预期：测试失败，提示 `FenceViewModel` 不存在。

- [ ] **步骤 2：实现文件打开服务**

创建 `src/DesktopBeautifier.App/Services/FileLauncher.cs`：

```csharp
using System.Diagnostics;

namespace DesktopBeautifier.Services;

public sealed class FileLauncher
{
    public void Open(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        });
    }
}
```

- [ ] **步骤 3：实现 ViewModel**

创建 `src/DesktopBeautifier.App/ViewModels/FenceViewModel.cs`：

```csharp
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.ViewModels;

public sealed class FenceViewModel : INotifyPropertyChanged
{
    private readonly FenceConfig _config;

    public FenceViewModel(FenceConfig config)
    {
        _config = config;
        Items = new ObservableCollection<FenceItemConfig>(_config.Items);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Title
    {
        get => _config.Title;
        set
        {
            if (_config.Title == value) return;
            _config.Title = value;
            OnPropertyChanged();
        }
    }

    public double X
    {
        get => _config.X;
        set
        {
            if (Math.Abs(_config.X - value) < 0.1) return;
            _config.X = value;
            OnPropertyChanged();
        }
    }

    public double Y
    {
        get => _config.Y;
        set
        {
            if (Math.Abs(_config.Y - value) < 0.1) return;
            _config.Y = value;
            OnPropertyChanged();
        }
    }

    public double Width
    {
        get => _config.Width;
        set
        {
            if (Math.Abs(_config.Width - value) < 0.1) return;
            _config.Width = Math.Max(220, value);
            OnPropertyChanged();
        }
    }

    public double Height
    {
        get => _config.Height;
        set
        {
            if (Math.Abs(_config.Height - value) < 0.1) return;
            _config.Height = Math.Max(120, value);
            OnPropertyChanged();
        }
    }

    public bool Collapsed
    {
        get => _config.Collapsed;
        private set
        {
            if (_config.Collapsed == value) return;
            _config.Collapsed = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<FenceItemConfig> Items { get; }

    public void ToggleCollapsed()
    {
        Collapsed = !Collapsed;
    }

    public void AddItem(string path)
    {
        if (Items.Any(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var item = new FenceItemConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Kind = Directory.Exists(path) ? "folder" : "file",
            Path = path,
            DisplayName = Path.GetFileName(path)
        };

        _config.Items.Add(item);
        Items.Add(item);
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
```

创建 `src/DesktopBeautifier.App/ViewModels/MainViewModel.cs`：

```csharp
using System.Collections.ObjectModel;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.ViewModels;

public sealed class MainViewModel
{
    private readonly AppConfig _config;

    public MainViewModel(AppConfig config)
    {
        _config = config;
        Fences = new ObservableCollection<FenceViewModel>(config.Fences.Select(fence => new FenceViewModel(fence)));
    }

    public ObservableCollection<FenceViewModel> Fences { get; }

    public void AddFence()
    {
        var config = new FenceConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = "新分区",
            X = 120 + Fences.Count * 24,
            Y = 120 + Fences.Count * 24
        };

        _config.Fences.Add(config);
        Fences.Add(new FenceViewModel(config));
    }
}
```

- [ ] **步骤 4：运行测试**

```powershell
dotnet test tests/DesktopBeautifier.Tests/DesktopBeautifier.Tests.csproj --filter FenceViewModelTests
```

预期：测试通过。

- [ ] **步骤 5：提交**

```powershell
git add src/DesktopBeautifier.App/Services/FileLauncher.cs src/DesktopBeautifier.App/ViewModels tests/DesktopBeautifier.Tests/FenceViewModelTests.cs
git commit -m "feat: add fence view models"
```

## 任务 6：实现 WPF 桌面分区界面

**文件：**

- 修改：`src/DesktopBeautifier.App/App.xaml`
- 修改：`src/DesktopBeautifier.App/App.xaml.cs`
- 修改：`src/DesktopBeautifier.App/MainWindow.xaml`
- 修改：`src/DesktopBeautifier.App/MainWindow.xaml.cs`
- 新建：`src/DesktopBeautifier.App/Views/FenceControl.xaml`
- 新建：`src/DesktopBeautifier.App/Views/FenceControl.xaml.cs`

- [ ] **步骤 1：配置应用启动**

修改 `src/DesktopBeautifier.App/App.xaml`：

```xml
<Application x:Class="DesktopBeautifier.App"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             ShutdownMode="OnMainWindowClose">
    <Application.Resources />
</Application>
```

修改 `src/DesktopBeautifier.App/App.xaml.cs`：

```csharp
using System.Windows;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var store = ConfigStore.CreateDefault();
        var config = await store.LoadAsync();
        var viewModel = new MainViewModel(config);
        var window = new MainWindow(viewModel, store, config);
        MainWindow = window;
        window.Show();
    }
}
```

- [ ] **步骤 2：实现主窗口 XAML**

修改 `src/DesktopBeautifier.App/MainWindow.xaml`：

```xml
<Window x:Class="DesktopBeautifier.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:views="clr-namespace:DesktopBeautifier.Views"
        Title="Desktop Beautifier"
        WindowStyle="None"
        AllowsTransparency="True"
        Background="Transparent"
        ShowInTaskbar="False"
        Topmost="False"
        ResizeMode="NoResize"
        Width="{Binding Source={x:Static SystemParameters.PrimaryScreenWidth}}"
        Height="{Binding Source={x:Static SystemParameters.PrimaryScreenHeight}}"
        Left="0"
        Top="0">
    <Canvas Background="Transparent">
        <ItemsControl ItemsSource="{Binding Fences}">
            <ItemsControl.ItemsPanel>
                <ItemsPanelTemplate>
                    <Canvas />
                </ItemsPanelTemplate>
            </ItemsControl.ItemsPanel>
            <ItemsControl.ItemContainerStyle>
                <Style TargetType="ContentPresenter">
                    <Setter Property="Canvas.Left" Value="{Binding X}" />
                    <Setter Property="Canvas.Top" Value="{Binding Y}" />
                </Style>
            </ItemsControl.ItemContainerStyle>
            <ItemsControl.ItemTemplate>
                <DataTemplate>
                    <views:FenceControl />
                </DataTemplate>
            </ItemsControl.ItemTemplate>
        </ItemsControl>
    </Canvas>
</Window>
```

- [ ] **步骤 3：实现主窗口代码**

修改 `src/DesktopBeautifier.App/MainWindow.xaml.cs`：

```csharp
using System.Windows;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier;

public partial class MainWindow : Window
{
    private readonly ConfigStore _store;
    private readonly AppConfig _config;
    private readonly DebouncedAction _saveDebounced;

    public MainWindow(MainViewModel viewModel, ConfigStore store, AppConfig config)
    {
        InitializeComponent();
        DataContext = viewModel;
        _store = store;
        _config = config;
        _saveDebounced = new DebouncedAction(TimeSpan.FromMilliseconds(500), () => _store.SaveAsync(_config));
    }

    public void RequestSave()
    {
        _saveDebounced.Trigger();
    }

    protected override void OnClosed(EventArgs e)
    {
        _saveDebounced.Dispose();
        base.OnClosed(e);
    }
}
```

- [ ] **步骤 4：实现分区控件 XAML**

创建 `src/DesktopBeautifier.App/Views/FenceControl.xaml`：

```xml
<UserControl x:Class="DesktopBeautifier.Views.FenceControl"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             AllowDrop="True"
             Drop="OnDrop">
    <Border Width="{Binding Width}"
            MinWidth="220"
            Height="{Binding Height}"
            MinHeight="120"
            CornerRadius="10"
            BorderBrush="#44FFFFFF"
            BorderThickness="1"
            Background="#B820252A">
        <DockPanel>
            <Border DockPanel.Dock="Top"
                    Height="34"
                    Background="#33101010"
                    MouseLeftButtonDown="OnTitleMouseLeftButtonDown">
                <Grid>
                    <TextBlock Text="{Binding Title}"
                               Margin="12,0,48,0"
                               VerticalAlignment="Center"
                               Foreground="#F2FFFFFF"
                               FontWeight="SemiBold" />
                    <Button Content="—"
                            Width="28"
                            Height="24"
                            HorizontalAlignment="Right"
                            Margin="0,5,8,5"
                            Click="OnToggleCollapsed" />
                </Grid>
            </Border>

            <ScrollViewer Visibility="{Binding Collapsed, Converter={x:Static BooleanToVisibilityConverter.Instance}, ConverterParameter=Invert}"
                          VerticalScrollBarVisibility="Auto"
                          HorizontalScrollBarVisibility="Disabled">
                <ItemsControl ItemsSource="{Binding Items}">
                    <ItemsControl.ItemsPanel>
                        <ItemsPanelTemplate>
                            <WrapPanel />
                        </ItemsPanelTemplate>
                    </ItemsControl.ItemsPanel>
                    <ItemsControl.ItemTemplate>
                        <DataTemplate>
                            <Border Width="78"
                                    Margin="8"
                                    Padding="6"
                                    CornerRadius="8"
                                    Background="#22000000"
                                    MouseLeftButtonUp="OnItemMouseLeftButtonUp">
                                <StackPanel>
                                    <Border Width="34"
                                            Height="34"
                                            CornerRadius="7"
                                            Background="#DDE9F1F4"
                                            HorizontalAlignment="Center" />
                                    <TextBlock Text="{Binding DisplayName}"
                                               Foreground="White"
                                               FontSize="11"
                                               TextAlignment="Center"
                                               TextTrimming="CharacterEllipsis"
                                               Margin="0,6,0,0" />
                                </StackPanel>
                            </Border>
                        </DataTemplate>
                    </ItemsControl.ItemTemplate>
                </ItemsControl>
            </ScrollViewer>
        </DockPanel>
    </Border>
</UserControl>
```

如果静态 `BooleanToVisibilityConverter.Instance` 不存在，改为在代码中控制折叠显示；第一版实现时优先选择能编译的最小方案。

- [ ] **步骤 5：实现分区控件代码**

创建 `src/DesktopBeautifier.App/Views/FenceControl.xaml.cs`：

```csharp
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Views;

public partial class FenceControl : UserControl
{
    private readonly FileLauncher _launcher = new();

    public FenceControl()
    {
        InitializeComponent();
    }

    private void OnTitleMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not FenceViewModel fence || Window.GetWindow(this) is not MainWindow window)
        {
            return;
        }

        var start = e.GetPosition(window);
        var originalX = fence.X;
        var originalY = fence.Y;

        MouseMoveEventHandler? move = null;
        MouseButtonEventHandler? up = null;

        move = (_, args) =>
        {
            var current = args.GetPosition(window);
            fence.X = originalX + current.X - start.X;
            fence.Y = originalY + current.Y - start.Y;
        };

        up = (_, _) =>
        {
            window.MouseMove -= move;
            window.MouseLeftButtonUp -= up;
            window.RequestSave();
        };

        window.MouseMove += move;
        window.MouseLeftButtonUp += up;
        e.Handled = true;
    }

    private void OnToggleCollapsed(object sender, RoutedEventArgs e)
    {
        if (DataContext is FenceViewModel fence)
        {
            fence.ToggleCollapsed();
            (Window.GetWindow(this) as MainWindow)?.RequestSave();
        }
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (DataContext is not FenceViewModel fence)
        {
            return;
        }

        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
        {
            return;
        }

        foreach (var path in paths)
        {
            fence.AddItem(path);
        }

        (Window.GetWindow(this) as MainWindow)?.RequestSave();
    }

    private void OnItemMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is FenceItemConfig item)
        {
            _launcher.Open(item.Path);
        }
    }
}
```

- [ ] **步骤 6：运行构建**

```powershell
dotnet build DesktopBeautifier.sln
```

预期：构建通过。如果 `BooleanToVisibilityConverter.Instance` 编译失败，新增本地转换器或改用控件代码设置可见性后再构建。

- [ ] **步骤 7：提交**

```powershell
git add src/DesktopBeautifier.App/App.xaml src/DesktopBeautifier.App/App.xaml.cs src/DesktopBeautifier.App/MainWindow.xaml src/DesktopBeautifier.App/MainWindow.xaml.cs src/DesktopBeautifier.App/Views
git commit -m "feat: add desktop fence window"
```

## 任务 7：补齐可编译折叠转换器和设置入口

**文件：**

- 新建：`src/DesktopBeautifier.App/Converters/InverseBooleanToVisibilityConverter.cs`
- 修改：`src/DesktopBeautifier.App/App.xaml`
- 修改：`src/DesktopBeautifier.App/Views/FenceControl.xaml`

- [ ] **步骤 1：创建转换器**

创建 `src/DesktopBeautifier.App/Converters/InverseBooleanToVisibilityConverter.cs`：

```csharp
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DesktopBeautifier.Converters;

public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is Visibility.Collapsed;
    }
}
```

- [ ] **步骤 2：注册转换器资源**

修改 `src/DesktopBeautifier.App/App.xaml`：

```xml
<Application x:Class="DesktopBeautifier.App"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             xmlns:converters="clr-namespace:DesktopBeautifier.Converters"
             ShutdownMode="OnMainWindowClose">
    <Application.Resources>
        <converters:InverseBooleanToVisibilityConverter x:Key="InverseBooleanToVisibilityConverter" />
    </Application.Resources>
</Application>
```

- [ ] **步骤 3：使用转换器**

修改 `src/DesktopBeautifier.App/Views/FenceControl.xaml` 中的 `ScrollViewer`：

```xml
<ScrollViewer Visibility="{Binding Collapsed, Converter={StaticResource InverseBooleanToVisibilityConverter}}"
              VerticalScrollBarVisibility="Auto"
              HorizontalScrollBarVisibility="Disabled">
```

- [ ] **步骤 4：运行构建和测试**

```powershell
dotnet build DesktopBeautifier.sln
dotnet test DesktopBeautifier.sln
```

预期：构建和测试通过。

- [ ] **步骤 5：提交**

```powershell
git add src/DesktopBeautifier.App/Converters src/DesktopBeautifier.App/App.xaml src/DesktopBeautifier.App/Views/FenceControl.xaml
git commit -m "fix: support fence collapsed visibility"
```

## 任务 8：最终验证和低占用检查

**文件：**

- 修改：`docs/superpowers/plans/2026-06-16-desktop-fences-mvp.md`

- [ ] **步骤 1：运行完整验证**

```powershell
dotnet build DesktopBeautifier.sln
dotnet test DesktopBeautifier.sln
```

预期：全部通过。

- [ ] **步骤 2：运行应用手工检查**

```powershell
dotnet run --project src/DesktopBeautifier.App/DesktopBeautifier.App.csproj
```

检查：

- 桌面出现默认分区。
- 拖动标题栏可以移动分区。
- 点击折叠按钮可以折叠和展开内容。
- 拖入文件后分区内出现项目。
- 双击项目可以用系统默认程序打开。
- 关闭并重启应用后布局恢复。

- [ ] **步骤 3：资源占用观察**

在任务管理器中观察应用：

- 空闲时 CPU 不应持续占用。
- 内存应保持在设计目标附近；MVP 阶段如果高于 150 MB，需要记录原因。
- 没有用户操作时，界面不应出现持续动画或明显重绘。

- [ ] **步骤 4：提交最终修订**

```powershell
git status --short
git add docs/superpowers/plans/2026-06-16-desktop-fences-mvp.md
git commit -m "docs: add desktop fences mvp plan"
```

## 自查

规格覆盖：

- 第一版分区、拖放、打开项目、布局保存：任务 2、5、6 覆盖。
- 低占用、防抖、无持续轮询：任务 3、4、8 覆盖。
- 不接管 Explorer 真实桌面图标：桌面扫描只读取文件路径，任务 4 覆盖。
- 长期功能隔离：计划不实现任务栏透明和小组件，只保留模型扩展空间。

占位检查：

- 文档没有使用未定占位标记或空泛的“后续补充”步骤。
- 每个代码步骤都给出具体文件和具体代码。

类型一致性：

- `AppConfig`、`FenceConfig`、`FenceItemConfig`、`ThemeConfig` 在测试、服务和 ViewModel 中命名一致。
- `ConfigStore.LoadAsync`、`SaveAsync` 在测试和应用启动中签名一致。
- `FenceViewModel.AddItem`、`ToggleCollapsed` 在测试和 WPF 控件中签名一致。
