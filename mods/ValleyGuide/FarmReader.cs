using System;
using System.Collections.Generic;
using System.Linq;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Objects;
using StardewValley.Quests;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;

namespace ValleyGuide;

internal static class FarmReader
{
    internal static bool AreMinesOpen => Game1.player.deepestMineLevel > 0 || Game1.year > 1 ||
        Game1.season != Season.Spring || Game1.dayOfMonth >= 5;

    internal static bool HasOpenQuest(Farmer p, string id) => p.questLog.Any(q => q != null && q.id.Value == id && !q.completed.Value);

    internal static FarmDay Read(bool suggestBirthdayGifts = true)
    {
        var p = Game1.player;
        var farm = Game1.getFarm();
        var house = Utility.getHomeOfFarmer(p);
        var d = new FarmDay
        {
            Location = Game1.currentLocation is MineShaft ? "UndergroundMine" : Game1.currentLocation.Name,
            AtHome = Game1.currentLocation == house,
            Day = Game1.dayOfMonth, Time = Game1.timeOfDay, Money = p.Money,
            MineDepth = Math.Min(p.deepestMineLevel, 120),
            MineOpen = AreMinesOpen,
            LowEnergy = p.Stamina < 25,
            Raining = Game1.IsRainingHere(farm), GreenRain = Game1.IsGreenRainingHere(farm),
            Festival = Utility.isFestivalDay(),
            FurnaceRecipe = p.craftingRecipes.TryGetValue("Furnace", out int made), FurnaceCrafted = made > 0,
            FurnaceQuest = HasOpenQuest(p, "11"), SmeltQuest = HasOpenQuest(p, "12"),
            Joja = p.mailReceived.Contains("JojaMember"), Carts = p.hasOrWillReceiveMail("ccBoilerRoom")
        };
        foreach (var tile in farm.terrainFeatures.Values)
        {
            if (tile is not HoeDirt soil || soil.crop == null || soil.crop.dead.Value) continue;
            if (soil.readyForHarvest()) d.Ripe++;
            if (!soil.isWatered() && soil.needsWatering()) d.Dry++;
        }
        foreach (var item in p.Items)
        {
            if (item == null) continue;
            d.Rod |= item is FishingRod;
            d.Pick |= item is Pickaxe;
            d.HasSword |= item is MeleeWeapon weapon && !weapon.isScythe();
            d.Can |= item is WateringCan;
            AddMaterials(d, item);
            if (item.QualifiedItemId == "(BC)13") d.FurnaceCrafted = true;
            if (d.Seeds == null && item.Category == -74 && Game1.cropData.TryGetValue(item.ItemId, out var crop)
                && crop.Seasons.Contains(Game1.season) && crop.DaysInPhase.Sum() <= 28 - d.Day)
            {
                string seed = item.DisplayName;
                d.Seeds = new($"seed/{item.ItemId}", $"种下{seed}", "回农场，找一小片能浇到水的空地。",
                    $"背包里有当季可种的{seed}，这个月还来得及成熟。用锄头翻地，放种子" + (d.Raining ? "，今天的雨会帮你浇水。" : "，再用水壶浇一遍。"), "农场");
            }
        }
        d.BagCopper = d.Copper; d.BagStone = d.Stone; d.BagCoal = d.Coal;
        ReadStorage(farm, "农场露天", d);
        ReadStorage(house, "农舍里", d);
        var guildQuest = p.questLog.OfType<SlayMonsterQuest>().FirstOrDefault(q => q.id.Value == "15" && !q.completed.Value);
        if (guildQuest != null) d.SlimesRemaining = Math.Max(0, guildQuest.numberToKill.Value - guildQuest.numberKilled.Value);
        foreach (var quest in p.questLog)
        {
            if (quest is not ItemDeliveryQuest q || q.completed.Value || string.IsNullOrWhiteSpace(q.ItemId.Value)) continue;
            string id = ItemRegistry.QualifyItemId(q.ItemId.Value);
            var item = p.Items.FirstOrDefault(i => i?.QualifiedItemId == id && i.Stack >= Math.Max(1, q.number.Value));
            if (item == null || string.IsNullOrEmpty(q.target.Value)) continue;
            var npc = Game1.getCharacterFromName(q.target.Value);
            if (npc?.currentLocation == null) continue;
            string where = npc.currentLocation.DisplayName;
            d.Deliveries.Add(new($"deliver/{q.target.Value}/{id}", $"把{item.DisplayName}交给{npc.displayName}",
                $"{npc.displayName}现在在{where}。按 M 可以查看地图位置。",
                $"背包里已经有委托要的东西。拿着{item.DisplayName}和对方交谈，再到日志里看报酬。", where, TaskPriority.Urgent));
        }
        foreach (Quest quest in QuestGuide.Active(p))
        {
            if (QuestGuide.Find(quest) is { } tip)
                d.JournalRoutes.Add(new($"quest/{quest.id.Value}", tip.Title, tip.Route, tip.Action, tip.Area));
        }
        if (!d.Festival && d.Time < 2000)
            ReadBirthdays(p, d, suggestBirthdayGifts);
        if (HasOpenQuest(p, "25") && !d.Festival && d.Time < 1800) d.Gift = FindGift(p);
        if (d.Festival)
        {
            try { d.FestivalTrip = ReadFestival(); }
            catch (Microsoft.Xna.Framework.Content.ContentLoadException) { /* A custom festival may supply no vanilla data file. */ }
        }
        return d;
    }

