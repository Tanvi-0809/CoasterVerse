
using UnityEngine;
using UnityEngine.Splines;

public class CoasterMovement : MonoBehaviour
{
    public SplineContainer track;

    [Header("Roller Coaster Physics")]
    public float initialSpeed = 12f;
    public float gravity = 9.81f;
    public float friction = 0.25f;

    private float currentSpeed;
    private float distanceTravelled;

    void Start()
    {
        currentSpeed = initialSpeed;
        distanceTravelled = 0f;

        if (track != null)
        {
            transform.position = track.EvaluatePosition(0f);
        }
    }

    void Update()
    {
        if (track == null) return;

        float trackLength = track.CalculateLength();
        if (trackLength <= 0f) return;

        float t = SplineUtility.GetNormalizedInterpolation(
         track.Spline,
         distanceTravelled,
         PathIndexUnit.Distance
         );

        Vector3 direction = track.EvaluateTangent(t);

        if (direction.sqrMagnitude < 0.0001f) return;

        direction.Normalize();

        // Gravity accelerates downhill and slows uphill
        float gravityAcceleration = -gravity * direction.y;

        // Friction always opposes forward movement
        float acceleration = gravityAcceleration - friction;

        currentSpeed += acceleration * Time.deltaTime;
        currentSpeed = Mathf.Max(0f, currentSpeed);

        // Move along the track
        distanceTravelled += currentSpeed * Time.deltaTime;
        distanceTravelled = Mathf.Min(distanceTravelled, trackLength);

        t = SplineUtility.GetNormalizedInterpolation(
            track.Spline,
            distanceTravelled,
            PathIndexUnit.Distance
        );

        transform.position = track.EvaluatePosition(t);

        Vector3 forward = track.EvaluateTangent(t);

        if (forward.sqrMagnitude > 0.0001f)
        {
            transform.rotation = Quaternion.LookRotation(
                forward.normalized,
                Vector3.up
            );
        }

        // Stop at the end
        if (distanceTravelled >= trackLength)
        {
            currentSpeed = 0f;
            enabled = false;
        }
    }
}
