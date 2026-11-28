using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

// Menu: Pipe Drop > Import Figma Art
// Slices Assets/PipeDrop/Art/PipeDropSheet.png (exported from the Figma "Unity export sheet" frame at 4x),
// builds TextMeshPro font assets from Assets/PipeDrop/Fonts, generates rounded UI shapes,
// and fills Assets/PipeDrop/Resources/PipeDropSkin.asset. Re-run it after re-exporting the sheet from Figma.
// Menu: Pipe Drop > Import Theme Sheets
// Slices every Assets/PipeDrop/Art/Themes/PipeDropSheet_<themeId>.png (the same sheet exported in each shop theme)
// into Resources/PipeDropSkin_<themeId>.asset, sharing the fonts and rounded shapes of the Classic skin.
public static class PipeDropArtImporter
{
    const string Sheet = "Assets/PipeDrop/Art/PipeDropSheet.png";
    const string SkinPath = "Assets/PipeDrop/Resources/PipeDropSkin.asset";
    const int Cell = 256;           // 64px Figma cell at 4x
    const float TilePPU = 192f;     // a 48px Figma tile (192px at 4x) = 1 Unity unit

    // Sheet layout: rows top to bottom, 8 columns of 64px cells.
    static readonly string[][] Layout =
    {
        new[] { "slot", "straight", "corner", "tee", "cross", "oneWay", "rock", "pit" },
        new[] { "booster", "gate", "gateOpen", "plate", "plateHeld", "lift", "liftCornerRU", "liftCornerUR" },
        new[] { "ballTileOrange", "ballTileBlue", "ballTileGrey", "goalOrange", "goalBlue" },
        new[] { "ballOrange", "ballBlue", "ballGrey", "starOn", "starOff" },
        new[] { "iconBack", "iconMenu", "iconReset", "iconSettings", "iconMoves", "iconWaits", "iconLock", "iconShop" },
    };

    [MenuItem("Pipe Drop/Import Figma Art")]
    public static void Import()
    {
        var sprites = SliceSheet();
        var rounded = MakeRounded("Assets/PipeDrop/Art/RoundedUI.png", 100f);
        var roundedWorld = MakeRounded("Assets/PipeDrop/Art/RoundedWorld.png", 137f);

        Directory.CreateDirectory("Assets/PipeDrop/Resources");
        var skin = AssetDatabase.LoadAssetAtPath<UISkin>(SkinPath);
        if (skin == null) { skin = ScriptableObject.CreateInstance<UISkin>(); AssetDatabase.CreateAsset(skin, SkinPath); }

        skin.display = MakeFont("Baloo2-ExtraBold");
        skin.heading = MakeFont("Baloo2-Bold");
        skin.body = MakeFont("Nunito-SemiBold");
        skin.bodyBold = MakeFont("Nunito-Bold");
        skin.bodyBlack = MakeFont("Nunito-ExtraBold");
        skin.rounded = rounded;
        skin.roundedWorld = roundedWorld;

        var so = new SerializedObject(skin);
        foreach (var kv in sprites)
        {
            var prop = so.FindProperty(kv.Key);
            if (prop != null) prop.objectReferenceValue = kv.Value;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(skin);
        AssetDatabase.SaveAssets();
        ImportGlyphs();
        Debug.Log($"Pipe Drop: imported {sprites.Count} sprites, 5 fonts and the rounded shapes into {SkinPath}");
    }

    [MenuItem("Pipe Drop/Import Theme Sheets")]
    public static void ImportThemes()
    {
        var classic = AssetDatabase.LoadAssetAtPath<UISkin>(SkinPath);
        if (classic == null) { Debug.LogError("Pipe Drop: run Import Figma Art first (the Classic skin is missing)."); return; }
        int n = 0;
        foreach (var path in Directory.GetFiles("Assets/PipeDrop/Art/Themes", "PipeDropSheet_*.png"))
        {
            string sheet = path.Replace('\\', '/');
            string id = Path.GetFileNameWithoutExtension(sheet).Substring("PipeDropSheet_".Length);
            var sprites = SliceSheet(sheet);
            string skinPath = $"Assets/PipeDrop/Resources/PipeDropSkin_{id}.asset";
            var skin = AssetDatabase.LoadAssetAtPath<UISkin>(skinPath);
            if (skin == null) { skin = ScriptableObject.CreateInstance<UISkin>(); AssetDatabase.CreateAsset(skin, skinPath); }
            skin.display = classic.display; skin.heading = classic.heading; skin.body = classic.body;
            skin.bodyBold = classic.bodyBold; skin.bodyBlack = classic.bodyBlack;
            skin.rounded = classic.rounded; skin.roundedWorld = classic.roundedWorld;
            var so = new SerializedObject(skin);
            foreach (var kv in sprites) { var prop = so.FindProperty(kv.Key); if (prop != null) prop.objectReferenceValue = kv.Value; }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(skin);
            n++;
        }
        AssetDatabase.SaveAssets();
        ImportGlyphs();
        Debug.Log($"Pipe Drop: imported {n} theme skins");
    }

    // Menu: Pipe Drop > Import Glyphs
    // Slices Assets/PipeDrop/Art/Glyphs.png (the white Figma "Unity glyph sheet", 64px cells at 4x) and puts the
    // glyphs into every skin in Resources (they're tinted in code, so one sheet serves every theme).
    [MenuItem("Pipe Drop/Import Glyphs")]
    public static void ImportGlyphs()
    {
        const string path = "Assets/PipeDrop/Art/Glyphs.png";
        if (!File.Exists(path)) return;
        string[] names = { "glyphSound", "glyphMusic", "glyphVibration", "hand", "glyphHint" };
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.mipmapEnabled = false; imp.alphaIsTransparency = true; imp.filterMode = FilterMode.Bilinear;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        // Slice through the sprite data provider so every sprite gets a real, stable ID. The old 'spritesheet' setter left
        // newly added sprites with ID 0, so the skins lost them whenever the sheet was reimported (e.g. on a platform switch).
        var factory = new SpriteDataProviderFactories(); factory.Init();
        var data = factory.GetSpriteEditorDataProviderFromObject(imp);
        data.InitSpriteEditorDataProvider();
        var rects = new List<SpriteRect>();
        var ids = new List<SpriteNameFileIdPair>();
        for (int i = 0; i < names.Length; i++)
        {
            var r = new SpriteRect { name = names[i], rect = new Rect(i * Cell, 0, Cell, Cell), alignment = SpriteAlignment.Center, pivot = new Vector2(0.5f, 0.5f), spriteID = GUID.Generate() };
            rects.Add(r);
            ids.Add(new SpriteNameFileIdPair(r.name, r.spriteID));
        }
        data.SetSpriteRects(rects.ToArray());
        data.GetDataProvider<ISpriteNameFileIdDataProvider>().SetNameFileIdPairs(ids);
        data.Apply();
        imp.SaveAndReimport();
        var sprites = new Dictionary<string, Sprite>();
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Sprite s) sprites[s.name] = s;
        foreach (var guid in AssetDatabase.FindAssets("t:UISkin", new[] { "Assets/PipeDrop/Resources" }))
        {
            var skin = AssetDatabase.LoadAssetAtPath<UISkin>(AssetDatabase.GUIDToAssetPath(guid));
            var so = new SerializedObject(skin);
            foreach (var kv in sprites) { var prop = so.FindProperty(kv.Key); if (prop != null) prop.objectReferenceValue = kv.Value; }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(skin);
        }
        AssetDatabase.SaveAssets();
    }

