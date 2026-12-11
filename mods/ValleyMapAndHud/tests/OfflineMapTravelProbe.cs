using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using StardewValley.WorldMaps;

internal static class Program
{
    private static int Main(string[] args)
    {
        string game = args[0];
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            foreach (string directory in new[] { game, Path.Combine(game, "smapi-internal") })
            {
                string path = Path.Combine(directory, name.Name + ".dll");
                if (File.Exists(path))
                    return context.LoadFromAssemblyPath(path);
            }
            return null;
        };
        try
        {
            AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Stardew Valley.dll"));
            AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "StardewModdingAPI.dll"));
            Assembly.GetExecutingAssembly().GetType("TravelProbe", true)
                .GetMethod("TestTravel", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, args.Cast<object>().ToArray());
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}

public class TestMonitor : DispatchProxy
{
    protected override object Invoke(MethodInfo method, object[] args) =>
        throw new InvalidOperationException(args.FirstOrDefault()?.ToString() ?? method.Name);
}

internal static class TravelProbe
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static (string Location, Point Tile)? warp;
    private static int normalClicks;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void TestTravel(string game, string map, string guide)
    {
        var mapAssembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(map, "ValleyMapAndHud.dll"));
        var guideAssembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(guide, "ValleyGuide.dll"));
        Type pageType = mapAssembly.GetType("NPCMapLocations.Framework.Menus.ModMapPage", true);
        Type overlayType = mapAssembly.GetType("NPCMapLocations.Framework.Menus.MapTravelOverlay", true);
        Type contract = mapAssembly.GetType("NPCMapLocations.Framework.IValleyGuideWarpApi", true);
        Type mapEntry = mapAssembly.GetType("NPCMapLocations.ModEntry", true);
        Type locationUtil = mapAssembly.GetType("Bouhm.Shared.Locations.LocationUtil", true);
        Field(mapEntry, "LocationUtil").SetValue(null, Activator.CreateInstance(locationUtil, new object[] { null }));
        var mod = (Mod)Activator.CreateInstance(guideAssembly.GetType("ValleyGuide.ModEntry", true));
        typeof(Mod).GetProperty("Monitor", Any).SetValue(mod, DispatchProxy.Create<IMonitor, TestMonitor>());

        var factoryType = typeof(Mod).Assembly.GetType("StardewModdingAPI.Framework.Reflection.InterfaceProxyFactory", true);
        var factory = Activator.CreateInstance(factoryType, nonPublic: true);
        var api = factoryType.GetMethod("CreateProxy", Any).MakeGenericMethod(contract)
            .Invoke(factory, new[] { mod.GetApi(), "StoneOne.ValleyGuide", "Bouhm.NPCMapLocations" });
        var destinationsMethod = contract.GetMethod("GetDestinations");
        Assert(((Array)destinationsMethod.Invoke(api, null)).Length == 0, "The real SMAPI proxy binds both mods without a loaded save");

        SetupGame(game);
        var destinations = ((ValueTuple<string, string, Point, bool>[])destinationsMethod.Invoke(api, null));
        Assert(destinations.Length == 9 && destinations.Select(d => d.Item1).Distinct().Count() == 9,
            "The map reads the nine existing destinations from the F7 Mod");
        Assert(destinations.Count(d => !d.Item4) == 1 && destinations.Single(d => !d.Item4).Item1 == "矿洞入口",
            "A new save keeps only the mine destination locked");

        var harmony = new Harmony("StoneOne.OfflineMapTravel");
        harmony.Patch(typeof(Game1).GetMethod("warpFarmer", new[] { typeof(string), typeof(int), typeof(int), typeof(int) }),
            prefix: new HarmonyMethod(typeof(TravelProbe), nameof(RecordWarp)));
        harmony.Patch(typeof(Game1).GetProperty("activeClickableMenu", Any).SetMethod,
            prefix: new HarmonyMethod(typeof(TravelProbe), nameof(SetMenu)));
        harmony.Patch(typeof(MapPage).GetMethod("receiveLeftClick"),
            prefix: new HarmonyMethod(typeof(TravelProbe), nameof(RecordNormalClick)));
        harmony.Patch(typeof(GameLocation).GetMethod(nameof(GameLocation.IsTileOccupiedBy)),
            prefix: new HarmonyMethod(typeof(TravelProbe), nameof(OccupiedTileFixture)));

        var menu = (GameMenu)RuntimeHelpers.GetUninitializedObject(typeof(GameMenu));
        var page = (IClickableMenu)RuntimeHelpers.GetUninitializedObject(pageType);
        var overlay = Activator.CreateInstance(overlayType, api);
        var bounds = new Rectangle(44, 25, 1200, 720);
        var valley = WorldMapManager.GetMapRegions().Single(r => r.Id == "Valley");
        Field(typeof(MapPage), "mapRegion").SetValue(page, valley);
        Field(typeof(MapPage), "mapBounds").SetValue(page, bounds);
        Field(pageType, "TravelOverlay").SetValue(page, overlay);
        menu.currentTab = GameMenu.mapTab;
        var pages = new List<IClickableMenu>(new IClickableMenu[GameMenu.mapTab + 1]);
        pages[GameMenu.mapTab] = page;
        Field(typeof(GameMenu), "pages").SetValue(menu, pages);
        Field(typeof(GameMenu), "tabs").SetValue(menu, new List<ClickableComponent>());
        Game1.activeClickableMenu = menu;

        Point toggle = ((Rectangle)overlayType.GetMethod("GetButtonBounds", Any).Invoke(null, new object[] { bounds })).Center;
        menu.receiveLeftClick(5, 5);
        Assert(normalClicks == 1 && warp is null, "Normal map clicks perform the original action before travel is enabled");
        menu.receiveLeftClick(toggle.X, toggle.Y);
        var pins = ((Array)Field(overlayType, "Pins").GetValue(overlay)).Cast<object>().ToArray();
        Assert(pins.Length == 9 && normalClicks == 1 && warp is null,
            "The travel button projects all nine pins through the real world map data");

        Point Position(object pin) => ((Vector2)overlayType.GetMethod("GetPinPosition", Any)
            .Invoke(null, new[] { pin, (object)bounds })).ToPoint();
        int Index(object pin) => (int)pin.GetType().GetProperty("Index").GetValue(pin);
        Assert(pins.Select(Position).Distinct().Count() == 9 &&
            pins.All(pin => bounds.Contains(Position(pin)) &&
                ReferenceEquals(overlayType.GetMethod("GetPinAt", Any).Invoke(overlay, new object[] { Position(pin), bounds }), pin)),
            "Every pin is visible on the Valley map and is selectable at its own position");

        Point locked = Position(pins.Single(p => !destinations[Index(p)].Item4));
        menu.receiveLeftClick(locked.X, locked.Y);
        Assert(warp is null && ReferenceEquals(Game1.activeClickableMenu, menu) &&
            Field(overlayType, "Failure").GetValue(overlay).ToString().Contains("第 5 天"),
            "Clicking the locked mine preserves the menu and explains the unlocking date");

        var town = pins.First(p => destinations[Index(p)].Item2 == "Town");
        Point townClick = Position(town);
        Game1.player.CanMove = false;
        menu.receiveLeftClick(townClick.X, townClick.Y);
        Assert(warp is null && ReferenceEquals(Game1.activeClickableMenu, menu),
            "The map respects the original movement guard");
        Game1.player.CanMove = true;
        menu.receiveLeftClick(townClick.X, townClick.Y);
        Assert(warp is { } entered && entered.Location == "Town" && Game1.activeClickableMenu is null &&
            entered.Tile != destinations[Index(town)].Item3 &&
            Game1.getLocationFromName("Town").isTilePassable(entered.Tile.ToVector2()),
            "Clicking a pin avoids the occupied tile and closes the map after the original warp starts");

        warp = null;
        Game1.activeClickableMenu = menu;
        menu.receiveLeftClick(toggle.X, toggle.Y);
        menu.receiveLeftClick(townClick.X, townClick.Y);
        Assert(warp is null && normalClicks == 2 && ReferenceEquals(Game1.activeClickableMenu, menu),
            "Turning travel off restores regular map clicks at the same location");

        Game1.dayOfMonth = 5;
        menu.receiveLeftClick(toggle.X, toggle.Y);
        var unlockedPins = ((Array)Field(overlayType, "Pins").GetValue(overlay)).Cast<object>().ToArray();
        Assert(unlockedPins.All(pin => (bool)pin.GetType().GetProperty("Unlocked").GetValue(pin)),
            "The mine pin becomes available after the original unlock date");
        foreach (object pin in unlockedPins)
        {
            Game1.activeClickableMenu = menu;
            warp = null;
            Point point = Position(pin);
            menu.receiveLeftClick(point.X, point.Y);
            var destination = destinations[Index(pin)];
            Assert(warp is { } chosen && chosen.Location == destination.Item2 && Game1.activeClickableMenu is null,
                $"Map can select and safely dispatch to {destination.Item1}");
        }
    }

    private static void SetupGame(string game)
    {
        Game1.content = new LocalizedContentManager(new GameServiceContainer(), Path.Combine(game, "Content"));
        var instance = (Game1)RuntimeHelpers.GetUninitializedObject(typeof(Game1));
        Field(typeof(Game1), "game1").SetValue(null, instance);
        var locations = new List<GameLocation>();
        foreach (string name in new[] { "Farm", "BusStop", "Forest", "Town", "Mountain", "Beach" })
        {
            GameLocation location = name == "Farm" ? new Farm() : new GameLocation();
            AssignNetValue(location, Field(typeof(GameLocation), "name"), name);
            Field(typeof(GameLocation), "map").SetValue(location, Game1.content.Load<xTile.Map>("Maps\\" + name));
            var farmers = Field(typeof(GameLocation), "farmers");
            farmers.SetValue(location, Activator.CreateInstance(farmers.FieldType, location));
            locations.Add(location);
        }
        Field(typeof(Game1), "_locations").SetValue(instance, locations);
        Field(typeof(Game1), "instanceGameLocation").SetValue(instance, locations[0]);
        var screenFade = Field(typeof(Game1), "screenFade");
        screenFade.SetValue(null, RuntimeHelpers.GetUninitializedObject(screenFade.FieldType));
        var player = (Farmer)RuntimeHelpers.GetUninitializedObject(typeof(Farmer));
        var mineLevel = Field(typeof(Farmer), "netDeepestMineLevel");
        mineLevel.SetValue(player, Activator.CreateInstance(mineLevel.FieldType, true));
        var usingTool = Field(typeof(Farmer), "usingTool");
        usingTool.SetValue(player, Activator.CreateInstance(usingTool.FieldType, true));
        var locationRef = Field(typeof(Character), "currentLocationRef");
        locationRef.SetValue(player, Activator.CreateInstance(locationRef.FieldType, true));
        player.CanMove = true;
        Field(typeof(Game1), "_player").SetValue(null, player);
        typeof(Context).GetProperty(nameof(Context.IsWorldReady), Any).SetValue(null, true);
        Game1.year = 1;
        Game1.dayOfMonth = 1;
        Game1.season = Season.Spring;
        Game1.uiViewport = new xTile.Dimensions.Rectangle(0, 0, 1280, 768);
        WorldMapManager.ReloadData();
    }

    private static FieldInfo Field(Type owner, string name) =>
        owner.GetField(name, Any) ?? throw new MissingFieldException(owner.FullName, name);

    private static void AssignNetValue(object owner, FieldInfo field, object value) =>
        field.FieldType.GetProperty("Value").SetValue(field.GetValue(owner), value);

    private static bool RecordWarp(string __0, int __1, int __2)
    {
        warp = (__0, new Point(__1, __2));
        return false;
    }

    private static bool SetMenu(IClickableMenu __0)
    {
        Field(typeof(Game1), "_activeClickableMenu").SetValue(null, __0);
        return false;
    }

    private static bool RecordNormalClick()
    {
        normalClicks++;
        return false;
    }

    private static bool OccupiedTileFixture(GameLocation __instance, Vector2 tile, ref bool __result)
    {
        __result = __instance.Name == "Town" && tile == new Vector2(43, 58);
        return false;
    }

    private static void Assert(bool pass, string detail)
    {
        if (!pass)
            throw new InvalidOperationException(detail);
        Console.WriteLine("PASS " + detail);
    }
}
