using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Events;

public class MobileUIManager : MonoBehaviour
{
    public MobileTrackInput mobileInput;
    public MobileCameraController cameraController;

    private bool isARMode;

    private GameObject buildPanel;
    private GameObject ridePanel;
    private GameObject clearConfirmation;

    private RectTransform safeArea;
    private Text modeText;
    private Text statusText;
    private Text speedText;

    private Button pauseButton;
    private Text pauseButtonText;

    private Button[] trackButtons = new Button[10];

    private CoasterMovement cart;
    private Font uiFont;

    private int selectedTrack = 0;

    private Rect previousSafeArea;
    private Vector2Int previousScreenSize;

    private Color panelColor =
        new Color32(20, 26, 36, 245);

    private Color buttonColor =
        new Color32(48, 61, 80, 255);

    private Color accentColor =
        new Color32(37, 99, 235, 255);

    private Color greenColor =
        new Color32(22, 163, 74, 255);

    private Color redColor =
        new Color32(185, 48, 48, 255);

    void Start()
    {
        if (mobileInput == null)
            mobileInput = GetComponent<MobileTrackInput>();

        if (mobileInput == null)
        {
            Debug.LogError("MobileTrackInput is missing!");
            return;
        }

        isARMode = mobileInput.targetCamera != null &&
            mobileInput.targetCamera.GetComponent<UnityEngine.XR.ARFoundation.ARCameraManager>() != null;

        if (!isARMode && cameraController == null &&
            Camera.main != null)
        {
            cameraController = Camera.main
                .GetComponent<MobileCameraController>();
        }

        if (mobileInput.bridge != null &&
            mobileInput.bridge.coasterCartObject != null)
        {
            cart = mobileInput.bridge.coasterCartObject
                .GetComponent<CoasterMovement>();
        }

        uiFont = Resources.GetBuiltinResource<Font>(
            "LegacyRuntime.ttf"
        );

        CreateEventSystem();
        CreateUI();
        UpdateSafeArea();
        HighlightTrack();

        Debug.Log("Mobile interface created successfully.");
    }

    void Update()
    {
        if (buildPanel == null || ridePanel == null)
            return;

        if (Screen.safeArea != previousSafeArea ||
            Screen.width != previousScreenSize.x ||
            Screen.height != previousScreenSize.y)
        {
            UpdateSafeArea();
        }

        bool riding = mobileInput.bridge != null &&
                      mobileInput.bridge.IsRideMode;

        buildPanel.SetActive(!riding);
        ridePanel.SetActive(riding);

        modeText.text = riding
            ? "RIDE MODE"
            : "BUILD MODE";

        if (!riding)
        {
            switch (mobileInput.currentMode)
            {
                case MobileTrackInput.EditMode.Place:
                    statusText.text =
                        isARMode
                        ? "Tap to place | Move your phone to look around"
                        : "Tap to place | Two fingers to navigate";
                    break;

                case MobileTrackInput.EditMode.Move:
                    statusText.text =
                        "Tap a track piece to move it";
                    break;

                case MobileTrackInput.EditMode.Delete:
                    statusText.text =
                        "Tap a track piece to delete it";
                    break;
            }
        }
        else if (cart != null)
        {
            bool paused = cart.IsPaused();
            bool crashed = cart.HasCrashed();

            speedText.text = crashed
                ? "Speed: 0.0 m/s"
                : "Speed: " +
                  cart.GetCurrentSpeed().ToString("F1") +
                  " m/s";

            pauseButtonText.text =
                paused ? "Resume" : "Pause";

            pauseButton.interactable =
                !crashed &&
                (cart.IsRiding() || cart.HasFallen());

            if (crashed)
                statusText.text =
                    "Cart crashed! Restart the ride.";

            else if (paused)
                statusText.text = "Ride paused";

            else if (cart.HasFallen())
                statusText.text = "Cart falling!";

            else if (cart.IsRiding())
                statusText.text = "Simulation running";

            else
                statusText.text = "Ride finished";
        }
    }

