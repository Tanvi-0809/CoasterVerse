using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

internal static class QuestApkBuild
{
    private const string PendingKey = "CoasterVerse.QuestBuildPending";
    private const string LaunchScene = "Assets/_CoasterVerse/[ ] Scenes/TrackBuilderTestScene.unity";
    private const string Output = "Builds/Quest/CoasterVerse-Quest.apk";

    [MenuItem("CoasterVerse/Build/Build Native Quest APK")]
    private static void StartBuild()
    {
        Debug.Log("COASTERVERSE QUEST BUILD REQUESTED");
        if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android)
        {
            Build();
            return;
        }

        SessionState.SetBool(PendingKey, true);
        if (!EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildTargetGroup.Android, BuildTarget.Android))
        {
            SessionState.EraseBool(PendingKey);
            Debug.LogError("Unable to switch to Android.");
            return;
        }

        ResumePendingBuild();
    }

    [InitializeOnLoadMethod]
    private static void ResumePendingBuild()
    {
        if (SessionState.GetBool(PendingKey, false))
        {
            EditorApplication.update -= BuildWhenReady;
            EditorApplication.update += BuildWhenReady;
        }
    }

    private static void BuildWhenReady()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            return;

        EditorApplication.update -= BuildWhenReady;
        SessionState.EraseBool(PendingKey);
        Build();
    }

    public static void Build()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new InvalidOperationException("Switch to Android or pass -buildTarget Android in batch mode.");
        string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        if (scenes.Length == 0 || scenes[0] != LaunchScene)
            throw new InvalidOperationException("TrackBuilderTestScene must be the first enabled scene.");

        // OpenXR's Quest validator reads the selected group separately from the active target.
        EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Android;
        EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
        EditorUserBuildSettings.buildAppBundle = false;
        string output = Path.GetFullPath(Output);
        Directory.CreateDirectory(Path.GetDirectoryName(output));

        Type tools = AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType("UnityEditor.Android.AndroidExternalToolsSettings"))
            .FirstOrDefault(type => type != null);
        if (tools != null)
        {
            foreach (string property in new[] { "sdkRootPath", "ndkRootPath", "jdkRootPath", "gradlePath" })
                Debug.Log($"CoasterVerse Android {property}: {tools.GetProperty(property)?.GetValue(null)}");
        }

        Debug.Log($"COASTERVERSE QUEST BUILD START: {output}");
        BuildReport result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = output,
            target = BuildTarget.Android,
            options = BuildOptions.None
        });
        Debug.Log($"COASTERVERSE QUEST BUILD RESULT: {result.summary.result}; {result.summary.totalSize} bytes; {result.summary.totalTime}; {output}");
        if (result.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Native Quest APK build failed. See the Editor log.");
    }
}
