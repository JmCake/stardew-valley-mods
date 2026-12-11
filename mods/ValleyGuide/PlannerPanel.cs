using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace ValleyGuide;

internal sealed class PlannerPanel
{
    private static readonly Color Ink = new(63, 39, 23);
    private static readonly Color Green = new(51, 90, 49);
    private readonly DailyPlan plan;
    private readonly Action collapse;
    private readonly Action preparations;
    private readonly Action<Card> details;
    private readonly Action<Card, TaskStatus> mark;
    private readonly bool showRoute;
    private readonly Point anchor;
    private Point viewport;
    private Rectangle body, close, prepare, previous, next, open, complete, skip, important;
    private Rectangle[] rows = Array.Empty<Rectangle>();
    private Card selected;
    private int offset;
    private int routeY;

    internal PlannerPanel(DailyPlan plan, GuideConfig config, Action collapse, Action<Card> details, Action<Card, TaskStatus> mark,
        Action preparations)
    {
        this.plan = plan;
        this.collapse = collapse;
        this.details = details;
        this.mark = mark;
        this.preparations = preparations;
        showRoute = config.BuildDailyRoute;
        anchor = new Point(config.Left, config.Top);
        selected = plan.Rows.Count > 0 ? plan.Rows[0] : null;
        Layout();
    }

    private void Layout()
    {
        viewport = new Point(Game1.uiViewport.Width, Game1.uiViewport.Height);
        int width = Math.Min(680, Math.Max(172, viewport.X - 16));
        int line = Game1.smallFont.LineSpacing;
        int rowHeight = line + 12;
        int buttonHeight = Math.Max(27, line + 10);
        int top = (showRoute ? line * 2 : line) + 38;
        int footer = buttonHeight * 2 + 26;
        int count = Math.Clamp((viewport.Y - 16 - top - footer) / (rowHeight + 4), 1, 7);
        int height = top + count * (rowHeight + 4) + footer;
        body = new Rectangle(
            Math.Clamp(anchor.X, 4, Math.Max(4, viewport.X - width - 4)),
            Math.Clamp(anchor.Y, 4, Math.Max(4, viewport.Y - height - 4)), width, height);
        close = new Rectangle(body.Right - 50, body.Y + 9, 40, buttonHeight);
        int prepareWidth = Math.Min(100, width / 3);
        prepare = new Rectangle(close.Left - prepareWidth - 5, close.Y, prepareWidth, buttonHeight);
        routeY = body.Y + line + 23;
        rows = new Rectangle[count];
        for (int i = 0; i < rows.Length; i++)
            rows[i] = new Rectangle(body.X + 12, body.Y + top + i * (rowHeight + 4), width - 24, rowHeight);
        int navY = body.Bottom - 2 * (buttonHeight + 6) - 5;
        int navWidth = Math.Min(96, (width - 28) / 3);
        previous = new Rectangle(body.X + 12, navY, navWidth, buttonHeight);
        next = new Rectangle(body.Right - 12 - navWidth, navY, navWidth, buttonHeight);
        int actionY = body.Bottom - buttonHeight - 11;
        int buttonWidth = (width - 42) / 4;
        open = new Rectangle(body.X + 12, actionY, buttonWidth, buttonHeight);
        complete = new Rectangle(open.Right + 6, actionY, buttonWidth, buttonHeight);
        skip = new Rectangle(complete.Right + 6, actionY, buttonWidth, buttonHeight);
        important = new Rectangle(skip.Right + 6, actionY, buttonWidth, buttonHeight);
        offset = Math.Clamp(offset, 0, LastOffset);
    }

    private int LastOffset => plan.Rows.Count == 0 ? 0 : (plan.Rows.Count - 1) / rows.Length * rows.Length;

    private void EnsureLayout()
    {
        if (viewport.X != Game1.uiViewport.Width || viewport.Y != Game1.uiViewport.Height)
            Layout();
    }

