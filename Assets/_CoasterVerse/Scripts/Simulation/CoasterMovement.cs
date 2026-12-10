
using System.Collections.Generic;
using System.Text;
using Unity.Mathematics;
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
    private float rideScale = 1f;
    private float launchSpeedMultiplier = 1f;
    private float maximumRideSpeed = float.PositiveInfinity;
    private ParticleSystem activeCrashEffect;

    internal void ClearCrashEffect()
    {
        if (activeCrashEffect == null)
            return;

        activeCrashEffect.gameObject.SetActive(false);
        Destroy(activeCrashEffect.gameObject);
        activeCrashEffect = null;
    }

    internal void ConfigureRideSpeed(float launchMultiplier, float speedLimit)
    {
        launchSpeedMultiplier = launchMultiplier;
        maximumRideSpeed = speedLimit;
    }
    private Vector3 originalCartScale;
    private bool hasOriginalScale;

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
    private Spline preparedSpline;
    private bool loggedMovement;
    private bool loggedStall;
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
            cartRigidbody.useGravity = rideScale == 1f;
        }
    }

    void Start()
    {
        if (autoStart && !IsPrepared() && GetRideSpline(track) != null)
            StartRide();
    }

    internal void SetRideScale(float scale)
    {
        if (!math.isfinite(scale) || scale < 0.05f)
            return;

        if (!hasOriginalScale)
        {
            originalCartScale = transform.localScale;
            hasOriginalScale = true;
        }

        rideScale = scale;
        transform.localScale = originalCartScale * scale;
    }

    private void FixedUpdate()
    {
        if (rideScale != 1f && hasFallen && !isPaused && !hasCrashed &&
            cartRigidbody != null && !cartRigidbody.isKinematic)
        {
            cartRigidbody.AddForce(Physics.gravity * rideScale, ForceMode.Acceleration);
        }
    }

    // DYNAMIC TRACK INTEGRATION

    public void SetTrack(SplineContainer newTrack)
    {
        if (TryPrepareTrack(newTrack) && autoStart)
            StartRide();
    }

    public bool TryPrepareTrack(SplineContainer newTrack)
    {
        track = newTrack;
        ClearTrackGaps();
        return PrepareRide();
    }

    public bool IsPrepared()
    {
        return preparedSpline != null && GetRideSpline(track) == preparedSpline;
    }

    static Spline GetRideSpline(SplineContainer container)
    {
        if (container == null)
            return null;

        Spline spline = container.Spline;
        return spline != null && spline.Count >= 2 ? spline : null;
    }

    public void SetTrackGaps(IEnumerable<float> gapDistances)
    {
        trackGapDistances.Clear();

        if (!IsPrepared())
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

    bool PrepareRide()
    {
        preparedSpline = null;
        isRiding = false;
        trackLength = 0f;
        isClosedLoop = false;

        Spline spline = GetRideSpline(track);
        if (spline == null)
        {
            Debug.LogWarning("CoasterMovement: Assign a track with at least two knots before preparing a ride.", this);
            return false;
        }

        if (cartRigidbody == null)
            cartRigidbody = GetComponent<Rigidbody>();

        if (cartRigidbody == null)
        {
            Debug.LogError("CoasterMovement: Rigidbody is missing.", this);
            return false;
        }

        float length = track.CalculateLength();
        if (!math.isfinite(length) || length <= 0f)
        {
            Debug.LogError($"CoasterMovement: Invalid world track length {length} for '{track.name}' ({spline.Count} knots).", this);
            return false;
        }

        if (!TryEvaluateTrack(0f, out float3 position, out float3 tangent, out float3 up))
            return false;

        ClearCrashEffect();
        trackLength = length;
        isClosedLoop = spline.Closed;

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
        cartRigidbody.useGravity = rideScale == 1f;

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
        currentSpeed = Mathf.Clamp(initialSpeed * rideScale * launchSpeedMultiplier, -maximumRideSpeed, maximumRideSpeed);
        savedFallVelocity = Vector3.zero;
        savedAngularVelocity = Vector3.zero;

        isRiding = false;
        isPaused = false;
        hasFallen = false;
        hasStopped = false;
        hasCrashed = false;

        loggedMovement = false;
        loggedStall = false;
        ApplyCartPose(position, tangent, up, true);
        preparedSpline = spline;

        Debug.Log($"CoasterMovement: Prepared '{track.name}' ({spline.Count} knots, {trackLength:F2} m, closed={isClosedLoop}). Cart at {position}, tangent {tangent}, track scale {track.transform.lossyScale}, cart renderers {cartRenderers.Length}.", this);
        return true;
    }

    // SIMULATION CONTROLS

    internal string DescribeActivation()
    {
        var scene = gameObject.scene;
        var parents = new StringBuilder();
        for (Transform ancestor = transform.parent; ancestor != null; ancestor = ancestor.parent)
        {
            if (parents.Length > 0)
                parents.Append(" -> ");

            GameObject parentObject = ancestor.gameObject;
            parents.Append($"{parentObject.name} (activeSelf={parentObject.activeSelf}, activeInHierarchy={parentObject.activeInHierarchy})");
        }

        string sceneName = scene.IsValid() ? scene.name : "<no scene>";
        string parentStatus = parents.Length == 0 ? "<root>" : parents.ToString();
        return $"cart='{gameObject.name}', instance ID={gameObject.GetInstanceID()}, scene='{sceneName}', " +
            $"activeSelf={gameObject.activeSelf}, activeInHierarchy={gameObject.activeInHierarchy}, " +
            $"enabled={enabled}, parents={parentStatus}";
    }

    [ContextMenu("Start Ride")]
    public void StartRide()
    {
        if (!isActiveAndEnabled)
        {
            Debug.LogWarning($"CoasterMovement: Start blocked. {DescribeActivation()}.", this);
            return;
        }

        if (hasCrashed || hasFallen || hasStopped)
        {
            RestartRide();
            return;
        }

        if (isRiding && IsPrepared())
        {
            if (isPaused)
                ResumeRide();

            return;
        }

        if (!IsPrepared() && !PrepareRide())
            return;

        isRiding = true;
        isPaused = false;

        Debug.Log($"CoasterMovement: Ride started at {currentSpeed:F2} m/s (time scale {Time.timeScale:G}).", this);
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
            cartRigidbody.useGravity = rideScale == 1f;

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
        if (!isActiveAndEnabled || !PrepareRide())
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

        if (!IsPrepared())
        {
            StopRide("CoasterMovement: The prepared spline was removed or replaced during the ride.");
            return;
        }

        if (!TryEvaluateTrack(GetTrackT(distanceTravelled), out _, out float3 tangent, out _))
        {
            StopRide("CoasterMovement: Ride stopped after an invalid spline sample.");
            return;
        }

        Vector3 direction = math.normalize(tangent);

        float gravityAcceleration =
            -gravity * direction.y * rideScale;

        currentSpeed +=
            gravityAcceleration * Time.deltaTime;

        currentSpeed = Mathf.MoveTowards(
            currentSpeed,
            0f,
            friction * rideScale * Time.deltaTime
        );

        currentSpeed = Mathf.Clamp(currentSpeed, -maximumRideSpeed, maximumRideSpeed);

        float nextDistance =
            distanceTravelled +
            currentSpeed * Time.deltaTime;

        float previousDistance = distanceTravelled;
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

            if (UpdateCartTransform(0f, true))
                StopRide("Closed loop completed!");
            else
                StopRide("CoasterMovement: Could not return the cart to the station.");
            return;
        }

        Vector3 previousPosition = transform.position;
        if (!UpdateCartTransform(distanceTravelled, false))
        {
            StopRide("CoasterMovement: Ride stopped after an invalid cart pose.");
            return;
        }

        bool positionChanged = (transform.position - previousPosition).sqrMagnitude > 0f;
        if (!loggedMovement && positionChanged)
        {
            loggedMovement = true;
            Debug.Log($"CoasterMovement: Cart moved from {previousPosition.ToString("F4")} to {transform.position.ToString("F4")} at distance {distanceTravelled:F3} m (speed {currentSpeed:F2} m/s).", this);
        }

        if (!loggedStall && !positionChanged)
        {
            loggedStall = true;
            Debug.LogWarning($"CoasterMovement: Cart position stayed at {transform.position.ToString("F4")} (distance {previousDistance:F4} to {distanceTravelled:F4} m, speed {currentSpeed:F2} m/s, deltaTime {Time.deltaTime:G}, tangent Y {direction.y:F3}).", this);
        }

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
        out float crossedGap,
        float distanceScale = 1f)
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

        foreach (float originalDistance in gaps)
        {
            float gap = originalDistance * distanceScale;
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
        // SplineContainer evaluates normalized arc length in world space for
        // non-uniform scale. Under uniform scale the normalized ratio is unchanged.
        return Mathf.Clamp01(distance / trackLength);
    }

    // CART POSITION AND BANKING

    bool TryEvaluateTrack(float t, out float3 position, out float3 tangent, out float3 up)
    {
        bool evaluated = track.Evaluate(t, out position, out tangent, out up);
        if (evaluated && math.all(math.isfinite(position)) && math.all(math.isfinite(tangent)))
        {
            // Linear knots can have a zero derivative exactly at a knot.
            if (math.lengthsq(tangent) == 0f)
            {
                float nearbyT = t < 1f ? Mathf.Min(t + 0.0001f, 1f) : t - 0.0001f;
                tangent = track.EvaluateTangent(nearbyT);
            }

            float magnitudeSquared = math.lengthsq(tangent);
            if (math.isfinite(magnitudeSquared) && magnitudeSquared > 0f)
                return true;
        }

        Debug.LogError($"CoasterMovement: Invalid world spline sample on '{track.name}' at t={t:G} (position {position}, tangent {tangent}).", this);
        return false;
    }

    bool UpdateCartTransform(float distance, bool instantRotation)
    {
        if (!TryEvaluateTrack(GetTrackT(distance), out float3 position, out float3 tangent, out float3 up))
            return false;

        ApplyCartPose(position, tangent, up, instantRotation);
        return true;
    }

    void ApplyCartPose(Vector3 position, float3 tangent, Vector3 splineUp, bool instantRotation)
    {
        transform.position = position;
        Vector3 forward = math.normalize(tangent);

        if (currentSpeed < 0f)
            forward = -forward;

        Vector3 up = Vector3.up;

        if (followTrackBanking && math.all(math.isfinite((float3)splineUp)) && splineUp.sqrMagnitude > 0.0001f)
            up = splineUp.normalized;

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

        if (!TryEvaluateTrack(GetTrackT(distanceTravelled), out float3 position, out float3 tangent, out float3 up))
        {
            StopRide("CoasterMovement: Could not evaluate the pose at the track gap.");
            return;
        }

        ApplyCartPose(position, tangent, up, true);
        float approachDistance = gapDistance - Mathf.Sign(currentSpeed) * (0.002f * rideScale);
        if (TryEvaluateTrack(GetTrackT(approachDistance), out _, out float3 approachTangent, out _))
            tangent = approachTangent;
        ReleaseCart((Vector3)math.normalize(tangent) * currentSpeed);
    }

    void ReleaseCart(Vector3 releaseVelocity)
    {
        if (hasFallen || cartRigidbody == null)
            return;

        hasFallen = true;
        isRiding = false;
        isPaused = false;

        cartRigidbody.isKinematic = false;
        cartRigidbody.useGravity = rideScale == 1f;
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

        if (impactSpeed < crashSpeedThreshold * rideScale)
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

            if (rideScale != 1f)
            {
                effect.transform.localScale *= rideScale;
                foreach (ParticleSystem particles in effect.GetComponentsInChildren<ParticleSystem>(true))
                {
                    var main = particles.main;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                }
            }

            activeCrashEffect = effect;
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
