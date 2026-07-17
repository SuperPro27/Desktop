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
    IReadOnlyList<string> MissingIdentities,
    string? Error = null)
{
    public static DesktopFenceMemberViewApplyResult Failure(
        long generation,
        int requestedCount,
        string error) =>
        new(false, generation, requestedCount, 0, 0, 0, [], error);
}

public interface IDesktopFenceMemberViewHost : IDisposable
{
    bool IsActive { get; }
    string? LastError { get; }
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
        if (parts.Length >= 6 &&
            string.Equals(parts[0], "ok", StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(parts[1], out var generation) &&
            int.TryParse(parts[2], out var requested) &&
            int.TryParse(parts[3], out var matched) &&
            int.TryParse(parts[4], out var removed) &&
            long.TryParse(parts[5], out var explorerGeneration))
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
                [],
                complete ? null : "Explorer 未完整移除全部分区成员。" );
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
            missing,
            reply.Trim());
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
