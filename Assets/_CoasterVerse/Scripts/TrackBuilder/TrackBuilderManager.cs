using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

public class TrackBuilderManager : MonoBehaviour
{
  [Header("Track Piece Prefabs")]
  public List<TrackPiece> availablePrefabs = new List<TrackPiece>();

  [Header("Snapping & Placement Settings")]
  [Tooltip("Generous snap radius (meters) so aiming near any open start or end point locks reliably.")]
  public float snapDistance = 0.45f;

  [Tooltip("Height offset above a surface so the track bed rests cleanly on top without clipping.")]
  public float surfaceHeightOffset = 0.03f;

  [Tooltip("Degrees to rotate the preview piece when placing freely.")]
  public float rotationStep = 15f;

  [Tooltip("Layers treated as valid build surfaces (tables, floors, room mesh).")]
  public LayerMask surfaceLayerMask = ~0;

  [Header("Preview Visual Colors")]
  public Color freePlaceColor = new Color(0.2f, 0.85f, 1f, 0.55f);
  public Color snappedPlaceColor = new Color(0.2f, 1f, 0.35f, 0.65f);

  [Header("Runtime Track State (Read-Only)")]
  public List<TrackPiece> placedPieces = new List<TrackPiece>();

  private enum SnapAnchorType
  {
    None,
    TargetEndPoint,
    TargetStartPoint
  }

  private int selectedPrefabIndex = 0;
  private TrackPiece activePreview;
  private float manualYawOffset = 0f;
  private TrackPiece currentSnapTarget;
  private SnapAnchorType currentSnapAnchor = SnapAnchorType.None;
  private TrackPiece movingExistingPiece;
  private Material previewMaterial;
  private bool isBuildModeActive = true;

  private TrackSupportGenerator supportGenerator;
  private TrackSplineGenerator splineGenerator;
  private TrackAppearanceCustomizer appearanceCustomizer;

  public bool HasValidTrack => placedPieces.Count > 0;
  public int PieceCount => placedPieces.Count;
  public int SelectedPrefabIndex => selectedPrefabIndex;
  public bool IsBuildModeActive => isBuildModeActive;
  public bool IsMovingPiece => movingExistingPiece != null;

  private void Awake()
  {
    supportGenerator = GetComponent<TrackSupportGenerator>();
    splineGenerator = GetComponent<TrackSplineGenerator>();
    appearanceCustomizer = GetComponent<TrackAppearanceCustomizer>();
  }

  private void Start()
  {
    CreatePreviewMaterial();
    if (availablePrefabs.Count > 0)
    {
      SelectPrefab(0);
    }
  }

  private void CreatePreviewMaterial()
  {
    Shader shader = Shader.Find("Universal Render Pipeline/Lit");
    if (shader == null) shader = Shader.Find("Standard");
    previewMaterial = new Material(shader);
    previewMaterial.SetFloat("_Surface", 1f);
    previewMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
    previewMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
    previewMaterial.SetInt("_ZWrite", 0);
    previewMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
    previewMaterial.renderQueue = 3000;
    previewMaterial.color = freePlaceColor;
  }

  // --- PUBLIC API (Used by Desktop Tester & Member 3's Quest MR System) ---

  /// <summary>
  /// Anchors the entire track builder root onto a real-world Meta Quest table/plane pose.
  /// </summary>
  public void SetTrackWorldAnchor(Vector3 worldPosition, Quaternion worldRotation)
  {
    transform.SetPositionAndRotation(worldPosition, worldRotation);
    RefreshSupports();
  }

  /// <summary>
  /// Enables or disables build mode (hides the ghost preview while the coaster is riding).
  /// </summary>
  public void SetBuildModeActive(bool active)
  {
    isBuildModeActive = active;
    if (activePreview != null)
    {
      activePreview.gameObject.SetActive(active);
    }
    else if (active && availablePrefabs.Count > 0)
    {
      SpawnPreview(availablePrefabs[selectedPrefabIndex]);
    }
  }

  public void SelectPrefab(int index)
  {
    if (index < 0 || index >= availablePrefabs.Count || availablePrefabs[index] == null) return;

    if (movingExistingPiece != null)
    {
      movingExistingPiece.gameObject.SetActive(true);
      movingExistingPiece = null;
      RefreshSupports();
    }

    selectedPrefabIndex = index;
    if (isBuildModeActive)
    {
      SpawnPreview(availablePrefabs[selectedPrefabIndex]);
    }
  }

  public void RotatePreview(float direction = 1f)
  {
    manualYawOffset = Mathf.Repeat(manualYawOffset + rotationStep * direction, 360f);
  }

