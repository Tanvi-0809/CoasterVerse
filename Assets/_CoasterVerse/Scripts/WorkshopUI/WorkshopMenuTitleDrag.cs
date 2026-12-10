using UnityEngine;

[DisallowMultipleComponent]
public class WorkshopMenuTitleDrag : MonoBehaviour
{
    private WorkshopMenu menu;
    private Plane dragPlane;
    private bool dragging;

    private void Awake() => menu = GetComponentInParent<WorkshopMenu>();

    public bool BeginDrag(Camera camera, Vector2 screenPosition)
    {
        if (camera == null || dragging)
            return false;

        dragPlane = new Plane(camera.transform.forward, menu.transform.position);
        dragging = TryGetGrabPose(camera, screenPosition, out Pose pose) && menu.BeginGrab(pose);
        return dragging;
    }

    public void Drag(Camera camera, Vector2 screenPosition)
    {
        if (dragging && TryGetGrabPose(camera, screenPosition, out Pose pose))
            menu.UpdateGrab(pose);
    }

    public void EndDrag()
    {
        if (!dragging)
            return;

        dragging = false;
        menu.EndGrab();
    }

    private void OnDisable() => EndDrag();

    private bool TryGetGrabPose(Camera camera, Vector2 screenPosition, out Pose pose)
    {
        pose = default;
        if (camera == null)
            return false;

        Ray ray = camera.ScreenPointToRay(screenPosition);
        if (!dragPlane.Raycast(ray, out float distance))
            return false;

        pose = new Pose(ray.GetPoint(distance), Quaternion.identity);
        return true;
    }
}
