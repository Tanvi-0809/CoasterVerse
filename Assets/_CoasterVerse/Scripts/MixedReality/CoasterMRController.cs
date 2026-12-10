
using UnityEngine;
using UnityEngine.XR;

public class CoasterMRController : MonoBehaviour
{
    [Header("Track Builder")]
    public TrackBuilderManager trackBuilder;

    [Header("Coaster Bridge")]
    public CoasterTrackBridge coasterBridge;

    [Header("Meta XR Tracking")]
    public Transform trackingSpace;

    [Header("Controller Ray")]
    public float rayDistance = 10f;

    private InputDevice rightController;
    private InputDevice leftController;

    private bool triggerPressed;
    private bool wasTriggerPressed;

    private bool primaryButtonPressed;
    private bool wasPrimaryButtonPressed;

    private bool secondaryButtonPressed;
    private bool wasSecondaryButtonPressed;

    private bool gripPressed;
    private bool wasGripPressed;

    private bool thumbstickPressed;
    private bool wasThumbstickPressed;

    private bool leftTriggerPressed;
    private bool wasLeftTriggerPressed;

    private bool leftPrimaryPressed;
    private bool wasLeftPrimaryPressed;

    private bool leftSecondaryPressed;
    private bool wasLeftSecondaryPressed;

    private bool isHoldingPiece;
    private TrackPiece targetedPiece;

    private void Update()
    {
        if (!rightController.isValid)
        {
            rightController =
                InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        }

        if (!leftController.isValid)
        {
            leftController =
                InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        }

        if (rightController.isValid)
        {
            UpdateRightController();
        }

        if (leftController.isValid)
        {
            UpdateLeftController();
        }
    }

    private void UpdateRightController()
    {
        rightController.TryGetFeatureValue(
            CommonUsages.triggerButton, out triggerPressed);

        rightController.TryGetFeatureValue(
            CommonUsages.gripButton, out gripPressed);

        rightController.TryGetFeatureValue(
            CommonUsages.primaryButton, out primaryButtonPressed);

        rightController.TryGetFeatureValue(
            CommonUsages.secondaryButton, out secondaryButtonPressed);

        rightController.TryGetFeatureValue(
            CommonUsages.primary2DAxisClick, out thumbstickPressed);

        UpdateControllerRay();

        // Right trigger: place a track piece.
        if (triggerPressed && !wasTriggerPressed && !isHoldingPiece)
        {
            if (trackBuilder != null)
            {
                trackBuilder.ConfirmPlacement();
            }
        }

        // Right A button: rotate preview clockwise.
        if (primaryButtonPressed && !wasPrimaryButtonPressed)
        {
            if (trackBuilder != null)
            {
                trackBuilder.RotatePreview(1f);
            }
        }

        // Right B button: rotate preview in the opposite direction.
        if (secondaryButtonPressed && !wasSecondaryButtonPressed)
        {
            if (trackBuilder != null)
            {
                trackBuilder.RotatePreview(-1f);
            }
        }

        // Right grip: pick up the targeted track piece.
        if (gripPressed && !wasGripPressed)
        {
            if (trackBuilder != null && targetedPiece != null)
            {
                trackBuilder.PickUpPiece(targetedPiece);
                isHoldingPiece = true;
            }
        }

        // Release grip: confirm the moved piece's placement.
        if (!gripPressed && wasGripPressed && isHoldingPiece)
        {
            if (trackBuilder != null)
            {
                trackBuilder.ConfirmPlacement();
            }

            isHoldingPiece = false;
        }

        // Right thumbstick click: delete targeted piece.
        if (thumbstickPressed && !wasThumbstickPressed)
        {
            if (trackBuilder != null && targetedPiece != null)
            {
                trackBuilder.DeletePiece(targetedPiece);
                targetedPiece = null;
            }
        }

        wasTriggerPressed = triggerPressed;
        wasPrimaryButtonPressed = primaryButtonPressed;
        wasSecondaryButtonPressed = secondaryButtonPressed;
        wasGripPressed = gripPressed;
        wasThumbstickPressed = thumbstickPressed;
    }

    private void UpdateLeftController()
    {
        leftController.TryGetFeatureValue(
            CommonUsages.triggerButton, out leftTriggerPressed);

        leftController.TryGetFeatureValue(
            CommonUsages.primaryButton, out leftPrimaryPressed);

        leftController.TryGetFeatureValue(
            CommonUsages.secondaryButton, out leftSecondaryPressed);

        // Left trigger: build the coaster and start the ride.
        if (leftTriggerPressed && !wasLeftTriggerPressed)
        {
            if (coasterBridge != null)
            {
                coasterBridge.BuildAndStartRide();
            }
        }

        // Left X button: pause or resume the ride.
        if (leftPrimaryPressed && !wasLeftPrimaryPressed)
        {
            if (coasterBridge != null)
            {
                coasterBridge.TogglePauseRide();
            }
        }

        // Left Y button: restart the ride.
        if (leftSecondaryPressed && !wasLeftSecondaryPressed)
        {
            if (coasterBridge != null)
            {
                coasterBridge.RestartRide();
            }
        }

        wasLeftTriggerPressed = leftTriggerPressed;
        wasLeftPrimaryPressed = leftPrimaryPressed;
        wasLeftSecondaryPressed = leftSecondaryPressed;
    }

    private void UpdateControllerRay()
    {
        if (trackBuilder == null || trackingSpace == null)
        {
            return;
        }

        if (!rightController.TryGetFeatureValue(
            CommonUsages.devicePosition, out Vector3 localPosition))
        {
            return;
        }

        if (!rightController.TryGetFeatureValue(
            CommonUsages.deviceRotation, out Quaternion localRotation))
        {
            return;
        }

        // Convert controller pose from tracking space to world space.
        Vector3 worldPosition =
            trackingSpace.TransformPoint(localPosition);

        Quaternion worldRotation =
            trackingSpace.rotation * localRotation;

        Ray aimRay = new Ray(
            worldPosition,
            worldRotation * Vector3.forward
        );

        Debug.DrawRay(
            aimRay.origin,
            aimRay.direction * rayDistance,
            Color.green
        );

        if (Physics.Raycast(
            aimRay,
            out RaycastHit hit,
            rayDistance,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            targetedPiece =
                hit.collider.GetComponentInParent<TrackPiece>();

            trackBuilder.UpdatePreviewPose(
                aimRay,
                hit.point,
                hit.normal,
                true
            );
        }
        else
        {
            targetedPiece = null;

            trackBuilder.UpdatePreviewPose(
                aimRay,
                Vector3.zero,
                Vector3.up,
                false
            );
        }
    }
}