  public void UpdatePreviewPose(Ray aimRay, Vector3 surfaceHitPoint, Vector3 surfaceNormal, bool hasSurfaceHit)
  {
    if (!isBuildModeActive || activePreview == null) return;

    FindBestSnapTarget(aimRay, surfaceHitPoint, hasSurfaceHit, out currentSnapTarget, out currentSnapAnchor);

    if (currentSnapTarget != null && currentSnapAnchor != SnapAnchorType.None)
    {
      if (currentSnapAnchor == SnapAnchorType.TargetEndPoint)
      {
        AlignPiecePointToPose(activePreview, activePreview.startPoint, currentSnapTarget.endPoint.position, currentSnapTarget.endPoint.rotation);
      }
      else if (currentSnapAnchor == SnapAnchorType.TargetStartPoint)
      {
        Quaternion outwardRot = currentSnapTarget.startPoint.rotation * Quaternion.Euler(0f, 180f, 0f);
        AlignPiecePointToPose(activePreview, activePreview.startPoint, currentSnapTarget.startPoint.position, outwardRot);
      }
      SetPreviewColor(snappedPlaceColor);
    }
    else if (hasSurfaceHit)
    {
      Vector3 elevatedPos = surfaceHitPoint + surfaceNormal * surfaceHeightOffset;
      Quaternion flatRot = Quaternion.FromToRotation(Vector3.up, surfaceNormal) * Quaternion.Euler(0f, manualYawOffset, 0f);
      AlignPiecePointToPose(activePreview, activePreview.startPoint, elevatedPos, flatRot);
      SetPreviewColor(freePlaceColor);
    }
  }

  public void UpdatePreviewPose(Vector3 targetPoint, Vector3 surfaceNormal)
  {
    Ray dummyRay = new Ray(targetPoint + Vector3.up * 0.5f, Vector3.down);
    UpdatePreviewPose(dummyRay, targetPoint, surfaceNormal, true);
  }

  public TrackPiece ConfirmPlacement()
  {
    if (!isBuildModeActive || activePreview == null) return null;

    TrackPiece placed;
    if (movingExistingPiece != null)
    {
      placed = movingExistingPiece;
      placed.transform.SetPositionAndRotation(activePreview.transform.position, activePreview.transform.rotation);
      placed.gameObject.SetActive(true);
      movingExistingPiece = null;
    }
    else
    {
      placed = Instantiate(availablePrefabs[selectedPrefabIndex], activePreview.transform.position, activePreview.transform.rotation, transform);
      placed.name = $"{availablePrefabs[selectedPrefabIndex].name}_{placedPieces.Count + 1}";
      placedPieces.Add(placed);
    }

    placed.startOccupant = null;
    placed.endOccupant = null;
    placed.previousPiece = null;
    placed.nextPiece = null;
    placed.isReversedInChain = false;

    if (currentSnapTarget != null && currentSnapAnchor != SnapAnchorType.None)
    {
      placed.startOccupant = currentSnapTarget;

      if (currentSnapAnchor == SnapAnchorType.TargetEndPoint)
      {
        currentSnapTarget.endOccupant = placed;

        if (!currentSnapTarget.isReversedInChain)
        {
          currentSnapTarget.nextPiece = placed;
          placed.previousPiece = currentSnapTarget;
          placed.isReversedInChain = false;
        }
        else
        {
          placed.nextPiece = currentSnapTarget;
          currentSnapTarget.previousPiece = placed;
          placed.isReversedInChain = true;
        }
      }
      else if (currentSnapAnchor == SnapAnchorType.TargetStartPoint)
      {
        currentSnapTarget.startOccupant = placed;

        if (!currentSnapTarget.isReversedInChain)
        {
          placed.nextPiece = currentSnapTarget;
          currentSnapTarget.previousPiece = placed;
          placed.isReversedInChain = true;
        }
        else
        {
          currentSnapTarget.nextPiece = placed;
          placed.previousPiece = currentSnapTarget;
          placed.isReversedInChain = false;
        }
      }
    }

    if (appearanceCustomizer != null)
    {
      appearanceCustomizer.ApplyMaterialsToPiece(placed);
    }

    RefreshSupports();
    SpawnPreview(availablePrefabs[selectedPrefabIndex]);
    return placed;
  }

  public void PickUpPiece(TrackPiece piece)
  {
    if (!isBuildModeActive || piece == null) return;

    DisconnectPiece(piece);
    movingExistingPiece = piece;
    piece.gameObject.SetActive(false);
    RefreshSupports();
    SpawnPreview(piece);
  }

  public void DeletePiece(TrackPiece piece)
  {
    if (!isBuildModeActive || piece == null) return;

    DisconnectPiece(piece);
    placedPieces.Remove(piece);
    Destroy(piece.gameObject);
    RefreshSupports();
  }

  public void ClearAllPieces()
  {
    for (int i = placedPieces.Count - 1; i >= 0; i--)
    {
      if (placedPieces[i] != null) Destroy(placedPieces[i].gameObject);
    }
    placedPieces.Clear();
    if (movingExistingPiece != null)
    {
      movingExistingPiece = null;
      if (isBuildModeActive)
        SelectPrefab(selectedPrefabIndex);
    }
    RefreshSupports();
  }

