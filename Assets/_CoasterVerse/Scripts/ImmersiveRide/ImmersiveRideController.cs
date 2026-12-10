using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
[RequireComponent(typeof(CoasterTrackBridge), typeof(TrackScaleManager))]
public class ImmersiveRideController : MonoBehaviour
{
    public enum Mode { MRBuild, MRSimulation, ImmersiveRide }

    [SerializeField] private Camera desktopCamera;
    [SerializeField, Min(1f)] private float lifeSizeScale = 4f;
    [Tooltip("Seat position in world metres relative to the scaled cart pivot.")]
    [SerializeField] private Vector3 seatedEyeOffset = new Vector3(0f, 0.85f, 0.04f);
    [SerializeField, Range(0.05f, 1f)] private float launchSpeedMultiplier = 0.6f;
    [SerializeField, Min(1f)] private float maximumSpeedMetresPerSecond = 16f;
    [SerializeField] private bool reduceBanking = true;
    [SerializeField, Range(0f, 1f)] private float reducedBanking = 0.2f;
    [SerializeField, Min(0.1f)] private float rotationResponse = 12f;

    private CoasterTrackBridge bridge;
    private TrackScaleManager scales;
    private TrackBuilderManager builder;
    private WorkshopMenu workshop;
    private CoasterMovement cart;
    private Rigidbody cartBody;
    private DesktopCameraController desktopNavigation;
    private Transform xrRideSpace;
    private Transform xrTrackingSpace;
    private Camera xrEye;
    private Camera[] xrCompetingCameras;
    private Func<bool> readPassthrough;
    private Action<bool> setPassthrough;
    private bool restorePassthrough;
    private bool passthroughChanged;
    private bool isXR;
    private bool active;
    private float originalScale;
    private Pose originalAnchor;
    private bool workshopWasActive;
    private Transform viewerRoot;
    private Camera viewerCamera;
    private Pose viewerOriginalPose;
    private CameraClearFlags originalClearFlags;
    private Color originalBackground;
    private float originalNearClip;
    private float originalFarClip;
    private Vector3 calibratedEyePosition;
    private Quaternion calibratedHeading;
    private Quaternion seatRotation;
    private GameObject environment;
    private ImmersiveRideHUD hud;
    private readonly List<Camera> suspendedCameras = new List<Camera>();

    public Mode CurrentMode => active ? Mode.ImmersiveRide :
        bridge != null && bridge.IsRideMode ? Mode.MRSimulation : Mode.MRBuild;
    public bool IsImmersiveActive => active;
    public bool IsPaused => cart != null && cart.IsPaused();
    public bool CanPause => active && cart != null && !cart.HasCrashed() && (cart.IsRiding() || cart.HasFallen());
    public float SpeedMetresPerSecond => !CanPause || IsPaused ? 0f :
        cart.HasFallen() && cartBody != null ? cartBody.linearVelocity.magnitude : cart.GetCurrentSpeed();

    public bool CanEnter => isActiveAndEnabled && !active && bridge != null && scales != null && builder != null &&
        builder.StartingPiece != null && scales.CanChangeScale && bridge.coasterCartObject != null &&
        bridge.coasterCartObject.scene.isLoaded && (HasUsableXRView() || CanUseDesktopView);

    public event Action<bool> ImmersiveModeChanged;

    private bool CanUseDesktopView => DesktopCameraController.SupportsDesktopNavigation &&
        DesktopCameraController.IsStandaloneMainCamera(desktopCamera) && desktopCamera.isActiveAndEnabled;

    private void Awake()
    {
        bridge = GetComponent<CoasterTrackBridge>();
        scales = GetComponent<TrackScaleManager>();
        builder = GetComponent<TrackBuilderManager>();
    }

    internal void AttachWorkshop(WorkshopMenu menu) => workshop = menu;

    /// <summary>
    /// Supply a movable, unit-scale parent of the tracking space and the camera already driven
    /// by the headset. Additional cameras are suspended for the ride and restored on exit.
    /// </summary>
    public bool ConfigureXRView(Transform rideSpace, Transform trackingSpace, Camera trackedEye,
        Camera[] competingCameras = null)
    {
        if (active || !IsValidXRView(rideSpace, trackingSpace, trackedEye) ||
            (builder != null && builder.transform.IsChildOf(rideSpace)))
            return false;

        xrRideSpace = rideSpace;
        xrTrackingSpace = trackingSpace;
        xrEye = trackedEye;
        xrCompetingCameras = competingCameras == null ? null : (Camera[])competingCameras.Clone();
        return true;
    }

    /// <summary>Bridge the rig's existing passthrough implementation without a package dependency.</summary>
    public void ConfigurePassthrough(Func<bool> getEnabled, Action<bool> setEnabled)
    {
        if (active)
            return;

        readPassthrough = getEnabled;
        setPassthrough = setEnabled;
    }

