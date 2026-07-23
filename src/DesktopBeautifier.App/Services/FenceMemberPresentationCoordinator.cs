namespace DesktopBeautifier.Services;

/// <summary>
/// 串行化所有会改变 Explorer 成员视图的事务，避免拖放、心跳与重同步交叉覆盖租约。
/// </summary>
public sealed class FenceMemberPresentationCoordinator
{
    private readonly object _gate = new();

    public T Execute<T>(Func<T> action)
    {
        lock (_gate)
        {
            return action();
        }
    }
}
