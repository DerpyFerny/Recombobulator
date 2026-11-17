using TMPro;
using UnityEngine;

// The Figma design system, as Unity assets: fonts, the exported tile/icon sprites and generated rounded shapes.
// Lives at Assets/PipeDrop/Resources/PipeDropSkin.asset (made by Pipe Drop > Import Figma Art) and is loaded automatically.
[CreateAssetMenu(menuName = "Pipe Drop/UI Skin", fileName = "PipeDropSkin")]
public class UISkin : ScriptableObject
{
    [Header("Fonts (Baloo 2 for headings, Nunito for body text)")]
    public TMP_FontAsset display;     // Baloo 2 ExtraBold: logo, titles, buttons, numbers
    public TMP_FontAsset heading;     // Baloo 2 Bold: section headings
    public TMP_FontAsset body;        // Nunito SemiBold
    public TMP_FontAsset bodyBold;    // Nunito Bold: captions
    public TMP_FontAsset bodyBlack;   // Nunito ExtraBold: labels, counter values

    [Header("Shapes")]
    public Sprite rounded;            // 9-sliced rounded rectangle for UI (corner radius set per Image)
    public Sprite roundedWorld;       // same shape for world-space panels (board, tray)

    [Header("Board tiles (48px Figma tile = 1 Unity unit, drawn in their base orientation)")]
    public Sprite slot, straight, corner, tee, cross, oneWay, rock, pit;
    public Sprite booster, gate, gateOpen, plate, plateHeld, lift, liftCornerRU, liftCornerUR;
    public Sprite ballTileOrange, ballTileBlue, ballTileGrey, goalOrange, goalBlue;

    [Header("Balls, stars and icons")]
    public Sprite ballOrange, ballBlue, ballGrey, starOn, starOff;
    public Sprite iconBack, iconMenu, iconReset, iconSettings, iconMoves, iconWaits, iconLock, iconShop;

    [Header("White glyphs (Art/Glyphs.png), tinted in code: settings toggles")]
    public Sprite glyphSound, glyphMusic, glyphVibration, glyphHint;
    [Tooltip("Tutorial / hint pointing hand (cell 4 of Glyphs.png, already coloured)")]
    public Sprite hand;

    public bool HasTileArt => straight != null && corner != null;

    // One skin per shop theme: Resources/PipeDropSkin (Classic) and Resources/PipeDropSkin_<themeId>.
    static readonly System.Collections.Generic.Dictionary<string, UISkin> cache = new System.Collections.Generic.Dictionary<string, UISkin>();

    public static string ResourceName(string themeId) => themeId == ThemeShop.DefaultId ? "PipeDropSkin" : "PipeDropSkin_" + themeId;

    // The skin of a theme (falls back to Classic if that theme's sheet hasn't been imported).
    public static UISkin For(string themeId)
    {
        if (cache.TryGetValue(themeId, out var s) && s != null) return s;
        s = Resources.Load<UISkin>(ResourceName(themeId));
        if (s == null || !s.HasTileArt) s = Resources.Load<UISkin>("PipeDropSkin");
        cache[themeId] = s;
        return s;
    }

    // The skin of the theme on screen (equipped, or the one being previewed).
    public static UISkin Current => For(ThemeShop.Current.id);

    public Sprite BallTile(int colorIndex) => colorIndex == 1 ? ballTileBlue : colorIndex == 2 ? ballTileGrey : ballTileOrange;
    public Sprite Goal(int colorIndex) => colorIndex == 1 ? goalBlue : goalOrange;
    public Sprite Ball(int colorIndex) => colorIndex == 1 ? ballBlue : colorIndex == 2 ? ballGrey : ballOrange;
}

// Colour tokens from the Figma "Pipe Drop" variable collection, in the theme on screen (see ThemeShop).
public static class Theme
{
    static ThemePalette P => ThemeShop.Current.palette;

    public static Color Canvas => P.canvas;
    public static Color Board => P.board;
    public static Color Slot => P.slot;
    public static Color Tile => P.tile;
    public static Color Card => P.card;
    public static Color Divider => P.divider;
    public static Color EdgeTan => P.edge;
    public static Color Ink => P.ink;
    public static Color Muted => P.muted;
    public static Color OnAccent => P.onAccent;
    public static Color Orange => P.orange;
    public static Color OrangeEdge => P.orangeEdge;
    public static Color Blue => P.blue;
    public static Color Green => P.green;
    public static Color GreenEdge => P.greenEdge;
    public static Color Navy => P.navy;
    public static Color NavyEdge => P.navyEdge;
    public static Color Gold => P.starGold;
    public static Color StarOff => P.starOff;
    public static readonly Color Red = new Color(0.851f, 0.282f, 0.231f);
    public static Color Dim => new Color(P.navy.r, P.navy.g, P.navy.b, 0.6f);
}
