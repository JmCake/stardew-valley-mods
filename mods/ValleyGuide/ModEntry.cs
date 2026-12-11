using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewModdingAPI.Utilities;
using StardewValley;
using StardewValley.Menus;

namespace ValleyGuide;

public sealed class GuideConfig
{
    internal const float MinWalkingSpeed = 1f;
    internal const float MaxWalkingSpeed = 2.5f;
    internal const float WalkingSpeedStep = 0.25f;
    internal const float DefaultWalkingSpeed = 1.5f;

    public SButton ToggleKey { get; set; } = SButton.F7;
    public KeybindList PlannerKey { get; set; } = KeybindList.Parse("RightStick, F8");
    public bool ShowDailyHud { get; set; } = true;
    public int HudTaskCount { get; set; } = 5;
    public bool BuildDailyRoute { get; set; } = true;
    public bool ScanBirthdayGifts { get; set; } = true;
    public int Left { get; set; } = 12;
    public int Top { get; set; } = 88;
    public float WalkingSpeed { get; set; } = DefaultWalkingSpeed;
}

internal sealed class GuideState
{
    internal Card Pin;
    internal GuidePanel Panel;
    internal PlannerPanel Planner;
    internal readonly DailyPlan Plan = new();
    internal uint StartFish, StartForage, StartSeeds;
    internal bool Announced;
    internal int LastPreparationNoticeDay = -1;
}

public sealed class ModEntry : Mod
{
    private readonly PerScreen<GuideState> screens = new(() => new GuideState());
    private static GuideConfig config;
    private BookCatalog bookCatalog;
    private bool reported;

    public override object GetApi() => new WarpApi(Warp);

    public override void Entry(IModHelper helper)
    {
        config = helper.ReadConfig<GuideConfig>();
        config.PlannerKey ??= KeybindList.Parse("RightStick, F8");
        config.HudTaskCount = Math.Clamp(config.HudTaskCount, 1, 8);
        config.WalkingSpeed = float.IsFinite(config.WalkingSpeed)
            ? Math.Clamp(MathF.Round(config.WalkingSpeed / GuideConfig.WalkingSpeedStep) * GuideConfig.WalkingSpeedStep,
                GuideConfig.MinWalkingSpeed, GuideConfig.MaxWalkingSpeed)
            : GuideConfig.DefaultWalkingSpeed;
        new Harmony(ModManifest.UniqueID).Patch(
            AccessTools.DeclaredMethod(typeof(Farmer), nameof(Farmer.getMovementSpeed), Type.EmptyTypes),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(ApplyWalkingSpeed)));

