using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public class DesktopCameraController : MonoBehaviour
{
    [SerializeField] private DesktopTrackBuilderInput builderInput;
    [SerializeField, Min(0.1f)] private float moveSpeed = 3f;
    [SerializeField, Min(0.01f)] private float lookSensitivity = 0.18f;
    [SerializeField, Min(0.01f)] private float zoomStep = 0.55f;
    [SerializeField, Min(0.01f)] private float movementSmoothTime = 0.12f;
    [SerializeField, Min(0.01f)] private float rotationResponse = 16f;
    [SerializeField] private float desktopRenderPriority = 10f;

    private readonly List<Renderer> pieceRenderers = new List<Renderer>();
    private Camera controlledCamera;
    private TrackBuilderManager builder;
    private Pose originalPose;
    private Vector3 targetPosition;
    private Quaternion targetRotation;
    private Vector3 moveVelocity;
    private float originalPriority;
    private float originalOrthoSize;
    private float targetOrthoSize;
    private bool looking;
    private bool running;
    private bool started;
    private bool rideViewActive;
    private GameObject workshopRecovery;

    public static bool SupportsDesktopNavigation
    {
        get
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            return true;
#else
            return false;
#endif
        }
    }

    public bool IsNavigating => running;

    public static bool IsStandaloneMainCamera(Camera camera)
    {
        return camera != null && camera.transform.parent == null &&
            camera.CompareTag("MainCamera") && camera.gameObject.name == "Main Camera";
    }

    public void Configure(DesktopTrackBuilderInput input) => builderInput = input;

    private void OnEnable()
    {
        if (!SupportsDesktopNavigation)
        {
            enabled = false;
            return;
        }

        controlledCamera = GetComponent<Camera>();
        if (!IsStandaloneMainCamera(controlledCamera) || builderInput == null ||
            builderInput.targetCamera != controlledCamera)
        {
            Debug.LogWarning("Desktop camera controls require the standalone Main Camera assigned to DesktopTrackBuilderInput.", this);
            enabled = false;
            return;
        }

        builder = builderInput.GetComponent<TrackBuilderManager>();
        originalPose = new Pose(transform.position, transform.rotation);
        originalPriority = controlledCamera.depth;
        originalOrthoSize = controlledCamera.orthographicSize;
        controlledCamera.depth = Mathf.Max(originalPriority, desktopRenderPriority);
        StopMotion();
        running = true;
        if (workshopRecovery != null)
            workshopRecovery.SetActive(true);
        else if (started)
            SetUpWorkshopRecovery();
    }

    private void Start()
    {
        started = true;
        SetUpWorkshopRecovery();
    }

    private void SetUpWorkshopRecovery()
    {
        if (!running)
            return;

        foreach (WorkshopMenu workshop in FindObjectsByType<WorkshopMenu>(
                     FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (workshop.Builder != builder || workshop.gameObject.scene != gameObject.scene)
                continue;

            workshop.RecoverInView(controlledCamera);
            workshopRecovery = DesktopWorkshopRecovery.Create(controlledCamera, workshop);
            return;
        }
    }

    private void OnDisable()
    {
        if (!running)
            return;

        if (workshopRecovery != null)
            workshopRecovery.SetActive(false);

        controlledCamera.depth = originalPriority;
        running = false;
        looking = false;
    }

    private void OnDestroy()
    {
        if (workshopRecovery != null)
            Destroy(workshopRecovery);
    }

    internal void SetRideViewActive(bool active)
    {
        rideViewActive = active;
        looking = false;
        if (workshopRecovery != null)
        {
            workshopRecovery.GetComponent<Canvas>().enabled = !active;
            workshopRecovery.GetComponent<UnityEngine.UI.GraphicRaycaster>().enabled = !active;
        }

        if (running)
            StopMotion();
    }

    // The builder resolves the current frame's menu interaction before the camera moves.
    private void LateUpdate()
    {
        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;
        if (!running || rideViewActive || keyboard == null || mouse == null ||
            builderInput == null || !builderInput.isActiveAndEnabled)
            return;

        bool blocked = builderInput.BlocksCameraNavigation;
        if (!mouse.rightButton.isPressed || blocked)
            looking = false;
        else if (mouse.rightButton.wasPressedThisFrame)
            looking = true;

        if (blocked)
        {
            StopMotion();
            return;
        }

        float dt = Time.unscaledDeltaTime;
        if (keyboard.homeKey.wasPressedThisFrame)
        {
            targetPosition = originalPose.position;
            targetRotation = originalPose.rotation;
            targetOrthoSize = originalOrthoSize;
            moveVelocity = Vector3.zero;
        }
        else if (keyboard.fKey.wasPressedThisFrame)
        {
            FocusTrack();
        }
        else
        {
            if (looking)
                Look(mouse.delta.ReadValue());

            Quaternion heading = Quaternion.Euler(0f, targetRotation.eulerAngles.y, 0f);
            var movement = new Vector3(
                Axis(keyboard.aKey.isPressed, keyboard.dKey.isPressed),
                Axis(keyboard.downArrowKey.isPressed, keyboard.upArrowKey.isPressed),
                Axis(keyboard.sKey.isPressed, keyboard.wKey.isPressed));
            targetPosition += heading * Vector3.ClampMagnitude(movement, 1f) * (moveSpeed * dt);

            Zoom(mouse.scroll.ReadValue().y);
        }

        transform.position = Vector3.SmoothDamp(transform.position, targetPosition, ref moveVelocity,
            movementSmoothTime, Mathf.Infinity, dt);
        float blend = 1f - Mathf.Exp(-rotationResponse * dt);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, blend);
        if (controlledCamera.orthographic)
            controlledCamera.orthographicSize = Mathf.Lerp(controlledCamera.orthographicSize, targetOrthoSize, blend);
    }

    private static float Axis(bool negative, bool positive) => (positive ? 1f : 0f) - (negative ? 1f : 0f);

    private void StopMotion()
    {
        targetPosition = transform.position;
        targetRotation = transform.rotation;
        targetOrthoSize = controlledCamera.orthographicSize;
        moveVelocity = Vector3.zero;
    }

    private void Look(Vector2 delta)
    {
        if (delta == Vector2.zero)
            return;

        Vector3 euler = targetRotation.eulerAngles;
        float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, euler.x) - delta.y * lookSensitivity, -85f, 85f);
        targetRotation = Quaternion.Euler(pitch, euler.y + delta.x * lookSensitivity, 0f);
    }

    private void Zoom(float scroll)
    {
        if (Mathf.Approximately(scroll, 0f))
            return;

        // Older or platform-specific input settings can report 120 units per wheel notch.
        float steps = Mathf.Abs(scroll) >= 120f ? scroll / 120f : scroll;
        steps = Mathf.Clamp(steps, -4f, 4f);
        if (controlledCamera.orthographic)
            targetOrthoSize = Mathf.Max(0.1f, targetOrthoSize - steps * zoomStep);
        else
            targetPosition += (targetRotation * Vector3.forward) * (steps * zoomStep);
    }

    private void FocusTrack()
    {
        if (builder == null)
            return;

        Bounds bounds = default;
        bool hasBounds = false;
        foreach (TrackPiece piece in builder.placedPieces)
        {
            if (piece == null || !piece.gameObject.activeInHierarchy)
                continue;

            piece.GetComponentsInChildren(false, pieceRenderers);
            Bounds pieceBounds = new Bounds(piece.transform.position, Vector3.zero);
            foreach (Renderer pieceRenderer in pieceRenderers)
            {
                if (pieceRenderer.enabled)
                    pieceBounds.Encapsulate(pieceRenderer.bounds);
            }

            if (hasBounds)
                bounds.Encapsulate(pieceBounds);
            else
                bounds = pieceBounds;
            hasBounds = true;
        }
        pieceRenderers.Clear();
        if (!hasBounds)
            return;

        float yaw = transform.eulerAngles.y;
        float pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, transform.eulerAngles.x), 25f, 75f);
        targetRotation = Quaternion.Euler(pitch, yaw, 0f);

        float radius = Mathf.Max(bounds.extents.magnitude * 1.15f, 0.25f);
        float aspect = Mathf.Max(controlledCamera.aspect, 0.01f);
        float halfVerticalFov = controlledCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float halfHorizontalFov = Mathf.Atan(Mathf.Tan(halfVerticalFov) * aspect);
        float distance = radius / Mathf.Sin(Mathf.Min(halfVerticalFov, halfHorizontalFov));
        distance = Mathf.Max(distance, radius + controlledCamera.nearClipPlane + 0.1f);

        targetOrthoSize = radius / Mathf.Min(1f, aspect);
        targetPosition = bounds.center - (targetRotation * Vector3.forward) * distance;
        moveVelocity = Vector3.zero;
    }
}
