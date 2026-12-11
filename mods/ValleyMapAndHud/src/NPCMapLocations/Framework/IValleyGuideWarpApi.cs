using Microsoft.Xna.Framework;

namespace NPCMapLocations.Framework;

public interface IValleyGuideWarpApi
{
    (string Label, string LocationName, Point Tile, bool Unlocked)[] GetDestinations();

    // The index is the destination's position in GetDestinations. Null means the warp was started.
    string? WarpTo(int index);
}
