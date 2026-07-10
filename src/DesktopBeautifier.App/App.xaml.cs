using System.IO;
using System.Windows;
using System.Windows.Threading;
using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;
using DesktopBeautifier.Views;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace DesktopBeautifier.App;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceName = @"Local\DesktopBeautifier.App";
    private Forms.NotifyIcon? _trayIcon;
    private SettingsWindow? _settingsWindow;
    private SingleInstanceGuard? _singleInstanceGuard;
    private Drawing.Icon? _appIcon;
    private readonly DesktopIconVisibilityService _desktopIconVisibility = new();
    private readonly DesktopIconSessionGuard _desktopIconSessionGuard = DesktopIconSessionGuard.CreateDefault();
    private readonly StartupLaunchService _startupLaunch = StartupLaunchService.CreateDefault();
    private readonly DesktopIconRecoveryController _desktopIconRecovery;
    private readonly DispatcherTimer _desktopIconRecoveryTimer;
    private readonly DesktopIconCrashRecoveryLauncher _desktopIconCrashRecoveryLauncher = new();
    private SystemEffectsController? _systemEffectsController;
    private TaskbarWindowChangeMonitor? _taskbarWindowChangeMonitor;
    private TaskbarDynamicStateChangeMonitor? _taskbarDynamicStateChangeMonitor;
    private bool _desktopIconCrashRecoveryStarted;

    public App()
    {
        _desktopIconRecovery = new DesktopIconRecoveryController(ApplyHiddenNativeDesktopIcons);
        _desktopIconRecoveryTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _desktopIconRecoveryTimer.Tick += (_, _) => _desktopIconRecovery.Tick();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (DesktopIconCrashRecoveryCommand.TryParse(e.Args, out var recoveryCommand))
        {
            new DesktopIconCrashRecoveryRunner(_desktopIconVisibility).Run(recoveryCommand);
            Shutdown();
            return;
        }

        WriteStartupTrace("OnStartup begin");
        _singleInstanceGuard = SingleInstanceGuard.TryAcquire(SingleInstanceName);
        WriteStartupTrace($"SingleInstance ownership={_singleInstanceGuard.HasOwnership}");
        if (!_singleInstanceGuard.HasOwnership)
        {
            Shutdown();
            return;
        }

        WriteStartupTrace("Register recovery handlers");
        RegisterDesktopIconRecoveryHandlers();
        WriteStartupTrace("Recover desktop icons if needed");
        _desktopIconSessionGuard.RecoverIfNeeded(() => _desktopIconVisibility.TrySetVisible(true));

        WriteStartupTrace("Load config");
        var store = ConfigStore.CreateDefault();
        var config = await store.LoadAsync();
        FenceMenuTrace.Configure(config.EnableDiagnostics);
        WriteStartupTrace("Config loaded");
        var startupEnabled = _startupLaunch.IsEnabled();
        if (config.StartWithWindows != startupEnabled)
        {
            config.StartWithWindows = startupEnabled;
            await store.SaveAsync(config);
        }

        WriteStartupTrace("Scan desktop");
        var desktopScanner = DesktopScanner.CreateDefault();
        var initialScan = await desktopScanner.ScanAsync();
        var desktopItems = DesktopSyncService.CreateVirtualDesktopItems(config, initialScan.Items).ToList();
        WriteStartupTrace($"Desktop scan completed count={desktopItems.Count}");

        WriteStartupTrace("Create MainWindow");
        var viewModel = new MainViewModel(config, desktopItems);
        var window = new MainWindow(viewModel, store, config, desktopScanner);
        MainWindow = window;
        if (config.HideNativeDesktopIcons)
        {
            WriteStartupTrace("Hide native desktop icons");
            HideNativeDesktopIcons();
        }

        WriteStartupTrace("Setup tray icon");
        SetupTrayIcon(window, viewModel, config, desktopScanner);
        WriteStartupTrace("Start system effects");
        _systemEffectsController = new SystemEffectsController(config);
        _systemEffectsController.Start();
        _taskbarWindowChangeMonitor = new TaskbarWindowChangeMonitor(() =>
        {
            Dispatcher.BeginInvoke(() => _systemEffectsController?.ReapplyCurrentState(), DispatcherPriority.Background);
        });
        _taskbarWindowChangeMonitor.Start();
        _taskbarDynamicStateChangeMonitor = new TaskbarDynamicStateChangeMonitor(() =>
        {
            Dispatcher.BeginInvoke(() => _systemEffectsController?.ReapplyCurrentState(), DispatcherPriority.Background);
        });
        _taskbarDynamicStateChangeMonitor.Start();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        WriteStartupTrace("Show MainWindow");
        window.Show();
        window.StartShellContextMenuWarmup(desktopItems);
        window.StartFenceMenuWarmup();
        window.StartSteamArtworkWarmup();
        WriteStartupTrace("MainWindow shown");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_singleInstanceGuard?.HasOwnership == true)
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            _taskbarDynamicStateChangeMonitor?.Dispose();
            _taskbarWindowChangeMonitor?.Dispose();
            _systemEffectsController?.Dispose();
            RestoreNativeDesktopIcons();
            UnregisterDesktopIconRecoveryHandlers();
        }

        _trayIcon?.Dispose();
        _appIcon?.Dispose();
        _singleInstanceGuard?.Dispose();
        base.OnExit(e);
    }

    private void SetupTrayIcon(MainWindow window, MainViewModel viewModel, AppConfig config, DesktopScanner desktopScanner)
    {
        var menu = new Forms.ContextMenuStrip();
        var version = typeof(App).Assembly.GetName().Version?.ToString() ?? "1.1.2.8";
        menu.Items.Add(new Forms.ToolStripMenuItem($"版本：{version}") { Enabled = false });
        menu.Items.Add(new Forms.ToolStripSeparator());
        void OpenSettings(SettingsWindowSection section)
        {
            Dispatcher.Invoke(() =>
            {
                if (_settingsWindow is { IsVisible: true })
                {
                    _settingsWindow.ShowSection(section);
                    _settingsWindow.Activate();
                    window.ScheduleDesktopLayerZOrderRestore();
                    return;
                }

                _settingsWindow = new SettingsWindow(config, () =>
                {
                    window.ApplyTheme();
                    _systemEffectsController?.ApplyCurrentState(force: true);
                    window.RequestSave();
                }, section);
                _settingsWindow.Closed += (_, _) =>
                {
                    _settingsWindow = null;
                    window.ScheduleDesktopLayerZOrderRestore();
                };
                window.ShowWindowOnPrimary(_settingsWindow);
            });
        }

        menu.Items.Add("视觉设置", null, (_, _) => OpenSettings(SettingsWindowSection.Visual));
        menu.Items.Add("任务栏设置", null, (_, _) => OpenSettings(SettingsWindowSection.Taskbar));
        menu.Items.Add("新建分区", null, (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                viewModel.AddFence();
                window.RequestSave();
            });
        });
        menu.Items.Add("恢复虚拟桌面默认", null, (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                var result = window.ShowPrimaryMessageBox(
                    "这会清空当前分区和虚拟桌面图标布局，并从真实桌面重新扫描图标。桌面文件不会被删除。是否继续？",
                    "恢复虚拟桌面默认",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No);
                if (result != MessageBoxResult.Yes)
                {
                    return;
                }

                viewModel.ResetVirtualDesktopLayout(desktopScanner.Scan());
                window.RequestSave();
            });
        });
        menu.Items.Add("退出", null, (_, _) => Dispatcher.Invoke(Shutdown));

        var hideDesktopIconsItem = new Forms.ToolStripMenuItem("隐藏桌面图标")
        {
            CheckOnClick = true,
            Checked = config.HideNativeDesktopIcons
        };
        hideDesktopIconsItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                config.HideNativeDesktopIcons = hideDesktopIconsItem.Checked;
                if (config.HideNativeDesktopIcons)
                {
                    HideNativeDesktopIcons();
                }
                else
                {
                    RestoreNativeDesktopIcons();
                }

                window.RequestSave();
            });
        };
        menu.Items.Insert(Math.Max(0, menu.Items.Count - 1), hideDesktopIconsItem);

        var startWithWindowsItem = new Forms.ToolStripMenuItem("开机启动")
        {
            CheckOnClick = true,
            Checked = config.StartWithWindows
        };
        startWithWindowsItem.Click += (_, _) =>
        {
            Dispatcher.Invoke(() =>
            {
                try
                {
                    _startupLaunch.SetEnabled(startWithWindowsItem.Checked);
                    config.StartWithWindows = startWithWindowsItem.Checked;
                    window.RequestSave();
                }
                catch
                {
                    startWithWindowsItem.Checked = config.StartWithWindows;
                }
            });
        };
        menu.Items.Insert(Math.Max(0, menu.Items.Count - 1), startWithWindowsItem);

        _trayIcon = new Forms.NotifyIcon
        {
            Text = "Desktop Beautifier",
            Icon = GetAppIcon(),
            ContextMenuStrip = menu,
            Visible = true
        };
    }

    public void ShowSettingsWindow(MainWindow window, AppConfig config, SettingsWindowSection section)
    {
        Dispatcher.Invoke(() =>
        {
            if (_settingsWindow is { IsVisible: true })
            {
                _settingsWindow.ShowSection(section);
                _settingsWindow.Activate();
                window.ScheduleDesktopLayerZOrderRestore();
                return;
            }

            _settingsWindow = new SettingsWindow(config, () =>
            {
                window.ApplyTheme();
                _systemEffectsController?.ApplyCurrentState(force: true);
                window.RequestSave();
            }, section);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                window.ScheduleDesktopLayerZOrderRestore();
            };
            window.ShowWindowOnPrimary(_settingsWindow);
        });
    }

    public void SetNativeDesktopIconsVisible(bool visible, MainWindow window, AppConfig config)
    {
        Dispatcher.Invoke(() =>
        {
            config.HideNativeDesktopIcons = !visible;
            if (config.HideNativeDesktopIcons)
            {
                HideNativeDesktopIcons();
            }
            else
            {
                RestoreNativeDesktopIcons();
            }

            window.RequestSave();
        });
    }

    public void SetStartWithWindows(bool enabled, MainWindow window, AppConfig config)
    {
        Dispatcher.Invoke(() =>
        {
            try
            {
                _startupLaunch.SetEnabled(enabled);
                config.StartWithWindows = enabled;
                window.RequestSave();
            }
            catch
            {
                config.StartWithWindows = _startupLaunch.IsEnabled();
            }
        });
    }

    private Drawing.Icon GetAppIcon()
    {
        _appIcon ??= LoadAppIcon() ?? Drawing.SystemIcons.Application;
        return _appIcon;
    }

    private static Drawing.Icon? LoadAppIcon()
    {
        var resource = GetResourceStream(new Uri("pack://application:,,,/Assets/AppIcon.ico", UriKind.Absolute));
        if (resource is null)
        {
            return null;
        }

        using var icon = new Drawing.Icon(resource.Stream);
        return (Drawing.Icon)icon.Clone();
    }

    private void RegisterDesktopIconRecoveryHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        SystemEvents.SessionEnding += OnSessionEnding;
    }

    private void UnregisterDesktopIconRecoveryHandlers()
    {
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        SystemEvents.SessionEnding -= OnSessionEnding;
    }

    private void HideNativeDesktopIcons()
    {
        _desktopIconRecovery.Enable();
        _desktopIconRecoveryTimer.Start();
        ApplyHiddenNativeDesktopIcons();
    }

    private void ApplyHiddenNativeDesktopIcons()
    {
        if (_desktopIconVisibility.TrySetVisible(false))
        {
            _desktopIconSessionGuard.MarkHidden();
            EnsureDesktopIconCrashRecoveryStarted();
        }
    }

    private void EnsureDesktopIconCrashRecoveryStarted()
    {
        if (_desktopIconCrashRecoveryStarted)
        {
            return;
        }

        _desktopIconCrashRecoveryStarted = _desktopIconCrashRecoveryLauncher.Start(
            Environment.ProcessId,
            _desktopIconSessionGuard.StatePath);
    }

    private void RestoreNativeDesktopIcons()
    {
        _desktopIconRecovery.Disable();
        _desktopIconRecoveryTimer.Stop();
        _desktopIconCrashRecoveryStarted = false;
        try
        {
            _desktopIconVisibility.TrySetVisible(true);
            _desktopIconSessionGuard.Clear();
        }
        catch
        {
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        RestoreNativeDesktopIcons();
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        RestoreNativeDesktopIcons();
    }

    private void OnProcessExit(object? sender, EventArgs e)
    {
        RestoreNativeDesktopIcons();
    }

    private void OnSessionEnding(object sender, SessionEndingEventArgs e)
    {
        _systemEffectsController?.RestoreDefault();
        RestoreNativeDesktopIcons();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        _systemEffectsController?.ReapplyCurrentState();
    }

    private static void WriteStartupTrace(string message)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "DesktopBeautifier");
            Directory.CreateDirectory(directory);
            File.AppendAllText(
                Path.Combine(directory, "startup-current.log"),
                $"{DateTime.Now:O} {message}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}
