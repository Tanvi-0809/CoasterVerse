using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

public enum TrackPieceType
{
  Straight,
  CurveRight,
  CurveLeft,
  Uphill,
  Downhill,
  Drop,
  CurveRightUphill,
  CurveLeftUphill,
  CurveRightDownhill,
  CurveLeftDownhill
}

public class TrackPiece : MonoBehaviour
{
  [Header("Piece Identity")]
  public TrackPieceType pieceType = TrackPieceType.Straight;

  [Header("Connection Points")]
  public Transform startPoint;
  public Transform endPoint;

  [Header("Spline & Support Settings")]
  [Tooltip("Optional middle guide points for curved or sloped splines.")]
  public Transform[] internalWaypoints;

  [Tooltip("Whether this piece should spawn support pillars when elevated.")]
  public bool allowSupports = true;

  [Header("Runtime Connections (Managed by Builder)")]
  public TrackPiece previousPiece;
  public TrackPiece nextPiece;

  [Tooltip("Explicitly tracks what is snapped to the physical startPoint (null = free).")]
  public TrackPiece startOccupant;

  [Tooltip("Explicitly tracks what is snapped to the physical endPoint (null = free).")]
  public TrackPiece endOccupant;

  [Tooltip("True when this piece was snapped Start-to-Start so the cart traverses it End -> Start.")]
  public bool isReversedInChain = false;

  public bool HasConnectionPoints => startPoint != null && endPoint != null &&
      startPoint != endPoint && startPoint.IsChildOf(transform) && endPoint.IsChildOf(transform) &&
      (endPoint.position - startPoint.position).sqrMagnitude > 0.000001f;

  public void GetCenterline(List<Vector3> points, bool reversed = false, float heightOffset = 0f)
  {
    points.Clear();
    if (!HasConnectionPoints)
      return;

    points.Add(startPoint.position + startPoint.up * heightOffset);
    if (internalWaypoints != null)
    {
      foreach (Transform waypoint in internalWaypoints)
      {
        if (waypoint != null && waypoint.IsChildOf(transform))
          points.Add(waypoint.position + waypoint.up * heightOffset);
      }
    }
    points.Add(endPoint.position + endPoint.up * heightOffset);

    if (reversed)
      points.Reverse();
  }

  public bool IsStartFree => startPoint != null && startOccupant == null;
  public bool IsEndFree => endPoint != null && endOccupant == null;

  private void OnDrawGizmos()
  {
    if (startPoint != null)
    {
      Gizmos.color = IsStartFree ? Color.green : new Color(0.2f, 0.5f, 0.2f, 0.4f);
      Gizmos.DrawSphere(startPoint.position, IsStartFree ? 0.045f : 0.025f);
      if (IsStartFree) Gizmos.DrawRay(startPoint.position, startPoint.forward * 0.15f);
    }

    if (endPoint != null)
    {
      Gizmos.color = IsEndFree ? Color.red : new Color(0.5f, 0.2f, 0.2f, 0.4f);
      Gizmos.DrawSphere(endPoint.position, IsEndFree ? 0.045f : 0.025f);
      if (IsEndFree) Gizmos.DrawRay(endPoint.position, endPoint.forward * 0.15f);
    }

    if (internalWaypoints != null)
    {
      Gizmos.color = Color.yellow;
      foreach (Transform wp in internalWaypoints)
      {
        if (wp != null)
        {
          Gizmos.DrawSphere(wp.position, 0.025f);
        }
      }
    }

    if (startPoint != null && endPoint != null)
    {
      DrawThickPath();
    }
  }

  private void DrawThickPath()
  {
    int count = 2 + (internalWaypoints != null ? internalWaypoints.Length : 0);
    Vector3[] points = new Vector3[count];
    int index = 0;

    points[index++] = startPoint.position + Vector3.up * 0.02f;
    if (internalWaypoints != null)
    {
      foreach (Transform wp in internalWaypoints)
      {
        if (wp != null)
        {
          points[index++] = wp.position + Vector3.up * 0.02f;
        }
      }
    }
    points[index++] = endPoint.position + Vector3.up * 0.02f;

#if UNITY_EDITOR
    Handles.color = Color.cyan;
    Handles.DrawAAPolyLine(6f, points);
#else
    Gizmos.color = Color.cyan;
    for (int i = 0; i < index - 1; i++)
    {
      Gizmos.DrawLine(points[i], points[i + 1]);
    }
#endif
  }
}