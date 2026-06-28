#if UNITY_EDITOR
using UnityEngine;

namespace PixelPass.Editor
{
    internal static class HitImpactEditorPreview
    {
        public static HitImpactContext CreatePreviewContext()
        {
            HitImpactPlayer player = Object.FindFirstObjectByType<HitImpactPlayer>();
            Camera camera = player != null ? player.ResolveCamera() : Camera.main;
            Transform target = player != null ? player.TargetObject : null;
            if (target == null)
            {
                target = camera != null ? camera.transform : null;
            }

            return HitImpactContext.FromTarget(40f, target, camera: camera);
        }
    }
}
#endif
