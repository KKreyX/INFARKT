using System;
using System.IO;
using UnityEditor;
using UnityEngine;

internal static class InfraktWindowsBuild
{
    const BuildTarget Target = BuildTarget.StandaloneWindows64;
    static string Output => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "Infrakt", "Infrakt.exe").Replace('\\', '/');

    [InitializeOnLoadMethod]
    static void MigrateOldWindowsDestination()
    {
        if (Application.isBatchMode) return;
        EditorApplication.delayCall += () =>
        {
            string previous = EditorUserBuildSettings.GetBuildLocation(Target)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(previous) || string.Equals(previous, "D:/INFARKTIK/Builds/ССG.exe", StringComparison.OrdinalIgnoreCase))
                Configure();
        };
    }

    [MenuItem("Build/Infrakt/Set Windows output")]
    static void Configure()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        EditorUserBuildSettings.SetBuildLocation(Target, Output);
        if (PlayerSettings.productName == "ССG") PlayerSettings.productName = "Инфракт";
        Debug.Log("Infrakt Windows: " + EditorUserBuildSettings.GetBuildLocation(Target));
    }
}
