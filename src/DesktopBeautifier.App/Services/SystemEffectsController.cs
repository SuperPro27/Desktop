using DesktopBeautifier.Models;

namespace DesktopBeautifier.Services;

public sealed class SystemEffectsController : IDisposable
{
    private readonly AppConfig _config;
    private readonly TaskbarAppearanceApplier _applier;
    private readonly TaskbarStateMonitor _monitor;
    private TaskbarDynamicState _currentState = new();
    private bool _hasAppliedEffect;
    private bool _started;

    public SystemEffectsController(AppConfig config)
        : this(config, new TaskbarAppearanceApplier())
    {
    }

    public SystemEffectsController(
        AppConfig config,
        TaskbarAppearanceApplier applier,
        Func<TaskbarDynamicState>? detectState = null)
    {
        _config = config;
        _applier = applier;
        _monitor = new TaskbarStateMonitor(OnStateChanged, detectState);
    }

    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
        _monitor.Start();
    }

    public void ApplyCurrentState(bool force = false)
    {
        try
        {
            if (!_config.SystemEffects.Enabled)
            {
                RestoreOnlyIfNeeded();
                return;
            }

            var appearance = TaskbarStateResolver.Resolve(
                _config.SystemEffects,
                _currentState,
                _config.Theme.LowResourceMode);
            if (!appearance.Enabled)
            {
                RestoreOnlyIfNeeded();
                return;
            }

            var result = _applier.Apply(appearance);
            _hasAppliedEffect = _hasAppliedEffect || result.SuccessCount > 0;
        }
        catch
        {
            if (force)
            {
                RestoreOnlyIfNeeded();
            }
        }
    }

    public void RestoreDefault()
    {
        RestoreOnlyIfNeeded();
    }

    public void ReapplyCurrentState()
    {
        if (_started)
        {
            _monitor.Refresh(force: true);
            return;
        }

        ApplyCurrentState(force: true);
    }

    public void Dispose()
    {
        _monitor.Dispose();
        RestoreOnlyIfNeeded();
    }

    private void OnStateChanged(TaskbarDynamicState state, bool force)
    {
        _currentState = state;
        ApplyCurrentState(force);
    }

    private void TryRestoreDefault()
    {
        try
        {
            _applier.RestoreDefault();
        }
        catch
        {
        }
    }

    private void RestoreOnlyIfNeeded()
    {
        if (!_hasAppliedEffect)
        {
            return;
        }

        TryRestoreDefault();
        _hasAppliedEffect = false;
    }
}
