
using UnityEngine;
using UnityEngine.InputSystem;

public class MobileCameraController : MonoBehaviour
{
    [Header("Camera Settings")]
    public float zoomSpeed = 0.015f;
    public float panSpeed = 0.01f;
    public float rotationSpeed = 0.2f;

    public float minHeight = 1.5f;
    public float maxHeight = 30f;

    private Vector3 originalPosition;
    private Quaternion originalRotation;

    private Vector2 previousTouch1;
    private Vector2 previousTouch2;

    private bool gestureActive;

    public static bool IsNavigating { get; private set; }

    void Start()
    {
        originalPosition = transform.position;
        originalRotation = transform.rotation;
    }

    void Update()
    {
        IsNavigating = false;

        HandleTouch();
        HandleMouse();
    }

    void HandleTouch()
    {
        Touchscreen screen = Touchscreen.current;

        if (screen == null)
            return;

        int activeTouches = 0;

        Vector2 touch1 = Vector2.zero;
        Vector2 touch2 = Vector2.zero;

        foreach (var touch in screen.touches)
        {
            if (!touch.press.isPressed)
                continue;

            if (activeTouches == 0)
                touch1 = touch.position.ReadValue();
            else if (activeTouches == 1)
                touch2 = touch.position.ReadValue();

            activeTouches++;
        }

        if (activeTouches < 2)
        {
            gestureActive = false;
            return;
        }

        IsNavigating = true;

        if (!gestureActive)
        {
            previousTouch1 = touch1;
            previousTouch2 = touch2;
            gestureActive = true;
            return;
        }

        // Pinch zoom.

        float previousDistance =
            Vector2.Distance(previousTouch1, previousTouch2);

        float currentDistance =
            Vector2.Distance(touch1, touch2);

        float pinchDelta =
            currentDistance - previousDistance;

        Zoom(pinchDelta * zoomSpeed);

        // Two-finger pan.

        Vector2 previousCenter =
            (previousTouch1 + previousTouch2) * 0.5f;

        Vector2 currentCenter =
            (touch1 + touch2) * 0.5f;

        Pan(currentCenter - previousCenter);

        // Two-finger rotation.

        Vector2 previousDirection =
            previousTouch2 - previousTouch1;

        Vector2 currentDirection =
            touch2 - touch1;

        float angle = Vector2.SignedAngle(
            previousDirection,
            currentDirection
        );

        RotateCamera(angle);

        previousTouch1 = touch1;
        previousTouch2 = touch2;
    }

    void HandleMouse()
    {
        if (IsNavigating)
            return;

        Mouse mouse = Mouse.current;

        if (mouse == null)
            return;

        float scroll = mouse.scroll.ReadValue().y;

        if (Mathf.Abs(scroll) > 0.01f)
        {
            IsNavigating = true;
            Zoom(scroll * zoomSpeed);
        }

        if (mouse.middleButton.isPressed)
        {
            IsNavigating = true;
            Pan(mouse.delta.ReadValue());
        }

        if (mouse.rightButton.isPressed)
        {
            IsNavigating = true;

            RotateCamera(
                mouse.delta.ReadValue().x * rotationSpeed
            );
        }
    }

    void Zoom(float amount)
    {
        Vector3 position =
            transform.position + transform.forward * amount;

        position.y = Mathf.Clamp(
            position.y,
            minHeight,
            maxHeight
        );

        transform.position = position;
    }

    void Pan(Vector2 delta)
    {
        Vector3 right = transform.right;

        Vector3 forward = Vector3.ProjectOnPlane(
            transform.forward,
            Vector3.up
        ).normalized;

        transform.position -=
            right * delta.x * panSpeed;

        transform.position -=
            forward * delta.y * panSpeed;
    }

    void RotateCamera(float angle)
    {
        Plane ground = new Plane(
            Vector3.up,
            Vector3.zero
        );

        Ray ray = new Ray(
            transform.position,
            transform.forward
        );

        if (ground.Raycast(ray, out float distance))
        {
            Vector3 pivot = ray.GetPoint(distance);

            transform.RotateAround(
                pivot,
                Vector3.up,
                angle
            );
        }
    }

    public void ResetCamera()
    {
        transform.position = originalPosition;
        transform.rotation = originalRotation;
    }

    void OnDisable()
    {
        IsNavigating = false;
    }
}