        helper.Events.Display.RenderedHud += DrawTab;
        helper.Events.Display.MenuChanged += (_, e) =>
        {
            if (e.OldMenu is GuideBookMenu book) book.ReleaseKeyboard();
        };
        helper.Events.Input.ButtonPressed += Press;
        helper.Events.Input.ButtonsChanged += PressPlanner;
        helper.Events.GameLoop.SaveLoaded += (_, _) => LoadPlan();
        helper.Events.GameLoop.DayStarted += (_, _) => BeginDay();
        helper.Events.GameLoop.OneSecondUpdateTicked += (_, _) => RemindPreparation();
        helper.Events.GameLoop.Saving += (_, _) =>
        {
            if (Context.IsMainPlayer) Helper.Data.WriteSaveData("daily-plan", screens.Value.Plan.Progress);
        };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => screens.ResetAllScreens();
        helper.Events.GameLoop.TimeChanged += (_, _) => CheckPinned();
        helper.Events.Player.Warped += (_, e) => { if (e.IsLocalPlayer) CheckPinned(); };
    }

    private static int Today => Game1.Date.TotalDays;

    private void LoadPlan()
    {
        try
        {
            var saved = Context.IsMainPlayer ? Helper.Data.ReadSaveData<DailyProgress>("daily-plan") : null;
            screens.Value.Plan.Begin(Today, saved);
        }
        catch (Exception ex) { Report(ex); }
    }

    private void BeginDay()
    {
        var state = screens.Value;
        if (state.Plan.Progress.Day != Today)
        {
            var progress = state.Plan.Progress;
            state = screens.Value = new GuideState();
            state.Plan.Begin(Today, progress);
        }
        if (!config.ShowDailyHud) return;
        try { RefreshPlan(state); }
        catch (Exception ex) { Report(ex); }
    }

    private static void ApplyWalkingSpeed(Farmer __instance, ref float __result)
    {
        if (config.WalkingSpeed > GuideConfig.MinWalkingSpeed && __result > 0f &&
            ReferenceEquals(__instance, Game1.player) && !Game1.eventUp && Context.IsPlayerFree &&
            !__instance.UsingTool && !__instance.isRidingHorse())
        {
            __result *= config.WalkingSpeed;
        }
    }

    private void ChangeWalkingSpeed(int direction)
    {
        float previousSpeed = config.WalkingSpeed;
        float speed = Math.Clamp(previousSpeed + direction * GuideConfig.WalkingSpeedStep,
            GuideConfig.MinWalkingSpeed, GuideConfig.MaxWalkingSpeed);
        if (speed == previousSpeed) return;

        config.WalkingSpeed = speed;
        try
        {
            Helper.WriteConfig(config);
        }
        catch (Exception ex)
        {
            config.WalkingSpeed = previousSpeed;
            Monitor.Log($"保存行走速度失败：{ex.Message}", LogLevel.Warn);
            Game1.showRedMessage("无法保存行走速度");
        }
    }

    private void WarpTo(WarpDestination destination)
    {
        if (Warp(destination) is string error)
            Game1.showRedMessage(error);
    }

    private string Warp(WarpDestination destination)
    {
        if (!Context.IsWorldReady || Game1.player == null)
            return "请先进入存档。";
        if (!Game1.player.CanMove || Game1.player.UsingTool || Game1.eventUp || Game1.dialogueUp ||
            Game1.fadeToBlack || Game1.farmEvent != null || Game1.isFestival())
            return "请等当前动作结束后再传送。";

        if (destination.RequiresMines && !FarmReader.AreMinesOpen)
            return "矿洞入口会在第一年春季第 5 天开放。";

        try
        {
            var location = Game1.getLocationFromName(destination.LocationName);
            if (location == null || destination.FindLandingTile(location) is not Point tile)
                return $"{destination.Label}附近没有可用的落脚点。";

            Game1.warpFarmer(location.NameOrUniqueName, tile.X, tile.Y, 2);
            screens.Value.Panel = null;
            screens.Value.Planner = null;
            return null;
        }
        catch (Exception ex)
        {
            Monitor.Log($"传送到{destination.Label}失败：{ex}", LogLevel.Warn);
            return $"暂时无法传送到{destination.Label}。";
        }
    }

    private static bool HudVisible => Context.IsWorldReady && Game1.displayHUD &&
        Game1.activeClickableMenu == null && !Game1.eventUp && !Game1.dialogueUp && !Game1.fadeToBlack &&
        !Game1.isFestival() && Game1.farmEvent == null;

    private string TabText => screens.Value.Pin?.Title ?? "今天去哪？";
    private Rectangle TabBounds()
    {
        int w = Math.Min(Game1.uiViewport.Width - 60, (int)Math.Ceiling(Game1.smallFont.MeasureString(TabText).X) + 36);
        int h = Game1.smallFont.LineSpacing + 20;
        int x = Math.Clamp(config.Left, 4, Math.Max(4, Game1.uiViewport.Width - w - 4));
        int y = Math.Clamp(config.Top, 4, Math.Max(4, Game1.uiViewport.Height - h - 4));
        return new Rectangle(x, y, w, h);
    }

    private static Rectangle BookBounds(Rectangle tab)
    {
        int side = Math.Min(44, tab.Height);
        int x = tab.Right + side + 10 <= Game1.uiViewport.Width ? tab.Right + 5 : Math.Max(4, tab.X - side - 5);
        return new Rectangle(x, tab.Center.Y - side / 2, side, side);
    }

    private void DrawTab(object sender, RenderedHudEventArgs e)
    {
        if (!HudVisible) return;
        var state = screens.Value;
        if (state.Planner is PlannerPanel planner)
        {
            planner.Draw(e.SpriteBatch);
            return;
        }
        if (state.Panel is GuidePanel panel)
        {
            panel.Draw(e.SpriteBatch);
            return;
        }
        var bounds = TabBounds();
        GuidePanel.DrawButton(e.SpriteBatch, bounds, TabText, true, bounds.Contains(Game1.getMousePosition(true)));
        if (config.ShowDailyHud) DrawTasks(e.SpriteBatch, state, bounds);
        var book = BookBounds(bounds);
        IClickableMenu.drawTextureBox(e.SpriteBatch, book.X, book.Y, book.Width, book.Height, Color.White);
        var icon = ItemRegistry.GetDataOrErrorItem("(O)102");
        e.SpriteBatch.Draw(icon.GetTexture(), new Rectangle(book.X + 6, book.Y + 6, book.Width - 12, book.Height - 12),
            icon.GetSourceRect(), Color.White);
        if (book.Contains(Game1.getMousePosition(true)))
            IClickableMenu.drawHoverText(e.SpriteBatch, "星露谷百科", Game1.smallFont);
    }

    private void OpenBook(bool preparations = false)
    {
        try
        {
            bookCatalog ??= new BookCatalog(System.IO.Path.Combine(Helper.DirectoryPath, "wiki-zh.zip"));
            Game1.activeClickableMenu = new GuideBookMenu(bookCatalog, preparations);
            var state = screens.Value;
            state.Panel = null;
            state.Planner = null;
        }
        catch (Exception ex)
        {
            Monitor.Log($"打开星露谷百科失败：{ex}", LogLevel.Warn);
            Game1.showRedMessage("星露谷百科暂时无法打开。");
        }
    }

    private void RemindPreparation()
    {
        if (!HudVisible || !Context.IsPlayerFree) return;
        var state = screens.Value;
        int today = Today;
        if (state.LastPreparationNoticeDay == today) return;
        state.LastPreparationNoticeDay = today;
        try
        {
            foreach (PreparationNotice notice in PreparationGuide.Read())
            {
                if (notice.DaysAway == notice.LeadDays || notice.DaysAway == 1)
                    Game1.addHUDMessage(new HUDMessage($"{notice.Heading}。{notice.Summary}"));
            }
        }
        catch (Exception ex) { Report(ex); }
    }

    private static void DrawTasks(SpriteBatch batch, GuideState state, Rectangle tab)
    {
        var font = Game1.smallFont;
        int count = Math.Min(config.HudTaskCount, (Game1.uiViewport.Height - tab.Bottom - 22) / font.LineSpacing);
        if (count <= 0 || state.Plan.Available.Count == 0) return;
        var rows = state.Plan.Available.Where(card => card.Id != state.Pin?.Id).Take(count).ToList();
        if (rows.Count == 0) return;
        int width = Math.Min(Game1.uiViewport.Width - tab.X - 4,
            Math.Min(384, 28 + (int)rows.Max(card => font.MeasureString(card.Title).X)));
        if (width <= 30) return;
        int top = tab.Bottom + 4;
        IClickableMenu.drawTextureBox(batch, tab.X, top, width, font.LineSpacing * rows.Count + 16, Color.White);
        for (int i = 0; i < rows.Count; i++)
        {
            string title = rows[i].Title;
            float scale = Math.Min(1f, (width - 24) / font.MeasureString(title).X);
            batch.DrawString(font, title, new Vector2(tab.X + 12, top + 8 + i * font.LineSpacing),
                new Color(63, 39, 23), 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        }
    }

    private void PressPlanner(object sender, ButtonsChangedEventArgs e)
    {
        if (!HudVisible || !Context.IsPlayerFree || !config.PlannerKey.JustPressed()) return;
        Helper.Input.SuppressActiveKeybinds(config.PlannerKey);
        var state = screens.Value;
        if (state.Planner != null)
        {
            state.Planner = null;
            return;
        }
        try
        {
            RefreshPlan(state);
            state.Panel = null;
            state.Planner = new PlannerPanel(state.Plan, config, () => state.Planner = null, card => ShowGuide(state, card),
                (card, status) =>
                {
                    state.Plan.SetStatus(card, status);
                    if (status != TaskStatus.Pending && state.Pin?.Id == card.Id) state.Pin = null;
                }, () => OpenBook(preparations: true));
        }
        catch (Exception ex) { Report(ex); }
    }

    private void RefreshPlan(GuideState state)
    {
        if (state.Plan.Progress.Day != Today) state.Plan.Begin(Today);
        var day = FarmReader.Read(config.ScanBirthdayGifts);
        UpdateProgress(state, day);
        state.Plan.Refresh(day);
        if (state.Pin != null && !state.Plan.Available.Any(card => card.Id == state.Pin.Id)) state.Pin = null;
    }

    private void Press(object sender, ButtonPressedEventArgs e)
    {
        if (!HudVisible || e.IsSuppressed() || !Context.IsPlayerFree) return;
        var state = screens.Value;
        if (state.Planner is PlannerPanel planner && e.Button != config.ToggleKey)
        {
            if (planner.HandleInput(e.Button)) Helper.Input.Suppress(e.Button);
            return;
        }
        if (state.Panel is GuidePanel panel)
        {
            if (panel.HandleInput(e.Button, config.ToggleKey, Helper.Input.IsDown))
                Helper.Input.Suppress(e.Button);
            return;
        }
        if (e.Button == SButton.MouseLeft && BookBounds(TabBounds()).Contains(Game1.getMousePosition(true)))
        {
            Helper.Input.Suppress(e.Button);
            OpenBook();
            return;
        }
        if (e.Button != config.ToggleKey && (e.Button != SButton.MouseLeft ||
            !TabBounds().Contains(Game1.getMousePosition(true)))) return;
        Helper.Input.Suppress(e.Button);
        try
        {
            RefreshPlan(state);
            ShowGuide(state);
        }
        catch (Exception ex) { Report(ex); }
    }

    private void ShowGuide(GuideState state, Card selected = null)
    {
        var cards = new List<Card>(state.Plan.Available);
        if (selected != null && cards.All(card => card.Id != selected.Id)) cards.Insert(0, selected);
        if (cards.Count == 0)
            cards.Add(new("free", "今天的目标做好了", "可以在附近自由逛逛，也可以先回农舍。",
                "有想做的事就顺路去；想结束今天，回家上床就能保存。"));
        int index = Math.Max(0, cards.FindIndex(card => card.Id == (selected ?? state.Pin)?.Id));
        state.Planner = null;
        state.Panel = new GuidePanel(cards, index, state.Pin?.Id, config, card =>
        {
            if (card != null && state.Plan.Status(card) != TaskStatus.Pending)
            {
                Game1.showRedMessage("请先在今日计划里恢复这项任务。");
                return;
            }
            state.Pin = card;
            state.StartFish = Game1.player.stats.FishCaught;
            state.StartForage = Game1.player.stats.ItemsForaged;
            state.StartSeeds = Game1.player.stats.SeedsSown;
        }, () => state.Panel = null, ChangeWalkingSpeed, WarpTo);
        if (!state.Announced)
        {
            Monitor.Log($"向导已打开：{cards[index].Title}", LogLevel.Trace);
            state.Announced = true;
        }
    }

    private static string Family(Card c) => c.Id.Split('/')[0];

    private void CheckPinned()
    {
        if (!Context.IsWorldReady || screens.Value.Pin == null) return;
        try
        {
            var s = screens.Value;
            string id = s.Pin.Id;
            // Only the two fieldwork goals need a fresh look at soil as time passes.
            if (id is "harvest" or "water")
            {
                foreach (var tile in Game1.getFarm().terrainFeatures.Values)
                {
                    if (tile is not StardewValley.TerrainFeatures.HoeDirt soil || soil.crop == null || soil.crop.dead.Value) continue;
                    if (id == "harvest" ? soil.readyForHarvest() : soil.needsWatering() && !soil.isWatered()) return;
                }
                Done(s);
            }
            else UpdateProgress(s, null);
        }
        catch (Exception ex) { Report(ex); }
    }

    private static void UpdateProgress(GuideState s, FarmDay d)
    {
        if (s.Pin == null) return;
        var p = Game1.player;
        string id = s.Pin.Id;
        bool done = Family(s.Pin) switch
        {
            "mine" => int.TryParse(id.Substring(5), out int floor) && p.deepestMineLevel >= floor,
            "fish" => p.stats.FishCaught > s.StartFish,
            "forage" => p.stats.ItemsForaged > s.StartForage,
            "gift" => !FarmReader.HasOpenQuest(p, "25"),
            "birthday" => p.friendshipData.TryGetValue(s.Pin.Person, out var friendship) && friendship.GiftsToday > 0,
            "seed" => p.stats.SeedsSown > s.StartSeeds && Game1.getFarm().terrainFeatures.Values.Any(t =>
                t is StardewValley.TerrainFeatures.HoeDirt soil && "seed/" + soil.crop?.netSeedIndex.Value == id),
            "guild" => !FarmReader.HasOpenQuest(p, "15") || p.questLog.OfType<StardewValley.Quests.SlayMonsterQuest>().Any(q =>
                q.id.Value == "15" && q.numberKilled.Value >= q.numberToKill.Value),
            "furnace" => p.craftingRecipes.TryGetValue("Furnace", out int made) && made > 0,
            "smelt" => !FarmReader.HasOpenQuest(p, "12"),
            "joja" => p.hasOrWillReceiveMail("ccBoilerRoom"),
            "deliver" => !p.questLog.Any(q => q is StardewValley.Quests.ItemDeliveryQuest delivery && !delivery.completed.Value
                 && $"deliver/{delivery.target.Value}/{ItemRegistry.QualifyItemId(delivery.ItemId.Value)}" == id),
            "quest" => !FarmReader.HasOpenQuest(p, id.Substring("quest/".Length)),
            "harvest" => d?.Ripe == 0,
            "water" => d?.Dry == 0,
            "machines" => d?.ReadyMachines == 0,
            _ => false
        };
        if (done) Done(s);
        else if (Game1.timeOfDay >= 2300 && id != "rest") s.Pin = null;
    }

    private static void Done(GuideState s)
    {
        s.Plan.SetStatus(s.Pin, TaskStatus.Completed);
        s.Pin = null;
    }

    private void Report(Exception ex)
    {
        if (!reported) Monitor.Log($"读取向导建议失败：{ex}", LogLevel.Error);
        reported = true;
    }
}
