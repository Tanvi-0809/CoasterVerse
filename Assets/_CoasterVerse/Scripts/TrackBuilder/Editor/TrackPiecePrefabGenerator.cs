using System.IO;
using UnityEditor;
using UnityEngine;

public static class TrackPiecePrefabGenerator
{
  private const string PrefabFolder = "Assets/_CoasterVerse/[ ] Prefabs";
  private const int CurveSegments = 8;

  [MenuItem("CoasterVerse/Generate Remaining Track Prefabs")]
  public static void GenerateRemainingPrefabs()
  {
    if (!AssetDatabase.IsValidFolder(PrefabFolder))
    {
      Directory.CreateDirectory(PrefabFolder);
      AssetDatabase.Refresh();
    }

    // Flat 90-degree turns (radius 1.0m)
    BuildCurvedSlopePrefab("Track_CurveRight", TrackPieceType.CurveRight, radius: 1.0f, turnRight: true, heightDelta: 0f);
    BuildCurvedSlopePrefab("Track_CurveLeft", TrackPieceType.CurveLeft, radius: 1.0f, turnRight: false, heightDelta: 0f);

    // Straight slopes and drop
    BuildVerticalSlopePrefab("Track_Uphill", TrackPieceType.Uphill, length: 1.0f, heightDelta: 0.4f);
    BuildVerticalSlopePrefab("Track_Downhill", TrackPieceType.Downhill, length: 1.0f, heightDelta: -0.4f);
    BuildVerticalSlopePrefab("Track_Drop", TrackPieceType.Drop, length: 1.2f, heightDelta: -0.9f);

    // 90-degree turns combined with uphill/downhill elevation change
    BuildCurvedSlopePrefab("Track_CurveRightUphill", TrackPieceType.CurveRightUphill, radius: 1.0f, turnRight: true, heightDelta: 0.4f);
    BuildCurvedSlopePrefab("Track_CurveLeftUphill", TrackPieceType.CurveLeftUphill, radius: 1.0f, turnRight: false, heightDelta: 0.4f);
    BuildCurvedSlopePrefab("Track_CurveRightDownhill", TrackPieceType.CurveRightDownhill, radius: 1.0f, turnRight: true, heightDelta: -0.4f);
    BuildCurvedSlopePrefab("Track_CurveLeftDownhill", TrackPieceType.CurveLeftDownhill, radius: 1.0f, turnRight: false, heightDelta: -0.4f);

    AssetDatabase.SaveAssets();
    AssetDatabase.Refresh();
    Debug.Log("CoasterVerse: Generated all curved, sloped, drop, and spiral track prefabs!");
  }

  private static void BuildCurvedSlopePrefab(string name, TrackPieceType type, float radius, bool turnRight, float heightDelta)
  {
    GameObject root = new GameObject(name);
    TrackPiece piece = root.AddComponent<TrackPiece>();
    piece.pieceType = type;

    Transform startPt = CreateChild(root.transform, "StartPoint", Vector3.zero, Quaternion.identity);
    float endX = turnRight ? radius : -radius;
    float endYaw = turnRight ? 90f : -90f;
    Transform endPt = CreateChild(root.transform, "EndPoint", new Vector3(endX, heightDelta, radius), Quaternion.Euler(0f, endYaw, 0f));

    piece.startPoint = startPt;
    piece.endPoint = endPt;

    Vector3 center = new Vector3(turnRight ? radius : -radius, 0f, 0f);
    float[] fractions = { 0.25f, 0.5f, 0.75f };
    piece.internalWaypoints = new Transform[fractions.Length];

    for (int i = 0; i < fractions.Length; i++)
    {
      float t = fractions[i];
      Vector3 pos = CurvedSlopePoint(center, radius, t, turnRight, heightDelta);
      float yaw = (turnRight ? 1f : -1f) * (90f * t);
      piece.internalWaypoints[i] = CreateChild(root.transform, $"Waypoint_{i + 1}", pos, Quaternion.Euler(0f, yaw, 0f));
    }

    GameObject visuals = new GameObject("Visuals");
    visuals.transform.SetParent(root.transform, false);

    for (int i = 0; i < CurveSegments; i++)
    {
      float t0 = (float)i / CurveSegments;
      float t1 = (float)(i + 1) / CurveSegments;
      Vector3 p0 = CurvedSlopePoint(center, radius, t0, turnRight, heightDelta);
      Vector3 p1 = CurvedSlopePoint(center, radius, t1, turnRight, heightDelta);
      CreateTrackSegment(visuals.transform, p0, p1, $"Seg_{i}");
    }

    SaveAndCleanup(root, name);
  }

