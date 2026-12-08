using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Splines;

[RequireComponent(typeof(TrackBuilderManager))]
[RequireComponent(typeof(TrackSplineGenerator))]
public class CoasterTrackBridge : MonoBehaviour
{
  [Header("Member 2 Cart Reference")]
  [Tooltip("Assign the Coaster Cart GameObject (with Member 2's CoasterMovement component).")]
  public GameObject coasterCartObject;

  private TrackBuilderManager builder;
  private Component coasterMovement;
  private MethodInfo setTrackMethod;
  private MethodInfo setTrackGapsMethod;
  private MethodInfo startRideMethod;
  private MethodInfo pauseRideMethod;
  private MethodInfo resumeRideMethod;
  private MethodInfo restartRideMethod;

  private bool isRideMode = false;
  private bool isPaused = false;

  public bool IsRideMode => isRideMode;

  private void Awake()
  {
    builder = GetComponent<TrackBuilderManager>();
    CacheCartMethods();
  }

  public void AssignCartObject(GameObject cartObj)
  {
    coasterCartObject = cartObj;
    CacheCartMethods();
  }

  private void CacheCartMethods()
  {
    coasterMovement = null;
    if (coasterCartObject == null) return;

    foreach (Component comp in coasterCartObject.GetComponents<Component>())
    {
      if (comp != null && comp.GetType().Name == "CoasterMovement")
      {
        coasterMovement = comp;
        break;
      }
    }

    if (coasterMovement != null)
    {
      System.Type type = coasterMovement.GetType();
      setTrackMethod = type.GetMethod("SetTrack", BindingFlags.Public | BindingFlags.Instance);
      setTrackGapsMethod = type.GetMethod("SetTrackGaps", BindingFlags.Public | BindingFlags.Instance);
      startRideMethod = type.GetMethod("StartRide", BindingFlags.Public | BindingFlags.Instance);
      pauseRideMethod = type.GetMethod("PauseRide", BindingFlags.Public | BindingFlags.Instance);
      resumeRideMethod = type.GetMethod("ResumeRide", BindingFlags.Public | BindingFlags.Instance);
      restartRideMethod = type.GetMethod("RestartRide", BindingFlags.Public | BindingFlags.Instance);
    }
  }

  // --- PUBLIC BRIDGE API FOR MEMBER 3 (QUEST UI) & DESKTOP TESTER ---

  /// <summary>
  /// Finalizes supports & spline, hides the ghost preview, sends track + gaps to Member 2's cart, and starts the ride.
  /// </summary>
  [ContextMenu("Build & Start Coaster Ride")]
  public void BuildAndStartRide()
  {
    if (!builder.HasValidTrack)
    {
      Debug.LogWarning("CoasterTrackBridge: Place at least one track piece before starting the ride!");
      return;
    }

    SplineContainer generatedSpline = builder.FinalizeTrackForRide(out List<float> gapDistances);
    if (generatedSpline == null) return;

    isRideMode = true;
    isPaused = false;
    builder.SetBuildModeActive(false);

    if (coasterMovement == null) CacheCartMethods();

    if (coasterMovement != null)
    {
      coasterCartObject.SetActive(true);

      // IMPORTANT: Member 2's SetTrack() clears gaps, so always call SetTrack() first, then SetTrackGaps()
      setTrackMethod?.Invoke(coasterMovement, new object[] { generatedSpline });
      setTrackGapsMethod?.Invoke(coasterMovement, new object[] { gapDistances });
      startRideMethod?.Invoke(coasterMovement, null);

      Debug.Log($"CoasterTrackBridge: Sent spline + {gapDistances.Count} gap(s) to CoasterMovement and started ride!");
    }
    else
    {
      Debug.Log($"CoasterTrackBridge: Generated spline + {gapDistances.Count} gap(s). (Assign CoasterCartObject to launch Member 2's cart.)");
    }
  }

  public void TogglePauseRide()
  {
    if (!isRideMode || coasterMovement == null) return;

    if (!isPaused)
    {
      pauseRideMethod?.Invoke(coasterMovement, null);
      isPaused = true;
    }
    else
    {
      resumeRideMethod?.Invoke(coasterMovement, null);
      isPaused = false;
    }
  }

  public void RestartRide()
  {
    if (!isRideMode || coasterMovement == null) return;
    isPaused = false;
    restartRideMethod?.Invoke(coasterMovement, null);
  }

  /// <summary>
  /// Stops the ride, hides the cart, and returns to Build Mode so the player can edit the track.
  /// </summary>
  [ContextMenu("Return to Build Mode")]
  public void ReturnToBuildMode()
  {
    if (coasterMovement != null && !isPaused)
    {
      pauseRideMethod?.Invoke(coasterMovement, null);
    }

    if (coasterCartObject != null)
    {
      coasterCartObject.SetActive(false);
    }

    isRideMode = false;
    isPaused = false;
    builder.SetBuildModeActive(true);
    Debug.Log("CoasterTrackBridge: Returned to Build Mode.");
  }
}