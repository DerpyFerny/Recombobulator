using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class CampaignBoardEditor : EditorWindow
{
    enum Brush { Pipe, Erase, Ball, Goal, Rock, Pit, GreyBall, Plate, Gate, Reuse }
    enum Kind { Straight, Corner, Tee, Cross, OneWay, Booster, LiftStraight, LiftCorner }

    [SerializeField] CampaignBoard draft;
    [SerializeField] int slot = 1, target = 1, layer, turns, ball, blankSize = 5, blankRows = 5;
    [SerializeField] Brush brush;
    [SerializeField] Kind kind;
    [SerializeField] bool reverse;
    [SerializeField] Vector2Int reuseFrom = Invalid;
    Vector2 scroll;
    Vector2Int last = Invalid;
    string notice;
    bool painting;
    static Vector2Int Invalid => new Vector2Int(-1, -1);
    static string AssetPath(int number) => "Assets/PipeDrop/Resources/" + CampaignBoard.ResourceName(number) + ".asset";

    [MenuItem("Pipe Drop/Campaign Level Editor")]
    public static void Open() => GetWindow<CampaignBoardEditor>("Campaign Level Editor");

    void OnEnable()
    {
        minSize = new Vector2(400, 475);
        Undo.undoRedoPerformed += AfterUndo;
    }
    void OnDisable() => Undo.undoRedoPerformed -= AfterUndo;

    void AfterUndo() { if (draft) { hasUnsavedChanges = true; notice = ""; Repaint(); } }
    void Changed(string label)
    {
        Undo.RegisterCompleteObjectUndo(draft, label);
        hasUnsavedChanges = true;
        saveChangesMessage = $"Save the board to campaign level {target}?";
        notice = "";
    }

    bool CanDiscard() => !hasUnsavedChanges || EditorUtility.DisplayDialog("Discard this draft?", "The current drawing has unsaved edits.", "Discard", "Keep editing");

    void LoadSlot(int number)
    {
        number = Mathf.Clamp(number, 1, LevelCurve.LevelCount);
        if (!draft) { draft = CreateInstance<CampaignBoard>(); draft.hideFlags = HideFlags.HideAndDontSave; }
        Undo.ClearUndo(draft);
        draft.ReadLevel(LevelGenerator.Generate(number));
        slot = target = number; ball = 0; blankSize = draft.size;
        blankRows = draft.Height;
        hasUnsavedChanges = false; reuseFrom = Invalid; notice = "";
    }

    void Blank()
    {
        Changed("New blank board");
        var empty = CreateInstance<CampaignBoard>();
        empty.hideFlags = HideFlags.HideAndDontSave;
        empty.size = blankSize; empty.rows = blankRows; empty.twoStarExtra = 2;
        empty.pairs.Add(new CampaignBoard.Pair { start = new Vector2Int(0,0), goal = new Vector2Int(0,blankRows-1), goalSide = Sides.N });
        EditorUtility.CopySerialized(empty, draft);
        DestroyImmediate(empty);
        ball = 0; layer = 0; reuseFrom = Invalid;
    }

    public override void SaveChanges()
    {
        if (SaveTo(target)) base.SaveChanges();
    }

    bool SaveTo(int number)
    {
        string error = CampaignBoardChecks.Check(draft);
        if (error != null) { notice = error; ShowNotification(new GUIContent("Check the board before saving")); return false; }
        if (number != slot && !EditorUtility.DisplayDialog("Replace level " + number + "?", $"Save the drawing from level {slot} over level {number}?", "Replace", "Cancel")) return false;

        draft.par = LevelGenerator.OptimalMoves(draft.ToLevel(number));
        draft.freeLayout = draft.solution.Any(p => p.piece.lift) || draft.pairs.Any(p => p.start.y != 0 || p.goal.y != draft.Height-1);
        draft.crossing = draft.pairs.Count == 2 && draft.solution.Any(p => SideUtil.Count(p.piece.open) == 4);
        const string root = "Assets/PipeDrop/Resources";
        if (!AssetDatabase.IsValidFolder(root + "/CampaignBoards"))
            AssetDatabase.CreateFolder(root, "CampaignBoards");
        string path = AssetPath(number);
        var saved = AssetDatabase.LoadAssetAtPath<CampaignBoard>(path);
        if (!saved)
        {
            saved = Instantiate(draft);
            saved.hideFlags = HideFlags.None;
            AssetDatabase.CreateAsset(saved, path);
        }
        else
        {
            EditorUtility.CopySerialized(draft, saved);
            saved.hideFlags = HideFlags.None;
            EditorUtility.SetDirty(saved);
        }
        AssetDatabase.SaveAssetIfDirty(saved);
        slot = target = number;
        hasUnsavedChanges = false;
        notice = $"Saved level {slot}. Three stars at {draft.par} moves.";
        return true;
    }

    void OnGUI()
    {
        if (!draft || slot > LevelCurve.LevelCount) LoadSlot(slot);
        using (new EditorGUILayout.HorizontalScope())
        {
            int next = EditorGUILayout.DelayedIntField("Load campaign slot", slot);
            if (next != slot && CanDiscard()) LoadSlot(Mathf.Clamp(next, 1, LevelCurve.LevelCount));
            if (GUILayout.Button("Reload", GUILayout.Width(65)) && CanDiscard()) LoadSlot(slot);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            target = Mathf.Clamp(EditorGUILayout.DelayedIntField("Save to slot", target), 1, LevelCurve.LevelCount);
            if (GUILayout.Button("Replace level " + target, GUILayout.Width(130))) SaveChanges();
        }
        if (!string.IsNullOrEmpty(notice)) EditorGUILayout.HelpBox(notice, MessageType.Info);
        scroll = EditorGUILayout.BeginScrollView(scroll);
        blankSize = EditorGUILayout.IntSlider("New board columns", blankSize, 3, 7);
        using (new EditorGUILayout.HorizontalScope())
        {
            blankRows = EditorGUILayout.IntSlider("New board rows", blankRows, 3, 7);
            if (GUILayout.Button("New blank", GUILayout.Width(85)) && CanDiscard()) Blank();
        }
        layer = GUILayout.Toolbar(layer, new[] { "Starting Board", "Solution" });
        EditorGUILayout.HelpBox(layer == 0 ? "Paint the fixed tiles and the movable pipes the player sees. Right-click erases." :
            "Paint the intended pipe route between the shared fixed tiles. Right-click erases a solution pipe.", MessageType.None);
        brush = (Brush)EditorGUILayout.EnumPopup("Brush", brush);
        if (brush == Brush.Pipe)
        {
            kind = (Kind)EditorGUILayout.EnumPopup("Pipe", kind);
            if (kind != Kind.Booster) turns = GUILayout.Toolbar(turns, new[] { "0°", "90°", "180°", "270°" });
            if (kind == Kind.LiftCorner || kind == Kind.LiftStraight || kind == Kind.OneWay || kind == Kind.Booster)
                reverse = EditorGUILayout.Toggle("Reverse flow", reverse);
        }
        if (brush == Brush.Ball || brush == Brush.Goal)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                ball = EditorGUILayout.Popup("Pair", Mathf.Clamp(ball, 0, draft.pairs.Count-1), draft.pairs.Count == 1 ? new[] {"Orange"} : new[] {"Orange", "Blue"});
                if (draft.pairs.Count == 1 && GUILayout.Button("Add blue pair", GUILayout.Width(110)))
                {
                    Changed("Add blue pair");
                    draft.pairs.Add(new CampaignBoard.Pair { start = Invalid, goal = Invalid, goalSide = Sides.N });
                    ball = 1;
                }
                else if (draft.pairs.Count == 2 && GUILayout.Button("Remove blue", GUILayout.Width(110)))
                { Changed("Remove blue pair"); draft.pairs.RemoveAt(1); ball = 0; }
            }
            if (brush == Brush.Goal) turns = GUILayout.Toolbar(turns, new[] { "Open N", "Open E", "Open S", "Open W" });
        }
        if (brush == Brush.Reuse)
            EditorGUILayout.HelpBox(reuseFrom == Invalid ? "On Solution, click the donor pipe, then its later matching pipe." : $"Donor {reuseFrom}. Click its destination.", MessageType.None);

        DrawGrid();
        EditorGUILayout.LabelField("Starting tray", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Add missing pipes"))
            { var missing = CampaignBoardChecks.Missing(draft, true); if (missing.Count > 0) { Changed("Fill starting tray"); draft.tray.AddRange(missing); } }
            using (new EditorGUI.DisabledScope(brush != Brush.Pipe))
                if (GUILayout.Button("Add brush to tray")) { Changed("Add tray pipe"); draft.tray.Add(BrushPipe()); }
        }
        if (draft.tray.Count > 0) EditorGUILayout.LabelField("Click a tray pipe to remove it.", EditorStyles.miniLabel);
        int remove = -1;
        for (int i = 0; i < draft.tray.Count;)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                for (int j = 0; j < 5 && i < draft.tray.Count; j++, i++)
                {
                    var rect = GUILayoutUtility.GetRect(40, 36, GUILayout.ExpandWidth(false));
                    if (GUI.Button(rect, GUIContent.none)) remove = i;
                    DrawPipe(rect, draft.tray[i]);
                }
            }
        }
        if (remove >= 0) { Changed("Remove tray pipe"); draft.tray.RemoveAt(remove); }
        int extra = EditorGUILayout.IntSlider("Extra moves for two stars", draft.twoStarExtra, 0, 20);
        if (extra != draft.twoStarExtra) { Changed("Set star threshold"); draft.twoStarExtra = extra; }
        if (GUILayout.Button("Check board")) notice = CampaignBoardChecks.Check(draft) ?? "The drawn routes and starting inventory pass the board checks.";
        EditorGUILayout.EndScrollView();
    }

    PieceData BrushPipe()
    {
        var shape = kind == Kind.Corner || kind == Kind.LiftCorner ? PieceShape.Corner :
            kind == Kind.Tee ? PieceShape.Tee : kind == Kind.Cross ? PieceShape.Cross : PieceShape.Straight;
        int rotation = kind == Kind.Booster ? 1 : turns;
        var open = SideUtil.Rotate(PieceShapes.BaseOpen(shape), rotation);
        bool directed = kind == Kind.OneWay || kind == Kind.Booster || kind == Kind.LiftCorner || kind == Kind.LiftStraight;
        var exit = kind == Kind.Booster ? Sides.E : SideUtil.Rotate(Sides.N, rotation);
        return new PieceData { open = open, oneWay = directed ? (reverse ? open & ~exit : exit) : Sides.None,
            booster = kind == Kind.Booster, lift = kind == Kind.LiftCorner || kind == Kind.LiftStraight };
    }

    void DrawGrid()
    {
        float step = Mathf.Min(54, (position.width - 34) / draft.size);
        var grid = GUILayoutUtility.GetRect(step * draft.size, step * draft.Height, GUILayout.ExpandWidth(false));
        var pipes = layer == 0 ? draft.starting : draft.solution;
        for (int y = 0; y < draft.Height; y++)
            for (int x = 0; x < draft.size; x++)
            {
                var cell = new Vector2Int(x, y);
                var rect = new Rect(grid.x + x*step+1, grid.y+y*step+1, step-2, step-2);
                string tile = FixedLabel(cell);
                EditorGUI.DrawRect(rect, tile != "" ? new Color(.25f,.31f,.39f) : new Color(.17f,.20f,.23f));
                var p = pipes.Find(v => v.cell == cell).piece;
                if (p != null) DrawPipe(rect, p);
                if (tile.Length > 0) Center(rect, tile);
                if (layer == 1 && draft.reuse.Any(r => r.from == cell || r.to == cell))
                    GUI.Label(rect, "R", EditorStyles.whiteMiniLabel);
            }
        var e = Event.current;
        if (e.type == EventType.MouseUp) { painting = false; last = Invalid; }
        if (!grid.Contains(e.mousePosition)) return;
        bool down = e.type == EventType.MouseDown && (e.button == 0 || e.button == 1);
        if (!down && !(painting && e.type == EventType.MouseDrag)) return;
        var at = new Vector2Int((int)((e.mousePosition.x-grid.x)/step), (int)((e.mousePosition.y-grid.y)/step));
        if (down) { painting = true; last = Invalid; }
        if (at != last)
        {
            Paint(at, e.button == 1 ? Brush.Erase : brush);
            last = at; Repaint();
        }
        e.Use();
    }

    static void Center(Rect rect, string label)
    {
        var style = new GUIStyle(EditorStyles.whiteMiniLabel) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        GUI.Label(rect, label, style);
    }

    static void DrawPipe(Rect rect, PieceData p)
    {
        Color ink = p.lift ? new Color(.83f,.56f,1f) : p.booster ? new Color(.46f,.91f,.57f) : new Color(.43f,.79f,.95f);
        var c = rect.center;
        float w = Mathf.Min(rect.width,rect.height)*.16f;
        foreach (var s in SideUtil.All)
        {
            if ((p.open & s) == 0) continue;
            var d = SideUtil.GridDelta(s);
            float x = c.x + d.x*(rect.width-w)/2, y = c.y + d.y*(rect.height-w)/2;
            EditorGUI.DrawRect(Rect.MinMaxRect(Mathf.Min(x,c.x)-w/2, Mathf.Min(y,c.y)-w/2, Mathf.Max(x,c.x)+w/2, Mathf.Max(y,c.y)+w/2), ink);
        }
        if (p.oneWay != Sides.None)
        {
            var badge = new Rect(c.x-10,c.y-8,20,16);
            EditorGUI.DrawRect(badge, new Color(.14f,.16f,.19f));
            Center(badge, p.oneWay.ToString());
        }
    }

    string FixedLabel(Vector2Int cell)
    {
        for (int i = 0; i < draft.pairs.Count; i++)
        {
            var p = draft.pairs[i];
            if (cell == p.start) return "Ball " + (i+1);
            if (cell == p.goal) return "Goal " + (i+1) + "\n" + p.goalSide;
        }
        if (cell.y == 0 && draft.weights.Contains(cell.x)) return "Grey";
        if (draft.plates.Contains(cell)) return "Plate";
        if (draft.gates.Contains(cell)) return "Gate";
        if (draft.rocks.Contains(cell)) return "Rock";
        if (draft.pits.Contains(cell)) return "Pit";
        return "";
    }

    void Paint(Vector2Int cell, Brush tool)
    {
        var pipes = layer == 0 ? draft.starting : draft.solution;
        if (tool == Brush.Reuse)
        {
            if (layer == 0 || !pipes.Any(p => p.cell == cell)) return;
            if (reuseFrom == Invalid) { reuseFrom = cell; return; }
            Changed("Set reuse link");
            draft.reuse.RemoveAll(r => r.from == reuseFrom || r.to == cell);
            if (reuseFrom != cell) draft.reuse.Add(new CampaignBoard.Reuse { from = reuseFrom, to = cell });
            reuseFrom = Invalid;
            return;
        }
        if (layer == 1 && tool != Brush.Pipe && tool != Brush.Erase) { notice = "Place shared fixed tiles on Starting Board."; return; }
        if (tool == Brush.Pipe && FixedLabel(cell) != "") return;
        if (tool == Brush.GreyBall && cell.y != 0) { notice = "Grey balls start in the top row."; return; }
        Changed("Paint " + tool);
        if (tool == Brush.Pipe || (tool == Brush.Erase && layer == 1))
        {
            pipes.RemoveAll(x => x.cell == cell);
            if (tool == Brush.Pipe) pipes.Add(new CampaignBoard.Pipe { cell = cell, piece = BrushPipe() });
            else draft.reuse.RemoveAll(r => r.from == cell || r.to == cell);
            return;
        }
        // Erasing a starting pipe leaves the intended route underneath it intact.
        draft.starting.RemoveAll(x => x.cell == cell);
        if (tool != Brush.Erase)
        {
            draft.solution.RemoveAll(x => x.cell == cell);
            draft.reuse.RemoveAll(r => r.from == cell || r.to == cell);
        }
        for (int i = 0; i < draft.pairs.Count; i++)
        {
            var p = draft.pairs[i];
            if (p.start == cell) p.start = Invalid;
            if (p.goal == cell) p.goal = Invalid;
            draft.pairs[i] = p;
        }
        draft.rocks.Remove(cell); draft.pits.Remove(cell); draft.gates.Remove(cell); draft.plates.Remove(cell);
        if (cell.y == 0) draft.weights.Remove(cell.x);
        switch (tool)
        {
            case Brush.Ball: case Brush.Goal:
                var pair = draft.pairs[ball];
                if (tool == Brush.Ball) pair.start = cell;
                else { pair.goal = cell; pair.goalSide = SideUtil.Rotate(Sides.N, turns); }
                draft.pairs[ball] = pair; break;
            case Brush.Rock: draft.rocks.Add(cell); break;
            case Brush.Pit: draft.pits.Add(cell); break;
            case Brush.Gate: draft.gates.Add(cell); break;
            case Brush.Plate: draft.plates.Clear(); draft.plates.Add(cell); break;
            case Brush.GreyBall: draft.weights.Clear(); draft.weights.Add(cell.x); break;
        }
    }
}
