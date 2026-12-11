using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace ValleyGuide;

internal sealed class GuideBookMenu : IClickableMenu
{
    private static readonly Color Ink = new(68, 43, 27);
    private static readonly Color Green = new(54, 84, 52);
    private static readonly Color Paper = new(255, 244, 213);
    private static readonly string[] Tabs = { "目录", "提前准备", "我的日志" };
    private static readonly string[] EmptyMessages = { "没有找到相关词条。", "最近没有需要提前准备的生日或节日。", "当前日志里没有进行中的任务。" };
    private readonly BookCatalog catalog;
    private readonly TextBox search;
    private readonly Rectangle[] tabs = new Rectangle[Tabs.Length];
    private readonly HashSet<char> glyphs = new(Game1.smallFont.Characters);
    private Rectangle frame, close, searchArea, list, reader, previous, next, related, source, back;
    private IReadOnlyList<BookRow> rows;
    private BookArticle article, parentArticle;
    private string[] lines = Array.Empty<string>();
    private string query = "";
    private string notice = "";
    private int tab, selected = -1, rowOffset, lineOffset;
    private int lineHeight, rowHeight;

    internal GuideBookMenu(BookCatalog catalog, bool openPreparation)
    {
        this.catalog = catalog;
        search = new TextBox(Game1.content.Load<Texture2D>("LooseSprites\\textBox"), null, Game1.smallFont, Ink)
        {
            textLimit = 80
        };
        tab = openPreparation ? 1 : 0;
        Layout();
        RefreshRows();
    }

    private void Layout()
    {
        int w = Math.Min(1120, Game1.uiViewport.Width - 24);
        int h = Math.Min(800, Game1.uiViewport.Height - 20);
        frame = new Rectangle((Game1.uiViewport.Width - w) / 2, (Game1.uiViewport.Height - h) / 2, w, h);
        xPositionOnScreen = frame.X;
        yPositionOnScreen = frame.Y;
        width = w;
        height = h;
        lineHeight = Game1.smallFont.LineSpacing + 2;
        rowHeight = Math.Max(30, lineHeight + 10);
        close = new Rectangle(frame.Right - 54, frame.Top + 9, 40, 36);
        for (int i = 0; i < tabs.Length; i++)
            tabs[i] = new Rectangle(frame.X + 16 + i * 108, frame.Y + 50, 104, 38);
        searchArea = new Rectangle(frame.X + 18, frame.Y + 93, w - 36, 48);
        search.X = searchArea.X;
        search.Y = searchArea.Y;
        search.Width = searchArea.Width;
        int sideWidth = Math.Clamp(w / 3, 124, 326);
        int pageHeight = Math.Max(rowHeight, h - 195 - lineHeight);
        list = new Rectangle(frame.X + 16, frame.Y + 147, sideWidth, pageHeight);
        reader = new Rectangle(list.Right + 16, list.Y, frame.Right - list.Right - 32, pageHeight);
        int footer = list.Bottom + 6;
        int navWidth = Math.Min(96, (sideWidth - 8) / 2);
        previous = new Rectangle(list.Left, footer, navWidth, 37);
        next = new Rectangle(list.Right - navWidth, footer, navWidth, 37);
        int linkWidth = Math.Min(118, (reader.Width - 12) / 3);
        related = new Rectangle(reader.X, footer, linkWidth, 37);
        source = new Rectangle(reader.Right - linkWidth, footer, linkWidth, 37);
        back = new Rectangle(related.Right + 6, footer, linkWidth, 37);
        ReflowArticle();
    }

    internal void ReleaseKeyboard()
    {
        if (search.Selected)
            search.Selected = false;
    }

    protected override void cleanupBeforeExit()
    {
        ReleaseKeyboard();
        base.cleanupBeforeExit();
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds)
    {
        Layout();
        rowOffset = Math.Clamp(rowOffset, 0, MaxRowOffset);
    }

