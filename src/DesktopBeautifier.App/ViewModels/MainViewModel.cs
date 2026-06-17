using System.Collections.ObjectModel;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.ViewModels;

public sealed class MainViewModel
{
    private readonly AppConfig _config;

    public MainViewModel(AppConfig config, IEnumerable<FenceItemConfig>? desktopItems = null)
    {
        _config = config;
        Fences = new ObservableCollection<FenceViewModel>(config.Fences.Select(fence => new FenceViewModel(fence)));
        DesktopItems = new ObservableCollection<FenceItemConfig>(desktopItems ?? []);
    }

    public ObservableCollection<FenceItemConfig> DesktopItems { get; }

    public ObservableCollection<FenceViewModel> Fences { get; }

    public FenceViewModel AddFence()
    {
        var config = new FenceConfig
        {
            Id = Guid.NewGuid().ToString("N"),
            Title = "新分区",
            X = 120 + Fences.Count * 24,
            Y = 120 + Fences.Count * 24
        };

        _config.Fences.Add(config);
        var fence = new FenceViewModel(config);
        Fences.Add(fence);
        return fence;
    }

    public void RemoveFence(FenceViewModel fence)
    {
        var config = _config.Fences.FirstOrDefault(item => item.Id == fence.Id);
        if (config is not null)
        {
            _config.Fences.Remove(config);
        }

        Fences.Remove(fence);
    }

    public void SelectItem(FenceItemConfig item)
    {
        ClearSelection();
        item.IsSelected = true;
    }

    public void ClearSelection()
    {
        foreach (var item in AllItems())
        {
            item.IsSelected = false;
        }
    }

    public bool RemoveItem(string fenceId, string itemId)
    {
        var fence = Fences.FirstOrDefault(item => item.Id == fenceId);
        return fence?.RemoveItem(itemId) == true;
    }

    public bool MoveItemToDesktop(string fenceId, string itemId)
    {
        var fence = Fences.FirstOrDefault(item => item.Id == fenceId);
        if (fence?.TryRemoveItem(itemId, out var removedItem) != true || removedItem is null)
        {
            return false;
        }

        if (!DesktopItems.Any(item => string.Equals(item.Path, removedItem.Path, StringComparison.OrdinalIgnoreCase)))
        {
            DesktopItems.Add(new FenceItemConfig
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = removedItem.Kind,
                Path = removedItem.Path,
                DisplayName = removedItem.DisplayName,
                CoverImagePath = removedItem.CoverImagePath
            });
        }

        return true;
    }

    public bool RemoveDesktopItemByPath(string path)
    {
        var item = DesktopItems.FirstOrDefault(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
        return item is not null && DesktopItems.Remove(item);
    }

    private IEnumerable<FenceItemConfig> AllItems()
    {
        foreach (var item in DesktopItems)
        {
            yield return item;
        }

        foreach (var item in Fences.SelectMany(fence => fence.Items))
        {
            yield return item;
        }
    }
}
