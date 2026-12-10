
using UnityEngine;
using UnityEngine.Splines;

public class CoasterIntegrationTest : MonoBehaviour
{
    public CoasterMovement cart;
    public SplineContainer testTrack;

    [Header("Integration Test")]
    public float[] gapDistances = { 8f, 19f };
    public bool startAutomatically = true;

    void Start()
    {
        if (cart == null || testTrack == null)
        {
            Debug.LogError(
                "Integration Test: Assign Cart and Test Track!"
            );
            return;
        }

        // Assign the spline to Member 2's cart.
        cart.SetTrack(testTrack);

        // Send gap positions to the cart.
        cart.SetTrackGaps(gapDistances);

        // Begin the simulation.
        if (startAutomatically)
        {
            cart.StartRide();
        }

        Debug.Log("Integration test setup complete!");
    }
}
