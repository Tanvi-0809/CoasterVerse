using UnityEngine;

// Used only on the EventSystem created by the optional desktop installer.
[DefaultExecutionOrder(-1000)]
[DisallowMultipleComponent]
public class DesktopOnlyEventSystem : MonoBehaviour
{
    private void Awake()
    {
        if (!DesktopCameraController.SupportsDesktopNavigation)
            gameObject.SetActive(false);
    }
}
