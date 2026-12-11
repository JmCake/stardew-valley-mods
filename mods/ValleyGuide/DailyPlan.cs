using System;
using System.Collections.Generic;
using System.Linq;

namespace ValleyGuide;

public enum TaskStatus { Pending, Completed, Skipped }

public sealed class DailyProgress
{
    public int Day { get; set; } = -1;
    public Dictionary<string, TaskStatus> Status { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> Important { get; set; } = new(StringComparer.Ordinal);
}

internal sealed class DailyPlan
{
    internal DailyProgress Progress { get; private set; } = new();
    internal List<Card> Rows { get; private set; } = new();
    internal List<Card> Available { get; private set; } = new();
    internal string Route { get; private set; } = "";
    private List<Card> cards = new();
    private string currentArea = "";

    internal void Begin(int day, DailyProgress saved = null)
    {
        if (saved != null)
            Progress = saved;
        if (Progress.Day != day)
            Progress = new DailyProgress { Day = day, Important = Progress.Important ?? new(StringComparer.Ordinal) };
        Progress.Status ??= new(StringComparer.Ordinal);
        Progress.Important ??= new(StringComparer.Ordinal);
        cards.Clear();
        currentArea = "";
        Publish();
    }

    internal TaskStatus Status(Card card) => Progress.Status.GetValueOrDefault(Key(card));
    internal bool IsImportant(Card card) => Progress.Important.Contains(Key(card));

    internal void SetStatus(Card card, TaskStatus status)
    {
        if (status == TaskStatus.Pending) Progress.Status.Remove(Key(card));
        else Progress.Status[Key(card)] = status;
        Publish();
    }

    internal void ToggleImportant(Card card)
    {
        if (!Progress.Important.Add(Key(card))) Progress.Important.Remove(Key(card));
        Publish();
    }

    internal void Refresh(FarmDay day)
    {
        currentArea = day.AtHome ? "农场" : day.Location switch
        {
            "Farm" => "农场",
            "Town" => "鹈鹕镇",
            "Mountain" => "山区",
            "Mine" or "UndergroundMine" => "矿洞",
            "Beach" => "海滩",
            "Forest" => "煤矿森林",
            _ => ""
        };
        cards = cards.Where(card => Status(card) != TaskStatus.Pending)
            .Concat(Guide.Choose(day)).DistinctBy(Key).ToList();
        Publish();
    }

    private void Publish()
    {
        Available = cards.Where(card => Status(card) == TaskStatus.Pending)
            .OrderBy(card => !IsImportant(card)).ThenBy(card => card.Priority).ToList();
        Rows = Available.Concat(cards.Where(card => Status(card) != TaskStatus.Pending)).ToList();
        var areas = Available.Where(card => !string.IsNullOrWhiteSpace(card.Area))
            .GroupBy(card => card.Area, StringComparer.Ordinal)
            .OrderBy(group => !group.Any(IsImportant))
            .ThenBy(group => group.Min(card => card.Priority))
            .ThenBy(group => group.Key != currentArea)
            .Select(group => group.Key);
        Route = string.Join(" → ", areas);
    }

    private static string Key(Card card) => card.Id.StartsWith("mine/", StringComparison.Ordinal) ? "mine" : card.Id;
}
