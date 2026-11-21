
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
    public bool enableTestGap = true;
    public float gapDistance = 19f;

    [Header("Crash Settings")]
    public float crashSpeedThreshold = 2f;
    public ParticleSystem crashVFX;

    private float currentSpeed;
    private float distanceTravelled;
    private float trackLength;

    private Rigidbody cartRigidbody;
    private bool hasFallen = false;
    private bool hasStopped = false;
    private bool hasCrashed = false;

    void Start()
    {
        cartRigidbody = GetComponent<Rigidbody>();

        cartRigidbody.isKinematic = true;
        cartRigidbody.useGravity = true;

        currentSpeed = initialSpeed;
        distanceTravelled = 0f;

        if (track == null)
        {
            Debug.LogError("No track assigned!");
            enabled = false;
            return;
        }

        trackLength = track.CalculateLength();

        if (trackLength <= 0f)
        {
            Debug.LogError("Track has no length!");
            enabled = false;
            return;
        }

        UpdateCartTransform(0f);
    }

    void Update()
    {
        if (hasFallen || hasStopped || hasCrashed)
            return;

        float t = GetTrackT(distanceTravelled);
        Vector3 direction = track.EvaluateTangent(t);

        if (direction.sqrMagnitude < 0.0001f)
            return;

        direction.Normalize();

        float gravityAcceleration = -gravity * direction.y;
        float acceleration = gravityAcceleration - friction;

        currentSpeed += acceleration * Time.deltaTime;
        currentSpeed = Mathf.Max(0f, currentSpeed);

        float nextDistance =
            distanceTravelled + currentSpeed * Time.deltaTime;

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

        float impactSpeed = collision.relativeVelocity.magnitude;

        if (impactSpeed < crashSpeedThreshold)
            return;

        hasCrashed = true;

        Debug.Log(
            "CART CRASHED! Impact speed: " +
            impactSpeed.ToString("F2") + " m/s"
        );

        // Spawn the particle effect at the impact position.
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

        // Remove the cart after the crash.
        Destroy(gameObject);
    }
}
