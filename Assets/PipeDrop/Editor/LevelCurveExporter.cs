using System.IO;
using UnityEditor;
using UnityEngine;

// Menu: Pipe Drop > Export Level Curve (CSV)
// Writes one row per level (board size, balls, pieces, rocks, star limits...) to Assets/PipeDrop/LevelCurve.csv.
public static class LevelCurveExporter
{
    [MenuItem("Pipe Drop/Export Level Curve (CSV)")]
    static void Export()
    {
        const string path = "Assets/PipeDrop/LevelCurve.csv";
        File.WriteAllText(path, LevelGenerator.CurveCsv());
        AssetDatabase.ImportAsset(path);
        Debug.Log("Level curve written to " + path);
    }
}
