
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

[RequireComponent(typeof(Rigidbody))]
public class CoasterMovement : MonoBehaviour
{
    [Header("Track")]
    public SplineContainer track;

    [Header("Roller Coaster Physics")]
    public float initialSpeed = 12f;
    public float gravity = 9.81f;
    public float friction = 0.25f;

    [Header("Cart Orientation")]
    public bool smoothRotation = true;
    public float rotationSmoothness = 12f;
    public bool followTrackBanking = true;

    [Header("Simulation Controls")]
    public bool autoStart = false;

    [Header("Track Gap Testing")]
    public bool enableTestGaps = false;
    public float[] testGapDistances = { 19f };
    public bool testReverseGapsOnly = false;

    [Header("Crash Settings")]
    public float crashSpeedThreshold = 2f;
    public ParticleSystem crashVFX;

    private float currentSpeed;
    private float distanceTravelled;
    private float trackLength;

    private Rigidbody cartRigidbody;
    private Collider[] cartColliders;
    private Renderer[] cartRenderers;

    private readonly List<float> trackGapDistances =
        new List<float>();

    private bool isRiding;
    private bool isPaused;
    private bool hasFallen;
    private bool hasStopped;
    private bool hasCrashed;
    private bool isPrepared;
    private bool isClosedLoop;

    void Awake()
    {
        cartRigidbody = GetComponent<Rigidbody>();

        cartColliders =
            GetComponentsInChildren<Collider>(true);

        cartRenderers =
            GetComponentsInChildren<Renderer>(true);

        cartRigidbody.isKinematic = true;
        cartRigidbody.useGravity = true;
    }

    void Start()
    {
        if (track != null && !isPrepared)
        {
            PrepareRide();

            if (autoStart)
                StartRide();
        }
    }

    // DYNAMIC TRACK INTEGRATION

    public void SetTrack(SplineContainer newTrack)
    {
        if (newTrack == null)
        {
            Debug.LogError("Cannot assign a null track!");
            return;
        }

        track = newTrack;
        ClearTrackGaps();

        PrepareRide();

        if (autoStart)
            StartRide();
    }

    public void SetTrackGaps(IEnumerable<float> gapDistances)
    {
        trackGapDistances.Clear();

        if (gapDistances == null)
            return;

        foreach (float gap in gapDistances)
        {
            if (float.IsNaN(gap) || float.IsInfinity(gap))
                continue;

            if (gap <= 0f || gap >= trackLength)
                continue;

            if (!trackGapDistances.Contains(gap))
                trackGapDistances.Add(gap);
        }

        trackGapDistances.Sort();

        Debug.Log(
            "Track gaps assigned: " +
            trackGapDistances.Count
        );
    }

    public void ClearTrackGaps()
    {
        trackGapDistances.Clear();
    }

    // PREPARE CART

    void PrepareRide()
    {
        isPrepared = false;

        if (track == null)
            return;

        trackLength = track.CalculateLength();

        if (trackLength <= 0f)
        {
            Debug.LogWarning("Track has no length!");
            return;
        }

        // Check whether the spline forms a loop.
        isClosedLoop = track.Spline.Closed;

        if (!cartRigidbody.isKinematic)
        {
            cartRigidbody.linearVelocity = Vector3.zero;
            cartRigidbody.angularVelocity = Vector3.zero;
        }

        cartRigidbody.isKinematic = true;
        cartRigidbody.useGravity = true;

        foreach (Collider c in cartColliders)
            c.enabled = true;

        foreach (Renderer r in cartRenderers)
            r.enabled = true;

        distanceTravelled = 0f;
        currentSpeed = initialSpeed;

        isRiding = false;
        isPaused = false;
        hasFallen = false;
        hasStopped = false;
        hasCrashed = false;

        isPrepared = true;

        UpdateCartTransform(0f, true);

        Debug.Log(
            isClosedLoop
                ? "Closed-loop track detected!"
                : "Open track detected!"
        );
    }

    // SIMULATION CONTROLS

