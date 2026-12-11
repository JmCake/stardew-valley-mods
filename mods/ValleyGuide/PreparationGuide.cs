using System;
using System.Collections.Generic;
using System.Linq;
using StardewValley;

namespace ValleyGuide;

internal sealed record FestivalGuide(string Title, string WikiTitle, Season Season, int Day, int LastDay, int LeadDays,
    string Venue, string Prepare, string Visit, bool NeedsBus = false)
{
    internal string Date => Day == LastDay ? $"{PreparationGuide.SeasonName(Season)} {Day} 日"
        : $"{PreparationGuide.SeasonName(Season)} {Day}–{LastDay} 日";
}

internal sealed record PreparationNotice(string Title, string Summary, string Detail, string WikiTitle, int DaysAway, int LeadDays)
{
    internal string Heading => $"{(DaysAway == 1 ? "明天" : $"{DaysAway} 天后")} · {Title}";
}

internal static class PreparationGuide
{
    internal static readonly FestivalGuide[] Festivals =
    {
        new("彩蛋节", "彩蛋节", Season.Spring, 13, 13, 5, "鹈鹕镇广场 9:00–14:00",
            "每袋草莓种子 100 金。先按想种的数量留好金币，可以提前翻地。",
            "先找皮埃尔的摊位买种子，再跟刘易斯开始寻蛋。春 13 日回家当天种下并浇水，普通生长速度可在春 21、25 日各收一次。"),
        new("沙漠节", "沙漠节", Season.Spring, 15, 17, 2, "卡利科沙漠",
            "确认巴士已经修复。想做矿洞挑战可提前备食物、炸弹和补给。",
            "节日连办三天。可以在沙漠换卡利科蛋奖品，摊位商品会随日期变化。", NeedsBus: true),
        new("花舞节", "花舞节", Season.Spring, 24, 24, 3, "煤矿森林西侧 9:00–14:00",
            "想邀请舞伴，先把对方的友谊提高到至少四颗心。",
            "节日当天从煤矿森林进入舞会场地，和想邀请的人交谈。"),
        new("夏威夷宴会", "夏威夷宴会", Season.Summer, 11, 11, 3, "海滩 9:00–14:00",
            "给百乐汤留一份金星奶酪或金星花椰菜。",
            "带食材去海滩，在汤锅前投入一份，再和刘易斯交谈开始品尝。"),
        new("鳟鱼大赛", "鳟鱼大赛", Season.Summer, 20, 21, 2, "煤矿森林的河边",
            "把鱼竿和能用的鱼饵带好，背包留出位置。",
            "两天都可以在河里钓虹鳟鱼。钓上的金色标签可以在活动摊位兑奖。"),
        new("月光水母起舞", "月光水母起舞", Season.Summer, 28, 28, 1, "海滩 22:00–24:00",
            "晚上留出时间去码头看水母。",
            "白天可以照常打理农场。晚上入场后，和刘易斯交谈开始活动。"),
        new("星露谷展览会", "星露谷展览会", Season.Fall, 16, 16, 5, "鹈鹕镇广场 9:00–15:00",
            "先留 9 件展品。尽量凑齐 6 个类别，并选价高、品质好的。",
            "可从动物产品、工匠物品、料理、鱼、采集物、水果、矿物、蔬菜中搭配。放进展台后找刘易斯评分，结束记得取回。"),
        new("万灵节", "万灵节", Season.Fall, 27, 27, 1, "鹈鹕镇广场 22:00–24:00",
            "晚上留出时间逛迷宫。",
            "从镇广场进入节日，迷宫尽头有奖励，迷宫路线会随年份变化。"),
        new("冰雪节", "冰雪节", Season.Winter, 8, 8, 1, "煤矿森林 9:00–14:00",
            "明天去玛妮牧场旁的森林参加冰钓。",
            "比赛会发鱼竿。进场后和刘易斯交谈开始比赛。"),
        new("鱿鱼节", "鱿鱼节", Season.Winter, 12, 13, 2, "海滩",
            "带鱼竿，备好鱼饵，留几个背包空格。",
            "节日期间全天可在海滩钓到鱿鱼。按当天钓到的数量去摊位领奖。"),
        new("夜市", "夜市", Season.Winter, 15, 17, 3, "海滩 17:00 开市",
            "想补种子或坐潜艇，提前留金币。潜艇一次 1,000 金。",
            "魔法商船在冬 15、16、17 日分别卖春、夏、秋季种子，按要买的季节挑日子。"),
        new("冬日星盛宴", "冬日星盛宴", Season.Winter, 25, 25, 7, "鹈鹕镇广场 9:00–14:00",
            "看冬 18 日镇长的来信，确认交换礼物的对象，留一份对方喜欢的礼物。",
            "可以在百科搜收礼村民的名字查喜好。带礼物入场后找信里提到的人交谈。")
    };

