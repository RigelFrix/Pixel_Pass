using UnityEngine;
using UnityEngine.Rendering;

namespace PixelPass
{
    /// <summary>
    /// Owns the art-scale contract for the pixelated look: how many world units one
    /// rendered pixel covers, how large the low resolution grid is, and where the
    /// camera is allowed to sit.
    ///
    /// The grid is always upscaled by a whole number so every pixel block covers the
    /// same count of screen pixels, and the camera is quantized onto the grid so world
    /// detail stops crawling between blocks. The fractional part the quantization threw
    /// away is handed to the pixelation pass, which shifts the upscaled image by it so
    /// motion still reads as smooth instead of stepping a whole block at a time.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(-500)]
    [AddComponentMenu("PixelPass/Pixel Perfect Grid")]
    public sealed class PixelPerfectGrid : MonoBehaviour
    {
        [Header("Art Scale")]
        [Min(1f)]
        [Tooltip("Rendered pixels per world unit. This is the single source of truth for how large the art reads. " +
                 "Every display resolution keeps this identical, so a model is always the same number of pixels tall.")]
        [SerializeField] private float pixelsPerUnit = 32f;

        [Header("Grid")]
        [Min(16)]
        [Tooltip("Target height of the low resolution grid. The real grid is sized to the nearest whole upscale " +
                 "factor around this value, so 360 lands exactly at 720p, 1080p, 1440p and 2160p.")]
        [SerializeField] private int referencePixelHeight = 360;

        [Min(1)]
        [Tooltip("Upper bound on the upscale factor, which also bounds how small the grid can get on very tall displays.")]
        [SerializeField] private int maxUpscaleFactor = 16;

        [Header("Stability")]
        [Tooltip("Quantizes the camera onto whole grid pixels. This is what stops edges from crawling while the camera moves.")]
        [SerializeField] private bool snapCameraToGrid = true;

        [Tooltip("Feeds the discarded sub-pixel remainder to the pixelation pass so snapped camera motion still looks smooth. " +
                 "Turn off to see the raw snapping.")]
        [SerializeField] private bool smoothSubPixelMotion = true;

        [Tooltip("Drives the camera's orthographic size from the grid so the art scale never drifts. " +
                 "Turn off only if another system owns the zoom.")]
        [SerializeField] private bool driveOrthographicSize = true;

        [Header("Zoom")]
        [Range(0.25f, 3f)]
        [Tooltip("Minimum gameplay zoom. Below 1 zooms in (less world on screen). Pixel chunk size on screen stays fixed.")]
        [SerializeField] private float minZoomMultiplier = 0.5f;
        [Range(0.25f, 3f)]
        [Tooltip("Maximum gameplay zoom. Above 1 zooms out (more world on screen). Pixel chunk size on screen stays fixed.")]
        [SerializeField] private float maxZoomMultiplier = 2f;
        [Range(0.25f, 3f)]
        [Tooltip("Default camera coverage multiplier. 1 = authored framing; use CameraZoomController for gameplay zoom.")]
        [SerializeField] private float zoomMultiplier = 1f;

        private Camera targetCamera;
        private float runtimeZoomMultiplier = 1f;

        /// <summary>Most recently enabled grid. The render feature reads the active grid through this.</summary>
        public static PixelPerfectGrid Active { get; private set; }

        public Camera TargetCamera => targetCamera;

        /// <summary>Width of the low resolution buffer, in grid pixels.</summary>
        public int GridWidth { get; private set; } = 1;

        /// <summary>Height of the low resolution buffer, in grid pixels.</summary>
        public int GridHeight { get; private set; } = 1;

        /// <summary>Whole number of screen pixels each grid pixel covers along both axes.</summary>
        public int UpscaleFactor { get; private set; } = 1;

        /// <summary>
        /// Size of one grid pixel in world units, and therefore the camera's snap increment.
        /// Stays tied to art scale and volume chunkiness, not gameplay zoom — zoom only changes
        /// how much world fits in the view, not how many pixels a prop occupies on screen.
        /// </summary>
        public float WorldUnitsPerPixel { get; private set; } = 1f / 32f;

