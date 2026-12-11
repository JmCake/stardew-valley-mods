using System;
using System.Collections.Generic;

namespace ValleyGuide;

internal enum TaskPriority { Urgent, Today, Optional }

internal sealed record Card(string Id, string Title, string Route, string Action,
    string Area = "", TaskPriority Priority = TaskPriority.Today, string Person = null);

internal sealed class FarmDay
{
    internal string Location = "";
    internal int Time, MineDepth, Copper, Stone, Coal, Dry, Ripe, Money, Day;
    internal int BagCopper, BagStone, BagCoal, ReadyMachines;
    internal bool MineOpen, Pick, Rod, Can, LowEnergy, Raining, Festival, GreenRain;
    internal bool FurnaceRecipe, FurnaceCrafted, FurnaceQuest, SmeltQuest, FurnacePlaced;
    internal bool Joja, Carts, AtHome, HasSword;
    internal int SlimesRemaining;
    internal string FurnaceLocation = "";
    internal readonly List<Card> Deliveries = new();
    internal readonly List<Card> Birthdays = new();
    internal readonly List<Card> JournalRoutes = new();
    internal Card FestivalTrip, Seeds, Gift;
}

internal static class Guide
{
    internal static List<Card> Choose(FarmDay d)
    {
        var cards = new List<Card>();
        bool home = d.AtHome || d.Location == "Farm";
        string farm = home ? "就在自家农场。" : "先回自家农场，找到屋前的耕地。";
        string mountain = d.Location switch
        {
            "Mountain" => "你已经在山区，沿山湖往东北走，矿洞在桥的另一侧。",
            "Mine" => "你已经在矿洞入口，电梯就在入口大厅。",
            "UndergroundMine" => "你已经在矿井里，可以继续找梯子往下。",
            "Town" => "从镇子北口上山，经过木匠店，再往东北过桥进矿洞。",
            _ when d.Carts && home => "从农场东口到巴士站，坐矿车去矿井。",
            _ when home => "出农舍后走农场北口，沿小路经过木匠店，再往东北过桥进矿洞。",
            _ => "去山区，沿木匠店前的小路向东，过桥后往北进矿洞。"
        };

        if (d.Time >= 2300 || (d.LowEnergy && d.Time >= 1900))
        {
            cards.Add(new("rest", "回农舍休息", home ? "回屋，走到床边。" : "先沿原路回农场，再进农舍。",
                "今天就到这里。上床睡觉会保存今天的进度。", "农场", TaskPriority.Urgent));
            return cards;
        }
        if (d.Time < 1900)
            cards.AddRange(d.Deliveries);
        cards.AddRange(d.JournalRoutes);
        if (d.FestivalTrip != null)
            cards.Add(d.FestivalTrip);
        if (d.Ripe > 0)
            cards.Add(new("harvest", "收下成熟的作物", farm, $"露天田里有 {d.Ripe} 格已经成熟。先收这一茬，腾出的地方再决定种什么。", "农场", TaskPriority.Urgent));
        if (!d.Festival && d.Time < 2000)
            cards.AddRange(d.Birthdays);
        if (d.ReadyMachines > 0)
            cards.Add(new("machines", "收取加工成品", home ? "查看农场和农舍里放机器的地方。" : "回农场，查看露天和农舍里的机器。",
                $"有 {d.ReadyMachines} 台机器的成品可以收取。", "农场"));
        if (d.FurnaceRecipe && !d.FurnaceCrafted && !d.FurnacePlaced && d.Copper >= 20 && d.Stone >= 25)
            cards.Add(new("furnace", "做出第一台熔炉", (home ? "在农场就能做。" : "先回农场。") + FurnaceMaterials(d),
                "打开菜单里的制作页，用 20 个铜矿石和 25 个石头做一个熔炉，放在常经过的地方。", "农场"));
        if (d.SmeltQuest && d.FurnacePlaced && d.Copper >= 5 && d.Coal >= 1)
            cards.Add(new("smelt", "冶炼一块铜锭", $"到{d.FurnaceLocation}放熔炉的地方。",
                (d.BagCopper < 5 || d.BagCoal < 1 ? "先从家里的箱子取材料。" : "") + "带上 5 铜矿石和 1 煤炭，拿着铜矿石点空炉。约半个游戏小时后收铜锭。", "农场"));
        if (d.LowEnergy)
            cards.Add(new("walk", "去镇上散散步", d.Location == "Town" ? "你已经在镇里，去广场转转。" : "从农场东口经过巴士站，沿路进镇。",
                "体力不多了，到广场找一位遇见的村民聊两句。聊完就可以回家。", "鹈鹕镇", TaskPriority.Optional));

        bool mineDay = d.MineOpen && d.Pick && !d.LowEnergy && d.Time < 1630 && d.MineDepth < 120;
        if (mineDay)
        {
            int floor = Math.Max(0, d.MineDepth / 5 * 5);
            string step = d.Location == "UndergroundMine" ? "找梯子往下，到目标层就可以收工。" :
                floor == 0 ? "从入口的梯子下去，到第 5 层就能解锁第一站电梯。" :
                $"从电梯选第 {floor} 层，再下五层。到目标层就可以坐电梯回来。";
            if (d.FurnaceQuest && !d.FurnaceCrafted && !d.FurnacePlaced && d.Copper < 20)
                step += $"途中留些铜矿石，做熔炉还差 {20 - d.Copper} 个。";
            cards.Add(new($"mine/{floor+5}", $"下矿到第 {floor+5} 层", mountain, step, "矿洞"));
        }
        if (d.Dry > 0 && d.Can && !d.Raining && !d.LowEnergy)
            cards.Add(new("water", "给庄稼浇一轮水", farm, $"露天田里还有 {d.Dry} 格作物需要水。拿起水壶，浇到泥土变深就好。", "农场"));
        if (d.Seeds != null && !d.LowEnergy && d.Time < 1900)
            cards.Add(d.Seeds);
        if (d.SlimesRemaining > 0 && d.HasSword && d.Pick && d.MineOpen && !d.LowEnergy && d.Time < 1630)
            cards.Add(new("guild", $"再打 {d.SlimesRemaining} 只绿色史莱姆", mountain,
                "带剑去矿井前几层，绿色史莱姆出现时再打。任务日志会计数，凑够就可以离开。", "矿洞"));
        if (d.Joja && !d.Carts && !d.Festival && !d.GreenRain && d.Money >= 15000 && d.Time >= 900 && d.Time < 1600)
            cards.Add(new("joja", "去看看矿车修复项目", "进鹈鹕镇，往镇子东边过桥，到 Joja 超市找莫里斯。",
                "矿车修复要 15,000 金。你已经攒够了，打开社区发展申请书，再决定是否购买。", "鹈鹕镇", TaskPriority.Urgent));
        if (d.Rod && !d.LowEnergy && d.Time < 2100)
        {
            bool nearbyWater = d.Location is "Beach" or "Forest" or "Town" or "Mountain";
            string location = d.Location switch { "Beach" => "海边", "Forest" or "Town" => "河边", _ => "山湖边" };
            string route = nearbyWater ? $"就在{location}找一处能朝水面抛竿的位置。" :
                "从农场北口沿小路上山，走到木匠店东边的湖岸。";
            string area = d.Location switch { "Beach" => "海滩", "Forest" => "煤矿森林", "Town" => "鹈鹕镇", _ => "山区" };
            cards.Add(new("fish", $"去{location}钓一条鱼", route, "拿出鱼竿朝水里抛，鱼上钩时收线。今天钓到一条就算达成。", area, TaskPriority.Optional));
        }
        if (d.Gift != null && !d.Festival && d.Time < 1800 && !d.Birthdays.Exists(card => card.Person == d.Gift.Person))
            cards.Add(d.Gift);
        if (d.Time < 2000)
        {
            bool beach = d.Location == "Beach" || (d.Day % 2 == 0 && d.Location != "Forest");
            cards.Add(beach
                ? new("forage", "去海滩捡贝壳", d.Location == "Beach" ? "就在海滩，沿沙地走一小圈。" : "进鹈鹕镇，沿镇子南边的桥走到海滩。", "沿海岸看看有没有能捡的贝壳。走到码头就折返，今天空着也没关系。", "海滩", TaskPriority.Optional)
                : new("forage", "去森林走一圈", d.Location == "Forest" ? "沿森林里靠河的小路散散步。" : "从农场南口进煤矿森林，顺着小路往河边走。", "看看路边有没有能捡的东西。走到河边就可以折返。", "煤矿森林", TaskPriority.Optional));
        }
        if (cards.Count == 0 || d.Time >= 2000)
            cards.Add(new("rest", "回农舍收工", home ? "回农舍，床就在屋里。" : "沿原路返回农场，进农舍休息。", "收好明天要带的工具，准备好就上床存档。", "农场", TaskPriority.Optional));
        return cards;
    }

    private static string FurnaceMaterials(FarmDay d)
    {
        var missing = new List<string>();
        if (d.BagCopper < 20) missing.Add($"{20 - d.BagCopper} 个铜矿石");
        if (d.BagStone < 25) missing.Add($"{25 - d.BagStone} 个石头");
        return missing.Count > 0 ? $"从箱子取出{string.Join("和", missing)}。" : "背包里的材料够了。";
    }
}
