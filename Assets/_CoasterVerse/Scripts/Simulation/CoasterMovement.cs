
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

    // Store falling velocity when the game is paused.
    private Vector3 savedFallVelocity;
    private Vector3 savedAngularVelocity;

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

        if (cartRigidbody != null)
        {
            cartRigidbody.isKinematic = true;
            cartRigidbody.useGravity = true;
        }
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
        Debug.Log("CoasterMovement STEP A: SetTrack entered.");

        if (newTrack == null)
        {
            Debug.LogError("CoasterMovement: SetTrack received a null SplineContainer.");
            return;
        }

        if (newTrack.Splines == null || newTrack.Splines.Count == 0 || newTrack.Splines[0] == null)
        {
            Debug.LogError("CoasterMovement: The supplied SplineContainer has no valid spline.");
            return;
        }

        if (cartRigidbody == null)
            cartRigidbody = GetComponent<Rigidbody>();

        if (cartRigidbody == null)
        {
            Debug.LogError("CoasterMovement: Rigidbody is missing from the cart object.");
            return;
        }

        track = newTrack;
        ClearTrackGaps();

        Debug.Log("CoasterMovement STEP B: Track assigned; preparing ride.");
        PrepareRide();

        if (!isPrepared)
        {
            Debug.LogError("CoasterMovement: PrepareRide did not complete; ride was not started.");
            return;
        }

        if (autoStart)
            StartRide();

        Debug.Log("CoasterMovement STEP C: SetTrack completed successfully.");
    }

    public void SetTrackGaps(IEnumerable<float> gapDistances)
    {
        trackGapDistances.Clear();

        if (!isPrepared || track == null)
        {
            Debug.LogWarning("SetTrackGaps: Track is not prepared; gap values were not applied.");
            return;
        }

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

    // PREPARE AND RESET CART

    void PrepareRide()
    {
        isPrepared = false;
        Debug.Log("CoasterMovement PREPARE 1: Validating track.");

        if (track == null)
        {
            Debug.LogError("PrepareRide: Track reference is null.");
            return;
        }

        if (track.Splines == null || track.Splines.Count == 0 || track.Splines[0] == null)
        {
            Debug.LogError("PrepareRide: SplineContainer has no valid spline.");
            return;
        }

        if (cartRigidbody == null)
            cartRigidbody = GetComponent<Rigidbody>();

        if (cartRigidbody == null)
        {
            Debug.LogError("PrepareRide: Rigidbody is missing.");
            return;
        }

        Debug.Log("CoasterMovement PREPARE 2: Calculating track length.");
        trackLength = track.CalculateLength();

        if (float.IsNaN(trackLength) || float.IsInfinity(trackLength) || trackLength <= 0f)
        {
            Debug.LogError("PrepareRide: Invalid track length: " + trackLength);
            return;
        }

        Debug.Log("CoasterMovement PREPARE 3: Reading loop setting.");
        isClosedLoop = track.Splines[0].Closed;

        // Refresh cached child components in case the cart hierarchy changed.
        cartColliders = GetComponentsInChildren<Collider>(true);
        cartRenderers = GetComponentsInChildren<Renderer>(true);

        // Reset dynamic physics before becoming kinematic.
        if (!cartRigidbody.isKinematic)
        {
            cartRigidbody.linearVelocity = Vector3.zero;
            cartRigidbody.angularVelocity = Vector3.zero;
        }

        cartRigidbody.isKinematic = true;
        cartRigidbody.useGravity = true;

        foreach (Collider c in cartColliders)
        {
            if (c != null)
                c.enabled = true;
        }

        foreach (Renderer r in cartRenderers)
        {
            if (r != null)
                r.enabled = true;
        }

        distanceTravelled = 0f;
        currentSpeed = initialSpeed;
        savedFallVelocity = Vector3.zero;
        savedAngularVelocity = Vector3.zero;

        isRiding = false;
        isPaused = false;
        hasFallen = false;
        hasStopped = false;
        hasCrashed = false;

        Debug.Log("CoasterMovement PREPARE 4: Positioning cart on spline.");
        UpdateCartTransform(0f, true);

        isPrepared = true;
        Debug.Log("PrepareRide successful. Length: " + trackLength + ", Closed loop: " + isClosedLoop);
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
        {
            if (isPaused)
                ResumeRide();

            return;
        }

        if (!isPrepared)
            PrepareRide();

        if (!isPrepared)
            return;

        isRiding = true;
        isPaused = false;

        Debug.Log("Ride started!");
    }

    // PAUSE ON TRACK OR WHILE FALLING

    [ContextMenu("Pause Ride")]
    public void PauseRide()
    {
        if (isPaused || hasCrashed || hasStopped)
            return;

        if (!isRiding && !hasFallen)
            return;

        isPaused = true;

        if (hasFallen && !cartRigidbody.isKinematic)
        {
            // Save the current momentum.
            savedFallVelocity =
                cartRigidbody.linearVelocity;

            savedAngularVelocity =
                cartRigidbody.angularVelocity;

            // Freeze the cart in mid-air.
            cartRigidbody.isKinematic = true;

            Debug.Log("Cart paused while falling!");
        }
        else
        {
            Debug.Log("Ride paused on track!");
        }
    }

    // RESUME ON TRACK OR WHILE FALLING

    [ContextMenu("Resume Ride")]
    public void ResumeRide()
    {
        if (!isPaused || hasCrashed || hasStopped)
            return;

        if (hasFallen)
        {
            // Restore physics simulation.
            cartRigidbody.isKinematic = false;
            cartRigidbody.useGravity = true;

            // Restore the saved momentum.
            cartRigidbody.linearVelocity =
                savedFallVelocity;

            cartRigidbody.angularVelocity =
                savedAngularVelocity;

            Debug.Log("Cart resumed falling!");
        }
        else
        {
            Debug.Log("Ride resumed on track!");
        }

        isPaused = false;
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

    // SPLINE MOVEMENT AND GRAVITY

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

        float gravityAcceleration =
            -gravity * direction.y;

        currentSpeed +=
            gravityAcceleration * Time.deltaTime;

        currentSpeed = Mathf.MoveTowards(
            currentSpeed,
            0f,
            friction * Time.deltaTime
        );

        float nextDistance =
            distanceTravelled +
            currentSpeed * Time.deltaTime;

        float crossedGap;

        // Real gaps provided by Member 1.
        if (TryFindCrossedGap(
            trackGapDistances,
            distanceTravelled,
            nextDistance,
            out crossedGap))
        {
            FallAtGap(crossedGap);
            return;
        }

        // Manual gaps for testing.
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

        // Stop at station after one closed-loop circuit.
        if (isClosedLoop &&
            distanceTravelled >= trackLength &&
            currentSpeed > 0f)
        {
            distanceTravelled = 0f;
            currentSpeed = 0f;

            UpdateCartTransform(0f, true);

            StopRide("Closed loop completed!");
            return;
        }

        UpdateCartTransform(distanceTravelled, false);

        if (!isClosedLoop &&
            distanceTravelled >= trackLength &&
            currentSpeed > 0f)
        {
            StopRide("Cart reached the endpoint!");
        }

        if (distanceTravelled <= 0f &&
            currentSpeed < 0f)
        {
            StopRide("Cart rolled back to start!");
        }
    }

    // GAP DETECTION

    bool TryFindCrossedGap(
        IEnumerable<float> gaps,
        float previousDistance,
        float nextDistance,
        out float crossedGap)
    {
        crossedGap = 0f;

        if (gaps == null)
            return false;

        bool movingForward =
            nextDistance > previousDistance;

        bool movingBackward =
            nextDistance < previousDistance;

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
                ? previousDistance < gap &&
                  nextDistance >= gap
                : previousDistance > gap &&
                  nextDistance <= gap;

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
        if (track == null || track.Splines == null || track.Splines.Count == 0 || track.Splines[0] == null || trackLength <= 0f)
            return 0f;

        return SplineUtility.GetNormalizedInterpolation(
            track.Splines[0],
            Mathf.Clamp(distance, 0f, trackLength),
            PathIndexUnit.Distance
        );
    }

    // CART POSITION AND BANKING

    void UpdateCartTransform(
        float distance,
        bool instantRotation)
    {
        if (track == null || track.Splines == null || track.Splines.Count == 0 || track.Splines[0] == null)
        {
            Debug.LogError("UpdateCartTransform: Track or spline is missing.");
            return;
        }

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
        {
            up = Vector3.ProjectOnPlane(
                Vector3.forward,
                forward
            );
        }

        if (up.sqrMagnitude < 0.0001f)
        {
            up = Vector3.ProjectOnPlane(
                Vector3.right,
                forward
            );
        }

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

    // FALLING PHYSICS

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
        isPaused = false;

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

    // CRASH DETECTION AND EFFECTS

    void OnCollisionEnter(Collision collision)
    {
        if (!hasFallen || hasCrashed || isPaused)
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

    // PUBLIC METHODS FOR MEMBER 3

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

    public bool HasFallen()
    {
        return hasFallen;
    }
}