    public bool TryEnterImmersiveRide()
    {
        if (!CanEnter || !bridge.coasterCartObject.TryGetComponent(out cart) ||
            cart == null || cart.IsRiding() && cart.isActiveAndEnabled)
            return false;

        cartBody = cart.GetComponent<Rigidbody>();
        isXR = HasUsableXRView();
        viewerCamera = isXR ? xrEye : desktopCamera;
        viewerRoot = isXR ? xrRideSpace : desktopCamera.transform;

        originalScale = scales.CurrentScale;
        originalAnchor = new Pose(builder.transform.position, builder.transform.rotation);
        viewerOriginalPose = new Pose(viewerRoot.position, viewerRoot.rotation);
        originalClearFlags = viewerCamera.clearFlags;
        originalBackground = viewerCamera.backgroundColor;
        originalNearClip = viewerCamera.nearClipPlane;
        originalFarClip = viewerCamera.farClipPlane;
        workshopWasActive = workshop != null && workshop.gameObject.activeSelf;

        if (!bridge.ClaimImmersiveRide(this))
            return false;

        active = true;
        SuppressBuildPointer();
        try
        {
            // Keep the live layout and its joints. Separate ride colliders from the room spatially.
            builder.SetRideWorldAnchor(originalAnchor.position + Vector3.up * 1000f, originalAnchor.rotation);
            if (!scales.ApplyImmersiveScale(lifeSizeScale))
                return FailEntry("Unable to apply the immersive scale.");

            environment = CreateEnvironment(out float viewRange);
            cart.ConfigureRideSpeed(launchSpeedMultiplier, maximumSpeedMetresPerSecond);
            if (!bridge.StartImmersiveRide(this))
                return FailEntry("No rideable route could be prepared.");

            if (workshop != null)
                workshop.gameObject.SetActive(false);

            if (desktopCamera != null && desktopCamera.TryGetComponent(out desktopNavigation))
                desktopNavigation.SetRideViewActive(true);

            if (isXR)
            {
                SuspendCamera(desktopCamera);
                if (xrCompetingCameras != null)
                {
                    foreach (Camera camera in xrCompetingCameras)
                        SuspendCamera(camera);
                }

                CalibrateHeadset();
                if (setPassthrough != null)
                {
                    restorePassthrough = readPassthrough?.Invoke() ?? true;
                    passthroughChanged = true;
                    setPassthrough(false);
                }
            }
            else
            {
                calibratedEyePosition = Vector3.zero;
                calibratedHeading = Quaternion.identity;
            }

            viewerCamera.clearFlags = CameraClearFlags.SolidColor;
            viewerCamera.backgroundColor = new Color32(113, 169, 218, 255);
            viewerCamera.nearClipPlane = 0.04f;
            viewerCamera.farClipPlane = viewRange;
            FollowCart(true);
            hud = ImmersiveRideHUD.Create(this, viewerCamera, isXR);
            ImmersiveModeChanged?.Invoke(true);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogException(e, this);
            return FailEntry("Immersive initialization failed.");
        }
    }

    public void PauseRide()
    {
        if (CanPause)
            cart.PauseRide();
    }

    public void ResumeRide()
    {
        if (CanPause)
            cart.ResumeRide();
    }

    public void RestartRide()
    {
        if (!active || bridge == null)
            return;

        if (bridge.RestartImmersiveRide(this) && cart != null && viewerRoot != null)
            FollowCart(true);
        else
            ExitImmersiveRide();
    }

    public void ExitImmersiveRide()
    {
        if (!active)
            return;

        active = false;
        SuppressBuildPointer();
        if (hud != null)
        {
            hud.gameObject.SetActive(false);
            Destroy(hud.gameObject);
            hud = null;
        }

        if (environment != null)
        {
            environment.SetActive(false);
            Destroy(environment);
            environment = null;
        }

        if (viewerRoot != null)
            viewerRoot.SetPositionAndRotation(viewerOriginalPose.position, viewerOriginalPose.rotation);
        if (viewerCamera != null)
        {
            viewerCamera.clearFlags = originalClearFlags;
            viewerCamera.backgroundColor = originalBackground;
            viewerCamera.nearClipPlane = originalNearClip;
            viewerCamera.farClipPlane = originalFarClip;
        }

        foreach (Camera camera in suspendedCameras)
        {
            if (camera != null)
                camera.enabled = true;
        }
        suspendedCameras.Clear();

        if (desktopNavigation != null)
            desktopNavigation.SetRideViewActive(false);
        desktopNavigation = null;

        if (cart != null)
        {
            cart.ConfigureRideSpeed(1f, float.PositiveInfinity);
            cart.ClearCrashEffect();
        }

        if (bridge != null)
        {
            bridge.EndImmersiveRide(this);
        }
        else
        {
            if (cart != null)
            {
                cart.PauseRide();
                cart.gameObject.SetActive(false);
            }
            if (builder != null)
                builder.SetBuildModeActive(true);
        }

        if (builder != null)
        {
            builder.SetRideWorldAnchor(originalAnchor.position, originalAnchor.rotation);
            if (scales == null || !scales.TrySetScale(originalScale))
            {
                builder.ApplyGeometryScale(originalScale);
                if (cart != null)
                    cart.SetRideScale(originalScale);
            }
        }

        if (workshop != null)
            workshop.gameObject.SetActive(workshopWasActive);
        if (passthroughChanged)
        {
            passthroughChanged = false;
            try
            {
                setPassthrough?.Invoke(restorePassthrough);
            }
            catch (Exception e)
            {
                Debug.LogException(e, this);
            }
        }
        try
        {
            ImmersiveModeChanged?.Invoke(false);
        }
        catch (Exception e)
        {
            Debug.LogException(e, this);
        }
    }

