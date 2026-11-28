using System.IO;
using UnityEditor;
using UnityEngine;

// Menu: Pipe Drop > Export Level Curve (CSV)
// Writes one row per demo level (board size, balls, pieces, rocks, optimal moves...) to Assets/PipeDrop/DemoLevels.csv.
public static class LevelCurveExporter
{
    [MenuItem("Pipe Drop/Export Level Curve (CSV)")]
    static void Export()
    {
        const string path = "Assets/PipeDrop/DemoLevels.csv";   // LevelCurve.csv keeps all 50 original levels: don't overwrite it
        File.WriteAllText(path, LevelGenerator.CurveCsv());
        AssetDatabase.ImportAsset(path);
        Debug.Log("Level curve written to " + path);
    }
}
