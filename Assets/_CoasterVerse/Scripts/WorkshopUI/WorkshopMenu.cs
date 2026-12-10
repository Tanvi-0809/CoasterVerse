using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster))]
public class WorkshopMenu : MonoBehaviour
{
    public enum EditingTool { Place, Move, Delete }

    [Serializable]
    public class View
    {
        public RectTransform trackGrid;
        public Button trackTemplate;
        public Text pieces;
        public Text selection;
        public Text speed;
        public Text mode;
        public Text toolHint;
        public Text pauseLabel;
        public Text clearLabel;
        public Button[] buildButtons;
        public Button placeTool;
        public Button moveTool;
        public Button deleteTool;
        public Button clear;
        public Button theme;
        public Button start;
        public Button pause;
        public Button restart;
        public Button returnToBuild;
        public Button immersive;
    }

    [SerializeField] private TrackBuilderManager builder;
    [SerializeField] private Transform head;
    [SerializeField] private Camera eventCamera;
    [SerializeField, Range(0.65f, 0.85f)] private float panelWidthMetres = 0.76f;
    [SerializeField] private Vector3 headOffsetMetres = new Vector3(0.84f, 0.10f, 2.0f);
    [SerializeField] private bool positionOnStart = true;
    [SerializeField] private View view;
    [SerializeField] private RectTransform panelContent;
    [SerializeField] private Text visibilityLabel;
    [SerializeField] private Button[] scaleButtons;

    private static readonly Color DefaultButton = new Color32(32, 55, 75, 255);
    private static readonly Color ActiveButton = new Color32(14, 112, 111, 255);
    private static readonly Regex WordBreak = new Regex("(?<=[a-z])(?=[A-Z])");

    private readonly List<Button> trackButtons = new List<Button>();
    private readonly List<TrackPiece> catalog = new List<TrackPiece>();
    private CoasterTrackBridge bridge;
    private TrackAppearanceCustomizer appearance;
    private TrackScaleManager scaleManager;
    private ImmersiveRideController immersiveRide;
    private Text placeToolLabel;
    private GameObject cartObject;
    private CoasterMovement cart;
    private bool confirmClear;
    private bool started;
    private Vector3 grabPositionOffset;
    private Quaternion grabRotationOffset;

    public EditingTool ActiveTool { get; private set; }
    public TrackBuilderManager Builder => builder;
    public bool IsVisible { get; private set; } = true;
    public bool IsRepositioning { get; private set; }

    public void ConfigureGeneratedControls(RectTransform content, Text toggleLabel)
    {
        panelContent = content;
        visibilityLabel = toggleLabel;
    }

    public void ConfigureGeneratedImmersiveButton(Button button) => view.immersive = button;

    public void ConfigureGeneratedScaleButtons(Button[] buttons) => scaleButtons = buttons;

    public void ConfigureGeneratedView(View generatedView) => view = generatedView;

    private void Start()
    {
        started = true;
        Bind(builder, head, eventCamera);
        if (positionOnStart && (head != null || eventCamera != null))
            Reposition();
        else
            ApplyPanelSize();
    }

    private void Update()
    {
        if (view == null || !IsVisible)
            return;

        if (CatalogChanged())
            RefreshTrackButtons();

        RefreshStatus();
    }

    public void Bind(TrackBuilderManager trackBuilder, Transform headTransform, Camera inputCamera)
    {
        builder = trackBuilder;
        bridge = builder != null ? builder.GetComponent<CoasterTrackBridge>() : null;
        appearance = builder != null ? builder.GetComponent<TrackAppearanceCustomizer>() : null;
        scaleManager = builder != null ? builder.GetComponent<TrackScaleManager>() : null;
        immersiveRide = builder != null ? builder.GetComponent<ImmersiveRideController>() : null;
        if (immersiveRide != null)
            immersiveRide.AttachWorkshop(this);
        if (view != null && view.placeTool != null)
            placeToolLabel = view.placeTool.GetComponentInChildren<Text>();
        eventCamera = inputCamera;
        GetComponent<Canvas>().worldCamera = inputCamera;
        head = headTransform;
        if (started && view != null)
        {
            SetTool(EditingTool.Place);
            RefreshTrackButtons();
            RefreshStatus();
        }
    }

