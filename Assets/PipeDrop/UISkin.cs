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
    public Sprite iconBack, iconMenu, iconReset, iconSettings, iconMoves, iconWaits, iconLock;

    public bool HasTileArt => straight != null && corner != null;

    static UISkin current;
    static bool looked;
    public static UISkin Current
    {
        get
        {
            if (!looked) { current = Resources.Load<UISkin>("PipeDropSkin"); looked = true; }
            return current;
        }
    }

    public Sprite BallTile(int colorIndex) => colorIndex == 1 ? ballTileBlue : colorIndex == 2 ? ballTileGrey : ballTileOrange;
    public Sprite Goal(int colorIndex) => colorIndex == 1 ? goalBlue : goalOrange;
    public Sprite Ball(int colorIndex) => colorIndex == 1 ? ballBlue : colorIndex == 2 ? ballGrey : ballOrange;
}

// Colour tokens from the Figma "Pipe Drop" variable collection.
public static class Theme
{
    static Color H(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

    public static readonly Color Canvas = H("#F6EFE3");
    public static readonly Color Board = H("#E9DDC8");
    public static readonly Color Slot = H("#DCCDB4");
    public static readonly Color Tile = H("#FFFCF5");
    public static readonly Color Card = H("#FFFFFF");
    public static readonly Color Divider = H("#E2D5BF");
    public static readonly Color EdgeTan = H("#D6C4A8");
    public static readonly Color Ink = H("#1F2638");
    public static readonly Color Muted = H("#8A8070");
    public static readonly Color OnAccent = H("#FFFFFF");
    public static readonly Color Orange = H("#FF7A1A");
    public static readonly Color OrangeEdge = H("#C9530A");
    public static readonly Color Blue = H("#2F7FEA");
    public static readonly Color Green = H("#20A86E");
    public static readonly Color GreenEdge = H("#137A4E");
    public static readonly Color Navy = H("#26324A");
    public static readonly Color NavyEdge = H("#141C2C");
    public static readonly Color Gold = H("#FFC229");
    public static readonly Color StarOff = H("#D9CCB7");
    public static readonly Color Red = H("#D9483B");
    public static readonly Color Dim = new Color(0.149f, 0.196f, 0.290f, 0.6f);
}
