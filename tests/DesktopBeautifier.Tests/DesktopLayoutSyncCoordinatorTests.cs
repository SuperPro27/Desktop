using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Tests;

public sealed class DesktopLayoutSyncCoordinatorTests
{
    [Fact]
    public void EnteringVirtualDesktop_FirstImportReplacesLoosePositionOnly()
    {
        var loosePath = @"C:\Users\name\Desktop\Loose.lnk";
        var fencedPath = @"C:\Users\name\Desktop\Fenced.lnk";
        var config = AppConfig.CreateDefault();
        config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons = false;
        config.Fences[0].Items.Add(new FenceItemConfig
        {
            Path = fencedPath,
            ShellIdentity = ShellItemIdentity.FromFileSystemPath(fencedPath)
        });
        config.DesktopItemLayouts.Add(new DesktopItemLayoutConfig
        {
            Path = loosePath,
            ShellIdentity = ShellItemIdentity.FromFileSystemPath(loosePath),
            X = 500,
            Y = 600
        });
        var item = new FenceItemConfig
        {
            Path = loosePath,
            ShellIdentity = ShellItemIdentity.FromFileSystemPath(loosePath),
            DisplayName = "Loose"
        };
        var snapshot = CreateSnapshot(loosePath, 120, 240);
        var native = new FakeNativeDesktopLayoutService(snapshot);
        var coordinator = new DesktopLayoutSyncCoordinator(config, native);
        var viewModel = new MainViewModel(config, [item]);
        var layout = CreateLayout();

        var result = coordinator.SynchronizeEnteringVirtualDesktop(
            viewModel,
            layout,
            initialImportBackupAvailable: true);

        Assert.True(result.Succeeded);
        Assert.Equal(1, result.AffectedItems);
        Assert.Equal(120, config.DesktopItemLayouts[0].X);
        Assert.Equal(240, config.DesktopItemLayouts[0].Y);
        Assert.Single(config.Fences[0].Items);
        Assert.True(config.NativeDesktopLayout.InitialImportCompleted);
        Assert.Equal(
            config.NativeDesktopLayout.VirtualLayoutRevision,
            config.NativeDesktopLayout.LastExportedVirtualLayoutRevision);
    }

    [Fact]
    public void EnteringVirtualDesktop_WhenVirtualChangesArePending_ExportsWithoutImporting()
    {
        var path = @"C:\Users\name\Desktop\App.lnk";
        var config = AppConfig.CreateDefault();
        config.NativeDesktopLayout.InitialImportCompleted = true;
        config.NativeDesktopLayout.VirtualLayoutRevision = 4;
        config.NativeDesktopLayout.LastExportedVirtualLayoutRevision = 3;
        config.DesktopItemLayouts.Add(new DesktopItemLayoutConfig
        {
            Path = path,
            ShellIdentity = ShellItemIdentity.FromFileSystemPath(path),
            MonitorId = "primary",
            X = 400,
            Y = 300,
            PositionResolved = true
        });
        var viewModel = new MainViewModel(
            config,
            [
                new FenceItemConfig
                {
                    Path = path,
                    ShellIdentity = ShellItemIdentity.FromFileSystemPath(path)
                }
            ]);
        var native = new FakeNativeDesktopLayoutService(CreateSnapshot(path, 20, 30));
        var coordinator = new DesktopLayoutSyncCoordinator(config, native);

        var result = coordinator.SynchronizeEnteringVirtualDesktop(
            viewModel,
            CreateLayout(),
            initialImportBackupAvailable: true);

        Assert.True(result.Succeeded);
        Assert.Equal(400, config.DesktopItemLayouts[0].X);
        Assert.Equal(300, config.DesktopItemLayouts[0].Y);
        Assert.Single(native.LastAppliedPositions);
        Assert.Equal(4, config.NativeDesktopLayout.LastExportedVirtualLayoutRevision);
    }

    [Fact]
    public void EnteringVirtualDesktop_WhenAutoArrangeChangesImportedPositions_LeavesExportPending()
    {
        var path = @"C:\Users\name\Desktop\App.lnk";
        var config = AppConfig.CreateDefault();
        var item = new FenceItemConfig
        {
            Path = path,
            ShellIdentity = ShellItemIdentity.FromFileSystemPath(path)
        };
        var viewModel = new MainViewModel(config, [item]);
        var coordinator = new DesktopLayoutSyncCoordinator(
            config,
            new FakeNativeDesktopLayoutService(CreateSnapshot(path, 500, 400)));

        var result = coordinator.SynchronizeEnteringVirtualDesktop(
            viewModel,
            CreateLayout(),
            initialImportBackupAvailable: true);

        Assert.True(result.Succeeded);
        Assert.Equal(28, viewModel.DesktopItems[0].X);
        Assert.Equal(28, viewModel.DesktopItems[0].Y);
        Assert.True(
            config.NativeDesktopLayout.VirtualLayoutRevision >
            config.NativeDesktopLayout.LastExportedVirtualLayoutRevision);
    }

