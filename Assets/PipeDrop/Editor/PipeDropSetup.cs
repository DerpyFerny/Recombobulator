using System.IO;
using UnityEditor;
using UnityEngine;

// Menu: Pipe Drop > Create Default Prefabs And Library
// Makes one prefab per shape in Assets/PipeDrop/Prefabs plus a PieceLibrary, and assigns it to the GameManager in the open scene.
// Open a prefab afterwards, untick "Use Default Visual", and add your own sprites as children.
public static class PipeDropSetup
{
    [MenuItem("Pipe Drop/Create Default Prefabs And Library")]
    static void Create()
    {
        const string dir = "Assets/PipeDrop/Prefabs";
        Directory.CreateDirectory(dir);
        AssetDatabase.Refresh();

        PipePiece Make(PieceShape s)
        {
            var go = new GameObject(s + "Piece");
            go.AddComponent<PipePiece>().shape = s;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{dir}/{s}Piece.prefab");
            Object.DestroyImmediate(go);
            return prefab.GetComponent<PipePiece>();
        }

        var lib = ScriptableObject.CreateInstance<PieceLibrary>();
        lib.straight = Make(PieceShape.Straight);
        lib.corner = Make(PieceShape.Corner);
        lib.tee = Make(PieceShape.Tee);
        lib.cross = Make(PieceShape.Cross);
        lib.ballTile = Make(PieceShape.Ball);
        lib.goalTile = Make(PieceShape.Goal);
        AssetDatabase.CreateAsset(lib, "Assets/PipeDrop/PieceLibrary.asset");

        var gm = Object.FindObjectOfType<GameManager>();
        if (gm != null) { gm.library = lib; EditorUtility.SetDirty(gm); }

        AssetDatabase.SaveAssets();
        Selection.activeObject = lib;
        Debug.Log("Pipe Drop: prefabs and library created in Assets/PipeDrop.");
    }
}