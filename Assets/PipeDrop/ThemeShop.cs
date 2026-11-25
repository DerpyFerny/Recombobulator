using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Colours of one shop theme (the Figma "Pipe Drop" variable collection, one mode per theme).
public class ThemePalette
{
    public Color canvas, board, slot, tile, card, divider, edge, ink, muted, onAccent,
                 orange, orangeEdge, blue, blueEdge, green, greenEdge, navy, navyEdge,
                 starGold, starOff, gold, grey, pitBase, lift;
}

public class ShopTheme
{
    public string id, name, blurb;
    public ThemePalette palette;
    public bool Free => id == ThemeShop.DefaultId;
}

// The theme shop: every theme re-skins the colours and the piece sprites (its own UISkin, exported from the Figma
// "Shop Themes" page). Themes cost stars: the spendable balance is every star earned (best stars on levels 1-10
// plus stars from Endless stages) minus 15 for each theme unlocked. Classic is free.
// Switching theme (equip or preview) reloads the scene, so every screen is rebuilt in the new look.
public static class ThemeShop
{
    public const string DefaultId = "classic";
    public const int Price = 15;
    public const int PreviewLevel = 10;          // the board played when trying a theme (two balls, quick to solve)
    const string EquippedKey = "pd_theme";
    const string UnlockedKey = "pd_themes_unlocked";

    public static readonly ShopTheme[] All =
    {
        Make("classic", "Classic", "The look you know: warm paper and navy pipes.",
             "#F6EFE3 #E9DDC8 #DCCDB4 #FFFCF5 #FFFFFF #E2D5BF #D6C4A8 #1F2638 #8A8070 #FFFFFF #FF7A1A #C9530A #2F7FEA #1D5DB5 #20A86E #137A4E #26324A #141C2C #FFC229 #D9CCB7 #F5BA21 #8F97A3 #121826 #8F5CEB"),
        Make("candy", "Candy Pop", "Bubblegum board, candy-cane pipes, gumdrop rocks.",
             "#FFEAF3 #FFD2E5 #FBBFD8 #FFFAFC #FFFFFF #F9CFE0 #EFB2CA #4A2330 #B07A8C #FFFFFF #FF7B54 #C94F2C #3FA4FF #1F78C9 #33C491 #1F8F68 #6B3A2E #47251C #FFC229 #F3C6D8 #FFB627 #B4A6B0 #3A1D16 #18B3A6"),
        Make("forest", "Forest Grove", "Wooden planks, bamboo pipes, mossy stones.",
             "#E6EEDD #C49F72 #B28E63 #F4EBD8 #FFFAF0 #D9C9A8 #CBB894 #263322 #7D846F #FFFFFF #EA7A2E #A84F14 #3B8FC4 #24678F #4F9A3C #336B24 #2F4A32 #1C2E1E #FFC229 #D6CDB3 #E0A82E #8E9488 #1C130A #8A5CC7"),
        Make("ocean", "Ocean Breeze", "Teal water, bubbly pipes, sandstone rocks.",
             "#DDF2F4 #2A8A9C #24798A #EFFAF9 #FFFFFF #BFE3E6 #A9D3D8 #0B2E3A #5F8C96 #FFFFFF #FF7A45 #C84E22 #2F8CFF #1C63BF #22B07D #14805A #0D3B4C #06222D #FFC229 #C5E0E3 #F0B429 #8FA4AA #03141B #7B5CF0"),
        Make("arctic", "Arctic Frost", "Frosted tiles, glassy pipes, ice-block rocks.",
             "#EEF6FB #CFE2EE #BDD5E5 #FFFFFF #FFFFFF #D3E5F0 #BCD3E2 #1D3347 #7F97A9 #FFFFFF #FF7A1A #C9530A #2F6FE0 #1D4FB0 #20A86E #137A4E #2D4A63 #1A2F42 #FFC229 #D1E1EB #F5BA21 #97A6B2 #0B1824 #7C6CF0"),
        Make("sunset", "Sunset Dunes", "Carved sandstone, beaded clay pipes, cacti.",
             "#FFE6CC #F2B183 #E9A070 #FFF5EB #FFFAF4 #F3CFAE #E7B48C #3F1D33 #A57A86 #FFFFFF #FF6A3D #C2401A #3A6FD8 #2550A8 #2FA36B #1D7449 #5A2A4A #3A1830 #FFC229 #EFC8A8 #F2A91D #A99A95 #24101B #8F5CEB"),
        Make("neon", "Midnight Neon", "Dark arcade with glowing neon pipes.",
             "#11132A #181A36 #21254A #3A4180 #20244A #383D6D #0A0C1F #F1F3FF #8D92C2 #FFFFFF #FF8A00 #B85F00 #5B6CFF #3A47C4 #2EE6A0 #13A06C #3B4290 #262B66 #FFD400 #3A3F6E #FFD400 #9AA0C8 #000000 #C06BFF")
    };

