using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace ValleyGuide;

internal sealed class GuidePanel
{
    private static readonly Color Ink = new(63, 39, 23);
    private static readonly Color Green = new(51, 90, 49);
    private static readonly Color Leaf = new(213, 229, 174);
    private readonly List<Card> cards;
    private readonly string pinnedId;
    private readonly Action<Card> setPin;
    private readonly Action collapse;
    private readonly GuideConfig config;
    private readonly Action<int> changeWalkingSpeed;
    private readonly Action<WarpDestination> warpTo;
    private readonly Point anchor;
    private readonly Rectangle[] destinations = new Rectangle[WarpDestination.All.Length];
    private Point viewport;
    private bool choosingDestination;
    private int index;
    private Rectangle body, next, pin, warp, close, slower, faster, back;
    private string title, directions, action;
    private float scale;
    private int line, inset, routeY, actionY;

    internal GuidePanel(List<Card> cards, int index, string pinnedId, GuideConfig config, Action<Card> setPin,
        Action collapse, Action<int> changeWalkingSpeed, Action<WarpDestination> warpTo)
    {
        this.cards = cards; this.index = index; this.pinnedId = pinnedId; this.setPin = setPin;
        this.config = config;
        this.collapse = collapse;
        this.changeWalkingSpeed = changeWalkingSpeed;
        this.warpTo = warpTo;
        anchor = new Point(config.Left, config.Top);
        Layout();
    }

    private void Layout()
    {
        int vw = Game1.uiViewport.Width, vh = Game1.uiViewport.Height;
        viewport = new Point(vw, vh);
        int w = Math.Min(500, Math.Max(160, vw - 24));
        const int gap = 10;
        scale = 1f;
        var font = Game1.smallFont;
        if (choosingDestination)
        {
            LayoutDestinations(w, vw, vh, gap);
            return;
        }

        int h;
        do
        {
            inset = (int)Math.Ceiling(24 * scale);
            line = (int)Math.Ceiling(font.LineSpacing * scale);
            int inner = w - 2 * inset;
            var card = cards[index];
            title = Wrap(card.Title, inner, font, scale);
            directions = Wrap(card.Route, inner, font, scale);
            action = Wrap(card.Action, inner, font, scale);
            int titleY = inset + line + 12;
            routeY = titleY + TextHeight(title) + 12;
            actionY = routeY + TextHeight(directions) + 10;
            h = actionY + TextHeight(action) + 2 * (line + 16) + 2 * inset + gap;
            if (h <= vh - 12 || scale <= .56f) break;
            scale -= .08f;
        } while (true);
        PositionBody(w, h, vw, vh);
        int bh = line + 16;
        bool multipleCards = cards.Count > 1;
        int innerWidth = w - 2 * inset;
        int bw = multipleCards ? (innerWidth - 2 * gap) / 3 : (innerWidth - gap) / 2;
        next = new(body.X + inset, body.Bottom - inset - bh, bw, bh);
        pin = new(multipleCards ? next.Right + gap : next.X, next.Y, bw, bh);
        warp = new(pin.Right + gap, pin.Y, body.Right - inset - pin.Right - gap, bh);
        int speedButtonWidth = Math.Min(42, innerWidth / 4);
        slower = new(next.X, next.Y - gap - bh, speedButtonWidth, bh);
        faster = new(body.Right - inset - speedButtonWidth, slower.Y, speedButtonWidth, bh);
    }

    private void LayoutDestinations(int w, int vw, int vh, int gap)
    {
        int columns = w >= 420 ? 3 : 2;
        int rows = (destinations.Length + columns - 1) / columns;
        int h, bh;
        do
        {
            inset = (int)Math.Ceiling(24 * scale);
            line = (int)Math.Ceiling(Game1.smallFont.LineSpacing * scale);
            bh = line + 16;
            h = 2 * inset + bh + (rows + 1) * (bh + gap);
            if (h <= vh - 12 || scale <= .56f) break;
            scale -= .08f;
        } while (true);
        PositionBody(w, h, vw, vh);
        int left = body.X + inset;
        int bw = (w - 2 * inset - (columns - 1) * gap) / columns;
        int top = body.Y + inset + bh + gap;
        for (int i = 0; i < destinations.Length; i++)
            destinations[i] = new(left + i % columns * (bw + gap), top + i / columns * (bh + gap), bw, bh);
        back = new(left, body.Bottom - inset - bh, w - 2 * inset, bh);
    }

    private void PositionBody(int w, int h, int vw, int vh)
    {
        int x = Math.Clamp(anchor.X, 4, Math.Max(4, vw - w - 4));
        int y = Math.Clamp(anchor.Y, 4, Math.Max(4, vh - h - 4));
        body = new(x, y, w, h);
        close = new(body.Right - inset - 36, y + 9, 42, line + 16);
    }

    private int TextHeight(string text) => text.Split('\n').Length * line;

    internal static string Wrap(string text, int width, SpriteFont font, float scale)
    {
        var result = new StringBuilder();
        var row = new StringBuilder();
        foreach (char c in text)
        {
            row.Append(c);
            if (row.Length < 2 || font.MeasureString(row).X * scale <= width) continue;
            row.Length--;
            result.Append(row).Append('\n');
            row.Clear().Append(c);
        }
        return result.Append(row).ToString();
    }

