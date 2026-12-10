using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;

[RequireComponent(typeof(TrackBuilderManager))]
public class DesktopTrackBuilderInput : MonoBehaviour
{
  [Header("References")]
  public Camera targetCamera;

  private TrackBuilderManager builder;
  private TrackSplineGenerator splineGenerator;
  private TrackAppearanceCustomizer customizer;
  private CoasterTrackBridge bridge;
  private DesktopCameraController cameraController;

  public bool BlocksCameraNavigation { get; private set; }
  private WorkshopMenu workshopMenu;
  private WorkshopMenuTitleDrag titleDrag;
  private int suppressedFrame = -1;
  private InputAction leftMouse;
  private Vector2? leftPressPosition;
  private Vector2? leftReleasePosition;
  private Vector2 previousMousePosition;
  private WorkshopMenuTitleDrag previousTitle;
  private bool previouslyOverUI;
  private PointerEventData mousePointer;
  private EventSystem pointerEventSystem;
  private readonly List<RaycastResult> uiHits = new List<RaycastResult>();

  private void Awake()
  {
    builder = GetComponent<TrackBuilderManager>();
    splineGenerator = GetComponent<TrackSplineGenerator>();
    customizer = GetComponent<TrackAppearanceCustomizer>();
    bridge = GetComponent<CoasterTrackBridge>();

    if (targetCamera == null)
    {
      targetCamera = Camera.main;
    }
  }

  private void OnEnable()
  {
    if (!DesktopCameraController.SupportsDesktopNavigation)
    {
      enabled = false;
      return;
    }

    leftMouse = new InputAction("Workshop mouse press", InputActionType.Button, "<Mouse>/leftButton");
    leftMouse.performed += CaptureLeftPress;
    leftMouse.canceled += CaptureLeftRelease;
    leftMouse.Enable();
  }

  private void OnDisable()
  {
    leftMouse?.Dispose();
    leftMouse = null;
    leftPressPosition = null;
    leftReleasePosition = null;
    if (titleDrag != null)
      titleDrag.EndDrag();
    titleDrag = null;
  }

  private void CaptureLeftPress(InputAction.CallbackContext context)
  {
    if (context.control.device is Mouse mouse)
      leftPressPosition = mouse.position.ReadValue();
  }

  private void CaptureLeftRelease(InputAction.CallbackContext context)
  {
    if (context.control.device is Mouse mouse)
      leftReleasePosition = mouse.position.ReadValue();
  }

