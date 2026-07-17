using System.Text;

namespace DesktopBeautifier.Services;

public sealed record DesktopFenceMemberViewState(
    long Generation,
    IReadOnlyList<string> Identities)
{
    public IReadOnlyList<string> NormalizedIdentities { get; } = Identities
        .Select(NativeDesktopIdentity.Normalize)
        .Where(identity => identity.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(identity => identity, StringComparer.OrdinalIgnoreCase)
        .ToList();
}

public sealed record DesktopFenceMemberViewApplyResult(
    bool Succeeded,
    long Generation,
    int RequestedCount,
    int MatchedCount,
    int RemovedCount,
    long ExplorerGeneration,
    long ViewEpoch,
    IReadOnlyList<string> MissingIdentities,
    string? Error = null)
{
    public static DesktopFenceMemberViewApplyResult Failure(
        long generation,
        int requestedCount,
        string error) =>
        new(false, generation, requestedCount, 0, 0, 0, 0, [], error);
}

public enum NativeMemberViewStatusKind
{
    Unknown,
    Ready,
    Legacy,
    Reconciling,
    Failed
}

public sealed record NativeMemberViewStatus(
    NativeMemberViewStatusKind Kind,
    long ExplorerGeneration,
    long ViewEpoch,
    long MemberGeneration,
    int MemberCount,
    string? Error = null)
{
    public static NativeMemberViewStatus Unknown { get; } =
        new(NativeMemberViewStatusKind.Unknown, 0, 0, 0, 0);
}

public interface IDesktopFenceMemberViewHost : IDisposable
{
    bool IsActive { get; }
    string? LastError { get; }
    NativeMemberViewStatus MemberViewStatus { get; }
    bool Start(string mode);
    bool Heartbeat();
    DesktopFenceMemberViewApplyResult ApplyMembers(DesktopFenceMemberViewState state);
    DesktopFenceMemberViewApplyResult Reconcile();
    bool RestoreMember(string identity, NativeDesktopPoint position);
    void RestoreAll();
    void Stop();
}

public static class DesktopFenceMemberViewStateSerializer
{
    public static IReadOnlyList<string> Serialize(DesktopFenceMemberViewState state)
    {
        var lines = new List<string> { $"V\t4\t{state.Generation}" };
        lines.AddRange(state.NormalizedIdentities.Select(identity => $"I\t{Encode(identity)}"));
        return lines;
    }

    public static DesktopFenceMemberViewApplyResult ParseReply(
        string reply,
        DesktopFenceMemberViewState state)
    {
        var parts = reply.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 7 &&
            string.Equals(parts[0], "ok", StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(parts[1], out var generation) &&
            int.TryParse(parts[2], out var requested) &&
            int.TryParse(parts[3], out var matched) &&
            int.TryParse(parts[4], out var removed) &&
            long.TryParse(parts[5], out var explorerGeneration) &&
            long.TryParse(parts[6], out var viewEpoch))
        {
            var complete = generation == state.Generation &&
                requested == state.NormalizedIdentities.Count &&
                matched == requested &&
                removed == requested;
            return new DesktopFenceMemberViewApplyResult(
                complete,
                generation,
                requested,
                matched,
                removed,
                explorerGeneration,
                viewEpoch,
                [],
                complete ? null : "Explorer 未完整移除全部分区成员。" );
        }

        // Explorer 会在生命周期内固定加载 Tap DLL。直接运行新应用目录而没有
        // 重启 Explorer 时，可能仍连接到上一版、尚未携带 ViewEpoch 的 Tap。
        // 旧协议仍会返回完整的 identity 数量；在这种受限兼容状态下允许呈现，
        // 但绝不把它伪装成带租约的 Ready 状态。
        if (parts.Length == 6 &&
            string.Equals(parts[0], "ok", StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(parts[1], out var legacyGeneration) &&
            int.TryParse(parts[2], out var legacyRequested) &&
            int.TryParse(parts[3], out var legacyMatched) &&
            int.TryParse(parts[4], out var legacyRemoved) &&
            long.TryParse(parts[5], out var legacyExplorerGeneration))
        {
            var complete = legacyGeneration == state.Generation &&
                legacyRequested == state.NormalizedIdentities.Count &&
                legacyMatched == legacyRequested &&
                legacyRemoved == legacyRequested;
            return new DesktopFenceMemberViewApplyResult(
                complete,
                legacyGeneration,
                legacyRequested,
                legacyMatched,
                legacyRemoved,
                legacyExplorerGeneration,
                0,
                [],
                complete ? null : "旧版 DesktopFenceTap 未完整移除全部成员。");
        }

        var missing = parts
            .SkipWhile(part => !string.Equals(part, "missing", StringComparison.OrdinalIgnoreCase))
            .Skip(1)
            .Select(Decode)
            .Where(identity => identity.Length > 0)
            .ToList();
        return new DesktopFenceMemberViewApplyResult(
            false,
            state.Generation,
            state.NormalizedIdentities.Count,
            0,
            0,
            0,
            0,
            missing,
            reply.Trim());
    }

    public static NativeMemberViewStatus ParseStatus(string? reply)
    {
        var parts = reply?.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (parts.Length >= 6 &&
            string.Equals(parts[0], "status", StringComparison.OrdinalIgnoreCase) &&
            Enum.TryParse<NativeMemberViewStatusKind>(parts[1], ignoreCase: true, out var kind) &&
            long.TryParse(parts[2], out var explorerGeneration) &&
            long.TryParse(parts[3], out var viewEpoch) &&
            long.TryParse(parts[4], out var memberGeneration) &&
            int.TryParse(parts[5], out var memberCount))
        {
            return new NativeMemberViewStatus(kind, explorerGeneration, viewEpoch, memberGeneration, memberCount);
        }

        if (string.Equals(reply?.Trim(), "ok", StringComparison.OrdinalIgnoreCase))
        {
            return new NativeMemberViewStatus(NativeMemberViewStatusKind.Legacy, 0, 0, 0, 0);
        }

        return new NativeMemberViewStatus(
            NativeMemberViewStatusKind.Failed,
            0,
            0,
            0,
            0,
            string.IsNullOrWhiteSpace(reply) ? "DesktopFenceTap 未返回成员视图状态。" : reply.Trim());
    }

    public static string Encode(string value) =>
        Convert.ToHexString(Encoding.UTF8.GetBytes(value));

    private static string Decode(string value)
    {
        try
        {
            return Encoding.UTF8.GetString(Convert.FromHexString(value));
        }
        catch
        {
            return string.Empty;
        }
    }
}