  public SplineContainer FinalizeTrackForRide(out List<float> gapDistances)
  {
    RefreshSupports();

    if (splineGenerator == null) splineGenerator = GetComponent<TrackSplineGenerator>();
    if (splineGenerator != null)
    {
      SplineContainer container = splineGenerator.GenerateTrackSpline();
      gapDistances = new List<float>(splineGenerator.gapStartDistances);
      return container;
    }

    gapDistances = new List<float>();
    return null;
  }

  public void RefreshSupports()
  {
    if (supportGenerator == null) supportGenerator = GetComponent<TrackSupportGenerator>();
    if (supportGenerator != null)
    {
      supportGenerator.RebuildAllSupports();
    }
  }

  // --- INTERNAL HELPERS ---

  private void SpawnPreview(TrackPiece template)
  {
    if (activePreview != null)
    {
      Destroy(activePreview.gameObject);
    }

    activePreview = Instantiate(template, transform);
    activePreview.name = "TrackPreview_Ghost";
    activePreview.gameObject.SetActive(isBuildModeActive);

    foreach (Collider col in activePreview.GetComponentsInChildren<Collider>())
    {
      col.enabled = false;
    }

    foreach (Renderer rend in activePreview.GetComponentsInChildren<Renderer>())
    {
      rend.sharedMaterial = previewMaterial;
    }
  }

  private void SetPreviewColor(Color color)
  {
    if (previewMaterial != null && previewMaterial.color != color)
    {
      previewMaterial.color = color;
    }
  }

  private void FindBestSnapTarget(Ray aimRay, Vector3 surfaceHitPoint, bool hasSurfaceHit, out TrackPiece bestPiece, out SnapAnchorType bestAnchor)
  {
    bestPiece = null;
    bestAnchor = SnapAnchorType.None;
    float bestScore = snapDistance;

    foreach (TrackPiece candidate in placedPieces)
    {
      if (candidate == null || candidate == movingExistingPiece) continue;

      if (candidate.IsEndFree)
      {
        float score = EvaluateSnapDistance(aimRay, surfaceHitPoint, hasSurfaceHit, candidate.endPoint.position);
        if (score < bestScore)
        {
          bestScore = score;
          bestPiece = candidate;
          bestAnchor = SnapAnchorType.TargetEndPoint;
        }
      }

      if (candidate.IsStartFree)
      {
        float score = EvaluateSnapDistance(aimRay, surfaceHitPoint, hasSurfaceHit, candidate.startPoint.position);
        if (score < bestScore)
        {
          bestScore = score;
          bestPiece = candidate;
          bestAnchor = SnapAnchorType.TargetStartPoint;
        }
      }
    }
  }

  private float EvaluateSnapDistance(Ray aimRay, Vector3 surfaceHitPoint, bool hasSurfaceHit, Vector3 connectionPos)
  {
    Vector3 toPoint = connectionPos - aimRay.origin;
    float forwardDist = Vector3.Dot(toPoint, aimRay.direction.normalized);
    float rayDist = forwardDist > 0f
        ? Vector3.Cross(aimRay.direction.normalized, toPoint).magnitude
        : float.MaxValue;

    float surfaceDist3D = hasSurfaceHit ? Vector3.Distance(surfaceHitPoint, connectionPos) : float.MaxValue;
    float surfaceDistXZ = hasSurfaceHit
        ? Vector2.Distance(new Vector2(surfaceHitPoint.x, surfaceHitPoint.z), new Vector2(connectionPos.x, connectionPos.z))
        : float.MaxValue;

    return Mathf.Min(rayDist, Mathf.Min(surfaceDist3D, surfaceDistXZ));
  }

  private void AlignPiecePointToPose(TrackPiece piece, Transform pieceAnchor, Vector3 targetPos, Quaternion targetRot)
  {
    if (pieceAnchor == null)
    {
      piece.transform.SetPositionAndRotation(targetPos, targetRot);
      return;
    }

    Quaternion localAnchorRot = Quaternion.Inverse(piece.transform.rotation) * pieceAnchor.rotation;
    Quaternion newRootRot = targetRot * Quaternion.Inverse(localAnchorRot);
    piece.transform.rotation = newRootRot;

    Vector3 anchorOffset = pieceAnchor.position - piece.transform.position;
    piece.transform.position = targetPos - anchorOffset;
  }

  private void DisconnectPiece(TrackPiece piece)
  {
    if (piece.startOccupant != null)
    {
      if (piece.startOccupant.startOccupant == piece) piece.startOccupant.startOccupant = null;
      if (piece.startOccupant.endOccupant == piece) piece.startOccupant.endOccupant = null;
      piece.startOccupant = null;
    }

    if (piece.endOccupant != null)
    {
      if (piece.endOccupant.startOccupant == piece) piece.endOccupant.startOccupant = null;
      if (piece.endOccupant.endOccupant == piece) piece.endOccupant.endOccupant = null;
      piece.endOccupant = null;
    }

    if (piece.previousPiece != null)
    {
      piece.previousPiece.nextPiece = null;
      piece.previousPiece = null;
    }

    if (piece.nextPiece != null)
    {
      piece.nextPiece.previousPiece = null;
      piece.nextPiece = null;
    }

    piece.isReversedInChain = false;
  }
}