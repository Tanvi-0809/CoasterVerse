
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using System.Collections.Generic;

public class MobileTrackInput : MonoBehaviour
{
    [Header("References")]
    public Camera targetCamera;
    public TrackBuilderManager builder;
    public CoasterTrackBridge bridge;
    public TrackAppearanceCustomizer customizer;

    public enum EditMode
    {
        Place,
        Move,
        Delete
    }

    public EditMode currentMode = EditMode.Place;

    private bool movingPiece = false;

    // Touch and camera gesture protection
    private bool tapPending;
    private bool gestureBlocked;
    private Vector2 touchStart;

    void Awake()
    {
        if (targetCamera == null)
            targetCamera = Camera.main;

        if (builder == null)
            builder = GetComponent<TrackBuilderManager>();

        if (bridge == null)
            bridge = GetComponent<CoasterTrackBridge>();

        if (customizer == null)
            customizer = GetComponent<TrackAppearanceCustomizer>();
    }

    void Update()
    {
        if (builder == null || targetCamera == null)
            return;

        if (bridge != null && bridge.IsRideMode)
        {
            tapPending = false;
            return;
        }

        // MOBILE TOUCH INPUT

        Touchscreen touch = Touchscreen.current;

        if (touch != null)
        {
            int activeTouches = 0;

            foreach (var finger in touch.touches)
            {
                if (finger.press.isPressed)
                    activeTouches++;
            }

            // Prevent placement during camera gestures.

            if (activeTouches >= 2)
            {
                gestureBlocked = true;
                tapPending = false;
                return;
            }

            if (gestureBlocked)
            {
                if (activeTouches == 0)
                    gestureBlocked = false;

                return;
            }

            var primary = touch.primaryTouch;

            Vector2 position =
                primary.position.ReadValue();

            if (primary.press.wasPressedThisFrame)
            {
                touchStart = position;
                tapPending = !IsOverUI(position);
            }

            if (primary.press.isPressed)
            {
                if (Vector2.Distance(
                    touchStart, position) > 20f)
                {
                    tapPending = false;
                }

                if (tapPending)
                    ProcessPointer(position, false);

                return;
            }

            // Place only when a single tap is released.

            if (primary.press.wasReleasedThisFrame)
            {
                if (tapPending &&
                    !IsOverUI(position) &&
                    Vector2.Distance(
                        touchStart, position) <= 20f)
                {
                    ProcessPointer(position, true);
                }

                tapPending = false;
                return;
            }
        }

        // MOUSE INPUT FOR UNITY EDITOR

        Mouse mouse = Mouse.current;

        if (mouse == null)
            return;

        // Ignore camera navigation gestures.

        if (mouse.middleButton.isPressed ||
            mouse.rightButton.isPressed ||
            Mathf.Abs(mouse.scroll.ReadValue().y) > 0.01f)
        {
            return;
        }

        ProcessPointer(
            mouse.position.ReadValue(),
            mouse.leftButton.wasPressedThisFrame
        );
    }

    void ProcessPointer(Vector2 position, bool pressed)
    {
        if (IsOverUI(position))
            return;

        Ray ray =
            targetCamera.ScreenPointToRay(position);

        bool hasHit = Physics.Raycast(
            ray,
            out RaycastHit hit,
            100f,
            builder.surfaceLayerMask
        );

        // PLACE MODE

        if (currentMode == EditMode.Place)
        {
            builder.UpdatePreviewPose(
                ray,
                hit.point,
                hasHit ? hit.normal : Vector3.up,
                hasHit
            );

            if (pressed && hasHit)
            {
                builder.ConfirmPlacement();
                movingPiece = false;
            }
        }

        if (!pressed)
            return;

        // MOVE MODE

        if (currentMode == EditMode.Move)
        {
            TrackPiece piece =
                FindClosestPiece(ray);

            if (piece != null)
            {
                builder.PickUpPiece(piece);

                movingPiece = true;
                currentMode = EditMode.Place;
            }
        }

        // DELETE MODE

        else if (currentMode == EditMode.Delete)
        {
            TrackPiece piece =
                FindClosestPiece(ray);

            if (piece != null)
                builder.DeletePiece(piece);
        }
    }

