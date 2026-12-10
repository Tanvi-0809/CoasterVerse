using UnityEngine;

/// <summary>Routes the workshop to the existing Quest camera while preserving desktop preview in the Editor.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TrackBuilderManager))]
[DefaultExecutionOrder(-200)]
public class QuestSceneStartup : MonoBehaviour
{
    [SerializeField] private Camera desktopCamera;
    [SerializeField] private Camera centerEyeCamera;
    [SerializeField] private WorkshopMenu workshop;

    private void Awake()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (desktopCamera == null || centerEyeCamera == null || desktopCamera == centerEyeCamera)
        {
            Debug.LogError("Quest startup needs separate desktop and center-eye camera references.", this);
            return;
        }

        desktopCamera.gameObject.SetActive(false);
        if (workshop != null)
            workshop.Bind(GetComponent<TrackBuilderManager>(), centerEyeCamera.transform, centerEyeCamera);
#else
        if (desktopCamera != null && desktopCamera != centerEyeCamera)
            desktopCamera.enabled = true;
#endif
    }
}