  private void Start()
  {
    if (targetCamera != null)
      cameraController = targetCamera.GetComponent<DesktopCameraController>();

    foreach (WorkshopMenu menu in FindObjectsByType<WorkshopMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None))
    {
      if (menu.Builder == builder)
      {
        workshopMenu = menu;
        break;
      }
    }
  }

  internal void SuppressInteractionThisFrame()
  {
    suppressedFrame = Time.frameCount;
    leftPressPosition = leftReleasePosition = null;
  }

  private void Update()
  {
    if (suppressedFrame == Time.frameCount || (bridge != null && bridge.IsImmersiveRide))
    {
      leftPressPosition = leftReleasePosition = null;
      if (titleDrag != null)
        titleDrag.EndDrag();
      titleDrag = null;
      previouslyOverUI = false;
      BlocksCameraNavigation = true;
      return;
    }

    Mouse mouse = Mouse.current;
    Keyboard kb = Keyboard.current;
    Vector2 mousePos = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
    WorkshopMenuTitleDrag hoveredTitle = null;
    bool overUI = mouse != null && RaycastUI(mousePos, out hoveredTitle);
    Vector2? press = leftPressPosition;
    Vector2? release = leftReleasePosition;
    leftPressPosition = leftReleasePosition = null;

    // The cursor can leave a button or title bar before Update sees the mouse-down.
    WorkshopMenuTitleDrag pressedTitle = null;
    bool pressedUI = press.HasValue && RaycastUI(press.Value, out pressedTitle);
    // A fast down/up can be delivered with only the final cursor position by the platform.
    if (press.HasValue && release.HasValue && !pressedUI && previouslyOverUI && EventSystem.current != null &&
        (press.Value - previousMousePosition).sqrMagnitude > EventSystem.current.pixelDragThreshold *
        EventSystem.current.pixelDragThreshold)
    {
      press = previousMousePosition;
      pressedTitle = previousTitle;
      pressedUI = true;
    }

    previousMousePosition = mousePos;
    previousTitle = hoveredTitle;
    previouslyOverUI = overUI;
    if (pressedTitle != null && pressedTitle.BeginDrag(targetCamera, press.Value))
      titleDrag = pressedTitle;

    bool draggingMenu = titleDrag != null || (workshopMenu != null && workshopMenu.IsRepositioning);
    if (titleDrag != null)
    {
      titleDrag.Drag(targetCamera, release ?? mousePos);
      if (release.HasValue || mouse == null || !mouse.leftButton.isPressed)
      {
        titleDrag.EndDrag();
        titleDrag = null;
      }
    }

    BlocksCameraNavigation = overUI || pressedUI || draggingMenu ||
      (mouse != null && (mouse.leftButton.isPressed || press.HasValue));

    if (kb == null) return;
    if (workshopMenu != null)
    {
      if (kb.endKey.wasPressedThisFrame && DesktopCameraController.IsStandaloneMainCamera(targetCamera))
        workshopMenu.RecoverInView(targetCamera);
      else if (kb.hKey.wasPressedThisFrame)
        workshopMenu.ToggleVisibility();
    }

    // --- RIDE & THEME SHORTCUTS ---

    // Space or Enter: Build spline & start the coaster ride
    if ((kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame) && bridge != null)
    {
      if (!bridge.IsRideMode)
      {
        bridge.BuildAndStartRide();
      }
      else
      {
        bridge.RestartRide();
      }
    }

    // P: Pause / Resume ride
    if (kb.pKey.wasPressedThisFrame && bridge != null && bridge.IsRideMode)
    {
      bridge.TogglePauseRide();
    }

    // R: Return from Ride Mode back to Build Mode
    if (kb.rKey.wasPressedThisFrame && bridge != null && bridge.IsRideMode)
    {
      bridge.ReturnToBuildMode();
    }

    // C: Cycle track color theme
    if (kb.cKey.wasPressedThisFrame && customizer != null)
    {
      customizer.CycleNextTheme();
    }

    // G: Generate spline only (for Scene view inspection)
    if (kb.gKey.wasPressedThisFrame && splineGenerator != null)
    {
      splineGenerator.GenerateTrackSpline();
    }

    if (bridge != null && bridge.IsRideMode) return;

    // --- BUILD MODE CONTROLS ---

    if (kb.escapeKey.wasPressedThisFrame) builder.CancelMove();

    if (kb.digit1Key.wasPressedThisFrame) builder.SelectPrefab(0);
    if (kb.digit2Key.wasPressedThisFrame) builder.SelectPrefab(1);
    if (kb.digit3Key.wasPressedThisFrame) builder.SelectPrefab(2);
    if (kb.digit4Key.wasPressedThisFrame) builder.SelectPrefab(3);
    if (kb.digit5Key.wasPressedThisFrame) builder.SelectPrefab(4);
    if (kb.digit6Key.wasPressedThisFrame) builder.SelectPrefab(5);
    if (kb.digit7Key.wasPressedThisFrame) builder.SelectPrefab(6);
    if (kb.digit8Key.wasPressedThisFrame) builder.SelectPrefab(7);
    if (kb.digit9Key.wasPressedThisFrame) builder.SelectPrefab(8);
    if (kb.digit0Key.wasPressedThisFrame) builder.SelectPrefab(9);

    if (kb.qKey.wasPressedThisFrame) builder.RotatePreview(-1f);
    if (kb.eKey.wasPressedThisFrame) builder.RotatePreview(1f);

    if (mouse == null || targetCamera == null || draggingMenu) return;

    bool cameraOwnsMouse = cameraController != null && cameraController.IsNavigating;
    if (!cameraOwnsMouse && !overUI)
    {
      float scrollY = mouse.scroll.ReadValue().y;
      if (Mathf.Abs(scrollY) > 0.01f)
        builder.RotatePreview(scrollY > 0 ? 1f : -1f);
    }

    Ray ray = targetCamera.ScreenPointToRay(mousePos);
    if (overUI)
      builder.InvalidatePlacementPreview();
    else if (!press.HasValue)
      UpdateDesktopPreview(ray);

    if (press.HasValue && !pressedUI && !overUI)
    {
      Ray pressRay = targetCamera.ScreenPointToRay(press.Value);
      if (workshopMenu != null && workshopMenu.ActiveTool != WorkshopMenu.EditingTool.Place)
      {
        if (Physics.Raycast(pressRay, out RaycastHit targetHit, 100f))
          workshopMenu.TryApplyEditingTool(targetHit.collider.GetComponentInParent<TrackPiece>());
      }
      else
      {
        UpdateDesktopPreview(pressRay);
        builder.ConfirmPlacement();
      }
    }

    if (!overUI && (kb.deleteKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame ||
        (!cameraOwnsMouse && mouse.rightButton.wasPressedThisFrame)))
    {
      TrackPiece hovered = FindClosestPlacedPiece(ray, 0.35f);
      if (hovered != null)
      {
        builder.DeletePiece(hovered);
      }
    }

    if (!overUI && (mouse.middleButton.wasPressedThisFrame || kb.mKey.wasPressedThisFrame))
    {
      TrackPiece hovered = FindClosestPlacedPiece(ray, 0.35f);
      if (hovered != null)
      {
        builder.PickUpPiece(hovered);
      }
    }
  }

  private void UpdateDesktopPreview(Ray ray)
  {
    bool hitSurface = Physics.Raycast(ray, out RaycastHit hit, 100f, builder.surfaceLayerMask,
        QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<TrackPiece>() == null;
    builder.UpdatePreviewPose(ray, hit.point, hitSurface ? hit.normal : Vector3.up, hitSurface);
  }

  private bool RaycastUI(Vector2 position, out WorkshopMenuTitleDrag dragHandle)
  {
    dragHandle = null;
    EventSystem current = EventSystem.current;
    if (current == null)
      return false;

    if (pointerEventSystem != current)
    {
      pointerEventSystem = current;
      mousePointer = new PointerEventData(current);
    }

    // Raycast this frame to avoid depending on when the EventSystem processed mouse input.
    mousePointer.position = position;
    current.RaycastAll(mousePointer, uiHits);
    bool hitUI = false;
    foreach (RaycastResult hit in uiHits)
    {
      if (hit.module is GraphicRaycaster)
      {
        hitUI = true;
        dragHandle = hit.gameObject.GetComponent<WorkshopMenuTitleDrag>();
        break;
      }
    }
    uiHits.Clear();
    return hitUI;
  }

  private TrackPiece FindClosestPlacedPiece(Ray ray, float maxRadius)
  {
    TrackPiece closest = null;
    float bestDist = maxRadius;

    foreach (TrackPiece piece in builder.placedPieces)
    {
      if (piece == null || !piece.gameObject.activeInHierarchy) continue;

      Vector3 center = piece.startPoint != null && piece.endPoint != null
          ? (piece.startPoint.position + piece.endPoint.position) * 0.5f
          : piece.transform.position;

      float distToRay = Vector3.Cross(ray.direction, center - ray.origin).magnitude;
      if (distToRay < bestDist)
      {
        bestDist = distToRay;
        closest = piece;
      }
    }

    return closest;
  }
}