        /// <summary>
        /// Remainder discarded by the last snap, measured in grid pixels along the camera's
        /// right and up axes. Each component stays within half a pixel of zero.
        /// </summary>
        public Vector2 SubPixelOffset { get; private set; }

        public int ReferencePixelHeight => Mathf.Max(16, referencePixelHeight);

        public int MaxUpscaleFactor => Mathf.Max(1, maxUpscaleFactor);

        public bool SnapEnabled => snapCameraToGrid;

        /// <summary>True while this component owns the camera's orthographic size.</summary>
        public bool DrivesOrthographicSize => driveOrthographicSize;

        /// <summary>Orthographic half-height before any runtime zoom requests are applied.</summary>
        public float BaseOrthographicSize { get; private set; }

        /// <summary>Final orthographic half-height after authored and runtime zoom are applied.</summary>
        public float EffectiveOrthographicSize { get; private set; }

        /// <summary>Serialized default zoom multiplier used as the baseline for runtime requests.</summary>
        public float DefaultZoomMultiplier => ClampZoomMultiplier(zoomMultiplier);

        /// <summary>Transient gameplay multiplier layered on top of the default zoom.</summary>
        public float RuntimeZoomMultiplier => ClampZoomMultiplier(runtimeZoomMultiplier);

        /// <summary>Combined multiplier currently applied to framing.</summary>
        public float EffectiveZoomMultiplier => DefaultZoomMultiplier * RuntimeZoomMultiplier;

        public float MinZoomMultiplier => Mathf.Max(0.25f, minZoomMultiplier);

        public float MaxZoomMultiplier => Mathf.Max(MinZoomMultiplier, maxZoomMultiplier);

        private void OnEnable()
        {
            targetCamera = GetComponent<Camera>();
            Active = this;
            Refresh();
        }

        private void OnDisable()
        {
            if (Active == this)
            {
                Active = null;
            }

            runtimeZoomMultiplier = 1f;
            SubPixelOffset = Vector2.zero;
        }

        private void LateUpdate()
        {
            Refresh();
        }