    [Fact]
    public void ExportFailure_DoesNotAdvanceExportedRevision()
    {
        var path = @"C:\Users\name\Desktop\App.lnk";
        var config = AppConfig.CreateDefault();
        config.NativeDesktopLayout.InitialImportCompleted = true;
        config.NativeDesktopLayout.VirtualLayoutRevision = 7;
        config.NativeDesktopLayout.LastExportedVirtualLayoutRevision = 5;
        config.DesktopItemLayouts.Add(new DesktopItemLayoutConfig
        {
            Path = path,
            ShellIdentity = ShellItemIdentity.FromFileSystemPath(path),
            MonitorId = "primary",
            X = 10,
            Y = 20
        });
        var viewModel = new MainViewModel(
            config,
            [
                new FenceItemConfig
                {
                    Path = path,
                    ShellIdentity = ShellItemIdentity.FromFileSystemPath(path)
                }
            ]);
        var native = new FakeNativeDesktopLayoutService(
            CreateSnapshot(path, 10, 20),
            applySucceeds: false);
        var coordinator = new DesktopLayoutSyncCoordinator(config, native);

        var result = coordinator.ExportVirtualDesktop(viewModel, CreateLayout());

        Assert.False(result.Succeeded);
        Assert.Equal(5, config.NativeDesktopLayout.LastExportedVirtualLayoutRevision);
    }

    [Fact]
    public void Export_ClampsOutOfBoundsPositionsAndSeparatesCollisions()
    {
        var firstPath = @"C:\Users\name\Desktop\First.lnk";
        var secondPath = @"C:\Users\name\Desktop\Second.lnk";
        var config = AppConfig.CreateDefault();
        config.NativeDesktopLayout.InitialImportCompleted = true;
        config.DesktopItemLayouts.AddRange(
        [
            new DesktopItemLayoutConfig
            {
                Path = firstPath,
                ShellIdentity = ShellItemIdentity.FromFileSystemPath(firstPath),
                MonitorId = "primary",
                X = -100,
                Y = 2000
            },
            new DesktopItemLayoutConfig
            {
                Path = secondPath,
                ShellIdentity = ShellItemIdentity.FromFileSystemPath(secondPath),
                MonitorId = "primary",
                X = -100,
                Y = 2000
            }
        ]);
        var viewModel = new MainViewModel(
            config,
            [
                new FenceItemConfig
                {
                    Path = firstPath,
                    ShellIdentity = ShellItemIdentity.FromFileSystemPath(firstPath)
                },
                new FenceItemConfig
                {
                    Path = secondPath,
                    ShellIdentity = ShellItemIdentity.FromFileSystemPath(secondPath)
                }
            ]);
        var native = new FakeNativeDesktopLayoutService(
            CreateSnapshot(firstPath, 10, 20));
        var coordinator = new DesktopLayoutSyncCoordinator(config, native);

        var result = coordinator.ExportVirtualDesktop(viewModel, CreateLayout());

        Assert.True(result.Succeeded);
        Assert.Equal(2, native.LastAppliedPositions.Count);
        Assert.All(
            native.LastAppliedPositions,
            position =>
            {
                Assert.InRange(position.ScreenX, 0, 1920 - 94);
                Assert.InRange(position.ScreenY, 0, 1040 - 112);
            });
        Assert.NotEqual(
            (native.LastAppliedPositions[0].ScreenX, native.LastAppliedPositions[0].ScreenY),
            (native.LastAppliedPositions[1].ScreenX, native.LastAppliedPositions[1].ScreenY));
    }

    private static DesktopLayout CreateLayout()
    {
        return MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1040, 1)
        ]);
    }

    private static NativeDesktopLayoutSnapshot CreateSnapshot(
        string path,
        double x,
        double y)
    {
        var identity = ShellItemIdentity.FromFileSystemPath(path);
        return new NativeDesktopLayoutSnapshot(
            48,
            94,
            112,
            1,
            false,
            [new NativeDesktopItemPlacement(identity, x, y)],
            true,
            "captured");
    }

    private sealed class FakeNativeDesktopLayoutService : INativeDesktopLayoutService
    {
        private readonly NativeDesktopLayoutSnapshot _snapshot;
        private readonly bool _applySucceeds;

        public FakeNativeDesktopLayoutService(
            NativeDesktopLayoutSnapshot snapshot,
            bool applySucceeds = true)
        {
            _snapshot = snapshot;
            _applySucceeds = applySucceeds;
        }

        public IReadOnlyList<NativeDesktopWritePosition> LastAppliedPositions { get; private set; } = [];

        public bool TryGetAvailability(out string status)
        {
            status = "available";
            return true;
        }

        public bool TryCaptureLayout(out NativeDesktopLayoutSnapshot? snapshot)
        {
            snapshot = _snapshot;
            return true;
        }

        public NativeDesktopApplyResult TryApplyPositions(
            IReadOnlyList<NativeDesktopWritePosition> positions)
        {
            LastAppliedPositions = positions;
            return new NativeDesktopApplyResult(
                _applySucceeds,
                positions.Count,
                _applySucceeds ? positions.Count : 0,
                _applySucceeds ? "applied" : "failed");
        }
    }
}
