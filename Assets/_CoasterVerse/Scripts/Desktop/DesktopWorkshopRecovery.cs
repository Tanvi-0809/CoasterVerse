using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

internal static class DesktopWorkshopRecovery
{
    public static GameObject Create(Camera camera, WorkshopMenu workshop)
    {
        var root = new GameObject("Desktop Workshop Recovery", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        SceneManager.MoveGameObjectToScene(root, camera.gameObject.scene);

        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        canvas.targetDisplay = camera.targetDisplay;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        // The scene can supply its own EventSystem. This fallback exists only during desktop testing.
        if (Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include) == null)
        {
            root.AddComponent<EventSystem>().sendNavigationEvents = false;
            root.AddComponent<InputSystemUIInputModule>();
        }

        var buttonObject = new GameObject("Show / Recover Menu", typeof(RectTransform), typeof(Image), typeof(Button));
        RectTransform buttonRect = (RectTransform)buttonObject.transform;
        buttonRect.SetParent(root.transform, false);
        buttonRect.anchorMin = buttonRect.anchorMax = buttonRect.pivot = new Vector2(1f, 1f);
        buttonRect.anchoredPosition = new Vector2(-36f, -38f);
        buttonRect.sizeDelta = new Vector2(196f, 38f);
        Image background = buttonObject.GetComponent<Image>();
        background.color = new Color32(14, 112, 111, 255);

        Button button = buttonObject.GetComponent<Button>();
        button.targetGraphic = background;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() =>
        {
            if (workshop != null)
                workshop.RecoverInView(camera);
        });

        var labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
        RectTransform labelRect = (RectTransform)labelObject.transform;
        labelRect.SetParent(buttonRect, false);
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        Text label = labelObject.GetComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 17;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.text = "Show / Recover Menu";
        label.raycastTarget = false;
        return root;
    }
}
