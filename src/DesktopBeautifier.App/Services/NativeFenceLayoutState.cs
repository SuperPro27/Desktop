using System.Text;

namespace DesktopBeautifier.Services;

public sealed record NativeFenceContentBounds(
    string FenceId,
    int Left,
    int Top,
    int Right,
    int Bottom);

public sealed record NativeFenceMemberPlacement(
    string ShellIdentity,
    string FenceId,
    int ManualOrder,
    int X,
    int Y,
    int SlotLeft,
    int SlotTop,
    int SlotRight,
    int SlotBottom);

public sealed record NativeDesktopLoosePlacement(
    string ShellIdentity,
    int X,
    int Y);

public sealed record NativeFenceLayoutState(
    long Generation,
    IReadOnlyList<NativeFenceContentBounds> Fences,
    IReadOnlyList<NativeFenceMemberPlacement> Members,
    IReadOnlyList<NativeDesktopLoosePlacement>? LooseItems = null)
{
    public IReadOnlyList<NativeDesktopLoosePlacement> EffectiveLooseItems => LooseItems ?? [];
    public int PlacementCount => Members.Count + EffectiveLooseItems.Count;
}

public sealed record NativeFenceApplyResult(
    bool Succeeded,
    long Generation,
    int RequestedCount,
    int MatchedCount,
    int PositionedCount,
    string? Error = null)
{
    public static NativeFenceApplyResult Failure(long generation, int requestedCount, string error) =>
        new(false, generation, requestedCount, 0, 0, error);
}

public static class NativeFenceLayoutStateSerializer
{
    public static IReadOnlyList<string> Serialize(NativeFenceLayoutState state)
    {
        var lines = new List<string> { $"V\t3\t{state.Generation}" };
        lines.AddRange(state.Fences.Select(fence => string.Join('\t',
            "F",
            Encode(fence.FenceId),
            fence.Left,
            fence.Top,
            fence.Right,
            fence.Bottom)));
        lines.AddRange(state.Members.Select(member => string.Join('\t',
            "M",
            Encode(member.ShellIdentity),
            Encode(member.FenceId),
            member.ManualOrder,
            member.X,
            member.Y,
            member.SlotLeft,
            member.SlotTop,
            member.SlotRight,
            member.SlotBottom)));
        lines.AddRange(state.EffectiveLooseItems.Select(item => string.Join('\t',
            "L",
            Encode(item.ShellIdentity),
            item.X,
            item.Y)));
        return lines;
    }

    public static NativeFenceApplyResult ParseReply(string reply, NativeFenceLayoutState state)
    {
        var parts = reply.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 5 &&
            string.Equals(parts[0], "ok", StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(parts[1], out var generation) &&
            int.TryParse(parts[2], out var requested) &&
            int.TryParse(parts[3], out var matched) &&
            int.TryParse(parts[4], out var positioned))
        {
            return new NativeFenceApplyResult(
                generation == state.Generation && requested == state.PlacementCount && matched == requested && positioned == requested,
                generation,
                requested,
                matched,
                positioned,
                matched == requested && positioned == requested ? null : "Explorer 未定位全部分区成员。");
        }

        return NativeFenceApplyResult.Failure(state.Generation, state.PlacementCount, reply.Trim());
    }

    private static string Encode(string value) =>
        Convert.ToHexString(Encoding.UTF8.GetBytes(value));
}
