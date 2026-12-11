using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using Microsoft.Xna.Framework.Graphics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Menus;

public class TestProxy : DispatchProxy
{
    private Func<MethodInfo, object[], object> handler;
    internal static object Make(Type type, Func<MethodInfo, object[], object> invoke)
    {
        var proxy = (TestProxy)typeof(DispatchProxy).GetMethod(nameof(Create))!
            .MakeGenericMethod(type, typeof(TestProxy)).Invoke(null, null)!;
        proxy.handler = invoke;
        return proxy;
    }
    protected override object Invoke(MethodInfo method, object[] args) => handler(method, args);
}

internal static class Program
{
    public static int Main(string[] args)
    {
        string game = args[0];
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            foreach (string directory in new[] { game, Path.Combine(game, "smapi-internal") })
            {
                string path = Path.Combine(directory, name.Name + ".dll");
                if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
            }
            return null;
        };
        try
        {
            AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Stardew Valley.dll"));
            AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "StardewModdingAPI.dll"));
            Assembly.GetExecutingAssembly().GetType("OfflineProbe", true)!
                .GetMethod("Run", BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, new object[] { args[1] });
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}

internal static class OfflineProbe
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static SButton activeButton;
    private static bool questBoard;
    private static Type mapPageType;
    private static string root;
    private static readonly List<(string Name, object[] Args)> menuCalls = new();
    private static readonly List<(string Name, Delegate Handler)> subscriptions = new();
    private static readonly List<string> writes = new();

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Run(string package)
    {
        root = package;
        var manifest = JObject.Parse(File.ReadAllText(Path.Combine(root, "manifest.json")));
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(root, (string)manifest["EntryDll"]!));
        var entries = asm.GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(Mod))).ToArray();
        Assert(entries.Length == 1 && entries[0].FullName == "NPCMapLocations.ModEntry", "Single manifest and SMAPI entry");
        Assert(asm.GetType("UIInfoSuite2.UIElements.LocationOfTownsfolk") == null, "Exactly one map marker implementation");
        Assert(Environment.Version.Major == 6, "Matches the installed game's .NET runtime family");

        var game = (Game1)RuntimeHelpers.GetUninitializedObject(typeof(Game1));
        Field(typeof(Game1), "game1").SetValue(null, game);
        var location = new GameLocation();
        Field(typeof(GameLocation), "name").GetValue(location)!.GetType().GetProperty("Value")!
            .SetValue(Field(typeof(GameLocation), "name").GetValue(location), "Town");
        Field(typeof(Game1), "instanceGameLocation").SetValue(game, location);
        var farmer = (Farmer)RuntimeHelpers.GetUninitializedObject(typeof(Farmer));
        var farmerLocation = Field(typeof(Character), "currentLocationRef");
        farmerLocation.SetValue(farmer, Activator.CreateInstance(farmerLocation.FieldType, true));
        Field(typeof(Game1), "_player").SetValue(null, farmer);
        typeof(Context).GetProperty(nameof(Context.IsWorldReady), Any)!.SetValue(null, true);

        var mod = (Mod)Activator.CreateInstance(entries[0])!;
        var jsonType = Assembly.Load("SMAPI.Toolkit").GetType("StardewModdingAPI.Toolkit.Serialization.JsonHelper", true)!;
        var json = Activator.CreateInstance(jsonType, true);
        var jsonSettings = (JsonSerializerSettings)jsonType.GetProperty("JsonSettings", Any)!.GetValue(json)!;
        var keybindConverter = typeof(Mod).Assembly.GetType("StardewModdingAPI.Framework.Serialization.KeybindConverter", true)!;
        jsonSettings.Converters.Add((JsonConverter)Activator.CreateInstance(keybindConverter, true)!);
        MethodInfo deserialize = jsonType.GetMethod("Deserialize")!;
        object Read(string path, Type type) => File.Exists(path)
            ? deserialize.MakeGenericMethod(type).Invoke(json, new object[] { File.ReadAllText(path) })!
            : null!;
        var zh = JObject.Parse(File.ReadAllText(Path.Combine(root, "i18n", "zh.json")));
        var fallback = JObject.Parse(File.ReadAllText(Path.Combine(root, "i18n", "default.json")));
        var translation = typeof(Translation).GetConstructor(Any, null, new[] { typeof(string), typeof(string), typeof(string) }, null)!;
        object Service(Type type, Func<MethodInfo, object[], object> callback) => TestProxy.Make(type, callback);
        var monitor = (IMonitor)Service(typeof(IMonitor), (_, _) => null!);
        var modManifest = (IManifest)Service(typeof(IManifest), (m, a) =>
            m.Name == "get_UniqueID" ? (string)manifest["UniqueID"]! : null!);

        var helper = (IModHelper)Service(typeof(IModHelper), (m, a) => m.Name switch
        {
            "get_DirectoryPath" => root,
            "get_Translation" => Service(m.ReturnType, (t, b) => t.Name == "Get"
                ? translation.Invoke(new object[] { "zh", b[0], (string)(zh[(string)b[0]] ?? fallback[(string)b[0]])! })
                : null!),
            "get_Data" => Service(m.ReturnType, (d, b) =>
            {
                if (d.Name == "ReadJsonFile") return Read(Path.Combine(root, (string)b[0]), d.GetGenericArguments()[0]);
                if (d.Name == "WriteJsonFile") writes.Add((string)b[0]);
                return null!;
            }),
            "get_Events" => Service(m.ReturnType, (category, _) => Service(category.ReturnType, (evt, b) =>
            {
                if (evt.Name.StartsWith("add_")) subscriptions.Add((evt.Name.Substring(4), (Delegate)b[0]));
                if (evt.Name.StartsWith("remove_")) subscriptions.Remove((evt.Name.Substring(7), (Delegate)b[0]));
                return null!;
            })),
            "get_ModRegistry" => Service(m.ReturnType, (r, b) => r.Name switch
            {
                "GetApi" when b[0] as string == "spacechase0.GenericModConfigMenu" =>
                    Service(r.ReturnType, (menu, c) => { menuCalls.Add((menu.Name, c)); return null!; }),
                "GetApi" => null!,
                "IsLoaded" => false,
                _ => null!
            }),
            "get_ConsoleCommands" => Service(m.ReturnType, (_, _) => null!),
            "get_Input" => Service(m.ReturnType, (i, _) => i.ReturnType == typeof(bool) ? false : null!),
            "get_Reflection" => Service(m.ReturnType, (reflect, b) =>
            {
                object target = b[0];
                FieldInfo field = Field(target.GetType(), (string)b[1]);
                return Service(reflect.ReturnType, (get, trigger) =>
                {
                    if (get.Name == "GetValue") return field.GetValue(target)!;
                    if (get.Name == "SetValue") field.SetValue(target, trigger[0]);
                    return null!;
                });
            }),
            "ReadConfig" => Read(Path.Combine(root, "config.json"), m.GetGenericArguments()[0]),
            "WriteConfig" => RecordMapWrite(),
            _ => throw new InvalidOperationException("Unexpected fixture member " + m.Name)
        });
        object RecordMapWrite() { writes.Add("config.json"); return null!; }

        typeof(Mod).GetProperty("Helper", Any)!.SetValue(mod, helper);
        typeof(Mod).GetProperty("Monitor", Any)!.SetValue(mod, monitor);
        typeof(Mod).GetProperty("ModManifest", Any)!.SetValue(mod, modManifest);
        mod.Entry(helper);
        Assert(new[] { "NPCMapLocations.ModEntry", "UIInfoSuite2.ModEntry" }.All(type =>
            new[] { "GameLaunched", "SaveLoaded" }.All(name => subscriptions.Any(s =>
                s.Name == name && s.Handler.Method.DeclaringType?.FullName == type))),
            "Map and HUD are initialized by the single entry");

        Type entry = entries[0];
        var config = Field(entry, "Config").GetValue(null)!;
        var hud = Field(entry, "Hud").GetValue(mod)!;
        Type hudType = hud.GetType();
        var hudConfig = Field(hudType, "_modConfig").GetValue(null)!;
        Assert(Key(config, "MenuKey").Contains(SButton.Tab) && Key(config, "TooltipKey").Contains(SButton.Space) &&
            Key(config, "MinimapToggleKey").Contains(SButton.OemPipe), "Map hotkeys transferred from existing config");
        Assert(Key(hudConfig, "OpenCalendarKeybind").Contains(SButton.B) &&
            Key(hudConfig, "OpenQuestBoardKeybind").Contains(SButton.H) &&
            Key(hudConfig, "ShowOneRange").Contains(SButton.LeftControl), "Calendar, quest and range hotkeys transferred");

        var harmony = new Harmony("StoneOne.ValleyOfflineFixture");
        var graphicsField = Field(typeof(Game1), "graphics");
        graphicsField.SetValue(null, RuntimeHelpers.GetUninitializedObject(graphicsField.FieldType));
        Patch(harmony, graphicsField.FieldType.GetProperty("GraphicsDevice")!.GetMethod!, nameof(GraphicsFixture));
        Patch(harmony, typeof(GraphicsDevice).GetProperty("DisplayMode")!.GetMethod!, nameof(DisplayFixture));
        try { Invoke(entry, mod, "RegisterConfigMenu"); }
        catch
        {
            Console.Error.WriteLine("Config API calls: " + string.Join(", ", menuCalls.Select(c => c.Name)));
            Console.Error.WriteLine("World ready: " + Context.IsWorldReady);
            throw;
        }
        Assert(menuCalls.Count(c => c.Name == "Register") == 1, "One combined Generic Mod Config Menu entry");
        Assert(menuCalls.Count(c => c.Name == "AddKeybindList") == 7, "All seven configurable keybinds reachable from it");
        ((Action)menuCalls.Single(c => c.Name == "Register").Args[2])();
        Assert(writes.Contains("config.json") && writes.Contains("hud-config.json"), "Combined settings save both sections");
        Assert(File.Exists(Path.Combine(root, "assets", "LevelUp.wav")) &&
            File.Exists(Path.Combine(root, "assets", "buildings.png")) &&
            File.Exists(Path.Combine(root, "assets", "data.json")), "Both sets of runtime assets are packaged");

        Patch(harmony, typeof(KeybindList).GetMethod(nameof(KeybindList.JustPressed))!, nameof(PressFixture));
        Patch(harmony, typeof(Billboard).GetConstructor(new[] { typeof(bool) })!, nameof(BillboardFixture));
        Patch(harmony, typeof(Game1).GetMethod(nameof(Game1.RefreshQuestOfTheDay))!, nameof(SkipOriginal));
        Patch(harmony, typeof(Game1).GetProperty("activeClickableMenu", Any)!.SetMethod!, nameof(MenuFixture));
        var buttons = (StardewModdingAPI.Events.ButtonsChangedEventArgs)RuntimeHelpers
            .GetUninitializedObject(typeof(StardewModdingAPI.Events.ButtonsChangedEventArgs));
        activeButton = SButton.OemPipe;
        bool previousMinimap = (bool)config.GetType().GetProperty("ShowMinimap")!.GetValue(config)!;
        Invoke(entry, mod, "OnButtonsChanged", null, buttons);
        Assert((bool)config.GetType().GetProperty("ShowMinimap")!.GetValue(config)! != previousMinimap,
            "Map minimap shortcut runs the shipped toggle");

        activeButton = SButton.B;
        Invoke(hudType, null, "HandleCalendarAndQuestKeyBindings", helper);
        Assert(Game1.activeClickableMenu is Billboard && !questBoard, "B selects the actual calendar constructor");
        Field(typeof(Game1), "_activeClickableMenu").SetValue(null, null);
        activeButton = SButton.H;
        Invoke(hudType, null, "HandleCalendarAndQuestKeyBindings", helper);
        Assert(Game1.activeClickableMenu is Billboard && questBoard, "H selects the actual quest-board constructor");
        Field(typeof(Game1), "_activeClickableMenu").SetValue(null, null);

        var menu = (GameMenu)RuntimeHelpers.GetUninitializedObject(typeof(GameMenu));
        menu.currentTab = GameMenu.mapTab;
        var pages = new List<IClickableMenu>(new IClickableMenu[GameMenu.mapTab + 1]);
        Field(typeof(GameMenu), "pages").SetValue(menu, pages);
        Field(typeof(Game1), "_activeClickableMenu").SetValue(null, menu);
        mapPageType = asm.GetType("NPCMapLocations.Framework.Menus.ModMapPage", true)!;
        harmony.Patch(entry.GetMethod("CreateMapPage", Any, null, new[] { typeof(IClickableMenu) }, null)!,
            prefix: new HarmonyMethod(typeof(OfflineProbe).GetMethod(nameof(MapPageFixture), Any)!.MakeGenericMethod(mapPageType)));
        Invoke(entry, mod, "OpenModMap");
        Assert(pages[GameMenu.mapTab]?.GetType() == mapPageType, "The real map route installs the NPC map page");
        int tooltipMode = (int)config.GetType().GetProperty("NameTooltipMode")!.GetValue(config)!;
        activeButton = SButton.Space;
        Invoke(entry, mod, "OnButtonsChanged", null, buttons);
        Assert((int)config.GetType().GetProperty("NameTooltipMode")!.GetValue(config)! != tooltipMode, "Space cycles map tooltip mode");
    }

    private static IEnumerable<SButton> Key(object config, string name) =>
        ((KeybindList)config.GetType().GetProperty(name)!.GetValue(config)!).Keybinds.SelectMany(k => k.Buttons);

    private static void Assert(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }

    private static FieldInfo Field(Type type, string name) => type.GetField(name, Any)
        ?? throw new MissingFieldException(type.FullName, name);

    private static object Invoke(Type type, object target, string name, params object[] args) =>
        type.GetMethod(name, Any)!.Invoke(target, args)!;

    private static void Patch(Harmony harmony, MethodBase target, string prefix) =>
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(OfflineProbe), prefix));

    private static bool PressFixture(KeybindList __instance, ref bool __result)
    {
        __result = __instance.Keybinds.Any(k => k.Buttons.SequenceEqual(new[] { activeButton }));
        return false;
    }

    private static bool BillboardFixture(bool __0)
    {
        questBoard = __0;
        return false;
    }

    private static bool SkipOriginal() => false;

    private static bool GraphicsFixture(ref GraphicsDevice __result)
    {
        __result = (GraphicsDevice)RuntimeHelpers.GetUninitializedObject(typeof(GraphicsDevice));
        return false;
    }

    private static bool DisplayFixture(ref DisplayMode __result)
    {
        __result = (DisplayMode)Activator.CreateInstance(typeof(DisplayMode), Any, null,
            new object[] { 1280, 720, SurfaceFormat.Color }, null)!;
        return false;
    }

    private static bool MenuFixture(IClickableMenu __0)
    {
        Field(typeof(Game1), "_activeClickableMenu").SetValue(null, __0);
        return false;
    }

    private static bool MapPageFixture<T>(ref T __result) where T : class
    {
        __result = (T)RuntimeHelpers.GetUninitializedObject(mapPageType);
        return false;
    }
}
