using System.Threading;

namespace DesktopBeautifier.Services;

public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Mutex? _mutex;
    private bool _disposed;

    private SingleInstanceGuard(Mutex? mutex, bool hasOwnership)
    {
        _mutex = mutex;
        HasOwnership = hasOwnership;
    }

    public bool HasOwnership { get; }

    public static SingleInstanceGuard TryAcquire(string name)
    {
        var mutex = new Mutex(false, name);
        try
        {
            if (mutex.WaitOne(0))
            {
                return new SingleInstanceGuard(mutex, hasOwnership: true);
            }

            mutex.Dispose();
            return new SingleInstanceGuard(null, hasOwnership: false);
        }
        catch
        {
            mutex.Dispose();
            return new SingleInstanceGuard(null, hasOwnership: false);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_mutex is null)
        {
            return;
        }

        if (HasOwnership)
        {
            _mutex.ReleaseMutex();
        }

        _mutex.Dispose();
    }
}
