using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

[RequireComponent(typeof(TrackBuilderManager))]
[RequireComponent(typeof(SplineContainer))]
public class TrackSplineGenerator : MonoBehaviour
{
  [Header("Spline Settings")]
  [Tooltip("Tangent tension for smooth curves (0.25 - 0.35 works well for 1m pieces).")]
  [Range(0.1f, 0.5f)]
  public float tangentScale = 0.30f;

  [Tooltip("Height offset above track bed centerline so the cart wheels ride on top of the rails.")]
  public float cartRideHeightOffset = 0.03f;

  [Header("Generated Track Output (Read-Only)")]
  public bool isClosedLoop = false;
  public float totalTrackLength = 0f;

  [Tooltip("Distances (in meters along the spline) where genuine gaps/missing track pieces occur.")]
  public List<float> gapStartDistances = new List<float>();

  [Tooltip("Paired (startDistance, endDistance) ranges for each missing track gap.")]
  public List<Vector2> gapRanges = new List<Vector2>();

  private TrackBuilderManager builder;
  private SplineContainer splineContainer;

  public SplineContainer GeneratedSplineContainer => splineContainer;

  private void Awake()
  {
    builder = GetComponent<TrackBuilderManager>();
    splineContainer = GetComponent<SplineContainer>();
  }

  /// <summary>
  /// Builds a unified SplineContainer from all placed track pieces and computes real gap distances.
  /// Call this right before starting Member 2's cart simulation!
  /// </summary>
  public SplineContainer GenerateTrackSpline()
  {
    if (builder == null) builder = GetComponent<TrackBuilderManager>();
    if (splineContainer == null) splineContainer = GetComponent<SplineContainer>();

    gapStartDistances.Clear();
    gapRanges.Clear();
    isClosedLoop = false;
    totalTrackLength = 0f;

    // Clear existing splines
    while (splineContainer.Splines.Count > 0)
    {
      splineContainer.RemoveSplineAt(0);
    }

    List<List<TrackPiece>> chains = ExtractOrderedChains(builder.placedPieces);
    if (chains.Count == 0)
    {
      Debug.LogWarning("TrackSplineGenerator: No track pieces placed to generate a spline.");
      return splineContainer;
    }

    Spline mainSpline = new Spline();
    List<Vector3> worldPoints = new List<Vector3>();
    List<int> gapStartKnotIndices = new List<int>();

    for (int c = 0; c < chains.Count; c++)
    {
      List<TrackPiece> chain = chains[c];

      // If this is a subsequent disconnected chain, record a gap between the previous chain's end and this chain's start
      if (c > 0 && worldPoints.Count > 0)
      {
        gapStartKnotIndices.Add(worldPoints.Count - 1);
      }

      for (int p = 0; p < chain.Count; p++)
      {
        TrackPiece piece = chain[p];
        List<Vector3> piecePts = GetPieceWorldPoints(piece);

        for (int k = 0; k < piecePts.Count; k++)
        {
          // Avoid duplicating the exact shared joint point between two snapped pieces
          if (worldPoints.Count > 0 && Vector3.Distance(worldPoints[worldPoints.Count - 1], piecePts[k]) < 0.005f)
          {
            continue;
          }
          worldPoints.Add(piecePts[k]);
        }
      }
    }

    if (worldPoints.Count < 2)
    {
      Debug.LogWarning("TrackSplineGenerator: Not enough points to build a valid spline.");
      return splineContainer;
    }

    // Check if the final point loops back onto the very first point
    if (chains.Count == 1 && Vector3.Distance(worldPoints[0], worldPoints[worldPoints.Count - 1]) < 0.05f)
    {
      worldPoints.RemoveAt(worldPoints.Count - 1);
      isClosedLoop = true;
    }

    // Convert world-space points into SplineContainer local-space Bezier knots
    for (int i = 0; i < worldPoints.Count; i++)
    {
      Vector3 localPos = splineContainer.transform.InverseTransformPoint(worldPoints[i]);
      BezierKnot knot = new BezierKnot(new float3(localPos.x, localPos.y, localPos.z));
      mainSpline.Add(knot, TangentMode.AutoSmooth);
    }

    mainSpline.Closed = isClosedLoop;
    splineContainer.AddSpline(mainSpline);
    totalTrackLength = splineContainer.CalculateLength();

    // Compute exact spline distances (in meters) for each genuine gap between disconnected chains
    for (int g = 0; g < gapStartKnotIndices.Count; g++)
    {
      int startIdx = gapStartKnotIndices[g];
      int endIdx = startIdx + 1;
      if (endIdx < mainSpline.Count)
      {
        float distStart = GetDistanceAtKnot(mainSpline, startIdx, totalTrackLength);
        float distEnd = GetDistanceAtKnot(mainSpline, endIdx, totalTrackLength);
        gapStartDistances.Add(distStart);
        gapRanges.Add(new Vector2(distStart, distEnd));
      }
    }

    Debug.Log($"TrackSplineGenerator: Built spline ({worldPoints.Count} knots, {totalTrackLength:F2}m, Closed={isClosedLoop}, Gaps={gapStartDistances.Count}).");
    return splineContainer;
  }

