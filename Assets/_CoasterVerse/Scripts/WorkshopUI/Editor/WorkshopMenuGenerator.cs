using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class WorkshopMenuGenerator
{
    private const string AssetFolder = "Assets/_CoasterVerse/[ ] Prefabs";
    private const string PrefabPath = AssetFolder + "/WorkshopMenu.prefab";
    private const string MenuName = "CoasterVerse Workshop Menu";
    private const float Width = 1000f;
    private const float Height = 870f;

    private static readonly Color Navy = new Color32(12, 23, 38, 255);
    private static readonly Color Surface = new Color32(21, 38, 56, 255);
    private static readonly Color ButtonBlue = new Color32(32, 55, 75, 255);
    private static readonly Color Teal = new Color32(14, 112, 111, 255);
    private static readonly Color Accent = new Color32(99, 231, 214, 255);
    private static readonly Color TextWhite = new Color32(245, 249, 254, 255);
    private static readonly Color Muted = new Color32(177, 203, 222, 255);

    [MenuItem("CoasterVerse/UI/Generate Workshop Menu")]
    public static void Generate()
    {
        TrackBuilderManager builder = FindBuilder();
        if (builder == null)
            return;

        GameObject prefab = GeneratePrefab(builder);
        if (prefab != null)
            Debug.Log($"Generated Workshop Menu prefab with {builder.availablePrefabs.Count} track entries.", prefab);
        else
            Debug.LogError($"Could not save the Workshop Menu prefab at {PrefabPath}.");
    }

    [MenuItem("CoasterVerse/UI/Install Workshop Menu in Scene")]
    public static void Install()
    {
        TrackBuilderManager builder = FindBuilder();
        if (builder == null)
            return;

        Scene scene = builder.gameObject.scene;
        WorkshopMenu installed = null;
        foreach (WorkshopMenu menu in Object.FindObjectsByType<WorkshopMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (menu.gameObject.scene != scene)
                continue;

            if (installed != null)
            {
                Debug.LogWarning("This scene already has multiple workshop menus. Use the desired instance in the Hierarchy.", builder);
                return;
            }
            installed = menu;
        }

        if (installed != null)
        {
            Selection.activeGameObject = installed.gameObject;
            Debug.Log("Workshop Menu is already installed.", installed);
            return;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
            prefab = GeneratePrefab(builder);
        if (prefab == null)
            return;

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        Undo.RegisterCreatedObjectUndo(instance, "Install Workshop Menu");
        WorkshopMenu workshop = instance.GetComponent<WorkshopMenu>();
        DesktopTrackBuilderInput desktop = builder.GetComponent<DesktopTrackBuilderInput>();
        Camera camera = desktop != null && desktop.targetCamera != null ? desktop.targetCamera : Camera.main;
        workshop.Bind(builder, camera != null ? camera.transform : null, camera);
        workshop.Reposition();
        PrefabUtility.RecordPrefabInstancePropertyModifications(workshop);
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.GetComponent<Canvas>());
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = instance;
    }

    [MenuItem("CoasterVerse/UI/Install Desktop UI Input")]
    public static void InstallDesktopInput()
    {
        EventSystem[] systems = Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (systems.Length > 0)
        {
            if (systems.Length == 1 && systems[0].isActiveAndEnabled &&
                systems[0].TryGetComponent(out InputSystemUIInputModule module) && module.isActiveAndEnabled)
                Debug.Log("The existing Input System UI module can handle desktop clicks.", systems[0]);
            else
                Debug.LogWarning("An EventSystem already exists in the loaded scenes. Check that it supports desktop input before testing.", systems[0]);
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        var input = new GameObject("Workshop Desktop EventSystem", typeof(DesktopOnlyEventSystem),
            typeof(EventSystem), typeof(InputSystemUIInputModule));
        input.GetComponent<EventSystem>().sendNavigationEvents = false;
        Undo.RegisterCreatedObjectUndo(input, "Install Desktop UI Input");
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = input;
    }

    private static TrackBuilderManager FindBuilder()
    {
        Scene scene = SceneManager.GetActiveScene();
        TrackBuilderManager selected = Selection.activeGameObject != null
            ? Selection.activeGameObject.GetComponentInParent<TrackBuilderManager>()
            : null;
        if (selected != null && selected.gameObject.scene == scene)
            return selected;

        TrackBuilderManager match = null;
        foreach (TrackBuilderManager builder in Object.FindObjectsByType<TrackBuilderManager>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (builder.gameObject.scene != scene)
                continue;

            if (match != null)
            {
                Debug.LogWarning("Select the intended TrackBuilderManager in the active scene.");
                return null;
            }

            match = builder;
        }

        if (match == null)
            Debug.LogWarning("Open a scene with a TrackBuilderManager to use its track catalog.");
        return match;
    }

    private static GameObject GeneratePrefab(TrackBuilderManager builder)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
            return UpdateExistingPrefab(builder);

        var root = new GameObject(MenuName, typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(GraphicRaycaster), typeof(WorkshopMenu));
        try
        {
            var rootRect = (RectTransform)root.transform;
            rootRect.sizeDelta = new Vector2(Width, Height);
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 10;

            var menu = root.GetComponent<WorkshopMenu>();
            menu.ApplyPanelSize();
            var ui = new WorkshopMenu.View();
            menu.ConfigureGeneratedView(ui);

            Image background = root.AddComponent<Image>();
            Style(background, Navy);
            Panel(rootRect, "Header accent", 28, 25, 72, 5, Accent, false);
            Label(rootRect, "Title", "COASTERVERSE", 28, 40, 550, 55, 47, TextWhite, true);
            Label(rootRect, "Subtitle", "Mixed Reality Workshop", 30, 96, 540, 37, 27, Muted);
            ui.mode = Status(rootRect, "MODE", "Building", 752, 46, 220);

            ui.pieces = Status(rootRect, "PLACED PIECES", "0", 28, 151, 220);
            ui.selection = Status(rootRect, "SELECTED TRACK", "No track selected", 260, 151, 480);
            ui.speed = Status(rootRect, "COASTER SPEED", "0.0 m/s", 752, 151, 220);

            RectTransform track = Panel(rootRect, "Track library", 28, 249, 452, 524, Surface, false);
            Label(track, "Heading", "Track library", 20, 13, 410, 52, 33, TextWhite, true);
            BuildCatalog(track, rootRect, builder, ui);

            RectTransform controls = Panel(rootRect, "Build and ride controls", 492, 249, 480, 524, Surface, false);
            Label(controls, "Tools heading", "Track editing", 18, 13, 444, 52, 33, TextWhite, true);
            ui.placeTool = ButtonAt(controls, "Place tool", "Place", 18, 68, 140, 56, menu.SelectPlaceTool);
            ui.moveTool = ButtonAt(controls, "Move tool", "Move", 170, 68, 140, 56, menu.SelectMoveTool);
            ui.deleteTool = ButtonAt(controls, "Delete tool", "Delete", 322, 68, 140, 56, menu.SelectDeleteTool);
            Button left = ButtonAt(controls, "Rotate left", "Rotate left", 18, 134, 216, 54, menu.RotateLeft);
            Button right = ButtonAt(controls, "Rotate right", "Rotate right", 246, 134, 216, 54, menu.RotateRight);
            ui.clear = ButtonAt(controls, "Clear all", "Clear all", 18, 198, 216, 54, menu.ClearAll);
            ui.clearLabel = ui.clear.GetComponentInChildren<Text>();
            ui.theme = ButtonAt(controls, "Change theme", "Change theme", 246, 198, 216, 54, menu.ChangeTheme);
            ui.buildButtons = new[] { ui.placeTool, left, right };
            ui.toolHint = Label(controls, "Tool instructions", "Aim at a build surface and select to place a piece.", 18, 256, 444, 58, 23, Muted);
            Panel(controls, "Section divider", 18, 320, 444, 2, ButtonBlue, false);

            Label(controls, "Ride heading", "Ride controls", 18, 331, 444, 37, 30, TextWhite, true);
            ui.start = ButtonAt(controls, "Start ride", "Start Ride", 18, 374, 216, 47, menu.StartRide, primary: true);
            ui.pause = ButtonAt(controls, "Pause or resume", "Pause", 246, 374, 216, 47, menu.TogglePause);
            ui.pauseLabel = ui.pause.GetComponentInChildren<Text>();
            ui.restart = ButtonAt(controls, "Restart ride", "Restart", 18, 430, 216, 47, menu.RestartRide);
            ui.returnToBuild = ButtonAt(controls, "Return to build mode", "Return to Build Mode", 246, 430, 216, 47, menu.ReturnToBuild);
            ui.immersive = ButtonAt(controls, "Enter Immersive Ride", "Enter Immersive Ride", 18, 482, 444, 38, menu.EnterImmersiveRide);
            ui.immersive.interactable = false;

            AddPanelControls(rootRect, menu);
            AddScaleControls(rootRect, menu);
            return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static GameObject UpdateExistingPrefab(TrackBuilderManager builder)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var menu = root.GetComponent<WorkshopMenu>();
            var serialized = new SerializedObject(menu);
            SerializedProperty offset = serialized.FindProperty("headOffsetMetres");
            if (offset.vector3Value == new Vector3(0.10f, 0.12f, 1.25f))
            {
                offset.vector3Value = new Vector3(0.84f, 0.10f, 2.0f);
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            RectTransform grid = (RectTransform)serialized.FindProperty("view.trackGrid").objectReferenceValue;
            Button template = (Button)serialized.FindProperty("view.trackTemplate").objectReferenceValue;
            int count = builder.availablePrefabs.Count;
            for (int i = 0; i < count; i++)
            {
                Button button = i < grid.childCount ? grid.GetChild(i).GetComponent<Button>() :
                    Object.Instantiate(template, grid);
                button.gameObject.SetActive(true);
                WorkshopMenu.SetTrackButtonLabel(button, builder.availablePrefabs[i], i);
                button.image.color = i == builder.SelectedPrefabIndex ? Teal : ButtonBlue;
            }

            for (int i = count; i < grid.childCount; i++)
                grid.GetChild(i).gameObject.SetActive(false);

            var rootRect = (RectTransform)root.transform;
            rootRect.sizeDelta = new Vector2(Width, Height);
            AddPanelControls(rootRect, menu);
            Transform controls = rootRect.Find("Panel Content/Build and ride controls");
            Transform legacyButton = controls.Find("Immersive ride unavailable");
            if (legacyButton != null)
            {
                Button button = legacyButton.GetComponent<Button>();
                button.name = "Enter Immersive Ride";
                button.GetComponentInChildren<Text>().text = "Enter Immersive Ride";
                UnityEventTools.AddPersistentListener(button.onClick, menu.EnterImmersiveRide);
                menu.ConfigureGeneratedImmersiveButton(button);
            }
            AddScaleControls(rootRect, menu);
            return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void AddPanelControls(RectTransform root, WorkshopMenu menu)
    {
        if (root.Find("Panel Content") != null)
            return;

        RectTransform content = Rect(root, "Panel Content", 0, 0, Width, Height);
        content.anchorMax = Vector2.one;
        content.offsetMin = content.offsetMax = Vector2.zero;
        // The existing widgets keep their objects, anchors and serialized references.
        while (root.GetChild(0) != content)
            root.GetChild(0).SetParent(content, false);

        RectTransform dragHandle = Rect(content, "Title Bar Drag Handle", 25, 24, 546, 121);
        var hitArea = dragHandle.gameObject.AddComponent<Image>();
        hitArea.color = Color.clear;
        dragHandle.gameObject.AddComponent<WorkshopMenuTitleDrag>();
        Label(content, "Drag hint", "Drag title bar", 482, 106, 98, 28, 16, Muted);

        ButtonAt(content, "Reposition menu", "Reposition Menu", 579, 42, 163, 43, menu.Reposition);
        Button toggle = ButtonAt(root, "Toggle menu visibility", "Hide Menu", 579, 90, 163, 43, menu.ToggleVisibility, primary: true);
        menu.ConfigureGeneratedControls(content, toggle.GetComponentInChildren<Text>());
    }

    private static void AddScaleControls(RectTransform root, WorkshopMenu menu)
    {
        var content = (RectTransform)root.Find("Panel Content");
        if (content.Find("Track Scale") != null)
            return;

        RectTransform footer = Panel(content, "Track Scale", 28, 785, 944, 62, Surface, false);
        Label(footer, "Heading", "Track scale", 18, 5, 165, 52, 24, Accent, true);
        var buttons = new Button[3];
        for (int i = 0; i < buttons.Length; i++)
        {
            string name = ((TrackScaleManager.Preset)i).ToString();
            buttons[i] = ButtonAt(footer, "Scale " + name, name, 190 + i * 246, 6, 230, 50);
            UnityEventTools.AddIntPersistentListener(buttons[i].onClick, menu.SetScalePreset, i);
        }
        menu.ConfigureGeneratedScaleButtons(buttons);
    }

    private static void BuildCatalog(RectTransform panel, RectTransform root, TrackBuilderManager builder, WorkshopMenu.View ui)
    {
        RectTransform viewport = Panel(panel, "Track viewport", 18, 70, 416, 433, Navy, true);
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = panel.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 22f;

        RectTransform grid = Rect(viewport, "Track buttons", 0, 0, 416, 0);
        var layout = grid.gameObject.AddComponent<GridLayoutGroup>();
        layout.padding = new RectOffset(6, 6, 6, 6);
        layout.cellSize = new Vector2(196, 76);
        layout.spacing = new Vector2(12, 10);
        layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        layout.constraintCount = 2;
        var fit = grid.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = grid;
        ui.trackGrid = grid;
        ui.trackTemplate = ButtonAt(root, "Track button template", "Track type", 0, 0, 196, 76);
        ui.trackTemplate.gameObject.SetActive(false);

        for (int i = 0; i < builder.availablePrefabs.Count; i++)
        {
            Button button = ButtonAt(grid, "Track", "", 0, 0, 196, 76, primary: i == builder.SelectedPrefabIndex);
            WorkshopMenu.SetTrackButtonLabel(button, builder.availablePrefabs[i], i);
        }
    }

    private static Text Status(RectTransform parent, string title, string value, float x, float y, float width)
    {
        RectTransform card = Panel(parent, title, x, y, width, 78, Surface, false);
        Label(card, "Caption", title, 14, 7, width - 28, 24, 19, Accent, true);
        return Label(card, "Value", value, 14, 32, width - 28, 38, 28, TextWhite, true);
    }

    private static Button ButtonAt(RectTransform parent, string name, string caption, float x, float y, float width,
        float height, UnityAction action = null, bool primary = false)
    {
        RectTransform rect = Panel(parent, name, x, y, width, height, primary ? Teal : ButtonBlue, true);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        var colors = ColorBlock.defaultColorBlock;
        colors.highlightedColor = new Color32(222, 255, 249, 255);
        colors.pressedColor = new Color32(165, 211, 208, 255);
        colors.disabledColor = new Color32(160, 175, 193, 220);
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        if (action != null)
            UnityEventTools.AddPersistentListener(button.onClick, action);

        Text label = Label(rect, "Label", caption, 9, 3, width - 18, height - 6, height < 40 ? 20 : 25, TextWhite, true);
        label.alignment = TextAnchor.MiddleCenter;
        return button;
    }

    private static RectTransform Panel(RectTransform parent, string name, float x, float y, float width, float height,
        Color color, bool raycastTarget)
    {
        RectTransform rect = Rect(parent, name, x, y, width, height);
        Image image = rect.gameObject.AddComponent<Image>();
        Style(image, color);
        image.raycastTarget = raycastTarget;
        return rect;
    }

    private static void Style(Image image, Color color)
    {
        image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
        image.type = Image.Type.Sliced;
        image.color = color;
    }

    private static Text Label(RectTransform parent, string name, string content, float x, float y, float width,
        float height, int fontSize, Color color, bool bold = false)
    {
        RectTransform rect = Rect(parent, name, x, y, width, height);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        text.color = color;
        text.text = content;
        text.alignment = TextAnchor.MiddleLeft;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 15;
        text.resizeTextMaxSize = fontSize;
        text.raycastTarget = false;
        return text;
    }

    private static RectTransform Rect(RectTransform parent, string name, float x, float y, float width, float height)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }
}
