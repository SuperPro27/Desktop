using DesktopBeautifier.Models;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SystemEffectsControllerTests
{
    [Fact]
    public void ApplyCurrentState_WhenDisabledAndNothingWasApplied_DoesNotTouchTaskbar()
    {
        var applyCount = 0;
        var controller = new SystemEffectsController(
            AppConfig.CreateDefault(),
            new TaskbarAppearanceApplier(
                () => [new IntPtr(10)],
                (_, _) =>
                {
                    applyCount++;
                    return true;
                }));

        controller.ApplyCurrentState(force: true);

        Assert.Equal(0, applyCount);
    }

    [Fact]
    public void ApplyCurrentState_WhenDisabledAfterEnabled_RestoresTaskbar()
    {
        var states = new List<TaskbarAccentState>();
        var config = AppConfig.CreateDefault();
        config.SystemEffects.Enabled = true;
        config.SystemEffects.TaskbarMode = "transparent";
        config.SystemEffects.DefaultAppearance.Mode = "transparent";

        var controller = new SystemEffectsController(
            config,
            new TaskbarAppearanceApplier(
                () => [new IntPtr(10)],
                (_, policy) =>
                {
                    states.Add(policy.State);
                    return true;
                }));

        controller.ApplyCurrentState(force: true);
        config.SystemEffects.Enabled = false;
        controller.ApplyCurrentState(force: true);

        Assert.Equal(
            [TaskbarAccentState.EnableTransparentGradient, TaskbarAccentState.Disabled],
            states);
    }

    [Fact]
    public void ReapplyCurrentState_WhenEnabled_ReappliesCurrentTaskbarAppearance()
    {
        var commands = new List<string>();
        var config = AppConfig.CreateDefault();
        config.SystemEffects.Enabled = true;
        config.SystemEffects.DefaultAppearance.Mode = "transparent";

        var controller = new SystemEffectsController(
            config,
            new TaskbarAppearanceApplier(
                () => [new IntPtr(10)],
                (_, _) => true,
                command =>
                {
                    commands.Add(command);
                    return true;
                },
                () => 1234));

        controller.ApplyCurrentState(force: true);
        controller.ReapplyCurrentState();

        Assert.Equal(["solid #47F2F6FA stroke #57000000 line", "watchpid 1234", "solid #47F2F6FA stroke #57000000 line", "watchpid 1234"], commands);
    }

    [Fact]
    public void ReapplyCurrentState_WhenStarted_DetectsLatestDynamicStateBeforeApplying()
    {
        var commands = new List<string>();
        var states = new Queue<TaskbarDynamicState>([
            new TaskbarDynamicState(),
            new TaskbarDynamicState(HasVisibleWindow: true, HasMaximizedWindow: true)
        ]);
        var config = AppConfig.CreateDefault();
        config.SystemEffects.Enabled = true;
        config.SystemEffects.TaskbarTintPreset = "custom";
        config.SystemEffects.DefaultAppearance.Mode = "transparent";
        config.SystemEffects.MaximizedWindowAppearance.Enabled = true;
        config.SystemEffects.MaximizedWindowAppearance.Mode = "opaque";
        config.SystemEffects.MaximizedWindowAppearance.Color = "#CC101215";
        config.SystemEffects.MaximizedWindowAppearance.Opacity = 0.9;

        var controller = new SystemEffectsController(
            config,
            new TaskbarAppearanceApplier(
                () => [new IntPtr(10)],
                (_, _) => true,
                command =>
                {
                    commands.Add(command);
                    return true;
                },
                () => 1234),
            () => states.Count > 0 ? states.Dequeue() : new TaskbarDynamicState());

        controller.Start();
        controller.ReapplyCurrentState();

        Assert.Equal(["solid #47F2F6FA stroke #57000000 line", "watchpid 1234", "solid #19101215 stroke #57FFFFFF line", "watchpid 1234"], commands);
    }
}