    void CreateEventSystem()
    {
        if (EventSystem.current == null)
        {
            GameObject eventObject =
                new GameObject("MobileEventSystem");

            eventObject.AddComponent<EventSystem>();

            eventObject.AddComponent<
                InputSystemUIInputModule>();
        }
    }

    void UpdateSafeArea()
    {
        if (safeArea == null)
            return;

        Rect area = Screen.safeArea;

        safeArea.anchorMin = new Vector2(
            area.xMin / Screen.width,
            area.yMin / Screen.height
        );

        safeArea.anchorMax = new Vector2(
            area.xMax / Screen.width,
            area.yMax / Screen.height
        );

        safeArea.offsetMin = Vector2.zero;
        safeArea.offsetMax = Vector2.zero;

        previousSafeArea = area;

        previousScreenSize = new Vector2Int(
            Screen.width,
            Screen.height
        );
    }

    void CreateUI()
    {
        GameObject canvasObject =
            new GameObject("MobileCanvas");

        Canvas canvas =
            canvasObject.AddComponent<Canvas>();

        canvas.renderMode =
            RenderMode.ScreenSpaceOverlay;

        canvas.sortingOrder = 100;

        CanvasScaler scaler =
            canvasObject.AddComponent<CanvasScaler>();

        scaler.uiScaleMode =
            CanvasScaler.ScaleMode.ScaleWithScreenSize;

        scaler.referenceResolution =
            new Vector2(1920, 1080);

        scaler.screenMatchMode =
            CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;

        scaler.matchWidthOrHeight = 0.5f;

        canvasObject.AddComponent<GraphicRaycaster>();

        RectTransform root =
            canvasObject.GetComponent<RectTransform>();

        GameObject safeObject =
            new GameObject(
                "SafeArea",
                typeof(RectTransform)
            );

        safeObject.transform.SetParent(root, false);

        safeArea =
            safeObject.GetComponent<RectTransform>();

        // TOP HEADER

        RectTransform header = CreatePanel(
            "Header", safeArea,
            new Vector2(0f, 0.89f),
            new Vector2(1f, 1f),
            panelColor
        );

        CreateText(
            isARMode ? "COASTERVERSE AR" : "COASTERVERSE", header,
            new Vector2(0.02f, 0.35f),
            new Vector2(0.43f, 0.98f),
            38, TextAnchor.MiddleLeft
        );

        modeText = CreateText(
            "BUILD MODE", header,
            new Vector2(0.44f, 0.35f),
            new Vector2(isARMode ? 0.98f : 0.73f, 0.98f),
            30, TextAnchor.MiddleCenter
        );

        if (!isARMode)
        {
            CreateButton(
                "Reset Camera", header,
                new Vector2(0.77f, 0.35f),
                new Vector2(0.98f, 0.94f),
                buttonColor,
                ResetCamera
            );
        }

        statusText = CreateText(
            isARMode ? "Tap to place | Move your phone to look around"
                     : "Tap to place | Two fingers to navigate",
            header,
            new Vector2(0.02f, 0f),
            new Vector2(0.98f, 0.38f),
            25, TextAnchor.MiddleLeft
        );

        statusText.color =
            new Color32(175, 192, 210, 255);

        // BUILD MODE

        RectTransform build = CreatePanel(
            "BuildPanel", safeArea,
            new Vector2(0f, 0f),
            new Vector2(1f, 0.30f),
            panelColor
        );

        buildPanel = build.gameObject;

        string[] trackNames =
        {
            "Straight",
            "Curve R",
            "Curve L",
            "Uphill",
            "Downhill",
            "Drop",
            "Up R",
            "Up L",
            "Down R",
            "Down L"
        };

        for (int i = 0; i < trackNames.Length; i++)
        {
            int index = i;

            float x = 0.01f + i * 0.098f;

            trackButtons[i] = CreateButton(
                trackNames[i], build,
                new Vector2(x, 0.67f),
                new Vector2(x + 0.093f, 0.96f),
                buttonColor,
                () => SelectTrack(index)
            );
        }

        // EDITING BUTTONS

        string[] editNames =
        {
            "Place", "Move", "Delete",
            "Rotate L", "Rotate R", "Clear All"
        };

        UnityAction[] editActions =
        {
            mobileInput.SetPlaceMode,
            mobileInput.SetMoveMode,
            mobileInput.SetDeleteMode,
            mobileInput.RotateLeft,
            mobileInput.RotateRight,
            ShowClearConfirmation
        };

        for (int i = 0; i < editNames.Length; i++)
        {
            float x = 0.01f + i * 0.164f;

            Color color =
                i == 2 || i == 5
                ? redColor
                : buttonColor;

            CreateButton(
                editNames[i], build,
                new Vector2(x, 0.35f),
                new Vector2(x + 0.158f, 0.63f),
                color, editActions[i]
            );
        }

        // TRACK THEMES

        CreateButton(
            "Classic Steel", build,
            new Vector2(0.01f, 0.03f),
            new Vector2(0.23f, 0.31f),
            buttonColor,
            () => mobileInput.ApplyTheme(0)
        );

        CreateButton(
            "Neon Cyber", build,
            new Vector2(0.24f, 0.03f),
            new Vector2(0.46f, 0.31f),
            buttonColor,
            () => mobileInput.ApplyTheme(1)
        );

        CreateButton(
            "Gold Rush", build,
            new Vector2(0.47f, 0.03f),
            new Vector2(0.69f, 0.31f),
            buttonColor,
            () => mobileInput.ApplyTheme(2)
        );

        CreateButton(
            "START RIDE", build,
            new Vector2(0.71f, 0.03f),
            new Vector2(0.99f, 0.31f),
            greenColor,
            mobileInput.StartSimulation
        );

        // RIDE MODE

        RectTransform ride = CreatePanel(
            "RidePanel", safeArea,
            new Vector2(0f, 0f),
            new Vector2(1f, 0.17f),
            panelColor
        );

        ridePanel = ride.gameObject;

        speedText = CreateText(
            "Speed: 0.0 m/s", ride,
            new Vector2(0.02f, 0.57f),
            new Vector2(0.98f, 0.98f),
            32, TextAnchor.MiddleCenter
        );

        pauseButton = CreateButton(
            "Pause", ride,
            new Vector2(0.01f, 0.07f),
            new Vector2(0.32f, 0.53f),
            accentColor,
            mobileInput.PauseResume
        );

        pauseButtonText =
            pauseButton.GetComponentInChildren<Text>();

        CreateButton(
            "Restart", ride,
            new Vector2(0.34f, 0.07f),
            new Vector2(0.65f, 0.53f),
            buttonColor,
            mobileInput.RestartSimulation
        );

        CreateButton(
            "Return to Build", ride,
            new Vector2(0.67f, 0.07f),
            new Vector2(0.99f, 0.53f),
            greenColor,
            mobileInput.ReturnToBuild
        );

        ridePanel.SetActive(false);

        CreateClearConfirmation();
    }

