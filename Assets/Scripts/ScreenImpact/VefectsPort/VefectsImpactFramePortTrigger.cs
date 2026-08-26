using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Play Mode: fire the ground-up Vefects Advanced port (default key G).
/// Use F for your Screen Impact preset — A/B without mixing.
/// Press H anytime to dump a pasteable diagnostic report to the Console (+ clipboard).
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Camera/Vefects Impact Frame Port Trigger")]
public sealed class VefectsImpactFramePortTrigger : MonoBehaviour
{
    [SerializeField] private VefectsImpactFramePortDriver driver;
    [SerializeField] private Transform impactCenter;
    [SerializeField] private Vector3 impactCenterLocalOffset;
    [SerializeField] private Key fireKey = Key.G;
    [SerializeField] private Key diagnosticsKey = Key.H;

    [Tooltip("If on, stops Screen Impact when firing the Vefects port so A/B stays clean.")]
    [SerializeField] private bool muteScreenImpact = true;

    [Tooltip("Log + clipboard dump on every Fire (and on H). Paste the block into chat.")]
    [SerializeField] private bool autoDiagnosticsOnFire = true;

    [Tooltip("Also dump at ~peak (0.2s) and mid (0.5s) so a bad retrigger is caught mid-effect.")]
    [SerializeField] private bool autoDiagnosticsMidPlay = true;

    private Coroutine midPlayRoutine;

    private void Awake()
    {
        if (impactCenter == null)
            impactCenter = transform;
        if (driver == null)
            driver = GetComponent<VefectsImpactFramePortDriver>()
                     ?? FindAnyObjectByType<VefectsImpactFramePortDriver>();
    }

    private void Update()
    {
        if (Keyboard.current == null)
            return;

        if (Keyboard.current[diagnosticsKey].wasPressedThisFrame)
            DumpDiagnostics("manual-H");

        if (Keyboard.current[fireKey].wasPressedThisFrame)
            Fire();
    }

    [ContextMenu("Fire Vefects Port")]
    public void Fire()
    {
        if (driver == null)
        {
            driver = VefectsImpactFramePortDriver.Active != null
                ? VefectsImpactFramePortDriver.Active
                : GetComponent<VefectsImpactFramePortDriver>()
                  ?? FindAnyObjectByType<VefectsImpactFramePortDriver>();
        }

        if (driver == null)
        {
            Debug.LogWarning("VefectsImpactFramePortTrigger: add VefectsImpactFramePortDriver to the scene.", this);
            DumpDiagnostics("fire-failed-no-driver");
            return;
        }

        if (muteScreenImpact)
        {
            ScreenImpactDirector screen = ScreenImpactDirector.Active;
            if (screen != null)
                screen.Stop();
        }

        Transform center = impactCenter != null ? impactCenter : transform;
        ScreenImpactDiagnostics.NoteFire();
        VefectsImpactFramePortFeature.ResetTelemetry();
        DevLog.Action("VefectsPort", "Fire", $"gen→{driver.PlayGeneration + 1} center={center.name} muteSI={muteScreenImpact}");
        driver.Play(center, impactCenterLocalOffset);
        DevLog.Event("VefectsPort", "Play", $"gen={driver.PlayGeneration} duration={driver.Duration:F2}");

        if (autoDiagnosticsOnFire)
            DumpDiagnostics($"fire gen={driver.PlayGeneration}");

        if (autoDiagnosticsMidPlay)
        {
            if (midPlayRoutine != null)
                StopCoroutine(midPlayRoutine);
            midPlayRoutine = StartCoroutine(MidPlayDumps(driver.PlayGeneration));
        }
    }

    [ContextMenu("Dump Diagnostics")]
    public void DumpDiagnosticsManual()
    {
        DumpDiagnostics("context-menu");
    }

    private System.Collections.IEnumerator MidPlayDumps(int generation)
    {
        yield return new WaitForSecondsRealtime(0.2f);
        if (driver != null && driver.IsPlaying && driver.PlayGeneration == generation)
            DumpDiagnostics($"peak gen={generation} t={driver.Elapsed:F2}", copyToClipboard: false);

        yield return new WaitForSecondsRealtime(0.3f);
        if (driver != null && driver.IsPlaying && driver.PlayGeneration == generation)
            DumpDiagnostics($"mid gen={generation} t={driver.Elapsed:F2}", copyToClipboard: false);

        midPlayRoutine = null;
    }

    private void DumpDiagnostics(string reason, bool copyToClipboard = true)
    {
        ScreenImpactDiagnostics.LogReport(reason, driver, copyToClipboard);
    }
}
