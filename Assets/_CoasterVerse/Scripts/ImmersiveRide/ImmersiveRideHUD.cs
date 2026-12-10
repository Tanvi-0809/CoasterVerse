using UnityEngine;
using UnityEngine.UI;

internal class ImmersiveRideHUD : MonoBehaviour
{
    private ImmersiveRideController controller;
    private Button pause;
    private Button resume;
    private Text speed;
    private CanvasGroup fade;

    internal static ImmersiveRideHUD Create(ImmersiveRideController controller, Camera camera, bool xr)
    {
        var root = new GameObject("Immersive Ride Controls", typeof(RectTransform), typeof(Canvas),
            typeof(GraphicRaycaster), typeof(ImmersiveRideHUD));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.sortingOrder = 120;
        if (xr)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            root.transform.SetParent(camera.transform, false);
            root.transform.localPosition = new Vector3(0f, -0.28f, 1.2f);
            root.transform.localScale = Vector3.one * 0.00135f;
            ((RectTransform)root.transform).sizeDelta = new Vector2(622f, 72f);
        }
        else
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.targetDisplay = camera.targetDisplay;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Shrink;
        }

        var hud = root.GetComponent<ImmersiveRideHUD>();
        hud.controller = controller;
        hud.BuildControls((RectTransform)root.transform, xr);
        return hud;
    }

    private void BuildControls(RectTransform root, bool xr)
    {
        if (!xr)
        {
            RectTransform cover = CreateRect(root, "Entry Fade", Vector2.zero, Vector2.zero);
            cover.anchorMin = Vector2.zero;
            cover.anchorMax = Vector2.one;
            var image = cover.gameObject.AddComponent<Image>();
            image.color = Color.black;
            image.raycastTarget = false;
            fade = cover.gameObject.AddComponent<CanvasGroup>();
            fade.blocksRaycasts = false;
            fade.interactable = false;
        }

        RectTransform bar = CreateRect(root, "Ride Panel", new Vector2(622f, 72f), Vector2.zero);
        if (!xr)
        {
            bar.anchorMin = bar.anchorMax = new Vector2(0.5f, 0f);
            bar.anchoredPosition = new Vector2(0f, 72f);
        }

        bar.gameObject.AddComponent<Image>().color = new Color32(10, 25, 40, 244);
        speed = AddLabel(bar, "Speed", "0.0 m/s", -253f, 105f);
        pause = AddButton(bar, "Pause", -144f, 94f, controller.PauseRide);
        resume = AddButton(bar, "Resume", -41f, 94f, controller.ResumeRide);
        AddButton(bar, "Restart", 62f, 94f, controller.RestartRide);
        AddButton(bar, "Exit Immersive Ride", 204f, 171f, controller.ExitImmersiveRide);
    }

    private void Update()
    {
        if (controller == null)
            return;

        pause.interactable = controller.CanPause && !controller.IsPaused;
        resume.interactable = controller.CanPause && controller.IsPaused;
        speed.text = $"{controller.SpeedMetresPerSecond:F1} m/s";
        if (fade != null && fade.alpha > 0f)
            fade.alpha = Mathf.MoveTowards(fade.alpha, 0f, Time.unscaledDeltaTime / 0.22f);
    }

    private static RectTransform CreateRect(RectTransform parent, string name, Vector2 size, Vector2 position)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static Button AddButton(RectTransform parent, string name, float x, float width, UnityEngine.Events.UnityAction action)
    {
        RectTransform rect = CreateRect(parent, name, new Vector2(width, 50f), new Vector2(x, 0f));
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = name.StartsWith("Exit") ? new Color32(17, 117, 113, 255) : new Color32(40, 66, 86, 255);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(action);
        AddLabel(rect, "Label", name, 0f, width - 8f);
        return button;
    }

    private static Text AddLabel(RectTransform parent, string name, string caption, float x, float width)
    {
        Text label = CreateRect(parent, name, new Vector2(width, 44f), new Vector2(x, 0f)).gameObject.AddComponent<Text>();
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 17;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.text = caption;
        label.raycastTarget = false;
        return label;
    }
}