    static ShopTheme Make(string id, string name, string blurb, string hexes)
    {
        var h = hexes.Split(' ');
        int i = 0;
        Color N() { ColorUtility.TryParseHtmlString(h[i++], out var c); return c; }
        var p = new ThemePalette
        {
            canvas = N(), board = N(), slot = N(), tile = N(), card = N(), divider = N(), edge = N(), ink = N(), muted = N(), onAccent = N(),
            orange = N(), orangeEdge = N(), blue = N(), blueEdge = N(), green = N(), greenEdge = N(), navy = N(), navyEdge = N(),
            starGold = N(), starOff = N(), gold = N(), grey = N(), pitBase = N(), lift = N()
        };
        return new ShopTheme { id = id, name = name, blurb = blurb, palette = p };
    }

    public static ShopTheme Get(string id)
    {
        foreach (var t in All) if (t.id == id) return t;
        return All[0];
    }
    static bool Exists(string id) { foreach (var t in All) if (t.id == id) return true; return false; }

    // ---------- what is on screen ----------
    static string previewId;                                     // theme being tried before unlocking (not saved)
    public static bool Previewing => previewId != null;
    public static string PreviewId => previewId;
    public static ShopTheme Current => Get(previewId ?? EquippedId);

    // ---------- saved state ----------
    public static string EquippedId
    {
        get { var id = PlayerPrefs.GetString(EquippedKey, DefaultId); return IsUnlocked(id) ? id : DefaultId; }
    }

    static HashSet<string> UnlockedSet() =>
        new HashSet<string>(PlayerPrefs.GetString(UnlockedKey, "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries));

    public static bool IsUnlocked(string id) => id == DefaultId || UnlockedSet().Contains(id);

    public static int UnlockedPaidCount()
    {
        int n = 0;
        foreach (var id in UnlockedSet()) if (id != DefaultId && Exists(id)) n++;
        return n;
    }

    public static int Earned => PipeProgress.ShopStarsEarned();
    public static int Balance => Mathf.Max(0, Earned - Price * UnlockedPaidCount());
    public static bool CanUnlock(string id) => !IsUnlocked(id) && Balance >= Price;

    // Spends 15 stars on a theme. Returns false if it is already owned or the balance is too low.
    public static bool Unlock(string id)
    {
        if (!Exists(id) || !CanUnlock(id)) return false;
        var set = UnlockedSet(); set.Add(id);
        PlayerPrefs.SetString(UnlockedKey, string.Join(",", set));
        PlayerPrefs.Save();
        return true;
    }

    public static void Equip(string id)
    {
        if (!IsUnlocked(id)) return;
        PlayerPrefs.SetString(EquippedKey, id);
        PlayerPrefs.Save();
    }

    // Progress reset: themes lock again and Classic is equipped.
    public static void ResetAll()
    {
        PlayerPrefs.DeleteKey(EquippedKey);
        PlayerPrefs.DeleteKey(UnlockedKey);
        previewId = null;
    }

    // ---------- applying a theme ----------
    public enum After { None, OpenShop, StartPreview }
    static After pending;

    // Rebuilds the scene in the current theme, then runs 'next' (open the shop or start the preview level).
    public static void Reload(After next)
    {
        pending = next;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public static void BeginPreview(string id) { previewId = id; Reload(After.StartPreview); }
    public static void EndPreview() { previewId = null; Reload(After.OpenShop); }

    public static After TakePending() { var p = pending; pending = After.None; return p; }
}
