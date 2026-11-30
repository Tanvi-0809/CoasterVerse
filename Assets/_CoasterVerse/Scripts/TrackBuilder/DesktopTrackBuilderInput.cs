using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(TrackBuilderManager))]
public class DesktopTrackBuilderInput : MonoBehaviour
{
  [Header("References")]
  public Camera targetCamera;

  private TrackBuilderManager builder;
  private TrackSplineGenerator splineGenerator;

  private void Awake()
  {
    builder = GetComponent<TrackBuilderManager>();
    splineGenerator = GetComponent<TrackSplineGenerator>();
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

    // 1. Switch selected track piece using number keys 1-9 and 0 (for index 9)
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

    // 2. Rotate preview using Q / E or mouse scroll wheel
    if (kb.qKey.wasPressedThisFrame) builder.RotatePreview(-1f);
    if (kb.eKey.wasPressedThisFrame) builder.RotatePreview(1f);

    float scrollY = mouse.scroll.ReadValue().y;
    if (Mathf.Abs(scrollY) > 0.01f)
    {
      builder.RotatePreview(scrollY > 0 ? 1f : -1f);
    }

    // 3. Raycast from mouse cursor onto build surface + pass ray for elevated endpoint snapping
    Vector2 mousePos = mouse.position.ReadValue();
    Ray ray = targetCamera.ScreenPointToRay(mousePos);

    bool hasHit = Physics.Raycast(ray, out RaycastHit hit, 100f, builder.surfaceLayerMask);
    builder.UpdatePreviewPose(ray, hit.point, hasHit ? hit.normal : Vector3.up, hasHit);

    if (mouse.leftButton.wasPressedThisFrame)
    {
      builder.ConfirmPlacement();
    }

    // 4. Right-click or Delete/Backspace on an existing piece to delete it
    if (mouse.rightButton.wasPressedThisFrame || kb.deleteKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)
    {
      TrackPiece hovered = FindClosestPlacedPiece(ray, 0.35f);
      if (hovered != null)
      {
        builder.DeletePiece(hovered);
      }
    }

    // 5. Middle-click or M key to pick up and move an existing piece
    if (mouse.middleButton.wasPressedThisFrame || kb.mKey.wasPressedThisFrame)
    {
      TrackPiece hovered = FindClosestPlacedPiece(ray, 0.35f);
      if (hovered != null)
      {
        builder.PickUpPiece(hovered);
      }
    }

    // 6. Press G to generate the Unity Spline & compute gap distances
    if (kb.gKey.wasPressedThisFrame && splineGenerator != null)
    {
      splineGenerator.GenerateTrackSpline();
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