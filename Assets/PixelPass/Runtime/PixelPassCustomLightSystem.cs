using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PixelPass
{
    internal static class PixelPassCustomLightSystem
    {
        internal const int MaxLights = 8;

        private static readonly List<PixelPassCustomLight> s_Lights = new();
        private static readonly Vector4[] s_PositionType = new Vector4[MaxLights];
        private static readonly Vector4[] s_ColorIntensity = new Vector4[MaxLights];
        private static readonly Vector4[] s_DirectionRange = new Vector4[MaxLights];
        private static readonly Vector4[] s_SpotAndStepData = new Vector4[MaxLights];

        private static readonly int s_CountId = Shader.PropertyToID("_PixelPassCustomLightCount");
        private static readonly int s_PositionTypeId = Shader.PropertyToID("_PixelPassCustomLightPositionType");
        private static readonly int s_ColorIntensityId = Shader.PropertyToID("_PixelPassCustomLightColorIntensity");
        private static readonly int s_DirectionRangeId = Shader.PropertyToID("_PixelPassCustomLightDirectionRange");
        private static readonly int s_SpotAndStepDataId = Shader.PropertyToID("_PixelPassCustomLightSpotAndStepData");

        private static bool s_IsSubscribed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState()
        {
            s_Lights.Clear();
            s_IsSubscribed = false;
            ClearGlobals();
        }

        internal static void Register(PixelPassCustomLight light)
        {
            if (light == null)
                return;

            EnsureSubscribed();

            if (!s_Lights.Contains(light))
                s_Lights.Add(light);
        }

        internal static void Unregister(PixelPassCustomLight light)
        {
            if (light == null)
                return;

            s_Lights.Remove(light);
        }

        private static void EnsureSubscribed()
        {
            if (s_IsSubscribed)
                return;

            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            s_IsSubscribed = true;
        }

        private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            UploadLights();
        }

        private static void UploadLights()
        {
            int lightCount = 0;

            for (int index = s_Lights.Count - 1; index >= 0; --index)
            {
                PixelPassCustomLight light = s_Lights[index];
                if (light == null)
                {
                    s_Lights.RemoveAt(index);
                    continue;
                }

                if (!light.isActiveAndEnabled || !light.LightEnabled)
                    continue;

                if (lightCount >= MaxLights)
                    break;

                Vector3 linearColor = light.LinearColor;
                Vector3 direction = light.Forward.normalized;

                s_PositionType[lightCount] = new Vector4(
                    light.Position.x,
                    light.Position.y,
                    light.Position.z,
                    (float)light.LightType);

                s_ColorIntensity[lightCount] = new Vector4(
                    linearColor.x,
                    linearColor.y,
                    linearColor.z,
                    light.ClampedIntensity);

                s_DirectionRange[lightCount] = new Vector4(
                    direction.x,
                    direction.y,
                    direction.z,
                    light.ClampedRange);

                s_SpotAndStepData[lightCount] = new Vector4(
                    light.InnerCosAngle,
                    light.OuterCosAngle,
                    light.ClampedShadeSteps,
                    light.ClampedBandSoftness);

                lightCount++;
            }

            if (lightCount == 0)
            {
                ClearGlobals();
                return;
            }

            Shader.SetGlobalInt(s_CountId, lightCount);
            Shader.SetGlobalVectorArray(s_PositionTypeId, s_PositionType);
            Shader.SetGlobalVectorArray(s_ColorIntensityId, s_ColorIntensity);
            Shader.SetGlobalVectorArray(s_DirectionRangeId, s_DirectionRange);
            Shader.SetGlobalVectorArray(s_SpotAndStepDataId, s_SpotAndStepData);
        }

        private static void ClearGlobals()
        {
            Shader.SetGlobalInt(s_CountId, 0);
        }
    }
}
