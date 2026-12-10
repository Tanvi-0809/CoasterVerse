using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

[RequireComponent(typeof(TrackBuilderManager))]
[RequireComponent(typeof(SplineContainer))]
public class TrackSplineGenerator : MonoBehaviour
{
  [Header("Spline Settings")]
  [Tooltip("Unscaled cart pivot height above the authored centerline. Include wheel radius and rail height.")]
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

  public SplineContainer GenerateTrackSpline()
  {
    if (builder == null) builder = GetComponent<TrackBuilderManager>();
    if (splineContainer == null) splineContainer = GetComponent<SplineContainer>();

    if (builder == null || splineContainer == null)
    {
      Debug.LogError("TrackSplineGenerator: Track builder or spline container is missing.", this);
      return null;
    }

    gapStartDistances.Clear();
    gapRanges.Clear();
    isClosedLoop = false;
    totalTrackLength = 0f;

    while (splineContainer.Splines.Count > 0)
    {
      splineContainer.RemoveSplineAt(0);
    }

    TrackPiece station = builder.StartingPiece;
    if (station == null || builder.IsMovingPiece)
    {
      Debug.LogWarning("TrackSplineGenerator: Place a valid track and finish any move before generating a ride.", this);
      return null;
    }

    // Open routes start at the upstream end of the station's route. A cycle starts at the station.
    var visited = new HashSet<TrackPiece> { station };
    TrackPiece first = station;
    while (builder.GetRoutePrevious(first) is TrackPiece previous)
    {
      if (!visited.Add(previous))
      {
        first = station;
        break;
      }
      first = previous;
    }

    var mainSpline = new Spline();
    var worldPoints = new List<Vector3>();
    var piecePoints = new List<Vector3>();
    var gapStartKnotIndices = new List<int>();
    float scale = builder.WorldScale;
    float mergeTolerance = 0.005f * scale;
    float rideOffset = cartRideHeightOffset * scale;
    visited.Clear();
    TrackPiece current = first;
    bool enterAcrossGap = false;
    bool closeLoop = false;
    while (current != null && visited.Add(current))
    {
      current.GetCenterline(piecePoints, current.isReversedInChain, rideOffset);
      if (enterAcrossGap)
        gapStartKnotIndices.Add(worldPoints.Count - 1);

      for (int i = 0; i < piecePoints.Count; i++)
      {
        Vector3 point = piecePoints[i];
        if (worldPoints.Count == 0 || (enterAcrossGap && i == 0) ||
            Vector3.Distance(worldPoints[worldPoints.Count - 1], point) >= mergeTolerance)
          worldPoints.Add(point);
      }

      TrackPiece next = builder.GetRouteNext(current, out enterAcrossGap);
      if (next == first)
      {
        closeLoop = !enterAcrossGap && gapStartKnotIndices.Count == 0;
        if (enterAcrossGap)
        {
          gapStartKnotIndices.Add(worldPoints.Count - 1);
          worldPoints.Add(worldPoints[0]);
        }
        break;
      }
      current = next;
    }

    if (closeLoop && worldPoints.Count > 2 &&
        Vector3.Distance(worldPoints[0], worldPoints[worldPoints.Count - 1]) < 0.05f * scale)
      worldPoints.RemoveAt(worldPoints.Count - 1);

    if (worldPoints.Count < 2)
    {
      Debug.LogWarning("TrackSplineGenerator: Not enough points to build a valid spline.", this);
      return null;
    }

    foreach (Vector3 point in worldPoints)
    {
      Vector3 localPos = splineContainer.transform.InverseTransformPoint(point);
      if (!math.all(math.isfinite((float3)localPos)))
      {
        Debug.LogError($"TrackSplineGenerator: Invalid local knot position {localPos}.", this);
        return null;
      }
      mainSpline.Add(new BezierKnot((float3)localPos), TangentMode.AutoSmooth);
    }

    // A missing piece needs a distance span, but its chord must not shape the rails before the gap.
    foreach (int index in gapStartKnotIndices)
    {
      SetGapKnotTangents(mainSpline, index, true);
      SetGapKnotTangents(mainSpline, index + 1, false);
    }

    mainSpline.Closed = closeLoop;
    // Measure both the track and the gap boundaries on the world-space spline.
    using var worldSpline = new NativeSpline(mainSpline, splineContainer.transform.localToWorldMatrix);
    float length = worldSpline.GetLength();
    if (!math.isfinite(length) || length <= 0f)
    {
      Debug.LogError($"TrackSplineGenerator: Invalid world track length {length} ({mainSpline.Count} knots).", this);
      return null;
    }

    isClosedLoop = closeLoop;
    totalTrackLength = length;
    for (int g = 0; g < gapStartKnotIndices.Count; g++)
    {
      int startIdx = gapStartKnotIndices[g];
      int endIdx = startIdx + 1;
      if (endIdx < mainSpline.Count)
      {
        float distStart = SplineUtility.ConvertIndexUnit(worldSpline, startIdx, PathIndexUnit.Knot, PathIndexUnit.Distance);
        float distEnd = SplineUtility.ConvertIndexUnit(worldSpline, endIdx, PathIndexUnit.Knot, PathIndexUnit.Distance);
        gapStartDistances.Add(distStart);
        gapRanges.Add(new Vector2(distStart, distEnd));
      }
    }

    splineContainer.AddSpline(mainSpline);
    Debug.Log($"TrackSplineGenerator: Built spline ({worldPoints.Count} knots, {totalTrackLength:F2}m, Closed={isClosedLoop}, Gaps={gapStartDistances.Count}).", this);
    return splineContainer;
  }

  private static void SetGapKnotTangents(Spline spline, int index, bool gapFollows)
  {
    spline.SetTangentMode(index, TangentMode.Broken);
    BezierKnot knot = spline[index];
    quaternion inverse = math.inverse(knot.Rotation);
    if (gapFollows)
    {
      knot.TangentOut = float3.zero;
      knot.TangentIn = index > 0
          ? math.rotate(inverse, (spline[index - 1].Position - knot.Position) / 3f)
          : float3.zero;
    }
    else
    {
      knot.TangentIn = float3.zero;
      knot.TangentOut = index + 1 < spline.Count
          ? math.rotate(inverse, (spline[index + 1].Position - knot.Position) / 3f)
          : float3.zero;
    }
    spline[index] = knot;
  }
}
