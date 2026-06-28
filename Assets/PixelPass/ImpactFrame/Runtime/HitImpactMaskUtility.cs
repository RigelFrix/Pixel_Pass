using UnityEngine;
using UnityEngine.Rendering;

namespace PixelPass
{
    public static class HitImpactMaskUtility
    {
        public static void DrawRendererMask(RasterCommandBuffer cmd, Transform maskRoot, Material maskMaterial)
        {
            if (cmd == null || maskRoot == null || maskMaterial == null)
            {
                return;
            }

            Renderer[] renderers = maskRoot.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }

                cmd.DrawRenderer(renderer, maskMaterial, 0, 0);
            }
        }
    }
}
