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

    public bool RemoveItem(string fenceId, string itemId)
    {
        var fence = Fences.FirstOrDefault(item => item.Id == fenceId);
        return fence?.RemoveItem(itemId) == true;
    }
}
