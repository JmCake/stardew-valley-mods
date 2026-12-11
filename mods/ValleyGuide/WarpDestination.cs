using System;
using Microsoft.Xna.Framework;
using StardewValley;

namespace ValleyGuide;

internal sealed record WarpDestination(string Label, string LocationName, Point Anchor, bool RequiresMines = false)
{
    internal static readonly WarpDestination[] All =
    {
        new("农舍门口", "Farm", Point.Zero),
        new("巴士站", "BusStop", new(15, 17)),
        new("玛妮牧场外", "Forest", new(90, 17)),
        new("镇中心广场", "Town", new(43, 58)),
        new("镇西南住宅区", "Town", new(16, 90)),
        new("镇东铁匠铺外", "Town", new(94, 83)),
        new("木匠店外", "Mountain", new(12, 27)),
        new("矿洞入口", "Mountain", new(54, 6), RequiresMines: true),
        new("海滩码头", "Beach", new(30, 35))
    };

    internal Point? FindLandingTile(GameLocation location)
    {
        Point anchor = GetAnchor(location);
        for (int distance = 0; distance <= 4; distance++)
        {
            for (int dx = -distance; dx <= distance; dx++)
            {
                int dy = distance - Math.Abs(dx);
                var south = new Point(anchor.X + dx, anchor.Y + dy);
                if (CanLand(location, south)) return south;

                var north = new Point(anchor.X + dx, anchor.Y - dy);
                if (dy > 0 && CanLand(location, north)) return north;
            }
        }
        return null;
    }

    internal Point GetAnchor(GameLocation location) =>
        location is Farm farm ? farm.GetMainFarmHouseEntry() : Anchor;

    private static bool CanLand(GameLocation location, Point tile)
    {
        Vector2 position = tile.ToVector2();
        int size = Game1.tileSize;
        var center = new Rectangle(tile.X * size + size / 4, tile.Y * size + size / 4, size / 2, size / 2);
        return location.isTileOnMap(tile) && location.isTilePassable(position) &&
            !location.isWaterTile(tile.X, tile.Y) &&
            !location.IsTileOccupiedBy(position, ignorePassables: CollisionMask.Flooring | CollisionMask.TerrainFeatures) &&
            location.isCollidingWithWarpOrDoor(center, Game1.player) == null;
    }
}
