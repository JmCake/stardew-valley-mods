using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Newtonsoft.Json;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;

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
                if (File.Exists(path)) return context.LoadFromAssemblyPath(path);
            }
            return null;
        };
        try
        {
            AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "Stardew Valley.dll"));
            AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(game, "StardewModdingAPI.dll"));
            Assembly.GetExecutingAssembly().GetType("PlanProbe", true)!
                .GetMethod("Run", BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, new object[] { args[1], args.Length > 2 ? args[2] : null });
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}

public class PlanProxy : DispatchProxy
{
    private Func<MethodInfo, object[], object> handler;
    internal static object Make(Type type, Func<MethodInfo, object[], object> invoke)
    {
        var proxy = (PlanProxy)typeof(DispatchProxy).GetMethod(nameof(Create))!
            .MakeGenericMethod(type, typeof(PlanProxy)).Invoke(null, null)!;
        proxy.handler = invoke;
        return proxy;
    }
    protected override object Invoke(MethodInfo method, object[] args) => handler(method, args);
}

internal static class PlanProbe
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private static object farmDay;
    private static SButton pressed;

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Run(string package, string legacyConfig)
    {
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(package, "ValleyGuide.dll"));
        var type = asm.GetType("ValleyGuide.ModEntry", true)!;
        Assert(Environment.Version.Major == 6, "Test uses the game's .NET runtime family");
        Assert(asm.GetTypes().Count(t => !t.IsAbstract && t.IsSubclassOf(typeof(Mod))) == 1, "One SMAPI entry for both F7 and F8");

        var cardType = asm.GetType("ValleyGuide.Card", true)!;
        var priority = asm.GetType("ValleyGuide.TaskPriority", true)!;
        object Card(string id, string title, string area, string rank, string person = null) =>
            Activator.CreateInstance(cardType, Any, null,
                new object[] { id, title, "路线", "详情", area, Enum.Parse(priority, rank), person }, null)!;
        var farmDayType = asm.GetType("ValleyGuide.FarmDay", true)!;
        farmDay = Activator.CreateInstance(farmDayType)!;
        Set(farmDay, "Location", "Farm");
        Set(farmDay, "Time", 1000);
        Set(farmDay, "FurnaceRecipe", true);
        Set(farmDay, "Copper", 20);
        Set(farmDay, "Stone", 25);
        Set(farmDay, "ReadyMachines", 2);
        Set(farmDay, "MineOpen", true);
        Set(farmDay, "Pick", true);
        Set(farmDay, "MineDepth", 15);
        Set(farmDay, "Gift", Card("gift", "同一位村民的礼物", "鹈鹕镇", "Today", "Robin"));
        ((IList)Get(farmDay, "Birthdays")).Add(Card("birthday/Robin", "罗宾的生日", "山区", "Urgent", "Robin"));
        var delivery = Card("deliver/Robin/(O)388", "交付木材", "山区", "Urgent");
        ((IList)Get(farmDay, "Deliveries")).Add(delivery);
        ((IList)Get(farmDay, "Deliveries")).Add(delivery);

        var game = (Game1)RuntimeHelpers.GetUninitializedObject(typeof(Game1));
        typeof(Game1).GetField("game1", Any)!.SetValue(null, game);
        var location = new GameLocation();
        typeof(Game1).GetField("instanceGameLocation", Any)!.SetValue(game, location);
        var player = (Farmer)RuntimeHelpers.GetUninitializedObject(typeof(Farmer));
        typeof(Game1).GetField("_player", Any)!.SetValue(null, player);
        typeof(Context).GetProperty("IsWorldReady", Any)!.SetValue(null, true);
        Game1.displayHUD = true;
        Game1.uiViewport = new xTile.Dimensions.Rectangle(0, 0, 720, 480);
        var glyph = new List<Rectangle> { new Rectangle(0, 0, 15, 24) };
        Game1.smallFont = new SpriteFont(null, glyph, glyph, new List<char> { '?' }, 24, 0,
            new List<Vector3> { new Vector3(0, 15, 0) }, '?');

        Type configType = asm.GetType("ValleyGuide.GuideConfig", true)!;
        var jsonType = Assembly.Load("SMAPI.Toolkit").GetType("StardewModdingAPI.Toolkit.Serialization.JsonHelper", true)!;
        var json = Activator.CreateInstance(jsonType, true);
        var settings = (JsonSerializerSettings)jsonType.GetProperty("JsonSettings", Any)!.GetValue(json)!;
        var converter = typeof(Mod).Assembly.GetType("StardewModdingAPI.Framework.Serialization.KeybindConverter", true)!;
        settings.Converters.Add((JsonConverter)Activator.CreateInstance(converter, true)!);
        string configJson = File.Exists(legacyConfig) ? File.ReadAllText(legacyConfig) : "{}";
        var config = JsonConvert.DeserializeObject(configJson, configType, settings)!;
        var mod = (Mod)Activator.CreateInstance(type)!;
        object writtenConfig = null;
        var helper = (IModHelper)PlanProxy.Make(typeof(IModHelper), (m, arguments) => m.Name switch
        {
            "ReadConfig" => config,
            "WriteConfig" => Save(arguments[0]),
            "get_Events" => PlanProxy.Make(m.ReturnType, (category, _) => PlanProxy.Make(category.ReturnType, (_, _) => null)),
            "get_Input" => PlanProxy.Make(m.ReturnType, (input, _) => input.ReturnType == typeof(bool) ? false : null),
            _ => throw new InvalidOperationException(m.Name)
        });
        object Save(object value) { writtenConfig = value; return null; }
        typeof(Mod).GetProperty("Helper", Any)!.SetValue(mod, helper);
        typeof(Mod).GetProperty("Monitor", Any)!.SetValue(mod, PlanProxy.Make(typeof(IMonitor), (method, values) =>
        {
            if (values.Length > 0) Console.WriteLine(values[0]);
            return null;
        }));
        var manifestProperty = typeof(Mod).GetProperty("ModManifest", Any)!;
        manifestProperty.SetValue(mod, PlanProxy.Make(manifestProperty.PropertyType, (_, _) => "StoneOne.ValleyGuide"));
        mod.Entry(helper);
        Assert((SButton)configType.GetProperty("ToggleKey")!.GetValue(config)! == SButton.F7,
            "The existing F7 binding is preserved");
        var binding = (KeybindList)configType.GetProperty("PlannerKey")!.GetValue(config)!;
        Assert(binding.Keybinds.Any(k => k.Buttons.Contains(SButton.F8)), "F8 is bound in the merged guide");
        Assert(Harmony.GetPatchInfo(typeof(Farmer).GetMethod("getMovementSpeed")!).Owners.Contains("StoneOne.ValleyGuide"),
            "Walking speed is still registered on the real game method");

        var fixtures = new Harmony("StoneOne.ValleyPlanFixture");
        fixtures.Patch(asm.GetType("ValleyGuide.FarmReader")!.GetMethod("Read", Any)!,
            prefix: new HarmonyMethod(typeof(PlanProbe).GetMethod(nameof(ReadFixture), Any)!.MakeGenericMethod(farmDayType)));
        fixtures.Patch(typeof(KeybindList).GetMethod(nameof(KeybindList.JustPressed))!,
            prefix: new HarmonyMethod(typeof(PlanProbe), nameof(KeyFixture)));
        fixtures.Patch(typeof(ButtonPressedEventArgs).GetMethod(nameof(ButtonPressedEventArgs.IsSuppressed), Type.EmptyTypes)!,
            prefix: new HarmonyMethod(typeof(PlanProbe), nameof(UnsuppressedFixture)));
        fixtures.Patch(type.GetProperty("HudVisible", Any)!.GetMethod!,
            prefix: new HarmonyMethod(typeof(PlanProbe), nameof(VisibleHudFixture)));
        fixtures.Patch(type.GetProperty("Today", Any)!.GetMethod!,
            prefix: new HarmonyMethod(typeof(PlanProbe), nameof(DayNumberFixture)));

        pressed = SButton.F8;
        Call(type, mod, "PressPlanner", null, null);
        var screens = Get(mod, "screens");
        var state = screens.GetType().GetProperty("Value")!.GetValue(screens)!;
        var planner = Get(state, "Planner");
        var plan = Get(state, "Plan");
        var rows = (IList)plan.GetType().GetProperty("Rows", Any)!.GetValue(plan)!;
        string[] ids = rows.Cast<object>().Select(Id).ToArray();
        Assert(planner != null, "Real F8 handler opens the planner");
        Assert(ids.Count(id => id == "furnace") == 1 && ids.Count(id => id.StartsWith("deliver/")) == 1 &&
            ids.Contains("machines") && ids.Contains("birthday/Robin") && !ids.Contains("gift"),
            "Duplicate delivery and birthday/gift work is consolidated into one list");
        string route = (string)plan.GetType().GetProperty("Route", Any)!.GetValue(plan)!;
        var stops = route.Split(" → ");
        Assert(stops.Contains("山区") && stops.Contains("农场") && stops.Length == stops.Distinct().Count(),
            "The current plan produces an area-based route without repeated stops");

        var furnace = rows.Cast<object>().Single(card => Id(card) == "furnace");
        Set(planner, "selected", furnace);
        Assert(Click(planner, ((Rectangle)Get(planner, "complete")).Center), "F8 complete button updates the task");
        var available = (IList)plan.GetType().GetProperty("Available", Any)!.GetValue(plan)!;
        Assert(!available.Cast<object>().Any(card => Id(card) == "furnace"), "Completing a task removes it from F7 recommendations");
        var saved = plan.GetType().GetProperty("Progress", Any)!.GetValue(plan)!;
        var roundTrip = JsonConvert.DeserializeObject(JsonConvert.SerializeObject(saved), saved.GetType())!;
        var restoredPlan = Activator.CreateInstance(plan.GetType())!;
        int day = (int)saved.GetType().GetProperty("Day")!.GetValue(saved)!;
        Call(plan.GetType(), restoredPlan, "Begin", day, roundTrip);
        Call(plan.GetType(), restoredPlan, "Refresh", farmDay);
        Assert(Call(plan.GetType(), restoredPlan, "Status", furnace).ToString() == "Completed", "Status survives a save-data round trip");

        var input = (ButtonPressedEventArgs)RuntimeHelpers.GetUninitializedObject(typeof(ButtonPressedEventArgs));
        typeof(ButtonPressedEventArgs).GetField("<Button>k__BackingField", Any)!.SetValue(input, SButton.F7);
        pressed = SButton.F7;
        Call(type, mod, "Press", null, input);
        var guide = Get(state, "Panel");
        var suggestions = (IList)Get(guide, "cards");
        Assert(Get(state, "Planner") == null && !suggestions.Cast<object>().Any(card => Id(card) == "furnace"),
            "The real F7 handler reads the same F8 completion status");

        var speed = configType.GetProperty("WalkingSpeed")!;
        speed.SetValue(config, 1.5f);
        Assert(Click(guide, ((Rectangle)Get(guide, "faster")).Center) &&
            (float)speed.GetValue(config)! == 1.75f && ReferenceEquals(writtenConfig, config),
            "Walking speed control still updates and saves the existing setting");
        Assert(Click(guide, ((Rectangle)Get(guide, "warp")).Center) &&
            ((Array)Get(guide, "destinations")).Length == 9,
            "All nine existing warp destinations remain reachable");

        var restoredRows = (IList)plan.GetType().GetProperty("Rows", Any)!.GetValue(restoredPlan)!;
        var mine = restoredRows.Cast<object>().Single(card => Id(card) == "mine/20");
        var statusType = asm.GetType("ValleyGuide.TaskStatus", true)!;
        Call(plan.GetType(), restoredPlan, "SetStatus", mine, Enum.Parse(statusType, "Completed"));
        Set(farmDay, "MineDepth", 20);
        Call(plan.GetType(), restoredPlan, "Refresh", farmDay);
        restoredRows = (IList)plan.GetType().GetProperty("Rows", Any)!.GetValue(restoredPlan)!;
        Assert(restoredRows.Cast<object>().Count(card => Id(card).StartsWith("mine/")) == 1 &&
            restoredRows.Cast<object>().Any(card => Id(card) == "mine/20"),
            "The completed mine target is not replaced by the next floor in the same plan");
    }

    private static object Get(object obj, string field) => obj.GetType().GetField(field, Any)!.GetValue(obj);
    private static void Set(object obj, string field, object value) => obj.GetType().GetField(field, Any)!.SetValue(obj, value);
    private static string Id(object card) => (string)card.GetType().GetProperty("Id")!.GetValue(card)!;
    private static object Call(Type type, object obj, string method, params object[] args) =>
        type.GetMethod(method, Any)!.Invoke(obj, args);
    private static bool Click(object panel, Point point) => (bool)Call(panel.GetType(), panel, "Click", point)!;
    private static bool ReadFixture<T>(ref T __result) where T : class { __result = (T)farmDay; return false; }
    private static bool KeyFixture(KeybindList __instance, ref bool __result)
    {
        __result = __instance.Keybinds.Any(key => key.Buttons.SequenceEqual(new[] { pressed }));
        return false;
    }
    private static bool UnsuppressedFixture(ref bool __result) { __result = false; return false; }
    private static bool VisibleHudFixture(ref bool __result) { __result = true; return false; }
    private static bool DayNumberFixture(ref int __result) { __result = 17; return false; }

    private static void Assert(bool success, string detail)
    {
        if (!success) throw new InvalidOperationException(detail);
        Console.WriteLine("PASS " + detail);
    }
}
