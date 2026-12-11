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
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Quests;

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
            Assembly.GetExecutingAssembly().GetType("BookProbe", true)
                .GetMethod("Run", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { args[0], args[1] });
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}

internal sealed class BookTestContent : LocalizedContentManager
{
    internal BookTestContent(string root) : base(new GameServiceContainer(), root) { }

    public override T Load<T>(string name)
    {
        if (typeof(T) == typeof(Texture2D))
            return (T)RuntimeHelpers.GetUninitializedObject(typeof(Texture2D));
        return base.Load<T>(name);
    }
}

internal static class BookProbe
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(string game, string package)
    {
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(package, "ValleyGuide.dll"));
        Type catalogType = assembly.GetType("ValleyGuide.BookCatalog", true);
        Type menuType = assembly.GetType("ValleyGuide.GuideBookMenu", true);
        Type calendar = assembly.GetType("ValleyGuide.PreparationGuide", true);
        Type questGuide = assembly.GetType("ValleyGuide.QuestGuide", true);
        string archive = Path.Combine(package, "wiki-zh.zip");
        object catalog = Activator.CreateInstance(catalogType, Any, null, new object[] { archive }, null);
        Assert((int)Property(catalog, "WikiCount") == 1998 && (string)Property(catalog, "Snapshot") == "2026-08-11",
            "The complete Chinese snapshot opens with 1,998 unique articles");

        object wiki = Call(catalogType, catalog, "FindWiki", "草莓种子");
        Assert((string)Property(wiki, "Title") == "草莓种子" && ((string)Property(wiki, "Body")).Contains("8天") &&
            ((string)Property(wiki, "Link")).StartsWith("https://zh.stardewvalleywiki.com/"),
            "An article is readable offline with its specific original revision link");
        Assert(((IEnumerable)Call(catalogType, catalog, "Search", "草莓")).Cast<object>().Any(r => (string)Property(r, "Title") == "草莓种子"),
            "Chinese keyword search includes the strawberry seed article");
        Assert(((IEnumerable)Call(catalogType, catalog, "Search", "Robin Lost Axe")).Cast<object>().Any(r => (string)Property(r, "Title") == "罗宾丢失的斧子"),
            "Quest aliases lead to the localized Lost Axe instructions");
        Assert((int)Call(calendar, null, "DaysUntil", Season.Winter, 28, Season.Spring, 1) == 1 &&
            (int)Call(calendar, null, "DaysUntil", Season.Spring, 28, Season.Summer, 1) == 1,
            "Preparation dates cross seasons and years");

        SetupGame(game);
        var harmony = new Harmony("StoneOne.OfflineBook");
        harmony.Patch(typeof(Farmer).GetProperty(nameof(Farmer.Money)).GetMethod,
            prefix: new HarmonyMethod(typeof(BookProbe), nameof(MoneyFixture)));
        Game1.season = Season.Spring;
        Game1.dayOfMonth = 8;
        object eggFestival = Notices(calendar).Single(n => (string)Property(n, "Title") == "彩蛋节");
        Assert((int)Property(eggFestival, "DaysAway") == 5 && ((string)Property(eggFestival, "Detail")).Contains("12 袋"),
            "Five days before the Egg Festival the notice calculates the live seed budget");
        Game1.season = Season.Summer;
        Game1.dayOfMonth = 8;
        Assert(Notices(calendar).Any(n => (string)Property(n, "Title") == "夏威夷宴会" &&
            (int)Property(n, "DaysAway") == 3 && ((string)Property(n, "Detail")).Contains("金星奶酪")),
            "Three days before the Luau the notice names a potluck ingredient");
        Game1.season = Season.Fall;
        Game1.dayOfMonth = 11;
        Assert(Notices(calendar).Any(n => (string)Property(n, "Title") == "星露谷展览会" &&
            ((string)Property(n, "Detail")).Contains("9 件")),
            "The fair notice says how many items to set aside");
        Game1.dayOfMonth = 20;
        var birthday = Notices(calendar).Single(n => ((string)Property(n, "Title")).EndsWith("的生日"));
        Assert((int)Property(birthday, "DaysAway") == 1 && ((string)Property(birthday, "Summary")).Contains("Spaghetti", StringComparison.OrdinalIgnoreCase),
            "The real Robin birthday and gift tastes suggest a gift one day early");

        var lostAxe = (LostItemQuest)Quest.getQuestFromId("100");
        Game1.player.questLog.Add(lostAxe);
        Assert(((string)Property(Call(questGuide, null, "Find", lostAxe), "Route")).Contains("东南角"),
            "The actual active Lost Axe quest ID produces a specific field route");
        lostAxe.itemFound.Value = true;
        Assert(((string)Property(Call(questGuide, null, "Find", lostAxe), "Action")).Contains("已找到"),
            "After pickup the route switches to returning the item");

        var book = (IClickableMenu)Activator.CreateInstance(menuType, Any, null, new[] { catalog, (object)false }, null);
        Assert((string)Property(Field(book, "article"), "Title") == "日历", "The real book opens directly to a directory article");
        var search = (TextBox)Field(book, "search");
        var searchCenter = ((Rectangle)Field(book, "searchArea")).Center;
        book.receiveLeftClick(searchCenter.X, searchCenter.Y);
        Assert(ReferenceEquals(Game1.keyboardDispatcher.Subscriber, search), "Clicking the search field accepts keyboard input");
        search.RecieveTextInput("黑莓篮子");
        book.update(new GameTime());
        Assert((string)Property(Field(book, "article"), "Title") == "黑莓篮子", "Chinese text input changes results in the real book menu");
        book.receiveKeyPress(Keys.Escape);
        Assert(Game1.keyboardDispatcher.Subscriber == null, "Closing search releases the game's keyboard input");
        book.receiveKeyPress(Keys.PageDown);
        var tab = ((Rectangle[])Field(book, "tabs"))[2].Center;
        book.receiveLeftClick(tab.X, tab.Y);
        Assert(((string)Property(Field(book, "article"), "Body")).Contains("已找到"), "The journal tab displays the active quest's next action");
        Point related = ((Rectangle)Field(book, "related")).Center;
        book.receiveLeftClick(related.X, related.Y);
        Assert((string)Property(Field(book, "article"), "Title") == "任务", "Journal guidance links to the full offline quest article");
        book.gameWindowSizeChanged(new Rectangle(0, 0, 1280, 720), new Rectangle(0, 0, 1280, 720));
        Assert(ItemRegistry.GetData("(O)102") != null, "The HUD uses an icon that exists in the installed game");
    }

    private static void SetupGame(string game)
    {
        Game1.content = new BookTestContent(Path.Combine(game, "Content"));
        var instance = (Game1)RuntimeHelpers.GetUninitializedObject(typeof(Game1));
        typeof(Game1).GetField("game1", Any).SetValue(null, instance);
        var location = new GameLocation();
        var name = typeof(GameLocation).GetField("name", Any);
        name.FieldType.GetProperty("Value").SetValue(name.GetValue(location), "Mountain");
        var locations = new List<GameLocation> { location };
        typeof(Game1).GetField("_locations", Any).SetValue(instance, locations);
        typeof(Game1).GetField("instanceGameLocation", Any).SetValue(instance, location);
        Game1.objectData = DataLoader.Objects(Game1.content);
        Game1.bigCraftableData = DataLoader.BigCraftables(Game1.content);
        Game1.pantsData = DataLoader.Pants(Game1.content);
        Game1.shirtData = DataLoader.Shirts(Game1.content);
        Game1.toolData = DataLoader.Tools(Game1.content);
        Game1.weaponData = DataLoader.Weapons(Game1.content);
        Game1.characterData = DataLoader.Characters(Game1.content);
        Game1.locationData = DataLoader.Locations(Game1.content);
        Game1.NPCGiftTastes = DataLoader.NpcGiftTastes(Game1.content);
        typeof(CraftingRecipe).GetMethod("InitShared", Any)?.Invoke(null, null);
        typeof(ItemRegistry).GetMethod("RegisterItemTypes", Any).Invoke(null, null);
        var player = new Farmer();
        typeof(Game1).GetField("_player", Any).SetValue(null, player);
        var robin = new NPC { Name = "Robin" };
        location.characters.Add(robin);
        player.Items.Add(ItemRegistry.Create("(O)224"));
        Game1.year = 1;
        Game1.uiViewport = new xTile.Dimensions.Rectangle(0, 0, 1280, 720);
        Game1.keyboardDispatcher = (KeyboardDispatcher)RuntimeHelpers.GetUninitializedObject(typeof(KeyboardDispatcher));
        var glyph = new List<Rectangle> { new Rectangle(0, 0, 15, 24) };
        Game1.smallFont = new SpriteFont(null, glyph, glyph, new List<char> { '?' }, 24, 0,
            new List<Vector3> { new Vector3(0, 15, 0) }, '?');
        typeof(Context).GetProperty(nameof(Context.IsWorldReady), Any).SetValue(null, true);
    }

    private static IEnumerable<object> Notices(Type calendar) => ((IEnumerable)Call(calendar, null, "Read")).Cast<object>();
    private static object Call(Type type, object obj, string name, params object[] args) => type.GetMethod(name, Any).Invoke(obj, args);
    private static object Property(object obj, string name) => obj.GetType().GetProperty(name, Any).GetValue(obj);
    private static object Field(object obj, string name) => obj.GetType().GetField(name, Any).GetValue(obj);
    private static bool MoneyFixture(ref int __result)
    {
        __result = 1234;
        return false;
    }
    private static void Assert(bool result, string description)
    {
        if (!result) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }
}
