using UnityEngine;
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

  private void Update()
  {
    Mouse mouse = Mouse.current;
    Keyboard kb = Keyboard.current;
    if (mouse == null || kb == null || targetCamera == null) return;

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

    float scrollY = mouse.scroll.ReadValue().y;
    if (Mathf.Abs(scrollY) > 0.01f)
    {
      builder.RotatePreview(scrollY > 0 ? 1f : -1f);
    }

    Vector2 mousePos = mouse.position.ReadValue();
    Ray ray = targetCamera.ScreenPointToRay(mousePos);

    bool hasHit = Physics.Raycast(ray, out RaycastHit hit, 100f, builder.surfaceLayerMask);
    builder.UpdatePreviewPose(ray, hit.point, hasHit ? hit.normal : Vector3.up, hasHit);

    if (mouse.leftButton.wasPressedThisFrame)
    {
      builder.ConfirmPlacement();
    }

    if (mouse.rightButton.wasPressedThisFrame || kb.deleteKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)
    {
      TrackPiece hovered = FindClosestPlacedPiece(ray, 0.35f);
      if (hovered != null)
      {
        builder.DeletePiece(hovered);
      }
    }

    if (mouse.middleButton.wasPressedThisFrame || kb.mKey.wasPressedThisFrame)
    {
      TrackPiece hovered = FindClosestPlacedPiece(ray, 0.35f);
      if (hovered != null)
      {
        builder.PickUpPiece(hovered);
      }
    }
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