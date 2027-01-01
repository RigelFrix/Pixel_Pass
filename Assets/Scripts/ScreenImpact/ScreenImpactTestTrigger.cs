using UnityEngine;
using UnityEngine.InputSystem;
using EtherealStar.Diagnostics;

namespace EtherealStar.ScreenImpact
{
    /// <summary>
    /// Play Mode helper: fires a Screen Impact preset centered on Impact Center.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Screen Impact/Test Trigger")]
    public sealed class ScreenImpactTestTrigger : MonoBehaviour
    {
        [SerializeField] private ScreenImpactPreset preset;
        [SerializeField] private ScreenImpactDirector director;

        [Tooltip("Distort epicenter transform. Defaults to this object. Use Local Offset if the pivot is at the feet.")]
        [SerializeField] private Transform impactCenter;

        [Tooltip("Local-space offset from Impact Center (raise Y to move epicenter from feet toward chest).")]
        [SerializeField] private Vector3 impactCenterLocalOffset;

        [SerializeField] private Key fireKey = Key.G;

        [Tooltip("Dumps a pasteable state report to Console + Dev Log. None to disable.")]
        [SerializeField] private Key diagnosticsKey = Key.H;

        private void Awake()
        {
            if (impactCenter == null)
                impactCenter = transform;

            if (director == null)
                director = FindAnyObjectByType<ScreenImpactDirector>();
        }

        private void Update()
        {
            if (Keyboard.current == null)
                return;

            if (diagnosticsKey != Key.None && Keyboard.current[diagnosticsKey].wasPressedThisFrame)
                ScreenImpactDiagnostics.LogReport("manual");

            if (Keyboard.current[fireKey].wasPressedThisFrame)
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

            Transform center = impactCenter != null ? impactCenter : transform;
            ScreenImpactDiagnostics.NoteFire();
            DevLog.Action("ScreenImpact", "Fire", $"preset={(preset != null ? preset.name : "null")} center={center.name}");
            director.Play(preset, center, impactCenterLocalOffset);
        }
    }
}
