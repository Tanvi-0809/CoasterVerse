using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

[RequireComponent(typeof(TrackBuilderManager))]
[RequireComponent(typeof(TrackSplineGenerator))]
public class CoasterTrackBridge : MonoBehaviour
{
    [Header("Member 2 Cart Reference")]
    public GameObject coasterCartObject;

    private TrackBuilderManager builder;
    private CoasterMovement coasterMovement;
    private bool isRideMode;
    private ImmersiveRideController immersiveOwner;

    public bool IsRideMode => isRideMode;
    public bool IsImmersiveRide => immersiveOwner != null;

    internal bool ClaimImmersiveRide(ImmersiveRideController owner)
    {
        if (owner == null || IsRideMode || IsImmersiveRide)
            return false;

        immersiveOwner = owner;
        return true;
    }

    internal bool StartImmersiveRide(ImmersiveRideController owner)
    {
        if (immersiveOwner != owner || owner == null || isRideMode)
            return false;

        StartRideCore();
        return isRideMode;
    }

    internal bool RestartImmersiveRide(ImmersiveRideController owner)
    {
        if (immersiveOwner != owner || owner == null)
            return false;

        RestartRideCore();
        return isRideMode;
    }

    internal void EndImmersiveRide(ImmersiveRideController owner)
    {
        if (immersiveOwner != owner)
            return;

        immersiveOwner = null;
        ReturnToBuildModeCore();
    }

    private void Awake()
    {
        builder = GetComponent<TrackBuilderManager>();
    }

    public void AssignCartObject(GameObject cartObj)
    {
        coasterCartObject = cartObj;
        coasterMovement = cartObj != null ? cartObj.GetComponent<CoasterMovement>() : null;
    }

    internal void ApplyCartScale(float scale)
    {
        if (coasterCartObject != null && coasterCartObject.scene.IsValid() &&
            coasterCartObject.TryGetComponent(out CoasterMovement movement))
            movement.SetRideScale(scale);
    }

    [ContextMenu("Build & Start Coaster Ride")]
    public void BuildAndStartRide()
    {
        if (!IsImmersiveRide)
            StartRideCore();
    }

    private void StartRideCore()
    {
        if (builder == null)
            builder = GetComponent<TrackBuilderManager>();

        if (builder == null)
        {
            Debug.LogError("CoasterTrackBridge: TrackBuilderManager is missing.", this);
            return;
        }

        bool restoreBuildMode = isRideMode;
        isRideMode = false;

        try
        {
            if (!builder.HasValidTrack)
            {
                Debug.LogWarning("Place at least one track piece before starting!", this);
                return;
            }

            AssignCartObject(coasterCartObject);
            if (coasterMovement == null)
            {
                Debug.LogError("CoasterTrackBridge: Assign a cart with a CoasterMovement component.", this);
                return;
            }

            GameObject rideCart = coasterMovement.gameObject;
            if (!rideCart.scene.IsValid() || !rideCart.scene.isLoaded)
            {
                Debug.LogError($"CoasterTrackBridge: Assign a cart instance in a loaded scene. {coasterMovement.DescribeActivation()}.", this);
                return;
            }

            SplineContainer generatedSpline =
                builder.FinalizeTrackForRide(out List<float> gapDistances);

            if (generatedSpline == null)
            {
                Debug.LogWarning("CoasterTrackBridge: Track generation failed.", this);
                return;
            }

            restoreBuildMode = true;
            builder.SetBuildModeActive(false);
            Debug.Log($"CoasterTrackBridge: Before cart activation. {coasterMovement.DescribeActivation()}.", coasterMovement);
            rideCart.SetActive(true);
            if (!coasterMovement.isActiveAndEnabled)
            {
                Debug.LogWarning($"CoasterTrackBridge: Cart unavailable after activation. {coasterMovement.DescribeActivation()}.", coasterMovement);
                return;
            }

            ApplyCartScale(builder.WorldScale);
            if (!coasterMovement.TryPrepareTrack(generatedSpline))
            {
                Debug.LogWarning("CoasterTrackBridge: Cart preparation failed.", this);
                return;
            }

            coasterMovement.SetTrackGaps(gapDistances);
            Debug.Log($"CoasterTrackBridge: Before starting the prepared cart. {coasterMovement.DescribeActivation()}.", coasterMovement);
            coasterMovement.StartRide();

            if (!coasterMovement.IsRiding())
            {
                Debug.LogWarning("CoasterTrackBridge: The prepared cart did not start.", this);
                return;
            }

            isRideMode = true;
        }
        catch (Exception e)
        {
            Debug.LogException(e, this);
        }
        finally
        {
            if (restoreBuildMode && !isRideMode)
                ReturnToBuildModeCore();
        }
    }

    public void TogglePauseRide()
    {
        if (!isRideMode || IsImmersiveRide || coasterMovement == null)
            return;

        if (coasterMovement.IsPaused())
            coasterMovement.ResumeRide();
        else
            coasterMovement.PauseRide();
    }

    public void RestartRide()
    {
        if (!IsImmersiveRide)
            RestartRideCore();
    }

    private void RestartRideCore()
    {
        if (!isRideMode || coasterMovement == null)
            return;

        try
        {
            coasterMovement.RestartRide();
        }
        catch (Exception e)
        {
            Debug.LogException(e, this);
        }
        finally
        {
            if (coasterMovement == null || !coasterMovement.IsRiding() ||
                !coasterMovement.IsPrepared() || !coasterMovement.isActiveAndEnabled)
            {
                ReturnToBuildModeCore();
            }
        }
    }

    [ContextMenu("Return to Build Mode")]
    public void ReturnToBuildMode()
    {
        if (!IsImmersiveRide)
            ReturnToBuildModeCore();
    }

    private void ReturnToBuildModeCore()
    {
        isRideMode = false;
        try
        {
            if (coasterMovement != null)
                coasterMovement.PauseRide();

            if (coasterCartObject != null)
                coasterCartObject.SetActive(false);
        }
        finally
        {
            if (builder != null)
                builder.SetBuildModeActive(true);
        }
    }
}
