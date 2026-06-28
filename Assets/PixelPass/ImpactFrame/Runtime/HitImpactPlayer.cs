using UnityEngine;
using UnityEngine.Serialization;

namespace PixelPass
{
    [DisallowMultipleComponent]
    public sealed class HitImpactPlayer : MonoBehaviour
    {
        [SerializeField] private HitImpactLibrary library;
        [SerializeField] private Camera targetCamera;

        [InspectorName("Target Object")]
        [FormerlySerializedAs("defaultFocus")]
        [Tooltip("Transform that receives the Target Object color fill. Used when PlayHit has no target argument.")]
        [SerializeField] private Transform targetObject;

        public Transform TargetObject
        {
            get => targetObject;
            set => targetObject = value;
        }

        [SerializeField] private bool playOnEnable;
        [SerializeField] private HitImpactPreset debugPreset;

        public HitImpactLibrary Library
        {
            get => library;
            set => library = value;
        }

        private void Reset()
        {
            targetCamera = Camera.main;
            targetObject = transform;
        }

        private void OnEnable()
        {
            if (playOnEnable && debugPreset != null)
            {
                PlayPreset(debugPreset, HitImpactContext.FromTarget(10f, targetObject, camera: targetCamera));
            }
        }

        public void PlayHit(float damage, Transform target, bool isCrit = false, bool isFinisher = false)
        {
            if (library == null)
            {
                Debug.LogWarning("HitImpactPlayer has no library assigned.", this);
                return;
            }

            HitImpactContext context = BuildContext(damage, target, isCrit, isFinisher);
            HitImpactPreset preset = library.Resolve(context);
            if (preset == null)
            {
                Debug.LogWarning("HitImpactLibrary did not resolve a preset.", this);
                return;
            }

            HitImpactService.Play(preset, context);
        }

        public void PlayPreset(HitImpactPreset preset, HitImpactContext context)
        {
            if (preset == null)
            {
                Debug.LogWarning("HitImpactPlayer received a null preset.", this);
                return;
            }

            HitImpactService.Play(preset, NormalizeContext(context));
        }

        public void PlayStep(HitImpactStep step, HitImpactContext context)
        {
            if (step == null)
            {
                Debug.LogWarning("HitImpactPlayer received a null step.", this);
                return;
            }

            HitImpactService.Play(step, NormalizeContext(context));
        }

        public HitImpactContext BuildContext(float damage, Transform target, bool isCrit, bool isFinisher)
        {
            Transform focus = target != null ? target : targetObject;
            Camera camera = targetCamera != null ? targetCamera : Camera.main;
            return HitImpactContext.FromTarget(damage, focus, isCrit, isFinisher, camera);
        }

        private HitImpactContext NormalizeContext(HitImpactContext context)
        {
            Camera camera = context.camera != null ? context.camera : targetCamera != null ? targetCamera : Camera.main;
            Transform target = context.target != null ? context.target : targetObject;
            LayerMask layers = context.targetLayers.value != 0
                ? context.targetLayers
                : target != null
                    ? (1 << target.gameObject.layer)
                    : default;

            return new HitImpactContext(
                context.damage,
                context.isCrit,
                context.isFinisher,
                target,
                context.worldPosition,
                camera,
                layers);
        }

        public Camera ResolveCamera()
        {
            return targetCamera != null ? targetCamera : Camera.main;
        }

        public Transform ResolveFocusTransform()
        {
            return targetObject != null ? targetObject : transform;
        }
    }
}
