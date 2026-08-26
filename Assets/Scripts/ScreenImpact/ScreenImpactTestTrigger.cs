using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Play Mode helper: fires a Screen Impact preset centered on Impact Center.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Camera/Screen Impact Test Trigger")]
public sealed class ScreenImpactTestTrigger : MonoBehaviour
{
    [SerializeField] private ScreenImpactPreset preset;
    [SerializeField] private ScreenImpactDirector director;

    [Tooltip("Distort epicenter transform. Defaults to this object. Use Local Offset if the pivot is at the feet.")]
    [SerializeField] private Transform impactCenter;

    [Tooltip("Local-space offset from Impact Center (raise Y to move epicenter from feet toward chest).")]
    [SerializeField] private Vector3 impactCenterLocalOffset;

    [SerializeField] private Key fireKey = Key.F;

    [Tooltip("If on, stops Vefects Port when firing Screen Impact so A/B stays clean.")]
    [SerializeField] private bool muteVefectsPort = true;

    private void Awake()
    {
        if (impactCenter == null)
            impactCenter = transform;

        if (director == null)
            director = FindAnyObjectByType<ScreenImpactDirector>();
    }

    private void Update()
    {
        if (Keyboard.current == null || !Keyboard.current[fireKey].wasPressedThisFrame)
            return;

        Fire();
    }

    [ContextMenu("Fire Hit Impact")]
    public void Fire()
    {
        if (preset == null)
        {
            Debug.LogWarning("ScreenImpactTestTrigger: assign HitImpact_BWFlash preset.", this);
            return;
        }

        if (director == null)
        {
            director = ScreenImpactDirector.Active != null
                ? ScreenImpactDirector.Active
                : FindAnyObjectByType<ScreenImpactDirector>();
        }

        if (director == null)
        {
            Debug.LogWarning("ScreenImpactTestTrigger: no ScreenImpactDirector in the scene.", this);
            return;
        }

        if (muteVefectsPort)
        {
            VefectsImpactFramePortDriver port = VefectsImpactFramePortDriver.Active;
            if (port != null)
                port.Stop();
        }

        Transform center = impactCenter != null ? impactCenter : transform;
        DevLog.Action("ScreenImpact", "Fire", $"preset={(preset != null ? preset.name : "null")} center={center.name}");
        director.Play(preset, center, impactCenterLocalOffset);
    }
}