    [ContextMenu("Start Ride")]
    public void StartRide()
    {
        if (track == null)
        {
            Debug.LogWarning("Assign a track first!");
            return;
        }

        if (hasCrashed || hasFallen || hasStopped)
        {
            RestartRide();
            return;
        }

        if (isRiding)
            return;

        if (!isPrepared)
            PrepareRide();

        if (!isPrepared)
            return;

        isRiding = true;
        isPaused = false;

        Debug.Log("Ride started!");
    }

    [ContextMenu("Pause Ride")]
    public void PauseRide()
    {
        if (!isRiding || isPaused)
            return;

        isPaused = true;
        Debug.Log("Ride paused!");
    }

    [ContextMenu("Resume Ride")]
    public void ResumeRide()
    {
        if (!isRiding || !isPaused)
            return;

        isPaused = false;
        Debug.Log("Ride resumed!");
    }

    [ContextMenu("Restart Ride")]
    public void RestartRide()
    {
        if (track == null)
            return;

        PrepareRide();

        if (!isPrepared)
            return;

        isRiding = true;
        isPaused = false;

        Debug.Log("Ride restarted!");
    }

    // MOVEMENT AND PHYSICS

    void Update()
    {
        if (!isRiding || isPaused ||
            hasFallen || hasStopped || hasCrashed)
            return;

        float t = GetTrackT(distanceTravelled);

        Vector3 direction = track.EvaluateTangent(t);

        if (direction.sqrMagnitude < 0.0001f)
            return;

        direction.Normalize();

        float gravityAcceleration = -gravity * direction.y;

        currentSpeed += gravityAcceleration * Time.deltaTime;

        // Friction opposes movement in both directions.
        currentSpeed = Mathf.MoveTowards(
            currentSpeed,
            0f,
            friction * Time.deltaTime
        );

        float nextDistance =
            distanceTravelled + currentSpeed * Time.deltaTime;

        float crossedGap;

        if (TryFindCrossedGap(
            trackGapDistances,
            distanceTravelled,
            nextDistance,
            out crossedGap))
        {
            FallAtGap(crossedGap);
            return;
        }

        if (enableTestGaps &&
            (!testReverseGapsOnly || currentSpeed < 0f) &&
            TryFindCrossedGap(
                testGapDistances,
                distanceTravelled,
                nextDistance,
                out crossedGap))
        {
            FallAtGap(crossedGap);
            return;
        }

        distanceTravelled = Mathf.Clamp(
            nextDistance,
            0f,
            trackLength
        );

        // CLOSED LOOP: One full circuit.
        if (isClosedLoop &&
            distanceTravelled >= trackLength &&
            currentSpeed > 0f)
        {
            distanceTravelled = 0f;
            currentSpeed = 0f;

            UpdateCartTransform(0f, true);

            StopRide("Closed loop completed! Cart at station.");
            return;
        }

        UpdateCartTransform(distanceTravelled, false);

        // OPEN TRACK: Stop at endpoint.
        if (!isClosedLoop &&
            distanceTravelled >= trackLength &&
            currentSpeed > 0f)
        {
            StopRide("Cart reached the end!");
        }

        // Reverse travel: Stop at starting station.
        if (distanceTravelled <= 0f &&
            currentSpeed < 0f)
        {
            StopRide("Cart rolled back to the start!");
        }
    }

    bool TryFindCrossedGap(
        IEnumerable<float> gaps,
        float previousDistance,
        float nextDistance,
        out float crossedGap)
    {
        crossedGap = 0f;

        if (gaps == null)
            return false;

        bool movingForward = nextDistance > previousDistance;
        bool movingBackward = nextDistance < previousDistance;

        if (!movingForward && !movingBackward)
            return false;

        bool found = false;

        foreach (float gap in gaps)
        {
            if (float.IsNaN(gap) || float.IsInfinity(gap))
                continue;

            if (gap <= 0f || gap >= trackLength)
                continue;

            bool crossed = movingForward
                ? previousDistance < gap && nextDistance >= gap
                : previousDistance > gap && nextDistance <= gap;

            if (!crossed)
                continue;

            if (!found ||
                (movingForward && gap < crossedGap) ||
                (movingBackward && gap > crossedGap))
            {
                crossedGap = gap;
                found = true;
            }
        }

        return found;
    }

    void StopRide(string message)
    {
        currentSpeed = 0f;
        isRiding = false;
        hasStopped = true;

        Debug.Log(message);
    }

