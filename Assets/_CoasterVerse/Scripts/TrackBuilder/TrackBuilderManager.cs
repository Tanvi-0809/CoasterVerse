using System.Collections.Generic;
using Unity.Mathematics;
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
  private TrackPiece startingPiece;
  private Transform trackGeometry;
  private int previewPoseFrame = -1;
  private readonly Dictionary<TrackPiece, TrackPiece> removedTrackLinks = new Dictionary<TrackPiece, TrackPiece>();
  private readonly List<Vector3> previewSamples = new List<Vector3>();
  private readonly List<Vector3> existingSamples = new List<Vector3>();
  private Material previewMaterial;
  private bool isBuildModeActive = true;

  private TrackSupportGenerator supportGenerator;
  private TrackSplineGenerator splineGenerator;
  private TrackAppearanceCustomizer appearanceCustomizer;
  private CoasterTrackBridge rideBridge;

  public bool HasValidTrack => placedPieces.Count > 0;
  public int PieceCount => placedPieces.Count;
  public int SelectedPrefabIndex => selectedPrefabIndex;
  public bool IsBuildModeActive => isBuildModeActive;
  public bool IsMovingPiece => movingExistingPiece != null;
  public float WorldScale => trackGeometry != null ? trackGeometry.localScale.x : 1f;

  public TrackPiece StartingPiece
  {
    get
    {
      if (IsPlaced(startingPiece))
        return startingPiece;

      foreach (TrackPiece piece in placedPieces)
      {
        if (IsPlaced(piece))
          return piece;
      }

      return null;
    }
  }

  public bool TrySetStartingPiece(TrackPiece piece)
  {
    if (!isBuildModeActive || IsMovingPiece || !IsPlaced(piece))
      return false;

    startingPiece = piece;
    return true;
  }

  internal TrackPiece GetRoutePrevious(TrackPiece piece)
  {
    if (IsPlaced(piece.previousPiece))
      return piece.previousPiece;

    foreach (var link in removedTrackLinks)
    {
      if (link.Value == piece && IsPlaced(link.Key))
        return link.Key;
    }
    return null;
  }

  internal TrackPiece GetRouteNext(TrackPiece piece, out bool crossesGap)
  {
    crossesGap = false;
    if (IsPlaced(piece.nextPiece))
      return piece.nextPiece;

    if (removedTrackLinks.TryGetValue(piece, out TrackPiece next) && IsPlaced(next))
    {
      crossesGap = true;
      return next;
    }
    return null;
  }

  internal void ApplyGeometryScale(float scale)
  {
    if (trackGeometry == null)
    {
      trackGeometry = new GameObject("Track Geometry").transform;
      trackGeometry.SetParent(transform, false);
      foreach (TrackPiece piece in placedPieces)
      {
        if (piece != null)
          piece.transform.SetParent(trackGeometry, true);
      }
      if (activePreview != null)
        activePreview.transform.SetParent(trackGeometry, true);
    }

    trackGeometry.localScale = Vector3.one * scale;
    InvalidatePlacementPreview();
    RefreshSupports();
  }

  private void Awake()
  {
    supportGenerator = GetComponent<TrackSupportGenerator>();
    splineGenerator = GetComponent<TrackSplineGenerator>();
    appearanceCustomizer = GetComponent<TrackAppearanceCustomizer>();
    rideBridge = GetComponent<CoasterTrackBridge>();
  }

  private void Start()
  {
    CreatePreviewMaterial();
    for (int i = 0; i < availablePrefabs.Count; i++)
    {
      if (availablePrefabs[i] != null && availablePrefabs[i].HasConnectionPoints)
      {
        SelectPrefab(i);
        break;
      }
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
    if (rideBridge == null || !rideBridge.IsImmersiveRide)
      SetRideWorldAnchor(worldPosition, worldRotation);
  }

  internal void SetRideWorldAnchor(Vector3 worldPosition, Quaternion worldRotation)
  {
    transform.SetPositionAndRotation(worldPosition, worldRotation);
    InvalidatePlacementPreview();
    RefreshSupports();
  }

  /// <summary>
  /// Enables or disables build mode (hides the ghost preview while the coaster is riding).
  /// </summary>
  public void SetBuildModeActive(bool active)
  {
    isBuildModeActive = active;
    InvalidatePlacementPreview();
    if (!active)
      CancelMove();
    else if (activePreview == null)
      SpawnSelectedPreview();
  }

  public void SelectPrefab(int index)
  {
    if (!isBuildModeActive || index < 0 || index >= availablePrefabs.Count ||
        availablePrefabs[index] == null || !availablePrefabs[index].HasConnectionPoints)
      return;

    selectedPrefabIndex = index;
    if (!CancelMove() && isBuildModeActive)
      SpawnSelectedPreview();
  }

  public void RotatePreview(float direction = 1f)
  {
    if (!isBuildModeActive)
      return;

    manualYawOffset = Mathf.Repeat(manualYawOffset + rotationStep * direction, 360f);
    InvalidatePlacementPreview();
  }

  public void InvalidatePlacementPreview()
  {
    previewPoseFrame = -1;
    currentSnapTarget = null;
    currentSnapAnchor = SnapAnchorType.None;
    if (activePreview != null && activePreview.gameObject.activeSelf)
      activePreview.gameObject.SetActive(false);
  }

  public void UpdatePreviewPose(Ray aimRay, Vector3 surfaceHitPoint, Vector3 surfaceNormal, bool hasSurfaceHit)
  {
    if (!isBuildModeActive || activePreview == null)
      return;

    hasSurfaceHit = hasSurfaceHit && math.all(math.isfinite((float3)surfaceHitPoint)) &&
        math.all(math.isfinite((float3)surfaceNormal)) && surfaceNormal.sqrMagnitude > 0.0001f;
    FindBestSnapTarget(aimRay, surfaceHitPoint, hasSurfaceHit, out currentSnapTarget, out currentSnapAnchor);

    if (currentSnapTarget != null)
    {
      bool targetStart = currentSnapAnchor == SnapAnchorType.TargetStartPoint;
      Transform target = targetStart ? currentSnapTarget.startPoint : currentSnapTarget.endPoint;
      Quaternion rotation = targetStart ? target.rotation * Quaternion.Euler(0f, 180f, 0f) : target.rotation;
      AlignPiecePointToPose(activePreview, activePreview.startPoint, target.position, rotation);
    }
    else if (hasSurfaceHit)
    {
      Vector3 elevatedPos = surfaceHitPoint + surfaceNormal.normalized * (surfaceHeightOffset * WorldScale);
      Quaternion flatRot = Quaternion.FromToRotation(Vector3.up, surfaceNormal) * Quaternion.Euler(0f, manualYawOffset, 0f);
      AlignPiecePointToPose(activePreview, activePreview.startPoint, elevatedPos, flatRot);
    }

    if ((currentSnapTarget == null && !hasSurfaceHit) || OverlapsPlacedTrack())
    {
      InvalidatePlacementPreview();
      return;
    }

    previewPoseFrame = Time.frameCount;
    if (!activePreview.gameObject.activeSelf)
      activePreview.gameObject.SetActive(true);
    SetPreviewColor(currentSnapTarget != null ? snappedPlaceColor : freePlaceColor);
  }

  public void UpdatePreviewPose(Vector3 targetPoint, Vector3 surfaceNormal)
  {
    Ray dummyRay = new Ray(targetPoint + Vector3.up * 0.5f, Vector3.down);
    UpdatePreviewPose(dummyRay, targetPoint, surfaceNormal, true);
  }

  public TrackPiece ConfirmPlacement()
  {
    bool targetStart = currentSnapAnchor == SnapAnchorType.TargetStartPoint;
    if (!isBuildModeActive || activePreview == null || previewPoseFrame != Time.frameCount ||
        (currentSnapAnchor != SnapAnchorType.None &&
         (!IsPlaced(currentSnapTarget) || !IsEndpointAvailable(currentSnapTarget, targetStart) ||
          Vector3.Distance(activePreview.startPoint.position,
            (targetStart ? currentSnapTarget.startPoint : currentSnapTarget.endPoint).position) > 0.005f * WorldScale)))
    {
      CancelMove();
      InvalidatePlacementPreview();
      return null;
    }

    TrackPiece placed = movingExistingPiece;
    if (placed != null)
    {
      DetachWithGap(placed);
      movingExistingPiece = null;
      placed.transform.SetPositionAndRotation(activePreview.transform.position, activePreview.transform.rotation);
      placed.gameObject.SetActive(true);
    }
    else
    {
      TrackPiece template = availablePrefabs[selectedPrefabIndex];
      if (template == null || !template.HasConnectionPoints)
      {
        InvalidatePlacementPreview();
        return null;
      }

      if (trackGeometry != null && placedPieces.Count == 0)
      {
        // Keep the first build surface fixed when swapping scales.
        Vector3 previewPosition = activePreview.transform.position;
        trackGeometry.position = activePreview.startPoint.position - activePreview.startPoint.up * (surfaceHeightOffset * WorldScale);
        activePreview.transform.position = previewPosition;
      }

      placed = Instantiate(template, activePreview.transform.position, activePreview.transform.rotation, GeometryParent);
      placed.name = $"{template.name}_{placedPieces.Count + 1}";
      placedPieces.Add(placed);
    }

    placed.startOccupant = placed.endOccupant = null;
    placed.previousPiece = placed.nextPiece = null;
    placed.isReversedInChain = false;

    if (currentSnapTarget != null)
    {
      placed.isReversedInChain = targetStart != currentSnapTarget.isReversedInChain;
      ConnectEndpoints(placed, true, currentSnapTarget, targetStart);
    }
    ConnectMatchingEnd(placed);

    if (appearanceCustomizer != null)
      appearanceCustomizer.ApplyMaterialsToPiece(placed);

    RefreshSupports();
    SpawnSelectedPreview();
    return placed;
  }

  public void PickUpPiece(TrackPiece piece)
  {
    if (!isBuildModeActive || IsMovingPiece || !IsPlaced(piece))
      return;

    // Leave the graph intact until the move commits so cancelling restores every connection.
    movingExistingPiece = piece;
    piece.gameObject.SetActive(false);
    RefreshSupports();
    SpawnPreview(piece);
  }

  public bool CancelMove()
  {
    if (movingExistingPiece == null)
      return false;

    movingExistingPiece.gameObject.SetActive(true);
    movingExistingPiece = null;
    SpawnSelectedPreview();
    RefreshSupports();
    return true;
  }

  public void DeletePiece(TrackPiece piece)
  {
    if (!isBuildModeActive || !IsPlaced(piece))
      return;

    TrackPiece originalStart = StartingPiece;
    TrackPiece successor = GetRouteNext(piece, out _);
    TrackPiece predecessor = GetRoutePrevious(piece);
    DetachWithGap(piece);
    placedPieces.Remove(piece);
    if (originalStart == piece)
      startingPiece = successor != piece && successor != null ? successor : predecessor;
    piece.gameObject.SetActive(false);
    Destroy(piece.gameObject);
    InvalidatePlacementPreview();
    RefreshSupports();
  }

  public void ClearAllPieces()
  {
    if (!isBuildModeActive)
      return;

    foreach (TrackPiece piece in placedPieces)
    {
      if (piece == null) continue;
      piece.gameObject.SetActive(false);
      Destroy(piece.gameObject);
    }

    placedPieces.Clear();
    removedTrackLinks.Clear();
    startingPiece = null;
    movingExistingPiece = null;
    SpawnSelectedPreview();
    RefreshSupports();
  }

  public SplineContainer FinalizeTrackForRide(out List<float> gapDistances)
  {
    CancelMove();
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

  private Transform GeometryParent => trackGeometry != null ? trackGeometry : transform;

  private void SpawnSelectedPreview()
  {
    TrackPiece template = selectedPrefabIndex < availablePrefabs.Count ? availablePrefabs[selectedPrefabIndex] : null;
    SpawnPreview(template);
  }

  private void SpawnPreview(TrackPiece template)
  {
    InvalidatePlacementPreview();
    if (activePreview != null)
      Destroy(activePreview.gameObject);

    activePreview = null;
    if (!isBuildModeActive || template == null || !template.HasConnectionPoints)
      return;

    activePreview = Instantiate(template, GeometryParent);
    activePreview.name = "TrackPreview_Ghost";
    activePreview.gameObject.SetActive(false);
    activePreview.transform.localScale = template.transform.localScale;

    foreach (Collider col in activePreview.GetComponentsInChildren<Collider>(true))
      col.enabled = false;

    foreach (Renderer rend in activePreview.GetComponentsInChildren<Renderer>(true))
      rend.sharedMaterial = previewMaterial;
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
    float bestScore = snapDistance * WorldScale;

    foreach (TrackPiece candidate in placedPieces)
    {
      if (IsEndpointAvailable(candidate, false))
      {
        float score = EvaluateSnapDistance(aimRay, surfaceHitPoint, hasSurfaceHit, candidate.endPoint.position);
        if (score < bestScore)
        {
          bestScore = score;
          bestPiece = candidate;
          bestAnchor = SnapAnchorType.TargetEndPoint;
        }
      }

      if (IsEndpointAvailable(candidate, true))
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
    Vector3 direction = aimRay.direction.normalized;
    Vector3 toPoint = connectionPos - aimRay.origin;
    float forward = Vector3.Dot(toPoint, direction);
    float reach = hasSurfaceHit ? Vector3.Dot(surfaceHitPoint - aimRay.origin, direction) + snapDistance * WorldScale : 10f;
    float rayDistance = forward > 0f && forward <= reach
        ? Vector3.Cross(direction, toPoint).magnitude
        : float.MaxValue;
    float surfaceDistance = hasSurfaceHit ? Vector3.Distance(surfaceHitPoint, connectionPos) : float.MaxValue;
    return Mathf.Min(rayDistance, surfaceDistance);
  }

  private bool IsPlaced(TrackPiece piece)
  {
    return piece != null && piece.HasConnectionPoints && placedPieces.Contains(piece);
  }

  private bool IsEndpointAvailable(TrackPiece piece, bool start)
  {
    if (piece == null || piece == movingExistingPiece || !piece.HasConnectionPoints || !piece.gameObject.activeInHierarchy)
      return false;

    TrackPiece occupant = start ? piece.startOccupant : piece.endOccupant;
    return occupant == null || occupant == movingExistingPiece;
  }

  private bool OverlapsPlacedTrack()
  {
    activePreview.GetCenterline(previewSamples);
    if (previewSamples.Count < 2)
      return true;

    float clearance = 0.09f * WorldScale;
    Bounds previewBounds = GetSampleBounds(previewSamples);
    previewBounds.Expand(2f * clearance);
    float clearanceSquared = clearance * clearance;
    float jointAllowanceSquared = clearanceSquared * 1.25f * 1.25f;
    Vector3 previewStart = activePreview.startPoint.position;
    Vector3 previewEnd = activePreview.endPoint.position;
    foreach (TrackPiece piece in placedPieces)
    {
      if (piece == null || piece == movingExistingPiece || !piece.gameObject.activeInHierarchy)
        continue;

      piece.GetCenterline(existingSamples);
      if (existingSamples.Count == 0 || !previewBounds.Intersects(GetSampleBounds(existingSamples)))
        continue;

      for (int i = 1; i < previewSamples.Count; i++)
      {
        Vector3 start = previewSamples[i - 1];
        Vector3 end = previewSamples[i];
        int steps = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(start, end) / (clearance * 0.5f)));
        for (int step = 0; step <= steps; step++)
        {
          Vector3 sample = Vector3.Lerp(start, end, (float)step / steps);
          if ((sample - previewStart).sqrMagnitude < jointAllowanceSquared ||
              (sample - previewEnd).sqrMagnitude < jointAllowanceSquared)
            continue;

          for (int j = 1; j < existingSamples.Count; j++)
          {
            Vector3 origin = existingSamples[j - 1];
            Vector3 segment = existingSamples[j] - origin;
            float lengthSquared = segment.sqrMagnitude;
            if (lengthSquared < 0.00000001f)
              continue;
            float t = Mathf.Clamp01(Vector3.Dot(sample - origin, segment) / lengthSquared);
            if ((sample - origin - segment * t).sqrMagnitude < clearanceSquared)
              return true;
          }
        }
      }
    }
    return false;
  }

  private static Bounds GetSampleBounds(List<Vector3> samples)
  {
    var bounds = new Bounds(samples[0], Vector3.zero);
    for (int i = 1; i < samples.Count; i++)
      bounds.Encapsulate(samples[i]);
    return bounds;
  }

  private void ConnectMatchingEnd(TrackPiece placed)
  {
    float tolerance = 0.025f * WorldScale;
    TrackPiece best = null;
    bool bestStart = false;
    foreach (TrackPiece piece in placedPieces)
    {
      if (piece == placed || piece == null)
        continue;

      bool targetStart = placed.isReversedInChain == piece.isReversedInChain;
      if (!IsEndpointAvailable(piece, targetStart))
        continue;

      Transform anchor = targetStart ? piece.startPoint : piece.endPoint;
      Vector3 outward = targetStart ? -anchor.forward : anchor.forward;
      float distance = Vector3.Distance(placed.endPoint.position, anchor.position);
      if (distance < tolerance && Vector3.Dot(placed.endPoint.forward, outward) < -0.98f)
      {
        best = piece;
        bestStart = targetStart;
        tolerance = distance;
      }
    }

    if (best != null)
      ConnectEndpoints(placed, false, best, bestStart);
  }

  private void ConnectEndpoints(TrackPiece piece, bool pieceStart, TrackPiece other, bool otherStart)
  {
    if (pieceStart) piece.startOccupant = other;
    else piece.endOccupant = other;
    if (otherStart) other.startOccupant = piece;
    else other.endOccupant = piece;

    bool outgoing = pieceStart == piece.isReversedInChain;
    TrackPiece before = outgoing ? piece : other;
    TrackPiece after = outgoing ? other : piece;
    TrackPiece oldBefore = GetRoutePrevious(after);
    TrackPiece oldAfter = GetRouteNext(before, out bool hadForwardGap);
    if (oldBefore != null && removedTrackLinks.TryGetValue(oldBefore, out TrackPiece gapAfter) && gapAfter == after)
    {
      removedTrackLinks.Remove(oldBefore);
      if (oldBefore != before)
        removedTrackLinks[oldBefore] = before;
    }
    if (hadForwardGap)
    {
      removedTrackLinks.Remove(before);
      if (oldAfter != after)
        removedTrackLinks[after] = oldAfter;
    }

    before.nextPiece = after;
    after.previousPiece = before;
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

  private void DetachWithGap(TrackPiece piece)
  {
    TrackPiece before = GetRoutePrevious(piece);
    TrackPiece after = GetRouteNext(piece, out _);
    removedTrackLinks.Remove(piece);
    if (before != null && removedTrackLinks.TryGetValue(before, out TrackPiece gapAfter) && gapAfter == piece)
      removedTrackLinks.Remove(before);
    if (before != null && after != null && before != after)
      removedTrackLinks[before] = after;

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