    // PREVENT INPUT THROUGH UI

    bool IsOverUI(Vector2 position)
    {
        if (EventSystem.current == null)
            return false;

        PointerEventData data =
            new PointerEventData(EventSystem.current);

        data.position = position;

        List<RaycastResult> results =
            new List<RaycastResult>();

        EventSystem.current.RaycastAll(data, results);

        foreach (RaycastResult result in results)
        {
            if (result.module is
                UnityEngine.UI.GraphicRaycaster)
            {
                return true;
            }
        }

        return false;
    }

    // FIND TRACK PIECE FOR MOVE OR DELETE

    TrackPiece FindClosestPiece(Ray ray)
    {
        TrackPiece closest = null;
        float bestDistance = 0.35f;

        foreach (TrackPiece piece in builder.placedPieces)
        {
            if (piece == null ||
                !piece.gameObject.activeInHierarchy)
            {
                continue;
            }

            Vector3 center =
                piece.startPoint != null &&
                piece.endPoint != null
                ? (piece.startPoint.position +
                   piece.endPoint.position) * 0.5f
                : piece.transform.position;

            Vector3 offset =
                center - ray.origin;

            if (Vector3.Dot(ray.direction, offset) <= 0f)
                continue;

            float distance =
                Vector3.Cross(
                    ray.direction,
                    offset
                ).magnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                closest = piece;
            }
        }

        return closest;
    }

    bool CanBuild()
    {
        return builder != null &&
               (bridge == null || !bridge.IsRideMode);
    }

    // TRACK SELECTION

    public void SelectTrack(int index)
    {
        if (!CanBuild() || movingPiece)
            return;

        currentMode = EditMode.Place;

        builder.SelectPrefab(index);
    }

    // ROTATION BUTTONS

    public void RotateLeft()
    {
        if (CanBuild())
            builder.RotatePreview(-1f);
    }

    public void RotateRight()
    {
        if (CanBuild())
            builder.RotatePreview(1f);
    }

    // EDIT MODE BUTTONS

    public void SetPlaceMode()
    {
        if (CanBuild())
            currentMode = EditMode.Place;
    }

    public void SetMoveMode()
    {
        if (CanBuild() && !movingPiece)
            currentMode = EditMode.Move;
    }

    public void SetDeleteMode()
    {
        if (CanBuild() && !movingPiece)
            currentMode = EditMode.Delete;
    }

    // CLEAR TRACK

    public void ClearTrack()
    {
        if (!CanBuild() || movingPiece)
            return;

        builder.ClearAllPieces();

        currentMode = EditMode.Place;
    }

    // TRACK CUSTOMIZATION

    public void ChangeTheme()
    {
        if (CanBuild() && customizer != null)
            customizer.CycleNextTheme();
    }

    public void ApplyTheme(int index)
    {
        if (CanBuild() && customizer != null)
            customizer.ApplyTheme(index);
    }

    // START SIMULATION

    public void StartSimulation()
    {
        if (bridge != null &&
            !bridge.IsRideMode &&
            !movingPiece)
        {
            bridge.BuildAndStartRide();
        }
    }

    // PAUSE AND RESUME

    public void PauseResume()
    {
        if (bridge != null && bridge.IsRideMode)
            bridge.TogglePauseRide();
    }

    // RESTART SIMULATION

    public void RestartSimulation()
    {
        if (bridge != null && bridge.IsRideMode)
            bridge.RestartRide();
    }

    // RETURN TO BUILD MODE

    public void ReturnToBuild()
    {
        if (bridge != null && bridge.IsRideMode)
        {
            bridge.ReturnToBuildMode();

            currentMode = EditMode.Place;
        }
    }
}
