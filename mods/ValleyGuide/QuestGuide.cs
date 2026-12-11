using System;
using System.Collections.Generic;
using System.Linq;
using StardewValley;
using StardewValley.Quests;

namespace ValleyGuide;

internal sealed record QuestTip(string Title, string Route, string Action, string Area, string Keywords);

internal static class QuestGuide
{
    internal static readonly Dictionary<string, QuestTip> Tips = new(StringComparer.Ordinal)
    {
        ["100"] = new("罗宾丢失的斧子", "从玛妮牧场往南走，跨过河上的木桥，去煤矿森林东南角沿着崖壁找。",
            "斧子在下水道出口附近的地上。捡起后去山区木匠店找罗宾，按 M 能看她当前的位置。", "煤矿森林", "罗宾遗失的斧头 斧子 斧头 Robin Lost Axe"),
        ["102"] = new("镇长的短裤", "从农场南口到玛妮牧场，进店后去玛妮卧室。",
            "卧室门通常要与玛妮至少两颗心才能进入。拿起紫色短裤，去镇上找刘易斯交还。", "玛妮牧场", "刘易斯 镇长 幸运紫色短裤 紫裤 Lewis Mayor Shorts"),
        ["107"] = new("黑莓篮子", "从农场东口到巴士站，走上公路，一直向左进入西侧公路。",
            "篮子在隧道口附近的路边。捡起后按 M 找莱纳斯，他的帐篷在木匠店北侧。", "巴士站以西", "莱纳斯 篮筐 篮子 黑莓 Blackberry Basket Linus"),
        ["2"] = new("神秘的齐 · 彩虹贝壳", "去山区北边的铁路站台。",
            "把一个彩虹贝壳放进站台的盒子。贝壳可以在夏天的海滩捡到。", "铁路", "齐 彩虹贝壳 火车站 Qi"),
        ["3"] = new("神秘的齐 · 甜菜", "去镇长庄园，进屋找刘易斯的冰箱。",
            "带 10 个甜菜。种子可以在沙漠的绿洲买到，甜菜在秋季露天种植。", "鹈鹕镇", "齐 甜菜 冰箱"),
        ["4"] = new("神秘的齐 · 沙龙", "坐巴士去沙漠，找西侧的巨大骨架。",
            "拿着太阳精华，与骨架的头部交互。", "卡利科沙漠", "齐 沙龙 太阳精华 沙漠 骨架"),
        ["5"] = new("神秘的齐 · 俱乐部卡", "回到自家农舍外，查看紧挨房屋的木柴堆。",
            "与柴堆交互拿俱乐部卡。拿到后可进入沙漠绿洲商店后面的赌场。", "农场", "齐 木柴 赌场 俱乐部卡"),
        ["27"] = new("哥布林问题", "从铁路旁的山洞进女巫沼泽，走到挡路的哥布林面前。",
            "送一份虚空蛋黄酱让他让路。进小屋拿魔法墨水，然后交给法师。", "女巫沼泽", "哥布林 女巫 魔法墨水 虚空蛋黄酱"),
        ["28"] = new("暗黑护身符", "进下水道找科罗布斯，他会打开通往变种虫穴的路。",
            "去虫穴取箱子里的护身符，再回铁路，把它用在挡住洞口的东西上。", "下水道", "暗黑护身符 科罗布斯 变种虫穴"),
        ["30"] = new("秘文纸条", "去卡利科沙漠西北方，用骷髅钥匙进骷髅洞穴。",
            "按秘密纸条的约定下到 100 层。带好食物、炸弹或楼梯，当天到达目标层。", "骷髅洞穴", "秘密纸条 10 号 齐 一百层 100 层"),
        ["31"] = new("冬日谜团", "从巴士站进镇，沿雪地脚印往镇西北的游乐场走。",
            "在游乐场右边找到脚印通向的灌木，与它互动拿放大镜。", "鹈鹕镇", "冬日谜团 影子 灌木 放大镜 秘密纸条"),
        ["130"] = new("海盗的妻子", "从姜岛西部海边的伯迪开始，根据背包里的道具找下一位村民。",
            "交换顺序是肯特 → 格斯 → 桑迪 → 乔治 → 法师 → 威利。最后把海盗项链送回给伯迪。", "姜岛", "海盗 伯迪 肯特 海盗项链 Birdie Pirate")
    };

    internal static QuestTip Find(Quest quest)
    {
        if (quest is LostItemQuest lost && lost.itemFound.Value)
        {
            var recipient = Game1.getCharacterFromName(lost.npcName.Value);
            string name = recipient?.displayName ?? lost.npcName.Value;
            string area = recipient?.currentLocation?.DisplayName;
            return new QuestTip(quest.questTitle,
                area != null ? $"按 M 找到{name}，目前在{area}。" : $"按 M 查看{name}的位置。",
                "任务物品已找到，拿着交给对方。", area ?? "", name);
        }
        if (Tips.TryGetValue(quest.id.Value ?? "", out var tip))
            return tip;
        if (quest is LostItemQuest item)
        {
            string area = Game1.getLocationFromName(item.locationOfItem.Value)?.DisplayName ?? item.locationOfItem.Value;
            string name = Game1.getCharacterFromName(item.npcName.Value)?.displayName ?? item.npcName.Value;
            return new QuestTip(quest.questTitle, $"先去{area}，物品在地图坐标 ({item.tileX.Value}, {item.tileY.Value}) 附近。",
                $"带回去交给{name}。按 M 查看要去的区域。", area ?? "", name);
        }
        return null;
    }

    internal static IEnumerable<Quest> Active(Farmer player) =>
        player.questLog.Where(quest => quest != null && !quest.completed.Value && !quest.IsHidden());
}