    internal static void DrawButton(SpriteBatch b, Rectangle r, string text, bool primary, bool hover, float s = 1f)
    {
        IClickableMenu.drawTextureBox(b, r.X, r.Y, r.Width, r.Height, Color.White);
        Color fill = primary ? Leaf : new Color(245, 222, 174);
        b.Draw(Game1.staminaRect, new Rectangle(r.X + 6, r.Y + 6, r.Width - 12, r.Height - 12),
            hover ? Color.Lerp(fill, Color.White, .32f) : fill);
        var size = Game1.smallFont.MeasureString(text);
        s = Math.Min(s, Math.Max(1, r.Width - 8) / size.X);
        size *= s;
        var pos = new Vector2((int)(r.Center.X - size.X / 2), (int)(r.Center.Y - size.Y / 2));
        b.DrawString(Game1.smallFont, text, pos, Ink, 0, Vector2.Zero, s, SpriteEffects.None, 0);
    }

    private void Label(SpriteBatch b, string text, int y, Color color)
    {
        b.DrawString(Game1.smallFont, text, new Vector2(body.X + inset, body.Y + y), color,
            0, Vector2.Zero, scale, SpriteEffects.None, 0);
    }

    private void EnsureLayout()
    {
        if (viewport.X != Game1.uiViewport.Width || viewport.Y != Game1.uiViewport.Height)
            Layout();
    }

    internal void Draw(SpriteBatch b)
    {
        EnsureLayout();
        var mouse = Game1.getMousePosition(true);
        IClickableMenu.drawTextureBox(b, body.X, body.Y, body.Width, body.Height, Color.White);
        DrawButton(b, close, "－", false, close.Contains(mouse), scale);
        if (choosingDestination)
        {
            Label(b, "传送到哪里？", inset - 2, Green);
            for (int i = 0; i < destinations.Length; i++)
                DrawButton(b, destinations[i], WarpDestination.All[i].Label, i == 0, destinations[i].Contains(mouse), scale);
            DrawButton(b, back, "返回向导", false, back.Contains(mouse), scale);
            return;
        }

        Label(b, "今天去哪？", inset - 2, Green);
        Label(b, title, inset + line + 12, Ink);
        Label(b, directions, routeY, Green);
        Label(b, action, actionY, Ink);
        DrawWalkingSpeed(b, mouse);
        if (cards.Count > 1) DrawButton(b, next, "换个目标", false, next.Contains(mouse), scale);
        DrawButton(b, pin, cards[index].Id == pinnedId ? "取消标记" : "记在屏边", true, pin.Contains(mouse), scale);
        DrawButton(b, warp, "传送", false, warp.Contains(mouse), scale);
    }

    private void DrawWalkingSpeed(SpriteBatch b, Point mouse)
    {
        DrawButton(b, slower, "－", false, slower.Contains(mouse), scale);
        DrawButton(b, faster, "＋", false, faster.Contains(mouse), scale);
        string text = $"行走速度 {config.WalkingSpeed:0.##}×";
        var size = Game1.smallFont.MeasureString(text);
        float textScale = Math.Min(scale, (faster.Left - slower.Right - 8) / size.X);
        var position = new Vector2(body.Center.X - size.X * textScale / 2, slower.Center.Y - size.Y * textScale / 2);
        b.DrawString(Game1.smallFont, text, position, Green, 0, Vector2.Zero, textScale, SpriteEffects.None, 0);
    }

    internal bool HandleInput(SButton button, SButton toggleKey, Func<SButton, bool> isDown)
    {
        if (button == toggleKey) collapse();
        else if (button == SButton.MouseLeft) return Click(Game1.getMousePosition(true));
        else if (choosingDestination)
        {
            if (button != SButton.Escape) return false;
            ShowDestinations(false);
        }
        else if (button is SButton.Left or SButton.Right or SButton.Enter && isDown(SButton.LeftAlt))
        {
            if (button == SButton.Enter) Pin();
            else Cycle(button == SButton.Left ? -1 : 1);
        }
        else if (button is SButton.DPadLeft or SButton.DPadRight or SButton.ControllerX && isDown(SButton.LeftShoulder))
        {
            if (button == SButton.ControllerX) Pin();
            else Cycle(button == SButton.DPadLeft ? -1 : 1);
        }
        else return false;
        return true;
    }

    private bool Click(Point point)
    {
        EnsureLayout();
        if (close.Contains(point)) collapse();
        else if (choosingDestination) return ClickDestination(point);
        else if (warp.Contains(point)) ShowDestinations(true);
        else if (slower.Contains(point)) changeWalkingSpeed(-1);
        else if (faster.Contains(point)) changeWalkingSpeed(1);
        else if (pin.Contains(point)) Pin();
        else if (cards.Count > 1 && next.Contains(point)) Cycle(1);
        else return false;
        return true;
    }

    private bool ClickDestination(Point point)
    {
        if (back.Contains(point))
        {
            ShowDestinations(false);
            return true;
        }
        for (int i = 0; i < destinations.Length; i++)
        {
            if (!destinations[i].Contains(point)) continue;
            warpTo(WarpDestination.All[i]);
            return true;
        }
        return false;
    }

    private void ShowDestinations(bool show)
    {
        choosingDestination = show;
        Layout();
    }

    private void Pin()
    {
        setPin(cards[index].Id == pinnedId ? null : cards[index]);
        collapse();
    }

    private void Cycle(int direction)
    {
        index = (index + direction + cards.Count) % cards.Count;
        Layout();
        Game1.playSound("shwip");
    }

}
