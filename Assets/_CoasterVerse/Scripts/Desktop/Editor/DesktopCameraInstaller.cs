using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class DesktopCameraInstaller
{
    [MenuItem("CoasterVerse/Tools/Install Desktop Camera Controls")]
    public static void Install()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        DesktopTrackBuilderInput desktop = null;
        foreach (DesktopTrackBuilderInput candidate in Object.FindObjectsByType<DesktopTrackBuilderInput>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (candidate.gameObject.scene != activeScene)
                continue;
            if (desktop != null)
            {
                Debug.LogWarning("Install Desktop Camera Controls requires a single DesktopTrackBuilderInput in the active scene.");
                return;
            }
            desktop = candidate;
        }

        if (desktop == null)
        {
            Debug.LogWarning("Open the desktop test scene with DesktopTrackBuilderInput before installing camera controls.");
            return;
        }

        Camera camera = desktop.targetCamera;
        if (camera == null)
        {
            foreach (GameObject root in activeScene.GetRootGameObjects())
            {
                if (!root.TryGetComponent(out Camera candidate) || !DesktopCameraController.IsStandaloneMainCamera(candidate))
                    continue;
                if (camera != null)
                {
                    Debug.LogWarning("Assign the intended standalone Main Camera to DesktopTrackBuilderInput.");
                    return;
                }
                camera = candidate;
            }
        }

        if (!DesktopCameraController.IsStandaloneMainCamera(camera) || camera.gameObject.scene != activeScene)
        {
            Debug.LogWarning("The desktop input should reference the standalone, root-level Main Camera in the active scene.", desktop);
            return;
        }

        if (desktop.targetCamera != camera)
        {
            Undo.RecordObject(desktop, "Assign Desktop Camera");
            desktop.targetCamera = camera;
            PrefabUtility.RecordPrefabInstancePropertyModifications(desktop);
        }

        if (!camera.TryGetComponent(out DesktopCameraController controller))
            controller = Undo.AddComponent<DesktopCameraController>(camera.gameObject);

        Undo.RecordObject(controller, "Configure Desktop Camera Controls");
        controller.Configure(desktop);
        PrefabUtility.RecordPrefabInstancePropertyModifications(controller);
        EditorSceneManager.MarkSceneDirty(activeScene);
        Selection.activeGameObject = camera.gameObject;
    }

    [MenuItem("CoasterVerse/Tools/Install Desktop Camera Controls", true)]
    private static bool CanInstall() => !EditorApplication.isPlayingOrWillChangePlaymode;
}