    private static void ReadBirthdays(Farmer player, FarmDay day, bool suggestGifts)
    {
        IEnumerable<Item> gifts = suggestGifts ? player.Items : Array.Empty<Item>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Utility.ForEachCharacter(npc =>
        {
            if (!npc.IsVillager || !npc.isBirthday() || !npc.CanReceiveGifts() || !seen.Add(npc.Name) ||
                (player.friendshipData.TryGetValue(npc.Name, out var friendship) && friendship.GiftsToday > 0))
                return true;

            var gift = BestGift(npc, gifts);
            string area = npc.currentLocation?.DisplayName ?? "";
            string route = area.Length > 0 ? $"{npc.displayName}目前在{area}。按 M 找头像。" : "按 M 查看村民地图，找到对方的位置。";
            string action = gift != null ? $"背包里有对方喜欢的{gift.DisplayName}，今天可以带去送礼。" :
                "今天是对方的生日。可以在百科里搜名字查喜好，再带礼物去找对方。";
            day.Birthdays.Add(new($"birthday/{npc.Name}", $"{npc.displayName}的生日", route, action, area, TaskPriority.Urgent, npc.Name));
            return true;
        });
    }

    internal static StardewValley.Object BestGift(NPC npc, IEnumerable<Item> items) =>
        items.OfType<StardewValley.Object>()
            .Where(item => item.canBeGivenAsGift() && !item.questItem.Value)
            .Select(item => (Item: item, Taste: npc.getGiftTasteForThisItem(item)))
            .Where(candidate => candidate.Taste is 0 or 2)
            .OrderBy(candidate => candidate.Taste).ThenBy(candidate => candidate.Item.Price)
            .Select(candidate => candidate.Item).FirstOrDefault();

    private static Card FindGift(Farmer p)
    {
        var food = p.Items.OfType<StardewValley.Object>()
            .Where(i => i.Category is -75 or -79 && i.Price <= 120 && i.Quality == 0 && !i.questItem.Value)
            .OrderBy(i => i.Price).FirstOrDefault();
        if (food == null) return null;
        foreach (string name in new[] { "Robin", "Lewis", "Jodi", "Caroline", "Leah" })
        {
            var npc = Game1.getCharacterFromName(name);
            if (npc?.currentLocation == null || !npc.CanReceiveGifts() || !p.friendshipData.TryGetValue(name, out var friendship)
                || friendship.GiftsToday > 0 || friendship.GiftsThisWeek >= 2 || npc.getGiftTasteForThisItem(food) is not (0 or 2)) continue;
            return new("gift", $"给{npc.displayName}送份礼物", $"{npc.displayName}目前在{npc.currentLocation.DisplayName}。按 M 在地图上找头像。",
                $"背包里有{food.DisplayName}。拿在手上，走到对方面前送出一份，就能推进交友指南任务。",
                npc.currentLocation.DisplayName, TaskPriority.Today, npc.Name);
        }
        return null;
    }

    private static Card ReadFestival()
    {
        var key = $"{Game1.currentSeason}{Game1.dayOfMonth}";
        var data = Game1.content.Load<Dictionary<string, string>>($"Data/Festivals/{key}");
        if (!data.TryGetValue("conditions", out var text) || !data.TryGetValue("name", out var name)) return null;
        var parts = text.Split('/');
        if (parts.Length < 2) return null;
        var times = parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (times.Length < 2 || !int.TryParse(times[0], out int start) || !int.TryParse(times[1], out int end)
            || Game1.timeOfDay > end) return null;
        string location = Game1.getLocationFromName(parts[0])?.DisplayName;
        if (string.IsNullOrWhiteSpace(location)) return null;
        string clock(int t) => $"{t/100}:{t%100:00}";
        return new("festival", $"去逛{name}", $"入口在{location}，入场时间 {clock(start)} 至 {clock(end)}。",
            Game1.timeOfDay < start ? "现在还早，可以先照看农场。等开场后再过去，进去逛一圈就好。" : "现在可以入场。到现场和大家聊一圈，想参加活动时再找主持人。", location, TaskPriority.Urgent);
    }

    private static void AddMaterials(FarmDay d, Item item)
    {
        switch (item.QualifiedItemId)
        {
            case "(O)378": d.Copper += item.Stack; break;
            case "(O)390": d.Stone += item.Stack; break;
            case "(O)382": d.Coal += item.Stack; break;
        }
    }

    private static void ReadStorage(GameLocation location, string place, FarmDay d)
    {
        foreach (var obj in location.Objects.Values)
        {
            if (obj.QualifiedItemId == "(BC)13") { d.FurnacePlaced = true; d.FurnaceLocation = place; }
            if (obj.bigCraftable.Value && obj.readyForHarvest.Value && obj.heldObject.Value != null) d.ReadyMachines++;
            if (obj is not Chest chest || !chest.playerChest.Value ||
                chest.SpecialChestType is not (Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest)) continue;
            foreach (var item in chest.GetItemsForPlayer(Game1.player.UniqueMultiplayerID))
            {
                if (item == null) continue;
                AddMaterials(d, item);
                if (item.QualifiedItemId == "(BC)13") d.FurnaceCrafted = true;
            }
        }
    }
}
