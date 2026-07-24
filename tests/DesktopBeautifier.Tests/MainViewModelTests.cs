using DesktopBeautifier.Models;
using DesktopBeautifier.Services;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void AddFence_AddsViewModelAndBackingConfig()
    {
        var config = new AppConfig();
        var vm = new MainViewModel(config);

        var fence = vm.AddFence();

        Assert.Single(vm.Fences);
        Assert.Single(config.Fences);
        Assert.Equal(config.Fences[0].Id, fence.Id);
    }

    [Fact]
    public void RemoveFence_RemovesFenceButKeepsOriginalFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        File.WriteAllText(file, "desktop item");

        try
        {
            var config = new AppConfig
            {
                Fences =
                [
                    new FenceConfig
                    {
                        Items =
                        [
                            new FenceItemConfig
                            {
                                Path = file,
                                DisplayName = Path.GetFileName(file),
                                Kind = "file"
                            }
                        ]
                    }
                ]
            };
            var vm = new MainViewModel(config);

            vm.RemoveFence(vm.Fences[0]);

            Assert.Empty(vm.Fences);
            Assert.Empty(config.Fences);
            Assert.True(File.Exists(file));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void RemoveItem_RemovesItemFromMatchingFence()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "source",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Id = "item",
                            Path = "C:/image.png",
                            DisplayName = "image.png",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var vm = new MainViewModel(config);

        var removed = vm.RemoveItem("source", "item");

        Assert.True(removed);
        Assert.Empty(config.Fences[0].Items);
        Assert.Empty(vm.Fences[0].Items);
    }

    [Fact]
    public void RemoveDesktopItemByPath_RemovesVirtualDesktopItem()
    {
        var config = new AppConfig();
        var desktopItem = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var vm = new MainViewModel(config, [desktopItem]);

        var removed = vm.RemoveDesktopItemByPath("C:/Users/name/Desktop/Fork.lnk");

        Assert.True(removed);
        Assert.Empty(vm.DesktopItems);
    }

    [Fact]
    public void MoveDesktopItemToFence_PreservesRuntimeIconAndMovesSameItemAtomically()
    {
        var icon = new System.Windows.Media.DrawingImage();
        var desktopItem = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file",
            IconSource = icon
        };
        var config = new AppConfig
        {
            Fences = [new FenceConfig { Id = "target" }]
        };
        var vm = new MainViewModel(config, [desktopItem]);

        var moved = vm.MoveDesktopItemToFence("target", "virtual", out var targetItem);

        Assert.True(moved);
        Assert.Empty(vm.DesktopItems);
        var movedItem = Assert.IsType<FenceItemConfig>(targetItem);
        Assert.Same(desktopItem, movedItem);
        Assert.Same(icon, movedItem.IconSource);
        Assert.Same(desktopItem, Assert.Single(vm.Fences[0].Items));
        Assert.Same(desktopItem, Assert.Single(config.Fences[0].Items));
    }

    [Fact]
    public void MoveDesktopItemToFence_WhenTargetDoesNotExist_KeepsDesktopItem()
    {
        var desktopItem = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var vm = new MainViewModel(new AppConfig(), [desktopItem]);

        var moved = vm.MoveDesktopItemToFence("missing", "virtual", out var targetItem);

        Assert.False(moved);
        Assert.Null(targetItem);
        Assert.Same(desktopItem, Assert.Single(vm.DesktopItems));
    }

    [Fact]
    public void MoveFenceItemToFence_PreservesRuntimeIconAndRemovesSourceAfterTargetAccepts()
    {
        var icon = new System.Windows.Media.DrawingImage();
        var sourceItem = new FenceItemConfig
        {
            Id = "item",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file",
            IconSource = icon
        };
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig { Id = "source", Items = [sourceItem] },
                new FenceConfig { Id = "target" }
            ]
        };
        var vm = new MainViewModel(config);

        var moved = vm.MoveFenceItemToFence("source", "item", "target", out var targetItem);

        Assert.True(moved);
        Assert.Empty(vm.Fences[0].Items);
        var movedItem = Assert.IsType<FenceItemConfig>(targetItem);
        Assert.Same(sourceItem, movedItem);
        Assert.Same(icon, movedItem.IconSource);
        Assert.Same(sourceItem, Assert.Single(vm.Fences[1].Items));
    }

    [Fact]
    public void RemoveItemByPath_RemovesMatchingVirtualAndFenceItems()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "source",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Id = "fence-item",
                            Path = "C:/Users/name/Desktop/Fork.lnk",
                            DisplayName = "Fork",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var desktopItem = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var vm = new MainViewModel(config, [desktopItem]);

        var removed = vm.RemoveItemByPath("C:/Users/name/Desktop/Fork.lnk");

        Assert.True(removed);
        Assert.Empty(vm.DesktopItems);
        Assert.Empty(vm.Fences[0].Items);
        Assert.Empty(config.Fences[0].Items);
    }

    [Fact]
    public void SyncDesktopItems_RemovesDeletedVirtualDesktopItem()
    {
        var config = new AppConfig();
        var desktopItem = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var vm = new MainViewModel(config, [desktopItem]);

        var changed = vm.SyncDesktopItems([]);

        Assert.True(changed);
        Assert.Empty(vm.DesktopItems);
    }

    [Fact]
    public void SyncDesktopItems_AddsNewDesktopItemOutsideFences()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Path = "C:/Users/name/Desktop/Fork.lnk",
                            DisplayName = "Fork",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var vm = new MainViewModel(config);

        var changed = vm.SyncDesktopItems(
        [
            new FenceItemConfig
            {
                Path = "C:/Users/name/Desktop/Fork.lnk",
                DisplayName = "Fork",
                Kind = "file"
            },
            new FenceItemConfig
            {
                Path = "C:/Users/name/Desktop/Cursor.lnk",
                DisplayName = "Cursor",
                Kind = "file"
            }
        ]);

        Assert.True(changed);
        var desktopItem = Assert.Single(vm.DesktopItems);
        Assert.Equal("C:/Users/name/Desktop/Cursor.lnk", desktopItem.Path);
    }

    [Fact]
    public void SyncDesktopItems_ReturnsFalseWithoutChanges()
    {
        var desktopItem = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var vm = new MainViewModel(new AppConfig(), [desktopItem]);

        var changed = vm.SyncDesktopItems(
        [
            new FenceItemConfig
            {
                Path = "C:/Users/name/Desktop/Fork.lnk",
                DisplayName = "Fork",
                Kind = "file"
            }
        ]);

        Assert.False(changed);
        Assert.Single(vm.DesktopItems);
    }

    [Fact]
    public void SyncDesktopItems_UpdatesExistingShortcutDisplayName()
    {
        var desktopItem = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Age of Wonders 4.url",
            DisplayName = "Age of Wonders 4.url",
            Kind = "file"
        };
        var vm = new MainViewModel(new AppConfig(), [desktopItem]);

        var changed = vm.SyncDesktopItems(
        [
            new FenceItemConfig
            {
                Path = "C:/Users/name/Desktop/Age of Wonders 4.url",
                DisplayName = "Age of Wonders 4",
                Kind = "file"
            }
        ]);

        Assert.True(changed);
        Assert.Equal("Age of Wonders 4", vm.DesktopItems[0].DisplayName);
    }

    [Fact]
    public void SyncDesktopItems_RemovesDeletedFenceItem()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "source",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Id = "fence-item",
                            Path = "C:/Users/name/Desktop/Deleted.lnk",
                            DisplayName = "Deleted",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var vm = new MainViewModel(config);

        var changed = vm.SyncDesktopItems([]);

        Assert.True(changed);
        Assert.Empty(vm.Fences[0].Items);
        Assert.Empty(config.Fences[0].Items);
    }

    [Fact]
    public void SyncDesktopItems_RenameRemovesOldPathAndAddsNewPath()
    {
        var desktopItem = new FenceItemConfig
        {
            Id = "old",
            Path = "C:/Users/name/Desktop/Old.lnk",
            DisplayName = "Old",
            Kind = "file"
        };
        var vm = new MainViewModel(new AppConfig(), [desktopItem]);

        var changed = vm.SyncDesktopItems(
        [
            new FenceItemConfig
            {
                Id = "new",
                Path = "C:/Users/name/Desktop/New.lnk",
                DisplayName = "New",
                Kind = "file"
            }
        ]);

        Assert.True(changed);
        var item = Assert.Single(vm.DesktopItems);
        Assert.Equal("C:/Users/name/Desktop/New.lnk", item.Path);
        Assert.Equal("New", item.DisplayName);
    }

    [Fact]
    public void MoveItemToDesktop_RemovesFenceItemAndRestoresVirtualDesktopItem()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "source",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Id = "item",
                            Path = "C:/Users/name/Desktop/Madoka.url",
                            DisplayName = "Madoka",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var vm = new MainViewModel(config);

        var moved = vm.MoveItemToDesktop("source", "item");

        Assert.True(moved);
        Assert.Empty(config.Fences[0].Items);
        Assert.Empty(vm.Fences[0].Items);
        var desktopItem = Assert.Single(vm.DesktopItems);
        Assert.NotEqual("item", desktopItem.Id);
        Assert.Equal("C:/Users/name/Desktop/Madoka.url", desktopItem.Path);
        Assert.Equal("Madoka", desktopItem.DisplayName);
    }

    [Fact]
    public void MoveItemToDesktop_DoesNotDuplicateExistingVirtualDesktopItem()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "source",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Id = "item",
                            Path = "C:/Users/name/Desktop/Fork.lnk",
                            DisplayName = "Fork",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var vm = new MainViewModel(
            config,
            [
                new FenceItemConfig
                {
                    Id = "virtual",
                    Path = "C:/Users/name/Desktop/Fork.lnk",
                    DisplayName = "Fork",
                    Kind = "file"
                }
            ]);

        var moved = vm.MoveItemToDesktop("source", "item");

        Assert.True(moved);
        Assert.Empty(vm.Fences[0].Items);
        Assert.Single(vm.DesktopItems);
        Assert.Equal("virtual", vm.DesktopItems[0].Id);
    }

    [Fact]
    public void MoveItemToDesktop_WithCanvasBounds_SavesDesktopItemLayoutOnTargetMonitor()
    {
        var config = new AppConfig
        {
            NativeDesktopLayout = new NativeDesktopLayoutConfig
            {
                AutoArrangeLooseDesktopIcons = false
            },
            Fences =
            [
                new FenceConfig
                {
                    Id = "source",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Id = "item",
                            Path = "C:/Users/name/Desktop/Fork.lnk",
                            DisplayName = "Fork",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var vm = new MainViewModel(config);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);
        vm.ApplyDesktopLayout(layout);

        var moved = vm.MoveItemToDesktop("source", "item", new FenceBounds(120, 96, 86, 78));

        Assert.True(moved);
        var desktopItem = Assert.Single(vm.DesktopItems);
        Assert.Equal("left", desktopItem.MonitorId);
        Assert.Equal(120, desktopItem.X);
        Assert.Equal(96, desktopItem.Y);
        Assert.Equal(120, desktopItem.CanvasX);
        Assert.Equal(96, desktopItem.CanvasY);
    }

    [Fact]
    public void MoveDesktopItem_WithCanvasBounds_RepositionsExistingVirtualDesktopItem()
    {
        var config = new AppConfig();
        config.NativeDesktopLayout.AutoArrangeLooseDesktopIcons = false;
        var item = new FenceItemConfig
        {
            Id = "virtual",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var vm = new MainViewModel(config, [item]);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);
        vm.ApplyDesktopLayout(layout);

        var moved = vm.MoveDesktopItem("virtual", new FenceBounds(140, 110, 86, 78));

        Assert.True(moved);
        Assert.Equal("left", item.MonitorId);
        Assert.Equal(140, item.X);
        Assert.Equal(110, item.Y);
        Assert.Equal(140, item.CanvasX);
        Assert.Equal(110, item.CanvasY);
    }

    [Fact]
    public void ConstrainFences_SnapsSavedFenceIntoDesktop()
    {
        var fenceConfig = new FenceConfig
        {
            X = -80,
            Y = 760,
            Width = 360,
            Height = 240
        };
        var config = new AppConfig
        {
            Fences = [fenceConfig]
        };
        var vm = new MainViewModel(config);

        var changed = vm.ConstrainFences(1200, 900);

        Assert.True(changed);
        Assert.Equal(0, fenceConfig.X);
        Assert.Equal(660, fenceConfig.Y);
        Assert.Equal(0, vm.Fences[0].X);
        Assert.Equal(660, vm.Fences[0].Y);
    }

    [Fact]
    public void ConstrainFences_DoesNotSnapVisibleSavedFenceToNearbyEdge()
    {
        var fenceConfig = new FenceConfig
        {
            X = 8,
            Y = 9,
            Width = 360,
            Height = 240
        };
        var vm = new MainViewModel(new AppConfig { Fences = [fenceConfig] });

        var changed = vm.ConstrainFences(1200, 900);

        Assert.False(changed);
        Assert.Equal(8, vm.Fences[0].X);
        Assert.Equal(9, vm.Fences[0].Y);
    }

    [Fact]
    public void ApplyDesktopLayout_MapsSavedMonitorRelativePositionToCanvas()
    {
        var fenceConfig = new FenceConfig
        {
            MonitorId = "primary",
            X = 80,
            Y = 60,
            Width = 360,
            Height = 240
        };
        var vm = new MainViewModel(new AppConfig { Fences = [fenceConfig] });
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);

        vm.ApplyDesktopLayout(layout);

        Assert.Equal(1360, vm.Fences[0].CanvasX);
        Assert.Equal(60, vm.Fences[0].CanvasY);
        Assert.Equal(80, fenceConfig.X);
        Assert.Equal(60, fenceConfig.Y);
    }

    [Fact]
    public void ConstrainFences_WhenLeftMonitorExists_KeepsPrimaryFenceOnPrimaryCanvas()
    {
        var fenceConfig = new FenceConfig
        {
            MonitorId = "primary",
            X = 80,
            Y = 60,
            Width = 360,
            Height = 240
        };
        var vm = new MainViewModel(new AppConfig { Fences = [fenceConfig] });
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1),
            new MonitorWorkArea("right", false, 1920, 0, 1280, 984, 1)
        ]);
        vm.ApplyDesktopLayout(layout);

        var changed = vm.ConstrainFences(layout.VirtualBounds.Width, layout.VirtualBounds.Height);

        Assert.False(changed);
        Assert.Equal("primary", fenceConfig.MonitorId);
        Assert.Equal(80, fenceConfig.X);
        Assert.Equal(60, fenceConfig.Y);
        Assert.Equal(1360, vm.Fences[0].CanvasX);
        Assert.Equal(60, vm.Fences[0].CanvasY);
    }

    [Fact]
    public void ApplyDesktopLayout_WhenMonitorMoves_KeepsRelativePositionOnSameMonitor()
    {
        var fenceConfig = new FenceConfig
        {
            MonitorId = "primary",
            X = 80,
            Y = 60,
            Width = 360,
            Height = 240
        };
        var vm = new MainViewModel(new AppConfig { Fences = [fenceConfig] });
        var movedLayout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, -1920, 0, 1920, 1032, 1),
            new MonitorWorkArea("right", false, 0, 0, 1280, 984, 1)
        ]);

        vm.ApplyDesktopLayout(movedLayout);

        Assert.Equal(80, vm.Fences[0].CanvasX);
        Assert.Equal(60, vm.Fences[0].CanvasY);
        Assert.Equal("primary", fenceConfig.MonitorId);
        Assert.Equal(80, fenceConfig.X);
        Assert.Equal(60, fenceConfig.Y);
    }

    [Fact]
    public void ApplyDesktopLayout_WhenMonitorConfigChanges_ReturnsChanged()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    MonitorId = "primary",
                    X = 80,
                    Y = 60,
                    Width = 360,
                    Height = 240
                }
            ]
        };
        var vm = new MainViewModel(config);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);

        var changed = vm.ApplyDesktopLayout(layout);

        Assert.True(changed);
        Assert.Equal("primary", config.MonitorLayout.PrimaryMonitorId);
        Assert.Single(config.MonitorLayout.WorkAreas);
        Assert.Equal(1920, config.MonitorLayout.WorkAreas[0].Width);
    }

    [Fact]
    public void ApplyDesktopLayout_WhenCurrentLayoutHasFewerMonitors_DoesNotPersistTemporaryLayout()
    {
        var config = new AppConfig
        {
            MonitorLayout = new MonitorLayoutConfig
            {
                PrimaryMonitorId = "primary",
                WorkAreas =
                [
                    new MonitorWorkAreaConfig { MonitorId = "left", X = -1280, Y = 0, Width = 1280, Height = 984 },
                    new MonitorWorkAreaConfig { MonitorId = "primary", X = 0, Y = 0, Width = 1920, Height = 1032 },
                    new MonitorWorkAreaConfig { MonitorId = "right", X = 1920, Y = 0, Width = 1280, Height = 984 }
                ]
            },
            Fences =
            [
                new FenceConfig
                {
                    MonitorId = "primary",
                    X = 80,
                    Y = 60,
                    Width = 360,
                    Height = 240
                }
            ]
        };
        var vm = new MainViewModel(
            config,
            [
                new FenceItemConfig
                {
                    Path = "C:/Users/name/Desktop/NewApp.lnk",
                    DisplayName = "NewApp",
                    Kind = "file"
                }
            ]);
        var temporaryLayout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", true, 0, 0, 1280, 984, 1)
        ]);

        var changed = vm.ApplyDesktopLayout(temporaryLayout);

        Assert.False(changed);
        Assert.Equal("primary", config.MonitorLayout.PrimaryMonitorId);
        Assert.Equal(3, config.MonitorLayout.WorkAreas.Count);
        Assert.Equal("primary", config.Fences[0].MonitorId);
        Assert.Equal(80, config.Fences[0].X);
        Assert.Equal(80, vm.Fences[0].CanvasX);
        Assert.Empty(config.DesktopItemLayouts);
    }

    [Fact]
    public void ApplyDesktopLayout_WhenStableTopologyChangesPrimary_PersistsCurrentPrimary()
    {
        var config = new AppConfig
        {
            MonitorLayout = new MonitorLayoutConfig
            {
                PrimaryMonitorId = "primary",
                WorkAreas =
                [
                    new MonitorWorkAreaConfig { MonitorId = "left", X = -1280, Y = 0, Width = 1280, Height = 984 },
                    new MonitorWorkAreaConfig { MonitorId = "primary", X = 0, Y = 0, Width = 1920, Height = 1032 },
                    new MonitorWorkAreaConfig { MonitorId = "right", X = 1920, Y = 0, Width = 1280, Height = 984 }
                ]
            },
            Fences =
            [
                new FenceConfig
                {
                    MonitorId = "primary",
                    X = 80,
                    Y = 60,
                    Width = 360,
                    Height = 240
                }
            ]
        };
        var vm = new MainViewModel(
            config,
            [
                new FenceItemConfig
                {
                    Path = "C:/Users/name/Desktop/NewApp.lnk",
                    DisplayName = "NewApp",
                    Kind = "file"
                }
            ]);
        var temporaryLayout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", true, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", false, 0, 0, 1920, 1032, 1),
            new MonitorWorkArea("right", false, 1920, 0, 1280, 984, 1)
        ]);

        var changed = vm.ApplyDesktopLayout(temporaryLayout);

        Assert.True(changed);
        Assert.Equal("left", config.MonitorLayout.PrimaryMonitorId);
        Assert.Equal(3, config.MonitorLayout.WorkAreas.Count);
        Assert.Equal("primary", config.Fences[0].MonitorId);
        Assert.Equal("left", vm.DesktopItems[0].MonitorId);
        Assert.Equal(1360, vm.Fences[0].CanvasX);
        Assert.Equal(28, vm.DesktopItems[0].CanvasX);
        Assert.Single(config.DesktopItemLayouts);
    }

    [Fact]
    public void ApplyDesktopLayout_WhenSavedSingleScreenExpandsToNewPrimary_RemapsSavedPrimaryToCurrentPrimary()
    {
        var config = new AppConfig
        {
            MonitorLayout = new MonitorLayoutConfig
            {
                PrimaryMonitorId = "left",
                WorkAreas =
                [
                    new MonitorWorkAreaConfig { MonitorId = "left", X = 0, Y = 0, Width = 1280, Height = 984 }
                ]
            },
            Fences =
            [
                new FenceConfig
                {
                    MonitorId = "left",
                    X = 80,
                    Y = 60,
                    Width = 360,
                    Height = 240
                }
            ],
            DesktopItemLayouts =
            [
                new DesktopItemLayoutConfig
                {
                    Path = "C:/Users/name/Desktop/App.lnk",
                    MonitorId = "left",
                    X = 28,
                    Y = 28,
                    Width = 86,
                    Height = 100
                }
            ]
        };
        var vm = new MainViewModel(
            config,
            [
                new FenceItemConfig
                {
                    Path = "C:/Users/name/Desktop/App.lnk",
                    DisplayName = "App",
                    Kind = "file"
                }
            ]);
        var fullLayout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1),
            new MonitorWorkArea("right", false, 1920, 0, 1280, 984, 1)
        ]);

        var changed = vm.ApplyDesktopLayout(fullLayout);

        Assert.True(changed);
        Assert.Equal("primary", config.MonitorLayout.PrimaryMonitorId);
        Assert.Equal("primary", config.Fences[0].MonitorId);
        Assert.Equal(80, config.Fences[0].X);
        Assert.Equal(1360, vm.Fences[0].CanvasX);
        Assert.Equal("primary", config.DesktopItemLayouts[0].MonitorId);
        Assert.Equal(1308, vm.DesktopItems[0].CanvasX);
    }

    [Fact]
    public void ApplyDesktopLayout_WhenLegacyFenceBoundsAreInvalid_RepairsToVisiblePrimaryArea()
    {
        var fenceConfig = new FenceConfig
        {
            MonitorId = "missing",
            X = double.NaN,
            Y = double.PositiveInfinity,
            Width = -10,
            Height = 0
        };
        var vm = new MainViewModel(new AppConfig { Fences = [fenceConfig] });
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);

        var changed = vm.ApplyDesktopLayout(layout);

        Assert.True(changed);
        Assert.Equal("primary", fenceConfig.MonitorId);
        Assert.Equal(80, fenceConfig.X);
        Assert.Equal(80, fenceConfig.Y);
        Assert.Equal(360, fenceConfig.Width);
        Assert.Equal(240, fenceConfig.Height);
        Assert.Equal(80, vm.Fences[0].CanvasX);
        Assert.Equal(80, vm.Fences[0].CanvasY);
    }

    [Fact]
    public void SetFenceBounds_WhenMovedAcrossMonitors_SavesTargetMonitorRelativePosition()
    {
        var fenceConfig = new FenceConfig
        {
            MonitorId = "primary",
            X = 80,
            Y = 60,
            Width = 360,
            Height = 240
        };
        var vm = new MainViewModel(new AppConfig { Fences = [fenceConfig] });
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);
        vm.ApplyDesktopLayout(layout);

        vm.SetFenceBounds(vm.Fences[0], 100, 90, 360, 240, layout.VirtualBounds.Width, layout.VirtualBounds.Height);

        Assert.Equal("left", fenceConfig.MonitorId);
        Assert.Equal(100, fenceConfig.X);
        Assert.Equal(90, fenceConfig.Y);
        Assert.Equal(100, vm.Fences[0].CanvasX);
        Assert.Equal(90, vm.Fences[0].CanvasY);
    }

    [Fact]
    public void SetFenceBounds_WhenPrimaryHasLeftMonitor_MovesByExactCanvasDelta()
    {
        var fenceConfig = new FenceConfig
        {
            MonitorId = "primary",
            X = 80,
            Y = 60,
            Width = 360,
            Height = 240
        };
        var vm = new MainViewModel(new AppConfig { Fences = [fenceConfig] });
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -1280, 0, 1280, 984, 1),
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);
        vm.ApplyDesktopLayout(layout);

        vm.SetFenceBounds(vm.Fences[0], vm.Fences[0].CanvasX + 20, vm.Fences[0].CanvasY + 15, 360, 240, layout.VirtualBounds.Width, layout.VirtualBounds.Height);

        Assert.Equal("primary", fenceConfig.MonitorId);
        Assert.Equal(100, fenceConfig.X);
        Assert.Equal(75, fenceConfig.Y);
        Assert.Equal(1380, vm.Fences[0].CanvasX);
        Assert.Equal(75, vm.Fences[0].CanvasY);
    }

    [Fact]
    public void SetFenceBounds_WhenNearSecondaryFence_StaysSnappedToCurrentMonitorEdge()
    {
        var primaryFence = new FenceConfig
        {
            Id = "primary-fence",
            MonitorId = "primary",
            X = 300,
            Y = 40,
            Width = 220,
            Height = 120
        };
        var rightFence = new FenceConfig
        {
            Id = "right-fence",
            MonitorId = "right",
            X = 5,
            Y = 40,
            Width = 100,
            Height = 120
        };
        var vm = new MainViewModel(new AppConfig { Fences = [primaryFence, rightFence] });
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 500, 400, 1),
            new MonitorWorkArea("right", false, 500, 0, 500, 400, 1)
        ]);
        vm.ApplyDesktopLayout(layout);

        vm.SetFenceBounds(vm.Fences[0], 275, 40, 220, 120, layout.VirtualBounds.Width, layout.VirtualBounds.Height);

        Assert.Equal("primary", primaryFence.MonitorId);
        Assert.Equal(280, primaryFence.X);
        Assert.Equal(280, vm.Fences[0].CanvasX);
        Assert.Contains(vm.ActiveSnapGuides, guide =>
            guide.Orientation == SnapGuideOrientation.Vertical && guide.Position == 500);
    }

    [Fact]
    public void SetFenceBounds_WhenCenterCrossesMonitor_AllowsTargetMonitorChange()
    {
        var fenceConfig = new FenceConfig
        {
            MonitorId = "primary",
            X = 350,
            Y = 40,
            Width = 100,
            Height = 120
        };
        var vm = new MainViewModel(new AppConfig { Fences = [fenceConfig] });
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 500, 400, 1),
            new MonitorWorkArea("right", false, 500, 0, 500, 400, 1)
        ]);
        vm.ApplyDesktopLayout(layout);

        vm.SetFenceBounds(vm.Fences[0], 520, 40, 100, 120, layout.VirtualBounds.Width, layout.VirtualBounds.Height);

        Assert.Equal("right", fenceConfig.MonitorId);
        Assert.Equal(20, fenceConfig.X);
        Assert.Equal(520, vm.Fences[0].CanvasX);
    }

    [Fact]
    public void SetFenceBounds_SnapsMovingFenceToSiblingEdge()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig { Id = "a", X = 120, Y = 120, Width = 360, Height = 240 },
                new FenceConfig { Id = "b", X = 489, Y = 118, Width = 260, Height = 160 }
            ]
        };
        var vm = new MainViewModel(config);

        var changed = vm.SetFenceBounds(vm.Fences[1], 489, 118, 260, 160, 1200, 900);

        Assert.True(changed);
        Assert.Equal(480, vm.Fences[1].X);
        Assert.Equal(120, vm.Fences[1].Y);
    }

    [Fact]
    public void SetFenceBounds_WhenSnapAdjustsPosition_SetsSnapHighlight()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig { Id = "a", X = 120, Y = 120, Width = 360, Height = 240 },
                new FenceConfig { Id = "b", X = 489, Y = 118, Width = 260, Height = 160 }
            ]
        };
        var vm = new MainViewModel(config);

        vm.SetFenceBounds(vm.Fences[1], 489, 118, 260, 160, 1200, 900);

        Assert.True(vm.Fences[1].VisualState.IsSnapHighlighted);
    }

    [Fact]
    public void SetFenceBounds_WhenSnapAdjustsPosition_UpdatesActiveSnapGuides()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig { Id = "a", X = 120, Y = 120, Width = 360, Height = 240 },
                new FenceConfig { Id = "b", X = 489, Y = 118, Width = 260, Height = 160 }
            ]
        };
        var vm = new MainViewModel(config);

        vm.SetFenceBounds(vm.Fences[1], 489, 118, 260, 160, 1200, 900);

        Assert.Contains(vm.ActiveSnapGuides, guide =>
            guide.Orientation == SnapGuideOrientation.Vertical && guide.Position == 480);
        Assert.Contains(vm.ActiveSnapGuides, guide =>
            guide.Orientation == SnapGuideOrientation.Horizontal && guide.Position == 120);
    }

    [Fact]
    public void SetFenceBounds_WhenPositionDoesNotSnap_ClearsSnapHighlight()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig { Id = "a", X = 120, Y = 120, Width = 360, Height = 240 }
            ]
        };
        var vm = new MainViewModel(config);
        vm.Fences[0].VisualState.IsSnapHighlighted = true;

        vm.SetFenceBounds(vm.Fences[0], 300, 260, 360, 240, 1200, 900);

        Assert.False(vm.Fences[0].VisualState.IsSnapHighlighted);
    }

    [Fact]
    public void ClearSnapGuides_RemovesActiveSnapGuides()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig { Id = "a", X = 120, Y = 120, Width = 360, Height = 240 }
            ]
        };
        var vm = new MainViewModel(config);
        vm.SetFenceBounds(vm.Fences[0], 9, 11, 360, 240, 1200, 900);

        vm.ClearSnapGuides();

        Assert.Empty(vm.ActiveSnapGuides);
    }

    [Fact]
    public void SetFenceBounds_ResizeModeUpdatesSnapGuidesForRightAndBottomEdges()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig { Id = "a", X = 500, Y = 300, Width = 240, Height = 180 },
                new FenceConfig { Id = "b", X = 120, Y = 100, Width = 360, Height = 190 }
            ]
        };
        var vm = new MainViewModel(config);

        vm.SetFenceBounds(vm.Fences[1], 120, 100, 371, 209, 1200, 900, snapMode: FenceSnapMode.Resize);

        Assert.Equal(380, vm.Fences[1].Width);
        Assert.Equal(200, vm.Fences[1].Height);
        Assert.Contains(vm.ActiveSnapGuides, guide =>
            guide.Orientation == SnapGuideOrientation.Vertical && guide.Position == 500);
        Assert.Contains(vm.ActiveSnapGuides, guide =>
            guide.Orientation == SnapGuideOrientation.Horizontal && guide.Position == 300);
    }

    [Fact]
    public void SetFenceBounds_ClampsResizeWithinDesktop()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig { X = 1040, Y = 820, Width = 360, Height = 240 }
            ]
        };
        var vm = new MainViewModel(config);

        var changed = vm.SetFenceBounds(vm.Fences[0], 1040, 820, 80, 40, 1200, 900);

        Assert.True(changed);
        Assert.Equal(980, vm.Fences[0].X);
        Assert.Equal(780, vm.Fences[0].Y);
        Assert.Equal(220, vm.Fences[0].Width);
        Assert.Equal(120, vm.Fences[0].Height);
    }

    [Fact]
    public void GetSelectedItem_ReturnsVirtualDesktopItemWithoutFence()
    {
        var selected = new FenceItemConfig
        {
            Id = "desktop-item",
            Path = "C:/Users/name/Desktop/Fork.lnk",
            DisplayName = "Fork",
            Kind = "file"
        };
        var vm = new MainViewModel(new AppConfig(), [selected]);
        vm.SelectItem(selected);

        var context = vm.GetSelectedItem();

        Assert.NotNull(context);
        Assert.Same(selected, context.Item);
        Assert.Null(context.Fence);
    }

    [Fact]
    public void GetSelectedItem_ReturnsFenceItemWithOwningFence()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "work",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Id = "fence-item",
                            Path = "C:/Users/name/Desktop/Cursor.lnk",
                            DisplayName = "Cursor",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var vm = new MainViewModel(config);
        vm.SelectItem(vm.Fences[0].Items[0]);

        var context = vm.GetSelectedItem();

        Assert.NotNull(context);
        Assert.Same(vm.Fences[0].Items[0], context.Item);
        Assert.Same(vm.Fences[0], context.Fence);
    }

    [Fact]
    public void GetSelectedItem_ReturnsNullWithoutSelection()
    {
        var vm = new MainViewModel(new AppConfig());

        var context = vm.GetSelectedItem();

        Assert.Null(context);
    }

    [Fact]
    public void AddDesktopItem_AddsNewVirtualDesktopItem()
    {
        var vm = new MainViewModel(new AppConfig());

        var item = vm.AddDesktopItem("C:/Users/name/Desktop/Age of Wonders 4.url");

        Assert.Single(vm.DesktopItems);
        Assert.Same(item, vm.DesktopItems[0]);
        Assert.Equal("Age of Wonders 4", item.DisplayName);
    }

    [Fact]
    public void AddDesktopItem_ReturnsExistingFenceItemWithoutDuplicatingVirtualDesktop()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Path = "C:/Users/name/Desktop/Fork.lnk",
                            DisplayName = "Fork",
                            Kind = "file"
                        }
                    ]
                }
            ]
        };
        var vm = new MainViewModel(config);

        var item = vm.AddDesktopItem("C:/Users/name/Desktop/Fork.lnk");

        Assert.Empty(vm.DesktopItems);
        Assert.Same(vm.Fences[0].Items[0], item);
    }

    [Fact]
    public void ResetVirtualDesktopLayout_ClearsFencesAndRestoresScannedDesktopItems()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig
                {
                    Id = "old",
                    Items =
                    [
                        new FenceItemConfig
                        {
                            Path = "C:/Users/name/Desktop/Fork.lnk",
                            DisplayName = "Fork",
                            Kind = "file"
                        }
                    ]
                }
            ],
            DesktopItemLayouts =
            [
                new DesktopItemLayoutConfig
                {
                    Path = "C:/Users/name/Desktop/Old.lnk",
                    MonitorId = "missing",
                    X = 99999,
                    Y = 99999
                }
            ]
        };
        var vm = new MainViewModel(config);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1920, 1032, 1)
        ]);
        vm.ApplyDesktopLayout(layout);

        vm.ResetVirtualDesktopLayout(
        [
            new FenceItemConfig
            {
                Id = "scan-fork",
                Path = "C:/Users/name/Desktop/Fork.lnk",
                DisplayName = "Fork",
                Kind = "file"
            },
            new FenceItemConfig
            {
                Id = "scan-cursor",
                Path = "C:/Users/name/Desktop/Cursor.lnk",
                DisplayName = "Cursor",
                Kind = "file"
            }
        ]);

        var fence = Assert.Single(config.Fences);
        Assert.Equal("default", fence.Id);
        Assert.Empty(fence.Items);
        Assert.Single(vm.Fences);
        Assert.Equal(2, vm.DesktopItems.Count);
        Assert.Equal(2, config.DesktopItemLayouts.Count);
        Assert.All(vm.DesktopItems, item => Assert.Equal("primary", item.MonitorId));
        Assert.Contains(vm.DesktopItems, item => item.Path == "C:/Users/name/Desktop/Fork.lnk");
        Assert.Contains(vm.DesktopItems, item => item.Path == "C:/Users/name/Desktop/Cursor.lnk");
    }

    [Fact]
    public void ApplyDesktopLayout_DefaultDesktopItems_FillsPrimaryMonitorTopToBottomBeforeNextColumn()
    {
        var config = new AppConfig();
        var items = Enumerable.Range(0, 4)
            .Select(index => new FenceItemConfig
            {
                Id = $"item-{index}",
                Kind = "file",
                Path = $"C:/Users/name/Desktop/App-{index}.lnk",
                DisplayName = $"App {index}"
            })
            .ToList();
        var vm = new MainViewModel(config, items);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 1200, 420, 1),
            new MonitorWorkArea("right", false, 1200, 0, 800, 420, 1)
        ]);

        vm.ApplyDesktopLayout(layout);

        Assert.All(vm.DesktopItems, item => Assert.Equal("primary", item.MonitorId));
        Assert.Equal(28, vm.DesktopItems[0].CanvasX);
        Assert.Equal(28, vm.DesktopItems[0].CanvasY);
        Assert.Equal(28, vm.DesktopItems[1].CanvasX);
        Assert.Equal(140, vm.DesktopItems[1].CanvasY);
        Assert.Equal(28, vm.DesktopItems[2].CanvasX);
        Assert.Equal(252, vm.DesktopItems[2].CanvasY);
        Assert.Equal(122, vm.DesktopItems[3].CanvasX);
        Assert.Equal(28, vm.DesktopItems[3].CanvasY);
    }

    [Fact]
    public void ApplyDesktopLayout_DefaultDesktopItems_UsesSecondaryMonitorOnlyAfterPrimaryIsFull()
    {
        var config = new AppConfig();
        var items = Enumerable.Range(0, 3)
            .Select(index => new FenceItemConfig
            {
                Id = $"item-{index}",
                Kind = "file",
                Path = $"C:/Users/name/Desktop/App-{index}.lnk",
                DisplayName = $"App {index}"
            })
            .ToList();
        var vm = new MainViewModel(config, items);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 220, 300, 1),
            new MonitorWorkArea("right", false, 220, 0, 220, 300, 1)
        ]);

        vm.ApplyDesktopLayout(layout);

        Assert.Equal("primary", vm.DesktopItems[0].MonitorId);
        Assert.Equal("primary", vm.DesktopItems[1].MonitorId);
        Assert.Equal("right", vm.DesktopItems[2].MonitorId);
        Assert.Equal(28, vm.DesktopItems[0].CanvasX);
        Assert.Equal(28, vm.DesktopItems[0].CanvasY);
        Assert.Equal(28, vm.DesktopItems[1].CanvasX);
        Assert.Equal(140, vm.DesktopItems[1].CanvasY);
        Assert.Equal(248, vm.DesktopItems[2].CanvasX);
        Assert.Equal(28, vm.DesktopItems[2].CanvasY);
        Assert.True(vm.DesktopItems[1].CanvasY + vm.DesktopItems[1].Height <= 276);
    }

    [Fact]
    public void ApplyDesktopLayout_DefaultDesktopItems_PrioritizesPrimaryThenLeftToRight()
    {
        var config = new AppConfig();
        var items = Enumerable.Range(0, 5)
            .Select(index => new FenceItemConfig
            {
                Id = $"item-{index}",
                Kind = "file",
                Path = $"C:/Users/name/Desktop/App-{index}.lnk",
                DisplayName = $"App {index}"
            })
            .ToList();
        var vm = new MainViewModel(config, items);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("left", false, -220, 0, 220, 300, 1),
            new MonitorWorkArea("primary", true, 0, 0, 220, 300, 1),
            new MonitorWorkArea("right", false, 220, 0, 220, 300, 1)
        ]);

        vm.ApplyDesktopLayout(layout);

        Assert.Equal("primary", vm.DesktopItems[0].MonitorId);
        Assert.Equal("primary", vm.DesktopItems[1].MonitorId);
        Assert.Equal("left", vm.DesktopItems[2].MonitorId);
        Assert.Equal("left", vm.DesktopItems[3].MonitorId);
        Assert.Equal("right", vm.DesktopItems[4].MonitorId);
        Assert.Equal(248, vm.DesktopItems[0].CanvasX);
        Assert.Equal(28, vm.DesktopItems[0].CanvasY);
        Assert.Equal(248, vm.DesktopItems[1].CanvasX);
        Assert.Equal(140, vm.DesktopItems[1].CanvasY);
        Assert.Equal(28, vm.DesktopItems[2].CanvasX);
        Assert.Equal(28, vm.DesktopItems[2].CanvasY);
        Assert.Equal(28, vm.DesktopItems[3].CanvasX);
        Assert.Equal(140, vm.DesktopItems[3].CanvasY);
        Assert.Equal(468, vm.DesktopItems[4].CanvasX);
        Assert.Equal(28, vm.DesktopItems[4].CanvasY);
    }

    [Fact]
    public void ApplyDesktopLayout_HighDpiLargeItemSet_DoesNotCollapseItemsAtBottom()
    {
        var config = new AppConfig();
        var items = Enumerable.Range(0, 80)
            .Select(index => new FenceItemConfig
            {
                Id = $"item-{index}",
                Kind = "file",
                Path = $"C:/Users/name/Desktop/App-{index}.lnk",
                DisplayName = $"App {index}"
            })
            .ToList();
        var vm = new MainViewModel(config, items);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 3840, 2070, 1.5)
        ]);

        vm.ApplyDesktopLayout(layout);

        var positions = vm.DesktopItems
            .Select(item => (item.CanvasX, item.CanvasY))
            .ToList();
        Assert.Equal(positions.Count, positions.Distinct().Count());
        Assert.All(vm.DesktopItems, item =>
        {
            Assert.True(item.CanvasX >= 0);
            Assert.True(item.CanvasY >= 0);
            Assert.True(item.CanvasX + item.Width <= 2560.1);
            Assert.True(item.CanvasY + item.Height <= 1380.1);
        });
    }

    [Fact]
    public void ApplyDesktopLayout_RepairsLegacyPhysicalPixelPositionStoredAsDip()
    {
        var path = "C:/Users/name/Desktop/App.lnk";
        var config = new AppConfig
        {
            DesktopItemLayouts =
            [
                new DesktopItemLayoutConfig
                {
                    Path = path,
                    ShellIdentity = ShellItemIdentity.FromFileSystemPath(path),
                    MonitorId = "primary",
                    X = 28,
                    Y = 1900,
                    Width = 86,
                    Height = 100
                }
            ]
        };
        var vm = new MainViewModel(
            config,
            [
                new FenceItemConfig
                {
                    Id = "item-1",
                    Kind = "file",
                    Path = path,
                    ShellIdentity = ShellItemIdentity.FromFileSystemPath(path),
                    DisplayName = "App"
                }
            ]);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 3840, 2070, 1.5)
        ]);

        vm.ApplyDesktopLayout(layout);

        Assert.Equal(28, vm.DesktopItems[0].CanvasX);
        Assert.Equal(28, vm.DesktopItems[0].CanvasY);
        Assert.Equal(28, config.DesktopItemLayouts[0].X);
        Assert.Equal(28, config.DesktopItemLayouts[0].Y);
    }

    [Fact]
    public void ApplyDesktopLayout_WhenLegacyRepairCollidesWithValidItem_MovesOnlyCollisionToFreeCell()
    {
        var items = Enumerable.Range(0, 19)
            .Select(index => new FenceItemConfig
            {
                Id = $"item-{index}",
                Kind = "file",
                Path = $"C:/Users/name/Desktop/App-{index}.lnk",
                ShellIdentity = ShellItemIdentity.FromFileSystemPath(
                    $"C:/Users/name/Desktop/App-{index}.lnk"),
                DisplayName = $"App {index}"
            })
            .ToList();
        var config = new AppConfig
        {
            DesktopItemLayouts = items
                .Select((item, index) => new DesktopItemLayoutConfig
                {
                    Path = item.Path,
                    ShellIdentity = item.ShellIdentity.Clone(),
                    MonitorId = "primary",
                    X = 28 + index / 18 * 94,
                    Y = 28 + index % 18 * 112,
                    Width = 86,
                    Height = 100
                })
                .ToList()
        };
        var vm = new MainViewModel(config, items);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 3840, 2070, 1.5)
        ]);

        var changed = vm.ApplyDesktopLayout(layout);

        Assert.True(changed);
        var positions = vm.DesktopItems
            .Select(item => (item.CanvasX, item.CanvasY))
            .ToList();
        Assert.Equal(positions.Count, positions.Distinct().Count());
        Assert.Equal(28, vm.DesktopItems[0].CanvasX);
        Assert.Equal(28, vm.DesktopItems[0].CanvasY);
        Assert.All(vm.DesktopItems, item =>
        {
            Assert.True(item.CanvasX + item.Width <= 2560.1);
            Assert.True(item.CanvasY + item.Height <= 1380.1);
        });
    }

    [Fact]
    public void SetFenceBounds_ResizeMode_FiresPropertyChangedForWidthAndHeight()
    {
        var config = new AppConfig
        {
            Fences =
            [
                new FenceConfig { Id = "a", MonitorId = "primary", X = 100, Y = 100, Width = 360, Height = 160 }
            ]
        };
        var vm = new MainViewModel(config);
        var layout = MonitorLayoutService.CreateLayout(
        [
            new MonitorWorkArea("primary", true, 0, 0, 500, 400, 1)
        ]);
        vm.ApplyDesktopLayout(layout);

        var propertyChanges = new System.Collections.Generic.List<string>();
        vm.Fences[0].PropertyChanged += (sender, e) =>
        {
            if (e.PropertyName != null)
            {
                propertyChanges.Add(e.PropertyName);
            }
        };

        vm.SetFenceBounds(vm.Fences[0], 100, 100, 380, 180, 500, 400, snapMode: FenceSnapMode.Resize);

        Assert.Contains("Width", propertyChanges);
        Assert.Contains("Height", propertyChanges);
        Assert.Equal(380, vm.Fences[0].Width);
        Assert.Equal(180, vm.Fences[0].Height);
    }
}