    float GetTrackT(float distance)
    {
        return SplineUtility.GetNormalizedInterpolation(
            track.Spline,
            Mathf.Clamp(distance, 0f, trackLength),
            PathIndexUnit.Distance
        );
    }

    // POSITION AND ORIENTATION

    void UpdateCartTransform(float distance, bool instantRotation)
    {
        float t = GetTrackT(distance);

        Vector3 position = track.EvaluatePosition(t);
        Vector3 forward = track.EvaluateTangent(t);

        transform.position = position;

        if (forward.sqrMagnitude < 0.0001f)
            return;

        forward.Normalize();

        if (currentSpeed < 0f)
            forward = -forward;

        Vector3 up = Vector3.up;

        if (followTrackBanking)
        {
            Vector3 splineUp = track.EvaluateUpVector(t);

            if (splineUp.sqrMagnitude > 0.0001f)
                up = splineUp.normalized;
        }

        up = Vector3.ProjectOnPlane(up, forward);

        if (up.sqrMagnitude < 0.0001f)
            up = Vector3.ProjectOnPlane(
                Vector3.forward,
                forward
            );

        if (up.sqrMagnitude < 0.0001f)
            up = Vector3.ProjectOnPlane(
                Vector3.right,
                forward
            );

        up.Normalize();

        Quaternion targetRotation =
            Quaternion.LookRotation(forward, up);

        if (instantRotation || !smoothRotation)
        {
            transform.rotation = targetRotation;
        }
        else
        {
            float blend = 1f - Mathf.Exp(
                -Mathf.Max(0f, rotationSmoothness) *
                Time.deltaTime
            );

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                blend
            );
        }
    }

    // GAPS AND FALLING

    void FallAtGap(float gapDistance)
    {
        distanceTravelled = gapDistance;

        UpdateCartTransform(distanceTravelled, true);

        ReleaseCart();
    }

    void ReleaseCart()
    {
        if (hasFallen || cartRigidbody == null)
            return;

        hasFallen = true;
        isRiding = false;

        float t = GetTrackT(distanceTravelled);
        Vector3 direction = track.EvaluateTangent(t);

        if (direction.sqrMagnitude < 0.0001f)
            direction = track.transform.forward;

        Vector3 releaseVelocity =
            direction.normalized * currentSpeed;

        cartRigidbody.isKinematic = false;
        cartRigidbody.useGravity = true;
        cartRigidbody.linearVelocity = releaseVelocity;

        Debug.Log(
            currentSpeed >= 0f
                ? "Cart fell through a forward gap!"
                : "Cart fell through a backward gap!"
        );
    }

    // CRASH DETECTION

    void OnCollisionEnter(Collision collision)
    {
        if (!hasFallen || hasCrashed)
            return;

        float impactSpeed =
            collision.relativeVelocity.magnitude;

        if (impactSpeed < crashSpeedThreshold)
            return;

        hasCrashed = true;
        isRiding = false;

        Debug.Log(
            "CART CRASHED! Impact speed: " +
            impactSpeed.ToString("F2") + " m/s"
        );

        if (crashVFX != null)
        {
            ParticleSystem effect = Instantiate(
                crashVFX,
                transform.position,
                Quaternion.identity
            );

            effect.gameObject.SetActive(true);
            effect.Play();

            Destroy(effect.gameObject, 3f);
        }

        if (!cartRigidbody.isKinematic)
        {
            cartRigidbody.linearVelocity = Vector3.zero;
            cartRigidbody.angularVelocity = Vector3.zero;
        }

        cartRigidbody.isKinematic = true;

        foreach (Renderer r in cartRenderers)
            r.enabled = false;

        foreach (Collider c in cartColliders)
            c.enabled = false;
    }

    // PUBLIC METHODS FOR UI

    public float GetCurrentSpeed()
    {
        return Mathf.Abs(currentSpeed);
    }

    public float GetSignedSpeed()
    {
        return currentSpeed;
    }

    public bool IsRiding()
    {
        return isRiding;
    }

    public bool IsPaused()
    {
        return isPaused;
    }

    public bool HasCrashed()
    {
        return hasCrashed;
    }

    public bool IsClosedLoop()
    {
        return isClosedLoop;
    }
}