    public void SetHead(Transform headTransform) => head = headTransform;

    [ContextMenu("Reposition Workshop Menu")]
    public void Reposition()
    {
        if (head != null)
            PositionRelativeTo(head, eventCamera != null && eventCamera.transform == head ? eventCamera : null);
        else if (eventCamera != null)
            PositionRelativeTo(eventCamera.transform, eventCamera);
    }

    public void RecoverInView(Camera camera)
    {
        if (camera == null)
            return;

        gameObject.SetActive(true);
        Show();
        PositionRelativeTo(camera.transform, camera);
    }

    private void PositionRelativeTo(Transform viewer, Camera framingCamera)
    {
        Vector3 offset = headOffsetMetres;
        if (framingCamera != null)
        {
            RectTransform rect = (RectTransform)transform;
            Vector2 halfPanel = 0.5f * new Vector2(panelWidthMetres, panelWidthMetres * rect.rect.height / rect.rect.width);
            const float margin = 0.10f;
            float aspect = Mathf.Max(framingCamera.aspect, 0.01f);
            offset.z = Mathf.Max(offset.z, framingCamera.nearClipPlane + margin);
            float halfViewHeight = framingCamera.orthographicSize;
            if (!framingCamera.orthographic)
            {
                float slope = Mathf.Tan(framingCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                float heightNeeded = Mathf.Max(halfPanel.y + margin, (halfPanel.x + margin) / aspect);
                offset.z = Mathf.Max(offset.z, heightNeeded / slope);
                halfViewHeight = offset.z * slope;
            }

            Vector2 available = new Vector2(halfViewHeight * aspect, halfViewHeight) -
                halfPanel - Vector2.one * margin;
            float horizontalLimit = Mathf.Max(0f, available.x);
            float verticalLimit = Mathf.Max(0f, available.y);
            offset.x = Mathf.Clamp(offset.x, -horizontalLimit, horizontalLimit);
            offset.y = Mathf.Clamp(offset.y, -verticalLimit, verticalLimit);
        }

        EndGrab();
        SetWorldPose(viewer.position + viewer.rotation * offset, viewer.rotation);
    }

    public void SetWorldPose(Vector3 position, Quaternion rotation)
    {
        transform.SetPositionAndRotation(position, rotation);
        ApplyPanelSize();
    }

    // The supplied grab pose is in world space. Keep the offset to avoid snapping to the hand.
    public bool BeginGrab(Pose grabPose)
    {
        if (!IsVisible || IsRepositioning)
            return false;

        Quaternion inverseRotation = Quaternion.Inverse(grabPose.rotation);
        grabPositionOffset = inverseRotation * (transform.position - grabPose.position);
        grabRotationOffset = inverseRotation * transform.rotation;
        IsRepositioning = true;
        return true;
    }

    public void UpdateGrab(Pose grabPose)
    {
        if (IsRepositioning)
            SetWorldPose(grabPose.position + grabPose.rotation * grabPositionOffset, grabPose.rotation * grabRotationOffset);
    }

    public void EndGrab() => IsRepositioning = false;

    public void ApplyPanelSize()
    {
        RectTransform rect = (RectTransform)transform;
        if (rect.rect.width > 0f)
            rect.localScale = Vector3.one * (panelWidthMetres / rect.rect.width);
    }

    public void Show() => SetVisible(true);
    public void Hide() => SetVisible(false);

    public void ToggleVisibility() => SetVisible(!IsVisible);

    public void SetVisible(bool visible)
    {
        IsVisible = visible;
        CanvasGroup group = GetComponent<CanvasGroup>();
        bool keepCanvasActive = panelContent != null || visible;
        group.alpha = keepCanvasActive ? 1f : 0f;
        group.blocksRaycasts = keepCanvasActive;
        group.interactable = keepCanvasActive;

        if (panelContent != null)
        {
            panelContent.gameObject.SetActive(visible);
            GetComponent<Image>().enabled = visible;
            visibilityLabel.text = visible ? "Hide Menu" : "Show Menu";
        }

        if (!visible)
        {
            EndGrab();
            SetTool(EditingTool.Place);
        }
    }

    public void SelectTrack(int index)
    {
        if (!CanBuild || index < 0 || index >= builder.availablePrefabs.Count || builder.availablePrefabs[index] == null)
            return;

        builder.SelectPrefab(index);
        SetTool(EditingTool.Place);
    }

    public void SelectPlaceTool()
    {
        if (CanBuild)
            builder.CancelMove();
        SetTool(EditingTool.Place);
    }

    public void SetScalePreset(int index)
    {
        if (scaleManager != null && index >= 0 && index <= (int)TrackScaleManager.Preset.Original)
            scaleManager.TrySetPreset((TrackScaleManager.Preset)index);
    }
    public void SelectMoveTool() => SetTool(EditingTool.Move);
    public void SelectDeleteTool() => SetTool(EditingTool.Delete);

    private void SetTool(EditingTool tool)
    {
        ActiveTool = tool;
        confirmClear = false;
    }

    public bool TryApplyEditingTool(TrackPiece target)
    {
        if (!CanBuild || builder.IsMovingPiece || target == null ||
            !target.gameObject.activeInHierarchy || !builder.placedPieces.Contains(target))
            return false;

        switch (ActiveTool)
        {
            case EditingTool.Move:
                builder.PickUpPiece(target);
                break;
            case EditingTool.Delete:
                builder.DeletePiece(target);
                break;
            default:
                return false;
        }

        SetTool(EditingTool.Place);
        return true;
    }

    public void RotateLeft() { if (CanBuild) builder.RotatePreview(-1f); }
    public void RotateRight() { if (CanBuild) builder.RotatePreview(1f); }
    public void ChangeTheme() { if (appearance != null) appearance.CycleNextTheme(); }

    public void ClearAll()
    {
        if (!CanBuild || builder.PieceCount == 0)
            return;

        if (confirmClear)
        {
            builder.ClearAllPieces();
            SetTool(EditingTool.Place);
        }
        else
        {
            confirmClear = true;
        }
    }

    public void EnterImmersiveRide()
    {
        if (immersiveRide != null)
            immersiveRide.TryEnterImmersiveRide();
    }

    public void StartRide()
    {
        if (bridge != null && CanBuild && builder.HasValidTrack && !builder.IsMovingPiece)
            bridge.BuildAndStartRide();
    }

    public void TogglePause() { if (bridge != null) bridge.TogglePauseRide(); }
    public void RestartRide() { if (bridge != null) bridge.RestartRide(); }

    public void ReturnToBuild()
    {
        if (bridge == null || !bridge.IsRideMode)
            return;

        bridge.ReturnToBuildMode();
        SetTool(EditingTool.Place);
    }

    private bool CanBuild => builder != null && builder.IsBuildModeActive &&
        (bridge == null || !bridge.IsRideMode);

    private bool CatalogChanged()
    {
        int count = builder != null ? builder.availablePrefabs.Count : 0;
        if (catalog.Count != count)
            return true;
        for (int i = 0; i < count; i++)
        {
            if (catalog[i] != builder.availablePrefabs[i])
                return true;
        }
        return false;
    }

    private void RefreshTrackButtons()
    {
        if (trackButtons.Count == 0)
        {
            foreach (Transform child in view.trackGrid)
                RegisterTrackButton(child.GetComponent<Button>());
        }

        catalog.Clear();
        if (builder != null)
            catalog.AddRange(builder.availablePrefabs);

        while (trackButtons.Count < catalog.Count)
            RegisterTrackButton(Instantiate(view.trackTemplate, view.trackGrid));

        for (int i = 0; i < trackButtons.Count; i++)
        {
            Button button = trackButtons[i];
            button.gameObject.SetActive(i < catalog.Count);
            if (i >= catalog.Count)
                continue;

            SetTrackButtonLabel(button, catalog[i], i);
        }
    }

    private void RegisterTrackButton(Button button)
    {
        int index = trackButtons.Count;
        trackButtons.Add(button);
        button.onClick.AddListener(() => SelectTrack(index));
    }

    public static string TrackName(TrackPiece piece)
    {
        if (piece == null)
            return "Unavailable";

        string trackName = piece.name;
        if (trackName.StartsWith("Track_", StringComparison.Ordinal))
            trackName = trackName.Substring("Track_".Length);

        return WordBreak.Replace(trackName.Replace('_', ' '), " ");
    }

    public static void SetTrackButtonLabel(Button button, TrackPiece prefab, int index)
    {
        button.name = prefab != null ? $"Track {index} - {prefab.name}" : $"Track {index} - Unavailable";
        button.GetComponentInChildren<Text>(true).text = TrackName(prefab);
    }

    private void RefreshStatus()
    {
        bool riding = bridge != null && bridge.IsRideMode;
        GameObject assignedCart = bridge != null ? bridge.coasterCartObject : null;
        if (cartObject != assignedCart)
        {
            cartObject = assignedCart;
            cart = cartObject != null ? cartObject.GetComponent<CoasterMovement>() : null;
        }

        bool crashed = riding && cart != null && cart.HasCrashed();
        bool paused = riding && cart != null && cart.IsPaused();
        bool inMotion = riding && cart != null && (cart.IsRiding() || cart.HasFallen());
        bool canBuild = CanBuild;
        int count = builder != null ? builder.PieceCount : 0;
        bool movingPiece = canBuild && builder.IsMovingPiece;
        if (!canBuild || count == 0)
            SetTool(EditingTool.Place);

        view.mode.text = !riding ? "Building" : crashed ? "Crashed" :
            paused ? "Paused" : inMotion ? "Riding" : "Stopped";
        view.pieces.text = count.ToString();
        view.speed.text = inMotion && !crashed ? $"{cart.GetCurrentSpeed():F1} m/s" : "0.0 m/s";
        int selected = builder != null ? builder.SelectedPrefabIndex : -1;
        view.selection.text = selected >= 0 && selected < catalog.Count ? TrackName(catalog[selected]) : "No track selected";

        for (int i = 0; i < catalog.Count; i++)
        {
            trackButtons[i].interactable = canBuild && catalog[i] != null && catalog[i].HasConnectionPoints;
            Highlight(trackButtons[i], i == selected);
        }

        foreach (Button button in view.buildButtons)
            button.interactable = canBuild;
        if (placeToolLabel != null)
            placeToolLabel.text = movingPiece ? "Cancel Move" : "Place";
        view.moveTool.interactable = canBuild && count > 0 && !movingPiece;
        view.deleteTool.interactable = view.moveTool.interactable;
        Highlight(view.placeTool, ActiveTool == EditingTool.Place);
        Highlight(view.moveTool, ActiveTool == EditingTool.Move);
        Highlight(view.deleteTool, ActiveTool == EditingTool.Delete);

        view.clear.interactable = canBuild && count > 0;
        view.clearLabel.text = confirmClear ? "Confirm clear" : "Clear all";
        view.theme.interactable = appearance != null && appearance.themes.Count > 0;
        view.start.interactable = canBuild && count > 0 && bridge != null && !movingPiece;
        view.pause.interactable = inMotion && !crashed;
        view.pauseLabel.text = paused ? "Resume" : "Pause";
        view.restart.interactable = riding;
        view.returnToBuild.interactable = riding;
        if (view.immersive != null)
            view.immersive.interactable = immersiveRide != null && immersiveRide.CanEnter;
        if (scaleButtons != null)
        {
            for (int i = 0; i < scaleButtons.Length; i++)
            {
                scaleButtons[i].interactable = scaleManager != null && scaleManager.CanChangeScale;
                Highlight(scaleButtons[i], scaleManager != null && Mathf.Approximately(
                    scaleManager.CurrentScale, scaleManager.GetPresetScale((TrackScaleManager.Preset)i)));
            }
        }

        view.toolHint.text = riding ? "Return to build mode to edit the track." :
            movingPiece ? "Aim and place to finish moving the piece." :
            confirmClear ? "Press Confirm clear to remove all pieces." :
            ActiveTool == EditingTool.Move ? "Point at a placed track piece and select it to move." :
            ActiveTool == EditingTool.Delete ? "Point at a placed track piece and select it to delete." :
            "Aim at a build surface and select to place a piece.";
    }

    private static void Highlight(Button button, bool active)
    {
        Color color = active ? ActiveButton : DefaultButton;
        if (button.image.color != color)
            button.image.color = color;
    }
}
