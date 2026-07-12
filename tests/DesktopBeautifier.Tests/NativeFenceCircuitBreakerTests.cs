using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class NativeFenceCircuitBreakerTests
{
    [Fact]
    public void ThreeFailures_OpenBreakerUntilNextApplicationRun()
    {
        var breaker = new NativeFenceCircuitBreaker();

        breaker.RecordFailure();
        breaker.RecordFailure();
        Assert.True(breaker.CanAttempt);
        breaker.RecordFailure();

        Assert.False(breaker.CanAttempt);
        Assert.Equal(3, breaker.FailureCount);
    }

    [Fact]
    public void Success_ResetsConsecutiveFailures()
    {
        var breaker = new NativeFenceCircuitBreaker();
        breaker.RecordFailure();

        breaker.RecordSuccess();

        Assert.True(breaker.CanAttempt);
        Assert.Equal(0, breaker.FailureCount);
    }
}
