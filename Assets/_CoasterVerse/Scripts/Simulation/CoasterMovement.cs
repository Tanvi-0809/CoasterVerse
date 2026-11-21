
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

    [Header("Track Gap Testing")]
    public bool enableTestGap = false;
    public float gapDistance = 19f;

    [Header("Crash Settings")]
    public float crashSpeedThreshold = 2f;
    public ParticleSystem crashVFX;

    private float currentSpeed;
    private float distanceTravelled;
    private float trackLength;

    private Rigidbody cartRigidbody;

    private bool isRiding = false;
    private bool hasFallen = false;
    private bool hasStopped = false;
    private bool hasCrashed = false;

    void Awake()
    {
        cartRigidbody = GetComponent<Rigidbody>();

        cartRigidbody.isKinematic = true;
        cartRigidbody.useGravity = true;
    }

    void Start()
    {
        // Supports tracks already assigned in the Inspector.
        if (track != null && !isRiding)
        {
            BeginRide();
        }
    }

    // MEMBER 1 INTEGRATION:
    // Call this after generating a new track.
    public void SetTrack(SplineContainer newTrack)
    {
        if (newTrack == null)
        {
            Debug.LogError("Cannot assign a null track!");
            return;
        }

        track = newTrack;
        BeginRide();
    }

    public void BeginRide()
    {
        if (track == null)
        {
            Debug.LogWarning("No track assigned to cart.");
            return;
        }

        trackLength = track.CalculateLength();

        if (trackLength <= 0f)
        {
            Debug.LogWarning("Track is empty or too short.");
            return;
        }

        currentSpeed = initialSpeed;
        distanceTravelled = 0f;

        isRiding = true;
        hasFallen = false;
        hasStopped = false;
        hasCrashed = false;

        if (cartRigidbody == null)
            cartRigidbody = GetComponent<Rigidbody>();

        cartRigidbody.isKinematic = true;
        cartRigidbody.useGravity = true;

        cartRigidbody.linearVelocity = Vector3.zero;
        cartRigidbody.angularVelocity = Vector3.zero;

        UpdateCartTransform(0f);

        Debug.Log("Coaster ride started!");
    }

    void Update()
    {
        if (!isRiding || hasFallen || hasStopped || hasCrashed)
            return;

        float t = GetTrackT(distanceTravelled);

        Vector3 direction = track.EvaluateTangent(t);

        if (direction.sqrMagnitude < 0.0001f)
            return;

        direction.Normalize();

        // Gravity slows uphill and accelerates downhill.
        float gravityAcceleration = -gravity * direction.y;

        // Friction opposes forward movement.
        float acceleration = gravityAcceleration - friction;

        currentSpeed += acceleration * Time.deltaTime;
        currentSpeed = Mathf.Max(0f, currentSpeed);

        float nextDistance =
            distanceTravelled + currentSpeed * Time.deltaTime;

        // Temporary testing gap.
        // Will eventually use Member 1's actual track gaps.
        if (enableTestGap &&
            gapDistance >= 0f &&
            gapDistance < trackLength &&
            nextDistance >= gapDistance)
        {
            distanceTravelled = gapDistance;

            UpdateCartTransform(distanceTravelled);
            ReleaseCart();

            return;
        }

        distanceTravelled = Mathf.Min(
            nextDistance,
            trackLength
        );

        UpdateCartTransform(distanceTravelled);

        if (distanceTravelled >= trackLength)
        {
            currentSpeed = 0f;
            isRiding = false;
            hasStopped = true;

            Debug.Log("Cart reached the end of the track!");
        }
    }

    float GetTrackT(float distance)
    {
        return SplineUtility.GetNormalizedInterpolation(
            track.Spline,
            Mathf.Clamp(distance, 0f, trackLength),
            PathIndexUnit.Distance
        );
    }

    void UpdateCartTransform(float distance)
    {
        float t = GetTrackT(distance);

        Vector3 position = track.EvaluatePosition(t);
        Vector3 direction = track.EvaluateTangent(t);

        transform.position = position;

        if (direction.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(
                direction.normalized,
                Vector3.up
            );
        }
    }

    void ReleaseCart()
    {
        if (cartRigidbody == null || hasFallen)
            return;

        hasFallen = true;
        isRiding = false;

        float t = GetTrackT(distanceTravelled);
        Vector3 direction = track.EvaluateTangent(t);

        if (direction.sqrMagnitude < 0.0001f)
            direction = transform.forward;

        Vector3 releaseVelocity =
            direction.normalized * currentSpeed;

        cartRigidbody.isKinematic = false;
        cartRigidbody.useGravity = true;
        cartRigidbody.linearVelocity = releaseVelocity;

        Debug.Log("Cart left the track!");
    }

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

        Destroy(gameObject);
    }

    // Other systems can read the cart's current state.
    public float GetCurrentSpeed()
    {
        return currentSpeed;
    }

    public bool IsRiding()
    {
        return isRiding;
    }

    public bool HasCrashed()
    {
        return hasCrashed;
    }
}
