using System.Collections.Generic;
using UnityEngine;

namespace Stylized.Vfx
{
    /// <summary>
    /// Decoupled Perfect Dodge VFX coordinator attached alongside Niko's locomotion controller.
    /// Listens to confirmed Perfect Dodge events (never ordinary dodges) and dispatches them to
    /// independently configurable <see cref="IPerfectDodgeVfxModule"/> layers (afterimage +
    /// directional speed lines by default, with clean extension hooks for future effects).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(220)]
    [AddComponentMenu("Niko/Perfect Dodge VFX Director")]
    public sealed class PerfectDodgeVfxDirector : MonoBehaviour
    {
        [Header("Configuration")]
        [Tooltip("Editable Perfect Dodge VFX settings asset (Create -> Niko -> Perfect Dodge VFX Config). Uses runtime defaults if empty.")]
        [SerializeField] private PerfectDodgeVfxConfig config;

        [Header("Master Switch")]
        [SerializeField] private bool enableVfx = true;

        private readonly List<IPerfectDodgeVfxModule> modules = new(5);
        private PerfectDodgeVfxConfig runtimeFallbackConfig;
        private PerfectDodgeAfterimageModule afterimageModule;
        private PerfectDodgeCharacterSmearModule characterSmearModule;
        private PerfectDodgeSpeedLineModule speedLineModule;
        private PerfectDodgeSmokeBurstModule smokeBurstModule;
        private bool initialized;

        public PerfectDodgeVfxConfig Config => config != null ? config : EnsureRuntimeFallbackConfig();
        public PerfectDodgeAfterimageModule AfterimageModule => afterimageModule;
        public PerfectDodgeCharacterSmearModule CharacterSmearModule => characterSmearModule;
        public PerfectDodgeSpeedLineModule SpeedLineModule => speedLineModule;
        public PerfectDodgeSmokeBurstModule SmokeBurstModule => smokeBurstModule;
        public int ActiveAfterimageCount => afterimageModule != null ? afterimageModule.ActiveCount : 0;
        public int ActiveCharacterSmearCount => characterSmearModule != null ? characterSmearModule.ActiveCount : 0;
        public int ActiveSpeedLineBurstCount => speedLineModule != null ? speedLineModule.ActiveCount : 0;
        public int ActiveSmokeBurstCount => smokeBurstModule != null ? smokeBurstModule.ActiveCount : 0;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            ClearAll();
        }

        private void OnDestroy()
        {
            DisposeModules();
            if (runtimeFallbackConfig != null)
            {
                if (Application.isPlaying) Destroy(runtimeFallbackConfig);
                else DestroyImmediate(runtimeFallbackConfig);
                runtimeFallbackConfig = null;
            }
        }

        private void LateUpdate()
        {
            if (!enableVfx || !initialized) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Camera activeCamera = GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null
                ? GameCameraController.Active.DrivenCamera
                : (Camera.main != null ? Camera.main : (Camera.allCamerasCount > 0 ? Camera.allCameras[0] : null));

            StepAndRender(dt, activeCamera);
        }

        /// <summary>
        /// Receives a confirmed Perfect Dodge event and dispatches it to all registered VFX modules.
        /// Bound to <c>NikoLocomotionController.PerfectDodgeConfirmed</c>.
        /// </summary>
        public void HandlePerfectDodge(PerfectDodgeEvent evt)
        {
            if (!enableVfx) return;
            EnsureInitialized();

            for (int i = 0; i < modules.Count; i++)
            {
                modules[i]?.Trigger(evt);
            }

            if (afterimageModule != null)
            {
                DevLog.Action("PerfectDodgeVfx", "Spawn",
                    $"dir={evt.IsDirectional} baked={afterimageModule.LastCapturedBakedCount} static={afterimageModule.LastCapturedStaticCount} mat={afterimageModule.HasRenderMaterial} origin=({evt.OriginPosition.x:F2},{evt.OriginPosition.y:F2},{evt.OriginPosition.z:F2})");
            }
        }

        /// <summary>
        /// Steps and renders all registered modules. Callable directly from EditMode tests with a deterministic dt.
        /// </summary>
        public void StepAndRender(float dt, Camera activeCamera)
        {
            if (!initialized) return;
            int layer = gameObject.layer;
            for (int i = 0; i < modules.Count; i++)
            {
                modules[i]?.TickAndRender(dt, activeCamera, layer);
            }
        }

        /// <summary>Registers an additional custom Perfect Dodge VFX module without modifying dodge controllers.</summary>
        public void RegisterModule(IPerfectDodgeVfxModule module)
        {
            if (module == null) return;
            EnsureInitialized();
            if (!modules.Contains(module))
            {
                modules.Add(module);
            }
        }

        /// <summary>Unregisters a previously registered custom module.</summary>
        public void UnregisterModule(IPerfectDodgeVfxModule module)
        {
            if (module == null) return;
            modules.Remove(module);
        }

        /// <summary>Applies a new configuration asset and rebuilds built-in modules cleanly.</summary>
        public void ApplyConfig(PerfectDodgeVfxConfig newConfig)
        {
            config = newConfig;
            if (initialized)
            {
                DisposeModules();
                initialized = false;
                EnsureInitialized();
            }
        }

        /// <summary>Clears all active pooled afterimages and speed lines immediately (e.g. on arena teleport).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < modules.Count; i++)
            {
                modules[i]?.ClearAll();
            }
        }

        public void EnsureInitialized()
        {
            if (initialized) return;

            PerfectDodgeVfxConfig cfg = Config;
            afterimageModule = new PerfectDodgeAfterimageModule(cfg.afterimage);
            characterSmearModule = new PerfectDodgeCharacterSmearModule(cfg.characterSmear);
            speedLineModule = new PerfectDodgeSpeedLineModule(cfg.speedLines);
            smokeBurstModule = new PerfectDodgeSmokeBurstModule(cfg.smokeBurst);
            modules.Clear();
            modules.Add(afterimageModule);
            modules.Add(characterSmearModule);
            modules.Add(speedLineModule);
            modules.Add(smokeBurstModule);
            initialized = true;
        }

        private void DisposeModules()
        {
            for (int i = 0; i < modules.Count; i++)
            {
                modules[i]?.Dispose();
            }
            modules.Clear();
            afterimageModule = null;
            characterSmearModule = null;
            speedLineModule = null;
            smokeBurstModule = null;
        }

        private PerfectDodgeVfxConfig EnsureRuntimeFallbackConfig()
        {
            if (runtimeFallbackConfig == null)
            {
                runtimeFallbackConfig = ScriptableObject.CreateInstance<PerfectDodgeVfxConfig>();
                runtimeFallbackConfig.name = "RuntimeDefaultPerfectDodgeVfxConfig";
            }
            return runtimeFallbackConfig;
        }
    }
}
