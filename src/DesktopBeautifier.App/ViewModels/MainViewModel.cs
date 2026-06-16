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