  /// <summary>
  /// Groups placed pieces into connected sequences (chains) ordered from start to end.
  /// </summary>
  private List<List<TrackPiece>> ExtractOrderedChains(List<TrackPiece> allPieces)
  {
    List<List<TrackPiece>> chains = new List<List<TrackPiece>>();
    HashSet<TrackPiece> visited = new HashSet<TrackPiece>();

    // 1. Start from true chain heads (pieces with no previousPiece)
    foreach (TrackPiece piece in allPieces)
    {
      if (piece == null || visited.Contains(piece)) continue;
      if (piece.previousPiece == null)
      {
        chains.Add(TraverseChain(piece, visited));
      }
    }

    // 2. Catch any closed loops (where every piece has a previousPiece)
    foreach (TrackPiece piece in allPieces)
    {
      if (piece == null || visited.Contains(piece)) continue;
      chains.Add(TraverseChain(piece, visited));
    }

    return chains;
  }

  private List<TrackPiece> TraverseChain(TrackPiece head, HashSet<TrackPiece> visited)
  {
    List<TrackPiece> chain = new List<TrackPiece>();
    TrackPiece current = head;

    while (current != null && !visited.Contains(current))
    {
      visited.Add(current);
      chain.Add(current);
      current = current.nextPiece;
    }

    return chain;
  }

  private List<Vector3> GetPieceWorldPoints(TrackPiece piece)
  {
    List<Vector3> pts = new List<Vector3>();
    if (piece.startPoint == null || piece.endPoint == null) return pts;

    Vector3 offset = Vector3.up * cartRideHeightOffset;

    if (!piece.isReversedInChain)
    {
      pts.Add(piece.startPoint.position + offset);
      if (piece.internalWaypoints != null)
      {
        foreach (Transform wp in piece.internalWaypoints)
        {
          if (wp != null) pts.Add(wp.position + offset);
        }
      }
      pts.Add(piece.endPoint.position + offset);
    }
    else
    {
      pts.Add(piece.endPoint.position + offset);
      if (piece.internalWaypoints != null)
      {
        for (int i = piece.internalWaypoints.Length - 1; i >= 0; i--)
        {
          if (piece.internalWaypoints[i] != null)
          {
            pts.Add(piece.internalWaypoints[i].position + offset);
          }
        }
      }
      pts.Add(piece.startPoint.position + offset);
    }

    return pts;
  }

  private float GetDistanceAtKnot(Spline spline, int knotIndex, float totalLen)
  {
    if (spline.Count <= 1) return 0f;
    float normalizedT = SplineUtility.GetNormalizedInterpolation(spline, knotIndex, PathIndexUnit.Knot);
    return normalizedT * totalLen;
  }
}