using System;
using System.Linq;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;

namespace ValleyGuide;

public sealed class WarpApi
{
    private readonly Func<WarpDestination, string> warp;

    internal WarpApi(Func<WarpDestination, string> warp)
    {
        this.warp = warp;
    }

    public (string Label, string LocationName, Point Tile, bool Unlocked)[] GetDestinations()
    {
        if (!Context.IsWorldReady)
            return Array.Empty<(string, string, Point, bool)>();

        return WarpDestination.All.Select(destination =>
        {
            var location = Game1.getLocationFromName(destination.LocationName);
            return (destination.Label, destination.LocationName, destination.GetAnchor(location),
                !destination.RequiresMines || FarmReader.AreMinesOpen);
        }).ToArray();
    }

    // The index is the destination's position in GetDestinations. Null means the warp was started.
    public string WarpTo(int index) =>
        index >= 0 && index < WarpDestination.All.Length
            ? warp(WarpDestination.All[index])
            : "这个传送点不可用。";
}
