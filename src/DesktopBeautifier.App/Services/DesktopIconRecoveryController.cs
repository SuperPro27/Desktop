namespace DesktopBeautifier.Services;

public sealed class DesktopIconRecoveryController
{
    private readonly Action _applyHiddenState;

    public DesktopIconRecoveryController(Action applyHiddenState)
    {
        _applyHiddenState = applyHiddenState;
    }

    public bool IsEnabled { get; private set; }

    public void Enable()
    {
        IsEnabled = true;
    }

    public void Disable()
    {
        IsEnabled = false;
    }

    public void Tick()
    {
        if (IsEnabled)
        {
            _applyHiddenState();
        }
    }
}
