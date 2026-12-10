using UnityEngine;

/// <summary>
/// Scales managed track geometry around the first placement surface. Ride timing is kept
/// proportional: world distances, speeds and accelerations all use the same multiplier.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(TrackBuilderManager))]
public class TrackScaleManager : MonoBehaviour
{
    public enum Preset { Miniature, Medium, Original }

    [SerializeField, Min(0.05f)] private float miniatureScale = 0.25f;
    [SerializeField, Min(0.05f)] private float mediumScale = 0.5f;
    [SerializeField] private Preset desktopStart = Preset.Original;
    [SerializeField] private Preset questStart = Preset.Miniature;

    private TrackBuilderManager builder;
    private CoasterTrackBridge bridge;
    private TrackSplineGenerator splineGenerator;

    public float CurrentScale => builder != null ? builder.WorldScale : 1f;
    public bool CanChangeScale => builder != null && builder.IsBuildModeActive && !builder.IsMovingPiece &&
        (bridge == null || (!bridge.IsRideMode && !bridge.IsImmersiveRide));

    private void Awake()
    {
        builder = GetComponent<TrackBuilderManager>();
        bridge = GetComponent<CoasterTrackBridge>();
        splineGenerator = GetComponent<TrackSplineGenerator>();
    }

    private void Start()
    {
        TrySetPreset(Application.platform == RuntimePlatform.Android ? questStart : desktopStart);
    }

    public float GetPresetScale(Preset preset)
    {
        switch (preset)
        {
            case Preset.Miniature: return miniatureScale;
            case Preset.Medium: return mediumScale;
            default: return 1f;
        }
    }

    public bool TrySetPreset(Preset preset) => TrySetScale(GetPresetScale(preset));

    public bool TrySetScale(float scale)
    {
        return CanChangeScale && ApplyScale(scale, true);
    }

    internal bool ApplyImmersiveScale(float scale)
    {
        return bridge != null && bridge.IsImmersiveRide && !bridge.IsRideMode &&
            builder.IsBuildModeActive && !builder.IsMovingPiece && ApplyScale(scale, false);
    }

    private bool ApplyScale(float scale, bool refreshSpline)
    {
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale < 0.05f)
            return false;

        builder.ApplyGeometryScale(scale);
        if (bridge != null)
            bridge.ApplyCartScale(scale);
        if (refreshSpline && splineGenerator != null && splineGenerator.totalTrackLength > 0f)
            splineGenerator.GenerateTrackSpline();
        return true;
    }
}
