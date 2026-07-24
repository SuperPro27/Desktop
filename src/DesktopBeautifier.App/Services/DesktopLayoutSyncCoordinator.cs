using DesktopBeautifier.Models;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Services;

public sealed record DesktopLayoutSyncResult(
    bool Changed,
    bool Succeeded,
    string Status,
    int AffectedItems);

public sealed class DesktopLayoutSyncCoordinator
{
    private readonly AppConfig _config;
    private readonly INativeDesktopLayoutService _nativeDesktop;

    public DesktopLayoutSyncCoordinator(
        AppConfig config,
        INativeDesktopLayoutService nativeDesktop)
    {
        _config = config;
        _nativeDesktop = nativeDesktop;
    }

    public DesktopLayoutSyncResult SynchronizeEnteringVirtualDesktop(
        MainViewModel viewModel,
        DesktopLayout desktopLayout,
        bool initialImportBackupAvailable)
    {
        var settings = _config.NativeDesktopLayout;
        if (!settings.Enabled)
        {
            return new DesktopLayoutSyncResult(false, true, "disabled", 0);
        }

        if (!_nativeDesktop.TryCaptureLayout(out var snapshot) || snapshot is null)
        {
            settings.LastSyncStatus = snapshot?.Status ?? "capture-failed";
            viewModel.RefreshNativeDesktopVisualMetrics(desktopLayout);
            return new DesktopLayoutSyncResult(false, false, settings.LastSyncStatus, 0);
        }

        viewModel.UpdateNativeDesktopMetrics(snapshot, desktopLayout);
        var pendingVirtualChanges =
            settings.VirtualLayoutRevision > settings.LastExportedVirtualLayoutRevision;
        if (pendingVirtualChanges && settings.InitialImportCompleted)
        {
            return ExportVirtualDesktop(viewModel, desktopLayout);
        }

        if (!settings.InitialImportCompleted && !initialImportBackupAvailable)
        {
            settings.LastSyncStatus = "initial-import-backup-failed";
            return new DesktopLayoutSyncResult(true, false, settings.LastSyncStatus, 0);
        }

        var imported = viewModel.ImportNativeDesktopLayout(
            snapshot,
            desktopLayout,
            onlyUnresolved: false);
        var arranged = settings.AutoArrangeLooseDesktopIcons &&
            viewModel.ArrangeLooseDesktopItems(markLayoutRevision: false);
        settings.InitialImportCompleted = true;
        if (imported > 0 || arranged)
        {
            settings.VirtualLayoutRevision++;
        }

        if (!arranged)
        {
            settings.LastExportedVirtualLayoutRevision = settings.VirtualLayoutRevision;
        }
        settings.LastSyncStatus = snapshot.IsComplete
            ? $"imported:{imported};auto-arranged:{arranged}"
            : $"imported-partial:{imported};auto-arranged:{arranged}";
        return new DesktopLayoutSyncResult(true, true, settings.LastSyncStatus, imported);
    }

    public DesktopLayoutSyncResult ImportUnresolvedItems(
        MainViewModel viewModel,
        DesktopLayout desktopLayout)
    {
        var settings = _config.NativeDesktopLayout;
        if (!settings.Enabled)
        {
            return new DesktopLayoutSyncResult(false, true, "disabled", 0);
        }

        if (!_nativeDesktop.TryCaptureLayout(out var snapshot) || snapshot is null)
        {
            settings.LastSyncStatus = snapshot?.Status ?? "capture-failed";
            return new DesktopLayoutSyncResult(false, false, settings.LastSyncStatus, 0);
        }

        viewModel.UpdateNativeDesktopMetrics(snapshot, desktopLayout);
        var imported = viewModel.ImportNativeDesktopLayout(
            snapshot,
            desktopLayout,
            onlyUnresolved: true);
        var arranged = settings.AutoArrangeLooseDesktopIcons &&
            viewModel.ArrangeLooseDesktopItems(markLayoutRevision: false);
        if (imported > 0 || arranged)
        {
            settings.VirtualLayoutRevision++;
            if (!arranged)
            {
                settings.LastExportedVirtualLayoutRevision = settings.VirtualLayoutRevision;
            }
        }

        settings.LastSyncStatus = $"imported-unresolved:{imported};auto-arranged:{arranged}";
        return new DesktopLayoutSyncResult(imported > 0, true, settings.LastSyncStatus, imported);
    }

    public DesktopLayoutSyncResult ExportVirtualDesktop(
        MainViewModel viewModel,
        DesktopLayout desktopLayout)
    {
        var settings = _config.NativeDesktopLayout;
        if (!settings.Enabled)
        {
            return new DesktopLayoutSyncResult(false, true, "disabled", 0);
        }

        var positions = viewModel.CreateNativeDesktopWritePositions(desktopLayout);
        var result = _nativeDesktop.TryApplyPositions(positions);
        settings.LastSyncStatus = result.Status;
        if (!result.Succeeded)
        {
            return new DesktopLayoutSyncResult(false, false, result.Status, result.AppliedCount);
        }

        settings.LastExportedVirtualLayoutRevision = settings.VirtualLayoutRevision;
        viewModel.MarkDesktopPositionsResolved();
        return new DesktopLayoutSyncResult(true, true, result.Status, result.AppliedCount);
    }
}
