using System.IO;
using UnityEditor;
using UnityEngine;

// Menu: Pipe Drop > Export Level Curve (CSV)
// Exports the current campaign, including saved hand-drawn boards.
public static class LevelCurveExporter
{
    [MenuItem("Pipe Drop/Export Level Curve (CSV)")]
    static void Export()
    {
        const string path = "Assets/PipeDrop/CampaignLevels.csv";
        File.WriteAllText(path, LevelGenerator.CurveCsv());
        AssetDatabase.ImportAsset(path);
        Debug.Log("Level curve written to " + path);
    }
}