    void SelectTrack(int index)
    {
        mobileInput.SelectTrack(index);
        selectedTrack = index;
        HighlightTrack();
    }

    void HighlightTrack()
    {
        for (int i = 0; i < trackButtons.Length; i++)
        {
            if (trackButtons[i] == null)
                continue;

            Image image =
                trackButtons[i].GetComponent<Image>();

            image.color = i == selectedTrack
                ? accentColor
                : buttonColor;
        }
    }

    void ResetCamera()
    {
        if (cameraController != null)
            cameraController.ResetCamera();
    }

    // CLEAR TRACK CONFIRMATION

    void CreateClearConfirmation()
    {
        RectTransform overlay = CreatePanel(
            "ClearConfirmation", safeArea,
            Vector2.zero,
            Vector2.one,
            new Color(0f, 0f, 0f, 0.7f)
        );

        clearConfirmation = overlay.gameObject;

        RectTransform dialog = CreatePanel(
            "Dialog", overlay,
            new Vector2(0.25f, 0.30f),
            new Vector2(0.75f, 0.70f),
            panelColor
        );

        CreateText(
            "Clear the entire track?", dialog,
            new Vector2(0.04f, 0.58f),
            new Vector2(0.96f, 0.95f),
            42, TextAnchor.MiddleCenter
        );

        CreateText(
            "All placed track pieces will be removed.",
            dialog,
            new Vector2(0.05f, 0.38f),
            new Vector2(0.95f, 0.60f),
            28, TextAnchor.MiddleCenter
        );

        CreateButton(
            "Cancel", dialog,
            new Vector2(0.05f, 0.08f),
            new Vector2(0.47f, 0.32f),
            buttonColor,
            () => clearConfirmation.SetActive(false)
        );

        CreateButton(
            "Clear All", dialog,
            new Vector2(0.53f, 0.08f),
            new Vector2(0.95f, 0.32f),
            redColor,
            ConfirmClearTrack
        );

        clearConfirmation.SetActive(false);
    }

