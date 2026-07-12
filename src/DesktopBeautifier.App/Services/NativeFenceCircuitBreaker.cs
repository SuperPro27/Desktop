namespace DesktopBeautifier.Services;

public sealed class NativeFenceCircuitBreaker(int failureLimit = 3)
{
    private readonly int _failureLimit = Math.Max(1, failureLimit);

    public int FailureCount { get; private set; }
    public bool CanAttempt => FailureCount < _failureLimit;

    public void RecordSuccess()
    {
        FailureCount = 0;
    }

    public void RecordFailure()
    {
        if (FailureCount < _failureLimit)
        {
            FailureCount++;
        }
    }
}
