using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(TrackBuilderManager))]
public class TrackSupportGenerator : MonoBehaviour
{
  [Header("Support Pillar Settings")]
  [Tooltip("Minimum height (meters) above a surface before a support pillar is spawned.")]
  public float minHeightForSupport = 0.06f;

  [Tooltip("Maximum raycast distance downward to search for a table or floor surface.")]
  public float maxSupportHeight = 5.0f;

  [Tooltip("Diameter (meters) of each cylindrical support column.")]
  public float pillarDiameter = 0.045f;

  [Tooltip("Horizontal clearance (meters) kept around lower tracks so pillars never pierce or block them.")]
  public float trackClearanceRadius = 0.25f;

  [Tooltip("Optional custom material for the support pillars (uses default grey if empty).")]
  public Material pillarMaterial;

  [Tooltip("Layers considered valid ground/tables for supports to rest on.")]
  public LayerMask supportSurfaceMask = ~0;

  private TrackBuilderManager builder;
  private Transform supportsContainer;
  private readonly List<GameObject> spawnedSupports = new List<GameObject>();

  private void Awake()
  {
    builder = GetComponent<TrackBuilderManager>();
    EnsureContainer();
  }

  private void EnsureContainer()
  {
    if (supportsContainer == null)
    {
      Transform existing = transform.Find("GeneratedSupports");
      if (existing != null)
      {
        supportsContainer = existing;
      }
      else
      {
        GameObject containerObj = new GameObject("GeneratedSupports");
        containerObj.transform.SetParent(transform, false);
        supportsContainer = containerObj.transform;
      }
    }
  }

  public void RebuildAllSupports()
  {
    if (builder == null) builder = GetComponent<TrackBuilderManager>();
    EnsureContainer();
    ClearSupports();

    foreach (TrackPiece piece in builder.placedPieces)
    {
      if (piece == null || !piece.gameObject.activeInHierarchy || !piece.allowSupports)
      {
        continue;
      }

      GenerateSupportsForPiece(piece);
    }
  }

  public void ClearSupports()
  {
    for (int i = spawnedSupports.Count - 1; i >= 0; i--)
    {
      if (spawnedSupports[i] != null)
      {
        spawnedSupports[i].SetActive(false);
        Destroy(spawnedSupports[i]);
      }
    }
    spawnedSupports.Clear();
  }

  private void GenerateSupportsForPiece(TrackPiece piece)
  {
    List<Vector3> anchorPoints = new List<Vector3>();

    if (piece.startPoint != null && piece.endPoint != null)
    {
      if (piece.internalWaypoints != null && piece.internalWaypoints.Length > 0)
      {
        Transform midWp = piece.internalWaypoints[piece.internalWaypoints.Length / 2];
        if (midWp != null) anchorPoints.Add(midWp.position);
      }
      else
      {
        anchorPoints.Add((piece.startPoint.position + piece.endPoint.position) * 0.5f);
      }

      anchorPoints.Add(piece.endPoint.position);

      if (piece.IsStartFree)
      {
        anchorPoints.Add(piece.startPoint.position);
      }
    }

    foreach (Vector3 topPoint in anchorPoints)
    {
      TryCreatePillarAt(piece, topPoint);
    }
  }

  private void TryCreatePillarAt(TrackPiece ownerPiece, Vector3 trackCenterPoint)
  {
    Vector3 rayOrigin = trackCenterPoint - Vector3.up * (0.02f * builder.WorldScale);
    RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, maxSupportHeight * Mathf.Max(1f, builder.WorldScale), supportSurfaceMask, QueryTriggerInteraction.Ignore);

    float closestDist = float.MaxValue;
    Vector3 bestHitPoint = Vector3.zero;
    bool foundSurface = false;

    foreach (RaycastHit hit in hits)
    {
      if (hit.collider.transform.IsChildOf(transform)) continue;

      if (hit.distance < closestDist)
      {
        closestDist = hit.distance;
        bestHitPoint = hit.point;
        foundSurface = true;
      }
    }

    if (!foundSurface || closestDist < minHeightForSupport * builder.WorldScale)
    {
      return;
    }

    // Skip spawning this pillar if its vertical path passes through or blocks a lower track piece
    if (WouldIntersectOtherTrack(ownerPiece, rayOrigin, bestHitPoint))
    {
      return;
    }

    CreatePillarMesh(rayOrigin, bestHitPoint);
  }

  private bool WouldIntersectOtherTrack(TrackPiece ownerPiece, Vector3 topPos, Vector3 bottomPos)
  {
    Vector2 pillarXZ = new Vector2(topPos.x, topPos.z);
    float minY = bottomPos.y - 0.05f * builder.WorldScale;
    float maxY = topPos.y + 0.08f * builder.WorldScale;

    foreach (TrackPiece other in builder.placedPieces)
    {
      if (other == null || !other.gameObject.activeInHierarchy) continue;
      if (other == ownerPiece || other == ownerPiece.previousPiece || other == ownerPiece.nextPiece) continue;

      List<Vector3> samples = GetDensePieceSamples(other);
      for (int i = 0; i < samples.Count; i++)
      {
        Vector3 pt = samples[i];
        if (pt.y < minY || pt.y > maxY) continue;

        float horizontalDist = Vector2.Distance(pillarXZ, new Vector2(pt.x, pt.z));
        if (horizontalDist < trackClearanceRadius * builder.WorldScale)
        {
          return true;
        }
      }
    }

    return false;
  }

  private List<Vector3> GetDensePieceSamples(TrackPiece piece)
  {
    var raw = new List<Vector3>();
    piece.GetCenterline(raw);

    // Add midpoints between consecutive control points so curved/straight segments are densely checked
    List<Vector3> dense = new List<Vector3>(raw.Count * 2);
    for (int i = 0; i < raw.Count; i++)
    {
      dense.Add(raw[i]);
      if (i < raw.Count - 1)
      {
        dense.Add((raw[i] + raw[i + 1]) * 0.5f);
      }
    }

    return dense;
  }

  private void CreatePillarMesh(Vector3 topPos, Vector3 bottomPos)
  {
    float height = Vector3.Distance(topPos, bottomPos);
    if (height <= 0.005f) return;

    GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
    pillar.name = "SupportPillar";
    pillar.transform.SetParent(supportsContainer, false);
    pillar.transform.position = (topPos + bottomPos) * 0.5f;
    pillar.transform.localScale = new Vector3(pillarDiameter * builder.WorldScale, height * 0.5f, pillarDiameter * builder.WorldScale);

    Collider col = pillar.GetComponent<Collider>();
    if (col != null)
    {
      col.enabled = false;
      Destroy(col);
    }

    if (pillarMaterial != null)
    {
      Renderer rend = pillar.GetComponent<Renderer>();
      if (rend != null) rend.sharedMaterial = pillarMaterial;
    }

    GameObject foot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
    foot.name = "SupportFoot";
    foot.transform.SetParent(pillar.transform, false);
    foot.transform.position = bottomPos + Vector3.up * (0.005f * builder.WorldScale);
    foot.transform.localScale = new Vector3(1.8f, 0.005f * builder.WorldScale / Mathf.Max(0.01f, height * 0.5f), 1.8f);

    Collider footCol = foot.GetComponent<Collider>();
    if (footCol != null)
    {
      footCol.enabled = false;
      Destroy(footCol);
    }

    if (pillarMaterial != null)
    {
      Renderer footRend = foot.GetComponent<Renderer>();
      if (footRend != null) footRend.sharedMaterial = pillarMaterial;
    }

    spawnedSupports.Add(pillar);
  }
}