    void ShowClearConfirmation()
    {
        clearConfirmation.SetActive(true);
    }

    void ConfirmClearTrack()
    {
        mobileInput.ClearTrack();
        clearConfirmation.SetActive(false);
    }

    // UI HELPERS

    RectTransform CreatePanel(
        string objectName,
        RectTransform parent,
        Vector2 min,
        Vector2 max,
        Color color)
    {
        GameObject obj =
            new GameObject(
                objectName,
                typeof(RectTransform)
            );

        obj.transform.SetParent(parent, false);

        RectTransform rect =
            obj.GetComponent<RectTransform>();

        SetRect(rect, min, max);

        Image image = obj.AddComponent<Image>();
        image.color = color;

        return rect;
    }

    Text CreateText(
        string content,
        RectTransform parent,
        Vector2 min,
        Vector2 max,
        int fontSize,
        TextAnchor alignment)
    {
        GameObject obj =
            new GameObject(
                "Text",
                typeof(RectTransform)
            );

        obj.transform.SetParent(parent, false);

        RectTransform rect =
            obj.GetComponent<RectTransform>();

        SetRect(rect, min, max);

        Text text = obj.AddComponent<Text>();

        text.text = content;
        text.font = uiFont;
        text.fontSize = fontSize;
        text.color = Color.white;
        text.alignment = alignment;
        text.raycastTarget = false;

        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 12;
        text.resizeTextMaxSize = fontSize;

        return text;
    }

    Button CreateButton(
        string label,
        RectTransform parent,
        Vector2 min,
        Vector2 max,
        Color color,
        UnityAction action)
    {
        RectTransform rect = CreatePanel(
            label, parent, min, max, color
        );

        Button button =
            rect.gameObject.AddComponent<Button>();

        button.targetGraphic =
            rect.GetComponent<Image>();

        ColorBlock colors = button.colors;

        colors.normalColor = Color.white;

        colors.highlightedColor =
            new Color(0.85f, 0.85f, 0.85f);

        colors.pressedColor =
            new Color(0.65f, 0.65f, 0.65f);

        button.colors = colors;

        button.onClick.AddListener(action);

        Text labelText = CreateText(
            label, rect,
            new Vector2(0.03f, 0.03f),
            new Vector2(0.97f, 0.97f),
            29, TextAnchor.MiddleCenter
        );

        labelText.fontStyle = FontStyle.Bold;

        return button;
    }

    void SetRect(
        RectTransform rect,
        Vector2 min,
        Vector2 max)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;

        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }
}
