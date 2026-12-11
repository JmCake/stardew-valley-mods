using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using StardewValley;
using StardewValley.Quests;
using StardewValley.SpecialOrders;

namespace ValleyGuide;

internal sealed record BookArticle(string Title, string Body, string Link = null, string RelatedWiki = null, bool FromWiki = false);

internal sealed record BookRow(string Title, string Keywords, Func<BookArticle> Read);
internal sealed record WikiPage(string Id, string Title, string Summary, string Url);
internal sealed record WikiIndex(string Snapshot, WikiPage[] Pages);

internal sealed class BookCatalog
{
    private const string WikiRoot = "https://zh.stardewvalleywiki.com/";
    private readonly string archivePath;
    private readonly WikiPage[] pages = Array.Empty<WikiPage>();
    private readonly Dictionary<string, WikiPage> byTitle;
    internal string Snapshot { get; }
    internal int WikiCount => pages.Length;

    internal BookCatalog(string archivePath)
    {
        this.archivePath = archivePath;
        if (File.Exists(archivePath))
        {
            using var archive = ZipFile.OpenRead(archivePath);
            using var index = archive.GetEntry("index.json").Open();
            var data = JsonSerializer.Deserialize<WikiIndex>(index, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            Snapshot = data.Snapshot;
            pages = data.Pages.GroupBy(page => page.Title, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()).ToArray();
        }
        byTitle = pages.ToDictionary(page => page.Title, StringComparer.OrdinalIgnoreCase);
    }

    internal static string WikiLink(string title) => WikiRoot + Uri.EscapeDataString(title.Replace(' ', '_'));

    internal BookArticle FindWiki(string title)
    {
        if (byTitle.TryGetValue(title, out var page))
            return ReadWiki(page);
        return new BookArticle(title, "可以打开中文维基查看这个词条。", WikiLink(title));
    }

    private BookArticle ReadWiki(WikiPage page)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        using var text = new StreamReader(archive.GetEntry($"pages/{page.Id}.txt").Open());
        return new BookArticle(page.Title, text.ReadToEnd(), page.Url, FromWiki: true);
    }

    internal IReadOnlyList<BookRow> Directory()
    {
        (string Label, string Page)[] sections =
        {
            ("节日与日历", "日历"), ("村民与生日", "居民"), ("礼物与友谊", "友谊"),
            ("农作物与种子", "农作物"), ("鱼类与钓鱼", "鱼"), ("日志与委托", "任务"),
            ("社区中心收集包", "收集包"), ("博物馆捐献", "博物馆"), ("打造与配方", "打造"),
            ("烹饪与食谱", "烹饪"), ("动物与产品", "动物"), ("矿井与采矿", "矿井"),
            ("秘密纸条", "秘密纸条"), ("姜岛", "姜岛"), ("鹈鹕镇", "鹈鹕镇"), ("技能", "技能")
        };
        var rows = sections.Select(section => new BookRow(section.Label, section.Page, () => FindWiki(section.Page))).ToList();
        rows.AddRange(PreparationGuide.Festivals.Select(FestivalRow));
        return rows;
    }

    internal IReadOnlyList<BookRow> Search(string query)
    {
        var words = query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
            return Directory();

        var results = new List<BookRow>();
        results.AddRange(PreparationGuide.Festivals.Select(FestivalRow));
        results.AddRange(QuestGuide.Tips.Values.Select(tip => new BookRow(tip.Title, tip.Keywords,
            () => new BookArticle(tip.Title, $"{tip.Route}\n\n{tip.Action}", RelatedWiki: "任务"))));
        results.AddRange(pages.Select(page => new BookRow(page.Title, page.Summary, () => ReadWiki(page))));
        return results.Where(row => words.All(word => Contains(row.Title, word) || Contains(row.Keywords, word)))
            .OrderBy(row => row.Title.Equals(query.Trim(), StringComparison.OrdinalIgnoreCase) ? 0
                : row.Title.StartsWith(query.Trim(), StringComparison.OrdinalIgnoreCase) ? 1
                : Contains(row.Title, query.Trim()) ? 2 : 3)
            .ThenBy(row => row.Title.Length)
            .DistinctBy(row => row.Title)
            .ToArray();
    }

    private static bool Contains(string text, string query) => text?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;

    private static BookRow FestivalRow(FestivalGuide festival) =>
        new(festival.Title, $"{festival.Prepare} {festival.Visit}", () => new BookArticle(festival.Title,
            PreparationGuide.FestivalText(festival, Game1.player.Money), RelatedWiki: festival.WikiTitle));

    internal static IReadOnlyList<BookRow> Upcoming() => PreparationGuide.Read()
        .Select(notice => new BookRow(notice.Heading, notice.Summary, () => new BookArticle(
            notice.Heading, notice.Detail, RelatedWiki: notice.WikiTitle))).ToArray();

    internal static IReadOnlyList<BookRow> Journal()
    {
        var player = Game1.player;
        var rows = QuestGuide.Active(player)
            .Select(quest => new BookRow(quest.questTitle, "", () => BuildJournalArticle(quest))).ToList();
        if (player.team?.specialOrders is { } orders)
        {
            foreach (var order in orders)
            {
                if (order.IsHidden() || order.questState.Value != SpecialOrderStatus.InProgress) continue;
                rows.Add(new BookRow(order.GetName(), "", () => new BookArticle(order.GetName(),
                    string.Join("\n\n", order.GetObjectiveDescriptions().Append(order.GetDescription())), RelatedWiki: "任务")));
            }
        }
        return rows;
    }

    private static BookArticle BuildJournalArticle(Quest quest)
    {
        var paragraphs = new List<string>();
        string related = "任务";
        if (QuestGuide.Find(quest) is { } tip)
        {
            paragraphs.Add(tip.Route);
            paragraphs.Add(tip.Action);
        }
        else if (quest is ItemDeliveryQuest delivery)
        {
            var item = ItemRegistry.GetData(delivery.ItemId.Value);
            var npc = Game1.getCharacterFromName(delivery.target.Value);
            if (item != null)
            {
                related = item.DisplayName;
                int needed = Math.Max(1, delivery.number.Value);
                int carried = Game1.player.Items.Where(i => i?.QualifiedItemId == item.QualifiedItemId).Sum(i => i.Stack);
                paragraphs.Add($"需要 {needed} 个{item.DisplayName}，背包里有 {carried} 个。点「查攻略」可查看物品的获取方法。");
            }
            if (npc?.currentLocation != null)
                paragraphs.Add($"{npc.displayName}目前在{npc.currentLocation.DisplayName}。带上委托物品，按 M 找到对方。");
        }
        paragraphs.AddRange(quest.GetObjectiveDescriptions().Where(text => !string.IsNullOrWhiteSpace(text)));
        string description = quest.GetDescription();
        if (!string.IsNullOrWhiteSpace(description)) paragraphs.Add(description);
        return new BookArticle(quest.questTitle, string.Join("\n\n", paragraphs.Distinct()), RelatedWiki: related);
    }
}
