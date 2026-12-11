using System;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace NPCMapLocations.Framework.Menus;

internal sealed class MapTravelOverlay
{
    private sealed record Pin(int Index, string Label, WorldMapPosition Position, bool Unlocked);

    private static readonly Color PinColor = new(26, 145, 127);
    private readonly IValleyGuideWarpApi Api;
    private Pin[]? Pins;
    private (int Index, string Message)? Failure;

    public MapTravelOverlay(IValleyGuideWarpApi api)
    {
        this.Api = api;
    }

    public bool ReceiveLeftClick(Point mouse, Rectangle map, string regionId)
    {
        if (regionId != "Valley")
            return false;

        if (GetButtonBounds(map).Contains(mouse))
        {
            this.Pins = this.Pins is null ? this.LoadPins(regionId) : null;
            this.Failure = null;
            return true;
        }

        if (this.GetPinAt(mouse, map) is not { } target)
            return false;

        IClickableMenu? menu = Game1.activeClickableMenu;
        string? failure = this.Api.WarpTo(target.Index);
        if (failure is not null)
            this.Failure = (target.Index, failure);
        else if (ReferenceEquals(Game1.activeClickableMenu, menu))
            Game1.exitActiveMenu();
        return true;
    }

    public void Draw(SpriteBatch batch, Rectangle map, string regionId)
    {
        if (regionId != "Valley")
            return;

        Point mouse = Game1.getMousePosition();
        Rectangle button = GetButtonBounds(map);
        Color buttonColor = this.Pins is not null ? new Color(191, 234, 213) : Color.White;
        if (button.Contains(mouse))
            buttonColor = new Color(232, 251, 227);
        IClickableMenu.drawTextureBox(batch, Game1.menuTexture, new Rectangle(0, 256, 60, 60),
            button.X, button.Y, button.Width, button.Height, buttonColor, 0.5f);

        string label = this.Pins is null ? "传送" : "关闭传送";
        Vector2 labelPosition = button.Center.ToVector2() - Game1.smallFont.MeasureString(label) / 2;
        Utility.drawTextWithShadow(batch, label, Game1.smallFont, labelPosition, Game1.textColor);

        if (this.Pins is null)
            return;

        Pin? hovered = this.GetPinAt(mouse, map);
        foreach (Pin pin in this.Pins)
        {
            Vector2 at = GetPinPosition(pin, map);
            float size = ReferenceEquals(hovered, pin) ? 18f : 15f;
            Color fill = pin.Unlocked ? PinColor : Color.Gray;
            batch.Draw(Game1.staminaRect, at, null, Color.White, MathHelper.PiOver4,
                new Vector2(0.5f), size, SpriteEffects.None, 0f);
            batch.Draw(Game1.staminaRect, at, null, fill, MathHelper.PiOver4,
                new Vector2(0.5f), size - 4f, SpriteEffects.None, 0f);
        }
    }

    public bool DrawTooltip(SpriteBatch batch, Rectangle map, string regionId)
    {
        if (regionId != "Valley")
            return false;

        Point mouse = Game1.getMousePosition();
        if (GetButtonBounds(map).Contains(mouse))
        {
            if (this.Pins is not null)
            {
                string hint = this.Pins.Length == 0 ? "这张地图没有可用的传送点。" : "点击地图上的地标传送。";
                IClickableMenu.drawHoverText(batch, hint, Game1.smallFont);
            }
            return true;
        }

        if (this.GetPinAt(mouse, map) is not { } pin)
            return false;

        string hintText = pin.Unlocked ? "点击传送" : "尚未开放";
        if (this.Failure is { } failure && failure.Index == pin.Index)
            hintText = failure.Message;
        IClickableMenu.drawHoverText(batch, $"{pin.Label}\n{hintText}", Game1.smallFont);
        return true;
    }

    private Pin[] LoadPins(string regionId) =>
        this.Api.GetDestinations().Select((destination, index) =>
        {
            var position = ModEntry.GetWorldMapPosition(destination.LocationName, destination.Tile.X, destination.Tile.Y);
            return new Pin(index, destination.Label, position, destination.Unlocked);
        }).Where(pin => pin.Position.RegionId == regionId).ToArray();

    private static Rectangle GetButtonBounds(Rectangle map) =>
        new(Math.Max(map.Left, 0) + 14, Math.Min(map.Bottom, Game1.uiViewport.Height) - 60, 132, 46);

    private static Vector2 GetPinPosition(Pin pin, Rectangle map) =>
        new(map.Left + pin.Position.X, map.Top + pin.Position.Y);

    private Pin? GetPinAt(Point mouse, Rectangle map) =>
        this.Pins?.Select(pin => (Pin: pin, Distance: Vector2.DistanceSquared(GetPinPosition(pin, map), mouse.ToVector2())))
            .Where(candidate => candidate.Distance <= 16 * 16)
            .OrderBy(candidate => candidate.Distance)
            .Select(candidate => candidate.Pin)
            .FirstOrDefault();
}
