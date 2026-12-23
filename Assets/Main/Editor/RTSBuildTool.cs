using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

public static class RTSBuildTool
{
    private static readonly string[] RequiredRuntimeShaders =
    {
        "Sprites/Default",
        "Universal Render Pipeline/Lit",
        "Universal Render Pipeline/Unlit",
        "Universal Render Pipeline/Particles/Unlit",
    };

    [MenuItem("Tools/RTS/Prepare Build Settings")]
    public static void PrepareBuildSettings()
    {
        PlayerSettings.runInBackground = true;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.forceSingleInstance = false;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene("Assets/Scenes/MainMenu.unity", true),
            new EditorBuildSettingsScene("Assets/Scenes/BattleScene.unity", true),
        };

        EnsureAlwaysIncludedShaders();
        AssetDatabase.SaveAssets();
        Debug.Log("RTSBuildTool: настройки билда, сцены и шейдеры готовы к сборке Windows x64.");
    }

    [MenuItem("Tools/RTS/Build Windows x64")]
    public static void BuildWindows64()
    {
        PrepareBuildSettings();

        string defaultDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "Windows64");
        string exePath = EditorUtility.SaveFilePanel("Сборка RTS (Windows x64)", defaultDir, "RTS_Project", "exe");
        if (string.IsNullOrEmpty(exePath)) return;

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[]
            {
                "Assets/Scenes/MainMenu.unity",
                "Assets/Scenes/BattleScene.unity",
            },
            locationPathName = exePath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result == BuildResult.Succeeded)
        {
            Debug.Log($"Сборка успешна: {exePath} ({report.summary.totalSize / (1024f * 1024f):0.0} МБ)");
            EditorUtility.RevealInFinder(exePath);
        }
        else
        {
            Debug.LogError($"Ошибка сборки: {report.summary.result} (ошибок: {report.summary.totalErrors})");
        }
    }

    private static void EnsureAlwaysIncludedShaders()
    {
        Object gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
        if (gs == null) return;

        SerializedObject so = new SerializedObject(gs);
        SerializedProperty arr = so.FindProperty("m_AlwaysIncludedShaders");
        if (arr == null || !arr.isArray) return;

        var existing = new HashSet<Shader>();
        for (int i = 0; i < arr.arraySize; i++)
        {
            Shader s = arr.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
            if (s != null) existing.Add(s);
        }

        bool changed = false;
        foreach (string shaderName in RequiredRuntimeShaders)
        {
            Shader s = Shader.Find(shaderName);
            if (s != null && !existing.Contains(s))
            {
                int idx = arr.arraySize;
                arr.InsertArrayElementAtIndex(idx);
                arr.GetArrayElementAtIndex(idx).objectReferenceValue = s;
                existing.Add(s);
                changed = true;
            }
        }

        if (changed) so.ApplyModifiedPropertiesWithoutUndo();
    }
}
