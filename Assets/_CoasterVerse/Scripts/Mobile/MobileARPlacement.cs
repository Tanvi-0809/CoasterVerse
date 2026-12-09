
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

public class MobileARPlacement : MonoBehaviour
{
    [Header("AR References")]
    public ARRaycastManager raycastManager;
    public ARPlaneManager planeManager;
    public ARAnchorManager anchorManager;

    [Header("Coaster References")]
    public GameObject buildRoot;

    private bool isPlaced;
    private bool isPlacing;

    private ARAnchor buildAnchor;

    private Text instructionText;
    private GameObject instructionCanvas;

    private Vector2 touchStart;
    private bool tapPending;

    private readonly List<ARRaycastHit> hits =
        new List<ARRaycastHit>();

    void Start()
    {
        if (raycastManager == null)
            raycastManager = GetComponent<ARRaycastManager>();

        if (planeManager == null)
            planeManager = GetComponent<ARPlaneManager>();

        if (anchorManager == null)
            anchorManager = GetComponent<ARAnchorManager>();

        if (buildRoot == null ||
            raycastManager == null ||
            anchorManager == null)
        {
            Debug.LogError(
                "MobileARPlacement: Missing references!"
            );

            enabled = false;
            return;
        }

        buildRoot.SetActive(false);

        CreateInstructions();
    }

    void Update()
    {
        if (isPlaced || isPlacing)
            return;

        if (ARSession.state !=
            ARSessionState.SessionTracking)
        {
            instructionText.text =
                "Starting AR camera...";

            return;
        }

        bool surfaceDetected = false;

        if (planeManager != null)
        {
            foreach (ARPlane plane in planeManager.trackables)
            {
                if (plane.alignment ==
                    PlaneAlignment.HorizontalUp)
                {
                    surfaceDetected = true;
                    break;
                }
            }
        }

        instructionText.text = surfaceDetected
            ? "Surface detected! Tap to place CoasterVerse."
            : "Slowly move your phone to scan a table or floor.";

        Touchscreen screen = Touchscreen.current;

        if (screen != null)
        {
            int activeTouches = 0;

            foreach (var finger in screen.touches)
            {
                if (finger.press.isPressed)
                    activeTouches++;
            }

            if (activeTouches > 1)
            {
                tapPending = false;
                return;
            }

            var touch = screen.primaryTouch;

            Vector2 position =
                touch.position.ReadValue();

            if (touch.press.wasPressedThisFrame)
            {
                touchStart = position;
                tapPending = true;
            }

            if (touch.press.isPressed &&
                Vector2.Distance(touchStart, position) > 20f)
            {
                tapPending = false;
            }

            if (touch.press.wasReleasedThisFrame)
            {
                if (tapPending)
                    TryPlace(position);

                tapPending = false;
            }
        }

#if UNITY_EDITOR
        Mouse mouse = Mouse.current;

        if (mouse != null &&
            mouse.leftButton.wasPressedThisFrame)
        {
            TryPlace(mouse.position.ReadValue());
        }
#endif
    }

    async void TryPlace(Vector2 screenPosition)
    {
        if (isPlaced || isPlacing)
            return;

        if (!raycastManager.Raycast(
            screenPosition,
            hits,
            TrackableType.PlaneWithinPolygon))
        {
            return;
        }

        Pose hitPose = hits[0].pose;

        if (planeManager != null)
        {
            ARPlane plane =
                planeManager.GetPlane(hits[0].trackableId);

            if (plane == null ||
                plane.alignment != PlaneAlignment.HorizontalUp)
            {
                return;
            }
        }

        isPlacing = true;

        instructionText.text =
            "Anchoring CoasterVerse...";

        // Keep the building area horizontal.
        Pose anchorPose = new Pose(
            hitPose.position,
            Quaternion.identity
        );

        try
        {
            var result =
                await anchorManager.TryAddAnchorAsync(
                    anchorPose
                );

            if (!result.status.IsSuccess())
            {
                instructionText.text =
                    "Placement failed. Try another surface.";

                return;
            }

            buildAnchor = result.value;

            if (buildAnchor == null)
                return;

            buildRoot.transform.SetParent(
                buildAnchor.transform,
                false
            );

            buildRoot.transform.localPosition =
                Vector3.zero;

            buildRoot.transform.localRotation =
                Quaternion.identity;

            buildRoot.transform.localScale =
                Vector3.one;

            isPlaced = true;

            if (planeManager != null)
                planeManager.enabled = false;

            buildRoot.SetActive(true);

            instructionCanvas.SetActive(false);

            Debug.Log(
                "CoasterVerse AR placement successful!"
            );
        }
        catch (System.Exception error)
        {
            Debug.LogError(error.Message);

            instructionText.text =
                "Unable to create AR anchor. Try again.";
        }
        finally
        {
            isPlacing = false;
        }
    }

    void CreateInstructions()
    {
        instructionCanvas =
            new GameObject("ARInstructions");

        Canvas canvas =
            instructionCanvas.AddComponent<Canvas>();

        canvas.renderMode =
            RenderMode.ScreenSpaceOverlay;

        canvas.sortingOrder = 200;

        CanvasScaler scaler =
            instructionCanvas.AddComponent<CanvasScaler>();

        scaler.uiScaleMode =
            CanvasScaler.ScaleMode.ScaleWithScreenSize;

        scaler.referenceResolution =
            new Vector2(1920, 1080);

        GameObject panel = new GameObject(
            "InstructionPanel",
            typeof(RectTransform)
        );

        panel.transform.SetParent(
            instructionCanvas.transform,
            false
        );

        RectTransform panelRect =
            panel.GetComponent<RectTransform>();

        panelRect.anchorMin =
            new Vector2(0.05f, 0.77f);

        panelRect.anchorMax =
            new Vector2(0.95f, 0.95f);

        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;

        Image background = panel.AddComponent<Image>();

        background.color =
            new Color32(20, 26, 36, 235);

        GameObject textObject = new GameObject(
            "Instructions",
            typeof(RectTransform)
        );

        textObject.transform.SetParent(
            panel.transform,
            false
        );

        RectTransform textRect =
            textObject.GetComponent<RectTransform>();

        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;

        textRect.offsetMin = new Vector2(15, 10);
        textRect.offsetMax = new Vector2(-15, -10);

        instructionText =
            textObject.AddComponent<Text>();

        instructionText.font =
            Resources.GetBuiltinResource<Font>(
                "LegacyRuntime.ttf"
            );

        instructionText.fontSize = 38;

        instructionText.resizeTextForBestFit = true;
        instructionText.resizeTextMinSize = 16;
        instructionText.resizeTextMaxSize = 38;

        instructionText.color = Color.white;

        instructionText.alignment =
            TextAnchor.MiddleCenter;

        instructionText.raycastTarget = false;

        instructionText.text =
            "Move your phone slowly to detect a surface.";
    }
}