    internal static string SeasonName(Season season) => season switch
    {
        Season.Spring => "春季", Season.Summer => "夏季", Season.Fall => "秋季", _ => "冬季"
    };

    internal static int DaysUntil(Season season, int day, Season targetSeason, int targetDay)
        => ((int)targetSeason * 28 + targetDay - ((int)season * 28 + day) + 112) % 112;

    internal static List<PreparationNotice> Read()
    {
        var player = Game1.player;
        var notices = new List<PreparationNotice>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        Utility.ForEachCharacter(npc =>
        {
            var data = npc.GetData();
            if (!npc.IsVillager || data?.BirthSeason is not Season season ||
                data.BirthDay < 1 || DaysUntil(Game1.season, Game1.dayOfMonth, season, data.BirthDay) != 1 ||
                !npc.CanReceiveGifts() || !seen.Add(npc.Name))
                return true;

            var gift = FarmReader.BestGift(npc, player.Items);
            string favorites = LovedGiftNames(npc.Name);
            string summary = gift != null ? $"背包有{gift.DisplayName}，留一份明天送。"
                : favorites.Length != 0 ? $"可以准备{favorites}中的一份。" : "先查这位村民的礼物喜好。";
            string detail = $"{SeasonName(season)} {data.BirthDay} 日是{npc.displayName}的生日。\n\n{summary}";
            if (favorites.Length != 0 && gift != null)
                detail += $"\n\n常见最爱还有{favorites}。";
            detail += "\n\n明天按 M 找到对方的位置，拿着礼物交谈。";
            notices.Add(new($"{npc.displayName}的生日", summary, detail, npc.displayName, 1, 1));
            return true;
        });

        foreach (var festival in Festivals)
        {
            int until = DaysUntil(Game1.season, Game1.dayOfMonth, festival.Season, festival.Day);
            if (until < 1 || until > festival.LeadDays ||
                (festival.NeedsBus && !Game1.MasterPlayer.hasOrWillReceiveMail("ccVault")))
                continue;
            string detail = FestivalText(festival, player.Money);
            notices.Add(new(festival.Title, festival.Prepare, detail, festival.WikiTitle, until, festival.LeadDays));
        }
        return notices.OrderBy(notice => notice.DaysAway).ToList();
    }

    internal static string FestivalText(FestivalGuide festival, int money)
    {
        string budget = festival.Title == "彩蛋节"
            ? $"\n\n当前有 {money:N0} 金，全部用来买草莓种子最多可以买 {money / 100:N0} 袋。"
            : "";
        return $"{festival.Date} · {festival.Venue}\n\n{festival.Prepare}{budget}\n\n{festival.Visit}";
    }

    internal static string LovedGiftNames(string npcName)
    {
        var tastes = DataLoader.NpcGiftTastes(Game1.content);
        if (!tastes.TryGetValue(npcName, out string raw))
            return "";
        var ids = raw.Split('/').ElementAtOrDefault(1)?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
        return string.Join("、", ids.Where(id => !id.StartsWith("-"))
            .Select(id => ItemRegistry.GetData(id))
            .Where(data => data != null)
            .Select(data => data.DisplayName)
            .Distinct()
            .Take(4));
    }
}
