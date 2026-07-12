namespace DesktopBeautifier.Services;

public static class NativeFenceInputRouting
{
    public static bool IsMemberSlotPoint(
        IEnumerable<NativeFenceMemberPlacement> placements,
        int screenX,
        int screenY) => placements.Any(member =>
            screenX >= member.SlotLeft && screenX < member.SlotRight &&
            screenY >= member.SlotTop && screenY < member.SlotBottom);
}