    public override void update(GameTime time)
    {
        base.update(time);
        string text = search.Text.Trim();
        if (text == query) return;
        query = text;
        tab = 0;
        RefreshRows();
    }

    private void RefreshRows()
    {
        rows = tab switch
        {
            1 => BookCatalog.Upcoming(),
            2 => BookCatalog.Journal(),
            _ => query.Length == 0 ? catalog.Directory() : catalog.Search(query)
        };
        rowOffset = 0;
        SelectRow(rows.Count == 0 ? -1 : 0);
    }

    private void SelectRow(int index)
    {
        selected = index;
        parentArticle = null;
        notice = "";
        article = selected >= 0 ? rows[selected].Read() : null;
        lineOffset = 0;
        ReflowArticle();
    }

    private void ReflowArticle()
    {
        lines = article == null ? Array.Empty<string>() : Display(article.Body).Split('\n')
            .SelectMany(line => GuidePanel.Wrap(line, Math.Max(30, reader.Width - 22), Game1.smallFont, 1).Split('\n')).ToArray();
        lineOffset = Math.Clamp(lineOffset, 0, MaxLineOffset);
    }

    private string Display(string text) => new(text.Select(c => c == '\n' || glyphs.Contains(c) ? c : '?').ToArray());
    private int RowCount => Math.Max(1, list.Height / rowHeight);
    private int LineCount => Math.Max(1, (reader.Height - lineHeight - 16) / lineHeight);
    private int MaxRowOffset => Math.Max(0, (rows?.Count ?? 0) - RowCount);
    private int MaxLineOffset => Math.Max(0, lines.Length - LineCount);
    private Rectangle RowBounds(int index) => new(list.X, list.Y + index * rowHeight, list.Width, rowHeight - 2);

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        var mouse = new Point(x, y);
        if (close.Contains(mouse))
        {
            exitThisMenu();
            return;
        }
        search.Selected = searchArea.Contains(mouse);
        if (search.Selected) return;
        for (int i = 0; i < tabs.Length; i++)
        {
            if (!tabs[i].Contains(mouse)) continue;
            tab = i;
            search.Text = query = "";
            RefreshRows();
            return;
        }
        if (previous.Contains(mouse))
            rowOffset = Math.Max(0, rowOffset - RowCount);
        else if (next.Contains(mouse))
            rowOffset = Math.Min(MaxRowOffset, rowOffset + RowCount);
        else if (article?.RelatedWiki != null && related.Contains(mouse))
        {
            parentArticle = article;
            article = catalog.FindWiki(article.RelatedWiki);
            lineOffset = 0;
            ReflowArticle();
        }
        else if (parentArticle != null && back.Contains(mouse))
        {
            article = parentArticle;
            parentArticle = null;
            lineOffset = 0;
            ReflowArticle();
        }
        else if (article?.Link != null && source.Contains(mouse))
            OpenSource(article.Link);
        else if (list.Contains(mouse))
        {
            int index = rowOffset + (mouse.Y - list.Y) / rowHeight;
            if (index < rows.Count && index < rowOffset + RowCount)
                SelectRow(index);
        }
    }

    private void OpenSource(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            uri.Host != "zh.stardewvalleywiki.com")
            return;
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { notice = "无法打开默认浏览器。"; }
    }

    public override void receiveScrollWheelAction(int direction)
    {
        int step = -Math.Sign(direction) * 3;
        if (list.Contains(Game1.getMousePosition(true)))
            rowOffset = Math.Clamp(rowOffset + step, 0, MaxRowOffset);
        else
            lineOffset = Math.Clamp(lineOffset + step, 0, MaxLineOffset);
    }

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape)
        {
            if (search.Selected) ReleaseKeyboard();
            else exitThisMenu();
        }
        else if (!search.Selected)
        {
            int step = key switch { Keys.Down => 1, Keys.Up => -1, Keys.PageDown => LineCount, Keys.PageUp => -LineCount, _ => 0 };
            lineOffset = Math.Clamp(lineOffset + step, 0, MaxLineOffset);
        }
    }

    public override void draw(SpriteBatch batch)
    {
        batch.Draw(Game1.staminaRect, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * .45f);
        drawTextureBox(batch, frame.X, frame.Y, frame.Width, frame.Height, Color.White);
        Point mouse = Game1.getMousePosition(true);
        Text(batch, "星露谷百科", frame.X + 20, frame.Y + 15, frame.Width - 86, Green);
        GuidePanel.DrawButton(batch, close, "×", false, close.Contains(mouse));
        for (int i = 0; i < tabs.Length; i++)
            GuidePanel.DrawButton(batch, tabs[i], Tabs[i], i == tab && query.Length == 0, tabs[i].Contains(mouse));

        search.Draw(batch);
        if (!search.Selected && search.Text.Length == 0)
            Text(batch, "搜索攻略、物品或村民，如 草莓、罗宾、黑莓篮子", search.X + 14, search.Y + 10, search.Width - 28, Green);

        batch.Draw(Game1.staminaRect, reader, Paper);
        for (int i = 0; i < RowCount && rowOffset + i < rows.Count; i++)
        {
            var bounds = RowBounds(i);
            GuidePanel.DrawButton(batch, bounds, Display(rows[rowOffset + i].Title), rowOffset + i == selected, bounds.Contains(mouse));
        }
        if (rowOffset > 0) GuidePanel.DrawButton(batch, previous, "上一页", false, previous.Contains(mouse));
        if (rowOffset < MaxRowOffset) GuidePanel.DrawButton(batch, next, "下一页", false, next.Contains(mouse));

        if (article == null)
            Text(batch, EmptyMessages[tab], reader.X + 11, reader.Y + 10, reader.Width - 22, Green);
        else
        {
            Text(batch, Display(article.Title), reader.X + 11, reader.Y + 8, reader.Width - 22, Green);
            for (int i = 0; i < LineCount && lineOffset + i < lines.Length; i++)
                Text(batch, lines[lineOffset + i], reader.X + 11, reader.Y + 10 + (i + 1) * lineHeight, reader.Width - 22, Ink);
            if (MaxLineOffset > 0)
            {
                int track = reader.Height - lineHeight - 12;
                int thumb = Math.Max(18, track * LineCount / lines.Length);
                int y = reader.Y + lineHeight + 4 + (track - thumb) * lineOffset / MaxLineOffset;
                batch.Draw(Game1.staminaRect, new Rectangle(reader.Right - 7, y, 4, thumb), Green * .65f);
            }
            if (article.RelatedWiki != null) GuidePanel.DrawButton(batch, related, "查攻略", true, related.Contains(mouse));
            if (parentArticle != null) GuidePanel.DrawButton(batch, back, "返回", false, back.Contains(mouse));
            if (article.Link != null) GuidePanel.DrawButton(batch, source, "Wiki 原文", false, source.Contains(mouse));
        }

        string footer = notice.Length != 0 ? notice
            : article?.FromWiki == true ? $"星露谷物语中文维基  ·  {catalog.Snapshot}  ·  CC BY-NC-SA 3.0"
            : tab == 0 && query.Length != 0 ? $"{rows.Count} 条搜索结果"
            : $"中文 Wiki  ·  {catalog.WikiCount:N0} 篇离线词条";
        Text(batch, Display(footer), frame.X + 18, frame.Bottom - lineHeight - 3, frame.Width - 36, Green);
        drawMouse(batch);
    }

    private static void Text(SpriteBatch batch, string text, int x, int y, int width, Color color)
    {
        if (text.Length == 0) return;
        float scale = Math.Min(1f, width / Math.Max(1, Game1.smallFont.MeasureString(text).X));
        batch.DrawString(Game1.smallFont, text, new Vector2(x, y), color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }
}