        /// <summary>
        /// Nearest whole upscale factor for a display of <paramref name="screenHeight"/> pixels.
        /// Shared with the render feature so cameras without their own grid, such as the Scene
        /// view, land on the same chunkiness.
        /// </summary>
        public static int ComputeUpscaleFactor(int screenHeight, int referenceHeight, int maxUpscale)
        {
            int reference = Mathf.Max(16, referenceHeight);
            int nearest = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(1, screenHeight) / (float)reference));
            return Mathf.Clamp(nearest, 1, Mathf.Max(1, maxUpscale));
        }

        /// <summary>Grid dimensions that tile <paramref name="screenWidth"/> by <paramref name="screenHeight"/> at a whole scale.</summary>
        public static Vector2Int ComputeGridSize(int screenWidth, int screenHeight, int upscaleFactor)
        {
            int scale = Mathf.Max(1, upscaleFactor);
            return new Vector2Int(
                Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(1, screenWidth) / (float)scale)),
                Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(1, screenHeight) / (float)scale)));
        }

        /// <summary>
        /// Recomputes the grid for the current display size and applies the matching
        /// orthographic size. Runs ahead of camera controllers so they can snap against
        /// an up to date grid in the same frame.
        /// </summary>
        public void Refresh()
        {
            if (targetCamera == null)
            {
                targetCamera = GetComponent<Camera>();
                if (targetCamera == null)
                {
                    return;
                }
            }

            int screenWidth = Mathf.Max(1, targetCamera.pixelWidth);
            int screenHeight = Mathf.Max(1, targetCamera.pixelHeight);

            // Framing is pinned to the unmultiplied grid so that asking the volume for chunkier
            // pixels changes only how coarse the image is, never how much world is on screen.
            int baseScale = ComputeUpscaleFactor(screenHeight, ReferencePixelHeight, MaxUpscaleFactor);
            int baseGridHeight = ComputeGridSize(screenWidth, screenHeight, baseScale).y;
            float baseHalfHeight = baseGridHeight / (2f * Mathf.Max(0.0001f, pixelsPerUnit));
            BaseOrthographicSize = baseHalfHeight;

            UpscaleFactor = ResolveVolumeUpscaleFactor(baseScale);

            Vector2Int grid = ComputeGridSize(screenWidth, screenHeight, UpscaleFactor);
            GridWidth = grid.x;
            GridHeight = grid.y;

            // Zoom changes framing (ortho size) only. Grid step stays on the unzoomed art scale so
            // props keep the same on-screen pixel footprint while the mechanic shows more/less world.
            WorldUnitsPerPixel = 2f * baseHalfHeight / Mathf.Max(1, GridHeight);
            EffectiveOrthographicSize = baseHalfHeight * EffectiveZoomMultiplier;

            if (driveOrthographicSize && targetCamera.orthographic)
            {
                targetCamera.orthographicSize = EffectiveOrthographicSize;
            }

            if (!snapCameraToGrid || !smoothSubPixelMotion)
            {
                SubPixelOffset = Vector2.zero;
            }
        }

        /// <summary>
        /// Sets a transient runtime zoom multiplier layered on top of the serialized default.
        /// Use values above 1 to zoom out and below 1 to zoom in.
        /// Does not apply framing by itself — call <see cref="Refresh"/> (or let LateUpdate do it)
        /// after changing this from outside the normal grid update order.
        /// </summary>
        public void SetRuntimeZoomMultiplier(float multiplier)
        {
            float clamped = ClampZoomMultiplier(multiplier);
            if (Mathf.Abs(runtimeZoomMultiplier - clamped) <= 0.0001f)
                return;

            runtimeZoomMultiplier = clamped;
        }

        /// <summary>Clears any transient runtime zoom and returns to the serialized default.</summary>
        public void ResetRuntimeZoomMultiplier()
        {
            runtimeZoomMultiplier = 1f;
        }

        private void OnValidate()
        {
            targetCamera = GetComponent<Camera>();
            minZoomMultiplier = Mathf.Clamp(minZoomMultiplier, 0.25f, 3f);
            maxZoomMultiplier = Mathf.Clamp(maxZoomMultiplier, minZoomMultiplier, 3f);
            zoomMultiplier = ClampZoomMultiplier(zoomMultiplier);
            runtimeZoomMultiplier = ClampZoomMultiplier(runtimeZoomMultiplier);

            // Keep edit-mode / inspector zoomMultiplier changes visible immediately.
            if (isActiveAndEnabled)
                Refresh();
        }

        private float ClampZoomMultiplier(float value)
        {
            return Mathf.Clamp(value, MinZoomMultiplier, MaxZoomMultiplier);
        }

        private static int ResolveVolumeUpscaleFactor(int baseUpscaleFactor)
        {
            VolumeStack stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
            OutlinedPixelateVolume volume = stack != null ? stack.GetComponent<OutlinedPixelateVolume>() : null;
            return volume != null ? volume.ResolveUpscaleFactor(baseUpscaleFactor) : baseUpscaleFactor;
        }

        /// <summary>
        /// Quantizes <paramref name="position"/> onto the grid along the camera's right and
        /// up axes, leaving the view axis untouched, and records the discarded remainder.
        /// Callers should keep their own unquantized position as the smoothing state and
        /// only write the result of this call to the transform.
        /// </summary>
        public Vector3 Snap(Vector3 position, Quaternion rotation)
        {
            if (!snapCameraToGrid || targetCamera == null || !targetCamera.orthographic)
            {
                SubPixelOffset = Vector2.zero;
                return position;
            }

            float unit = WorldUnitsPerPixel;
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;
            Vector3 forward = rotation * Vector3.forward;

            float alongRight = Vector3.Dot(position, right);
            float alongUp = Vector3.Dot(position, up);
            float alongForward = Vector3.Dot(position, forward);

            float snappedRight = Mathf.Round(alongRight / unit) * unit;
            float snappedUp = Mathf.Round(alongUp / unit) * unit;

            SubPixelOffset = smoothSubPixelMotion
                ? new Vector2((alongRight - snappedRight) / unit, (alongUp - snappedUp) / unit)
                : Vector2.zero;

            return (right * snappedRight) + (up * snappedUp) + (forward * alongForward);
        }
    }
}
