
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.ExceptionServices;
using UnityEngine;
using UnityEngine.Splines;

[RequireComponent(typeof(TrackBuilderManager))]
[RequireComponent(typeof(TrackSplineGenerator))]
public class CoasterTrackBridge : MonoBehaviour
{
    [Header("Member 2 Cart Reference")]
    public GameObject coasterCartObject;

    private TrackBuilderManager builder;
    private Component coasterMovement;

    private MethodInfo setTrackMethod;
    private MethodInfo setTrackGapsMethod;
    private MethodInfo startRideMethod;
    private MethodInfo pauseRideMethod;
    private MethodInfo resumeRideMethod;
    private MethodInfo restartRideMethod;

    private bool isRideMode;
    private bool isPaused;

    public bool IsRideMode => isRideMode;

    private void Awake()
    {
        builder = GetComponent<TrackBuilderManager>();

        if (builder == null)
            Debug.LogError("CoasterTrackBridge: TrackBuilderManager missing!");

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

        setTrackMethod = null;
        setTrackGapsMethod = null;
        startRideMethod = null;
        pauseRideMethod = null;
        resumeRideMethod = null;
        restartRideMethod = null;

        if (coasterCartObject == null)
        {
            Debug.LogError("CoasterTrackBridge: Coaster Cart Object is not assigned!");
            return;
        }

        foreach (Component comp in coasterCartObject.GetComponents<Component>())
        {
            if (comp != null && comp.GetType().Name == "CoasterMovement")
            {
                coasterMovement = comp;
                break;
            }
        }

        if (coasterMovement == null)
        {
            Debug.LogError("CoasterTrackBridge: CoasterMovement component not found!");
            return;
        }

        Type type = coasterMovement.GetType();

        setTrackMethod = type.GetMethod("SetTrack", BindingFlags.Public | BindingFlags.Instance);
        setTrackGapsMethod = type.GetMethod("SetTrackGaps", BindingFlags.Public | BindingFlags.Instance);
        startRideMethod = type.GetMethod("StartRide", BindingFlags.Public | BindingFlags.Instance);
        pauseRideMethod = type.GetMethod("PauseRide", BindingFlags.Public | BindingFlags.Instance);
        resumeRideMethod = type.GetMethod("ResumeRide", BindingFlags.Public | BindingFlags.Instance);
        restartRideMethod = type.GetMethod("RestartRide", BindingFlags.Public | BindingFlags.Instance);

        if (setTrackMethod == null ||
            setTrackGapsMethod == null ||
            startRideMethod == null ||
            pauseRideMethod == null ||
            resumeRideMethod == null ||
            restartRideMethod == null)
        {
            Debug.LogError("CoasterTrackBridge: One or more CoasterMovement methods could not be found!");
            return;
        }

        Debug.Log("CoasterTrackBridge: Cart and all methods found successfully.");
    }

    [ContextMenu("Build & Start Coaster Ride")]
    public void BuildAndStartRide()
    {
        try
        {
            if (builder == null)
            {
                Debug.LogError("CoasterTrackBridge: Builder reference is missing!");
                return;
            }

            if (!builder.HasValidTrack)
            {
                Debug.LogWarning("Place at least one track piece before starting!");
                return;
            }

            Debug.Log("STEP 1: Finalizing track.");

            SplineContainer generatedSpline =
                builder.FinalizeTrackForRide(out List<float> gapDistances);

            if (generatedSpline == null)
            {
                Debug.LogError("STEP 1 FAILED: Generated spline is null!");
                return;
            }

            if (coasterMovement == null)
                CacheCartMethods();

            if (coasterMovement == null)
            {
                Debug.LogError("Cannot start ride: CoasterMovement is missing.");
                return;
            }

            if (setTrackMethod == null ||
                setTrackGapsMethod == null ||
                startRideMethod == null)
            {
                Debug.LogError("Cannot start ride: Required methods are missing.");
                return;
            }

            Debug.Log("STEP 2: Disabling build mode.");
            builder.SetBuildModeActive(false);

            Debug.Log("STEP 3: Activating cart.");
            coasterCartObject.SetActive(true);

            Debug.Log("STEP 4: Calling SetTrack.");
            setTrackMethod.Invoke(
                coasterMovement,
                new object[] { generatedSpline }
            );

            Debug.Log("STEP 5: Calling SetTrackGaps.");
            setTrackGapsMethod.Invoke(
                coasterMovement,
                new object[] { gapDistances }
            );

            Debug.Log("STEP 6: Calling StartRide.");
            startRideMethod.Invoke(coasterMovement, null);

            isRideMode = true;
            isPaused = false;

            Debug.Log("SUCCESS: Coaster ride started!");
        }
        catch (TargetInvocationException e)
        {
            isRideMode = false;

            Debug.LogError("COASTER MOVEMENT METHOD FAILED!");

            Exception actualError = e.InnerException ?? e;

            Debug.LogError(actualError.ToString());

            builder?.SetBuildModeActive(true);
        }
        catch (Exception e)
        {
            isRideMode = false;

            Debug.LogError("COASTER BRIDGE FAILED:");
            Debug.LogError(e.ToString());

            builder?.SetBuildModeActive(true);
        }
    }

    public void TogglePauseRide()
    {
        if (!isRideMode || coasterMovement == null)
            return;

        try
        {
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
        catch (Exception e)
        {
            Debug.LogError("Pause/Resume failed: " + (e.InnerException ?? e));
        }
    }

    public void RestartRide()
    {
        if (!isRideMode || coasterMovement == null)
            return;

        try
        {
            isPaused = false;
            restartRideMethod?.Invoke(coasterMovement, null);
        }
        catch (Exception e)
        {
            Debug.LogError("Restart ride failed: " + (e.InnerException ?? e));
        }
    }

    [ContextMenu("Return to Build Mode")]
    public void ReturnToBuildMode()
    {
        try
        {
            if (coasterMovement != null && !isPaused)
                pauseRideMethod?.Invoke(coasterMovement, null);

            if (coasterCartObject != null)
                coasterCartObject.SetActive(false);

            isRideMode = false;
            isPaused = false;

            if (builder != null)
                builder.SetBuildModeActive(true);

            Debug.Log("Returned to Build Mode.");
        }
        catch (Exception e)
        {
            Debug.LogError("Return to Build Mode failed: " + (e.InnerException ?? e));
        }
    }
}