    static Dictionary<string, Sprite> SliceSheet() => SliceSheet(Sheet);

    static Dictionary<string, Sprite> SliceSheet(string Sheet)
    {
        AssetDatabase.ImportAsset(Sheet);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Sheet);
        var imp = (TextureImporter)AssetImporter.GetAtPath(Sheet);
        int rows = Layout.Length;
        var metas = new List<SpriteMetaData>();
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < Layout[r].Length; c++)
                metas.Add(new SpriteMetaData
                {
                    name = Layout[r][c],
                    rect = new Rect(c * Cell, (rows - 1 - r) * Cell, Cell, Cell),
                    alignment = (int)SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f)
                });
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Multiple;
        imp.spritePixelsPerUnit = TilePPU;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.filterMode = FilterMode.Bilinear;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.maxTextureSize = 4096;
        // shortcut: this old setter gives newly added sprites ID 0 (iconShop has it); two such sprites in one sheet lose
        // their skin references on reimport. Before adding more sprites to a sheet, slice it like ImportGlyphs does.
#pragma warning disable 618
        imp.spritesheet = metas.ToArray();
#pragma warning restore 618
        imp.SaveAndReimport();

        var result = new Dictionary<string, Sprite>();
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Sheet))
            if (o is Sprite s) result[s.name] = s;
        return result;
    }

    // 128px rounded square with a 48px corner radius, 9-sliced (border 48) so any size/radius can be drawn from it.
    static Sprite MakeRounded(string path, float ppu)
    {
        const int S = 128, R = 48;
        var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                float cx = Mathf.Clamp(px, R, S - R), cy = Mathf.Clamp(py, R, S - R);
                float d = Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy));
                tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(R - d + 0.5f)));
            }
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.spritePixelsPerUnit = ppu;
        imp.spriteBorder = new Vector4(R, R, R, R);
        var ts = new TextureImporterSettings();
        imp.ReadTextureSettings(ts);
        ts.spriteMeshType = SpriteMeshType.FullRect;          // required for 9-slicing on SpriteRenderers
        imp.SetTextureSettings(ts);
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    static TMP_FontAsset MakeFont(string name)
    {
        string assetPath = $"Assets/PipeDrop/Fonts/{name} SDF.asset";
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
        if (existing != null) return existing;
        var font = AssetDatabase.LoadAssetAtPath<Font>($"Assets/PipeDrop/Fonts/{name}.ttf");
        var fa = TMP_FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
        fa.name = name + " SDF";
        AssetDatabase.CreateAsset(fa, assetPath);
        fa.atlasTextures[0].name = name + " Atlas";
        AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
        fa.material.name = name + " Material";
        AssetDatabase.AddObjectToAsset(fa.material, fa);
        string chars = "";
        for (char c = ' '; c <= '~'; c++) chars += c;
        fa.TryAddCharacters(chars + "·×–—…’", out _);
        EditorUtility.SetDirty(fa);
        AssetDatabase.SaveAssets();
        return fa;
    }
}