  private static Vector3 CurvedSlopePoint(Vector3 center, float radius, float t, bool turnRight, float heightDelta)
  {
    float rad = (90f * t) * Mathf.Deg2Rad;
    float dir = turnRight ? -1f : 1f;
    float smoothT = t * t * (3f - 2f * t); // Smooth vertical entry/exit so snapping stays horizontal
    return new Vector3(
        center.x + dir * radius * Mathf.Cos(rad),
        heightDelta * smoothT,
        center.z + radius * Mathf.Sin(rad)
    );
  }

  private static void BuildVerticalSlopePrefab(string name, TrackPieceType type, float length, float heightDelta)
  {
    GameObject root = new GameObject(name);
    TrackPiece piece = root.AddComponent<TrackPiece>();
    piece.pieceType = type;

    Transform startPt = CreateChild(root.transform, "StartPoint", Vector3.zero, Quaternion.identity);
    Transform endPt = CreateChild(root.transform, "EndPoint", new Vector3(0f, heightDelta, length), Quaternion.identity);

    piece.startPoint = startPt;
    piece.endPoint = endPt;

    float[] ts = { 0.25f, 0.5f, 0.75f };
    piece.internalWaypoints = new Transform[ts.Length];
    for (int i = 0; i < ts.Length; i++)
    {
      Vector3 pos = SlopePoint(ts[i], length, heightDelta);
      piece.internalWaypoints[i] = CreateChild(root.transform, $"Waypoint_{i + 1}", pos, Quaternion.identity);
    }

    GameObject visuals = new GameObject("Visuals");
    visuals.transform.SetParent(root.transform, false);

    for (int i = 0; i < CurveSegments; i++)
    {
      float t0 = (float)i / CurveSegments;
      float t1 = (float)(i + 1) / CurveSegments;
      CreateTrackSegment(visuals.transform, SlopePoint(t0, length, heightDelta), SlopePoint(t1, length, heightDelta), $"Seg_{i}");
    }

    SaveAndCleanup(root, name);
  }

  private static Vector3 SlopePoint(float t, float length, float heightDelta)
  {
    float smoothT = t * t * (3f - 2f * t);
    return new Vector3(0f, heightDelta * smoothT, length * t);
  }

  private static void CreateTrackSegment(Transform parent, Vector3 p0, Vector3 p1, string segName)
  {
    Vector3 mid = (p0 + p1) * 0.5f;
    Vector3 dir = p1 - p0;
    float segLen = dir.magnitude + 0.01f;
    Quaternion rot = Quaternion.LookRotation(dir.normalized, Vector3.up);

    GameObject seg = new GameObject(segName);
    seg.transform.SetParent(parent, false);
    seg.transform.localPosition = mid;
    seg.transform.localRotation = rot;

    CreateBox(seg.transform, "LeftRail", new Vector3(-0.12f, 0.02f, 0f), new Vector3(0.03f, 0.04f, segLen));
    CreateBox(seg.transform, "RightRail", new Vector3(0.12f, 0.02f, 0f), new Vector3(0.03f, 0.04f, segLen));
    CreateBox(seg.transform, "TrackBed", new Vector3(0f, -0.01f, 0f), new Vector3(0.28f, 0.02f, segLen));
  }

  private static void CreateBox(Transform parent, string name, Vector3 localPos, Vector3 localScale)
  {
    GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
    box.name = name;
    box.transform.SetParent(parent, false);
    box.transform.localPosition = localPos;
    box.transform.localScale = localScale;
    Object.DestroyImmediate(box.GetComponent<BoxCollider>());
  }

  private static Transform CreateChild(Transform parent, string name, Vector3 localPos, Quaternion localRot)
  {
    GameObject go = new GameObject(name);
    go.transform.SetParent(parent, false);
    go.transform.localPosition = localPos;
    go.transform.localRotation = localRot;
    return go.transform;
  }

  private static void SaveAndCleanup(GameObject root, string prefabName)
  {
    string path = $"{PrefabFolder}/{prefabName}.prefab";
    PrefabUtility.SaveAsPrefabAsset(root, path);
    Object.DestroyImmediate(root);
  }
}