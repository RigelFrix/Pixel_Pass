using UnityEngine;

namespace PixelPass
{
    public readonly struct HitImpactContext
    {
        public readonly float damage;
        public readonly bool isCrit;
        public readonly bool isFinisher;
        public readonly Transform target;
        public readonly Vector3 worldPosition;
        public readonly Camera camera;
        public readonly LayerMask targetLayers;

        public HitImpactContext(
            float damage,
            bool isCrit,
            bool isFinisher,
            Transform target,
            Vector3 worldPosition,
            Camera camera,
            LayerMask targetLayers)
        {
            this.damage = damage;
            this.isCrit = isCrit;
            this.isFinisher = isFinisher;
            this.target = target;
            this.worldPosition = worldPosition;
            this.camera = camera;
            this.targetLayers = targetLayers;
        }

        public static HitImpactContext FromTarget(
            float damage,
            Transform target,
            bool isCrit = false,
            bool isFinisher = false,
            Camera camera = null)
        {
            Camera renderCamera = camera != null ? camera : Camera.main;
            Vector3 position = target != null ? target.position : Vector3.zero;
            LayerMask layers = target != null ? (1 << target.gameObject.layer) : 0;

            return new HitImpactContext(
                damage,
                isCrit,
                isFinisher,
                target,
                position,
                renderCamera,
                layers);
        }

        public Vector3? GetWorldFocus()
        {
            return target != null ? target.position : worldPosition;
        }
    }
}