    internal void Draw(SpriteBatch batch)
    {
        EnsureLayout();
        Point mouse = Game1.getMousePosition(true);
        IClickableMenu.drawTextureBox(batch, body.X, body.Y, body.Width, body.Height, Color.White);
        DrawText(batch, "今日计划", body.X + 16, body.Y + 12, prepare.X - body.X - 20, Green);
        if (showRoute)
        {
            string route = plan.Route.Length > 0 ? $"路线  {plan.Route}" : "今天暂无待办路线";
            DrawText(batch, route, body.X + 16, routeY, body.Width - 32, Ink);
        }
        else if (plan.Rows.Count == 0)
            DrawText(batch, "今天暂无待办", body.X + 16, routeY, body.Width - 32, Ink);
        GuidePanel.DrawButton(batch, close, "－", false, close.Contains(mouse));
        GuidePanel.DrawButton(batch, prepare, "提前准备", false, prepare.Contains(mouse));

        for (int i = 0; i < rows.Length && offset + i < plan.Rows.Count; i++)
        {
            Card card = plan.Rows[offset + i];
            string badge = plan.Status(card) switch
            {
                TaskStatus.Completed => "完成",
                TaskStatus.Skipped => "略过",
                _ when plan.IsImportant(card) => "重要",
                _ => card.Priority switch { TaskPriority.Urgent => "优先", TaskPriority.Optional => "有空", _ => "今天" }
            };
            GuidePanel.DrawButton(batch, rows[i], $"{badge}  {card.Title}", card == selected, rows[i].Contains(mouse));
        }

        if (offset > 0) GuidePanel.DrawButton(batch, previous, "上一页", false, previous.Contains(mouse));
        if (offset < LastOffset) GuidePanel.DrawButton(batch, next, "下一页", false, next.Contains(mouse));
        if (selected == null) return;

        TaskStatus status = plan.Status(selected);
        GuidePanel.DrawButton(batch, open, "详情", true, open.Contains(mouse));
        GuidePanel.DrawButton(batch, complete, status == TaskStatus.Completed ? "撤销完成" : "完成", false, complete.Contains(mouse));
        GuidePanel.DrawButton(batch, skip, status == TaskStatus.Skipped ? "恢复" : "略过", false, skip.Contains(mouse));
        GuidePanel.DrawButton(batch, important, plan.IsImportant(selected) ? "取消重要" : "重要", false, important.Contains(mouse));
    }

    private static void DrawText(SpriteBatch batch, string text, int x, int y, int width, Color color)
    {
        var font = Game1.smallFont;
        float scale = Math.Min(1f, width / font.MeasureString(text).X);
        batch.DrawString(font, text, new Vector2(x, y), color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    internal bool HandleInput(SButton button)
    {
        if (button == SButton.Escape)
        {
            collapse();
            return true;
        }
        return button == SButton.MouseLeft && Click(Game1.getMousePosition(true));
    }

    private bool Click(Point point)
    {
        EnsureLayout();
        if (close.Contains(point)) collapse();
        else if (prepare.Contains(point)) preparations();
        else if (offset > 0 && previous.Contains(point)) ChangePage(-1);
        else if (offset < LastOffset && next.Contains(point)) ChangePage(1);
        else if (selected != null && open.Contains(point)) details(selected);
        else if (selected != null && complete.Contains(point))
            ChangeStatus(plan.Status(selected) == TaskStatus.Completed ? TaskStatus.Pending : TaskStatus.Completed);
        else if (selected != null && skip.Contains(point))
            ChangeStatus(plan.Status(selected) == TaskStatus.Skipped ? TaskStatus.Pending : TaskStatus.Skipped);
        else if (selected != null && important.Contains(point))
        {
            plan.ToggleImportant(selected);
            FollowSelection();
        }
        else
        {
            for (int i = 0; i < rows.Length && offset + i < plan.Rows.Count; i++)
            {
                if (!rows[i].Contains(point)) continue;
                selected = plan.Rows[offset + i];
                return true;
            }
            return false;
        }
        return true;
    }

    private void ChangePage(int direction)
    {
        offset += direction * rows.Length;
        selected = plan.Rows[offset];
    }

    private void ChangeStatus(TaskStatus status)
    {
        mark(selected, status);
        FollowSelection();
    }

    private void FollowSelection()
    {
        int index = plan.Rows.IndexOf(selected);
        if (index >= 0) offset = index / rows.Length * rows.Length;
    }
}