    private void SuppressBuildPointer()
    {
        if (builder != null && builder.TryGetComponent(out DesktopTrackBuilderInput desktopInput))
            desktopInput.SuppressInteractionThisFrame();
    }

    private void Update()
    {
        if (active && DesktopCameraController.SupportsDesktopNavigation &&
            Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            ExitImmersiveRide();
    }

    private void LateUpdate()
    {
        if (!active)
            return;

        if (cart == null || !cart.isActiveAndEnabled || viewerRoot == null ||
            viewerCamera == null || !viewerCamera.isActiveAndEnabled || builder == null ||
            bridge == null || scales == null || !bridge.IsRideMode || environment == null || hud == null)
        {
            ExitImmersiveRide();
            return;
        }

        FollowCart(false);
    }

    private void OnDisable() => ExitImmersiveRide();

    private bool FailEntry(string message)
    {
        Debug.LogWarning(message, this);
        ExitImmersiveRide();
        return false;
    }

    private bool HasUsableXRView() => IsValidXRView(xrRideSpace, xrTrackingSpace, xrEye) && xrEye.isActiveAndEnabled;

    private static bool IsValidXRView(Transform rideSpace, Transform trackingSpace, Camera eye)
    {
        return rideSpace != null && trackingSpace != null && eye != null &&
            rideSpace != trackingSpace && trackingSpace.IsChildOf(rideSpace) &&
            eye.transform.IsChildOf(trackingSpace) && eye.transform != trackingSpace &&
            (rideSpace.lossyScale - Vector3.one).sqrMagnitude < 0.0001f &&
            (trackingSpace.lossyScale - Vector3.one).sqrMagnitude < 0.0001f &&
            (eye.transform.lossyScale - Vector3.one).sqrMagnitude < 0.0001f;
    }

    private void SuspendCamera(Camera camera)
    {
        if (camera == null || camera == viewerCamera || !camera.enabled)
            return;

        camera.enabled = false;
        suspendedCameras.Add(camera);
    }

    private void CalibrateHeadset()
    {
        calibratedEyePosition = viewerRoot.InverseTransformPoint(viewerCamera.transform.position);
        Vector3 direction = viewerRoot.InverseTransformDirection(viewerCamera.transform.forward);
        direction.y = 0f;
        calibratedHeading = direction.sqrMagnitude > 0.0001f
            ? Quaternion.Inverse(Quaternion.LookRotation(direction, Vector3.up))
            : Quaternion.identity;
    }

    private void FollowCart(bool instant)
    {
        Transform cartPose = cart.transform;
        Quaternion orientation = cartPose.rotation;
        if (reduceBanking)
        {
            Vector3 forward = cartPose.forward;
            Vector3 upright = Vector3.ProjectOnPlane(Vector3.up, forward);
            if (upright.sqrMagnitude < 0.0025f)
                upright = Vector3.ProjectOnPlane(seatRotation * Vector3.up, forward);
            if (upright.sqrMagnitude > 0.0001f)
                orientation = Quaternion.Slerp(Quaternion.LookRotation(forward, upright), orientation, reducedBanking);
        }

        seatRotation = instant ? orientation :
            Quaternion.Slerp(seatRotation, orientation, 1f - Mathf.Exp(-rotationResponse * Time.unscaledDeltaTime));
        Quaternion rootRotation = seatRotation * calibratedHeading;
        Vector3 seat = cartPose.position + seatRotation * seatedEyeOffset;
        viewerRoot.SetPositionAndRotation(seat - rootRotation * calibratedEyePosition, rootRotation);
    }

    private GameObject CreateEnvironment(out float viewRange)
    {
        Bounds bounds = new Bounds(builder.StartingPiece.transform.position, Vector3.zero);
        var points = new List<Vector3>();
        foreach (TrackPiece piece in builder.placedPieces)
        {
            if (piece == null)
                continue;

            piece.GetCenterline(points);
            foreach (Vector3 point in points)
                bounds.Encapsulate(point);
        }

        float diameter = Mathf.Max(180f, Mathf.Max(bounds.size.x, bounds.size.z) + 160f);
        viewRange = Mathf.Min(750f, diameter * 2f + bounds.size.y);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "Immersive Ride Ground";
        floor.transform.position = new Vector3(bounds.center.x, bounds.min.y - Mathf.Max(3f, lifeSizeScale), bounds.center.z);
        floor.transform.localScale = new Vector3(diameter, 0.5f, diameter);
        Renderer renderer = floor.GetComponent<Renderer>();
        var properties = new MaterialPropertyBlock();
        properties.SetColor("_BaseColor", new Color32(82, 121, 98, 255));
        properties.SetColor("_Color", new Color32(82, 121, 98, 255));
        renderer.SetPropertyBlock(properties);
        return floor;
    }
}
