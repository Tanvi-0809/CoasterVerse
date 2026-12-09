
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using System.Collections.Generic;

public class MobileTrackInput : MonoBehaviour
{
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
            return;

        Touchscreen touch = Touchscreen.current;

        if (touch != null &&
            touch.primaryTouch.press.isPressed)
        {
            Vector2 position =
                touch.primaryTouch.position.ReadValue();

            ProcessPointer(
                position,
                touch.primaryTouch.press.wasPressedThisFrame
            );

            return;
        }

        // Mouse support for Unity Editor testing.
        Mouse mouse = Mouse.current;

        if (mouse != null)
        {
            ProcessPointer(
                mouse.position.ReadValue(),
                mouse.leftButton.wasPressedThisFrame
            );
        }
    }

    void ProcessPointer(Vector2 position, bool pressed)
    {
        if (IsOverUI(position))
            return;

        Ray ray = targetCamera.ScreenPointToRay(position);

        bool hasHit = Physics.Raycast(
            ray,
            out RaycastHit hit,
            100f,
            builder.surfaceLayerMask
        );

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

        if (currentMode == EditMode.Move)
        {
            TrackPiece piece = FindClosestPiece(ray);

            if (piece != null)
            {
                builder.PickUpPiece(piece);
                movingPiece = true;
                currentMode = EditMode.Place;
            }
        }
        else if (currentMode == EditMode.Delete)
        {
            TrackPiece piece = FindClosestPiece(ray);

            if (piece != null)
                builder.DeletePiece(piece);
        }
    }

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
                return true;
        }

        return false;
    }

    TrackPiece FindClosestPiece(Ray ray)
    {
        TrackPiece closest = null;
        float bestDistance = 0.35f;

        foreach (TrackPiece piece in builder.placedPieces)
        {
            if (piece == null ||
                !piece.gameObject.activeInHierarchy)
                continue;

            Vector3 center =
                piece.startPoint != null &&
                piece.endPoint != null
                ? (piece.startPoint.position +
                   piece.endPoint.position) * 0.5f
                : piece.transform.position;

            Vector3 offset = center - ray.origin;

            if (Vector3.Dot(ray.direction, offset) <= 0f)
                continue;

            float distance =
                Vector3.Cross(ray.direction, offset).magnitude;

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
        return bridge == null || !bridge.IsRideMode;
    }

    // MOBILE BUILD BUTTONS

    public void SelectTrack(int index)
    {
        if (!CanBuild() || movingPiece)
            return;

        currentMode = EditMode.Place;
        builder.SelectPrefab(index);
    }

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

    public void ClearTrack()
    {
        if (!CanBuild() || movingPiece)
            return;

        builder.ClearAllPieces();
        currentMode = EditMode.Place;
    }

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

    // MOBILE RIDE BUTTONS

    public void StartSimulation()
    {
        if (bridge != null &&
            !bridge.IsRideMode &&
            !movingPiece)
        {
            bridge.BuildAndStartRide();
        }
    }

    public void PauseResume()
    {
        if (bridge != null && bridge.IsRideMode)
            bridge.TogglePauseRide();
    }

    public void RestartSimulation()
    {
        if (bridge != null && bridge.IsRideMode)
            bridge.RestartRide();
    }

    public void ReturnToBuild()
    {
        if (bridge != null && bridge.IsRideMode)
        {
            bridge.ReturnToBuildMode();
            currentMode = EditMode.Place;
        }
    }
}
