using System.Collections.Generic;
using EtherealStar.Lighting;
using UnityEngine;
using UnityEngine.Rendering;
using EtherealStar.Locomotion;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Zero-GC pooled character afterimage module implementing <see cref="IPerfectDodgeVfxModule"/>.
    /// Captures Niko's exact silhouette and pose at the Perfect Dodge origin using pooled dynamic
    /// meshes (<see cref="SkinnedMeshRenderer.BakeMesh"/>) plus static bone-mounted meshes (e.g. hair),
    /// renders them as a subtle translucent Fresnel ghost with directional wind-sliver dissolve, and
    /// recycles slots cleanly so repeated dodges never accumulate or allocate.
    /// </summary>
    public sealed class PerfectDodgeAfterimageModule : IPerfectDodgeVfxModule
    {
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapSTId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int DesaturateId = Shader.PropertyToID("_Desaturate");
        private static readonly int ColorLiftId = Shader.PropertyToID("_ColorLift");
        private static readonly int GlowIntensityId = Shader.PropertyToID("_GlowIntensity");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int CoreFillId = Shader.PropertyToID("_CoreFill");
        private static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int DissolveDirId = Shader.PropertyToID("_DissolveDir");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");

        private const int MaxCapturedMeshesPerSlot = 40;
        private const int MaxStaticMeshesPerSlot = 16;

        private struct SurfaceSample
        {
            public Texture BaseMap;
            public Vector4 BaseMapST;
            public Color BaseColor;
        }

        private struct StaticMeshSnapshot
        {
            public Mesh SharedMesh;
            public Matrix4x4 Matrix;
            public SurfaceSample Surface;
        }

        private sealed class AfterimageSlot
        {
            public bool Alive;
            public float Age;
            public float Lifetime;
            public float Seed;
            public Vector3 OriginPosition;
            public Vector3 DodgeDirection;
            public MaterialPropertyBlock Mpb;

            public readonly Mesh[] BakedMeshes = new Mesh[MaxCapturedMeshesPerSlot];
            public readonly Matrix4x4[] BakedMatrices = new Matrix4x4[MaxCapturedMeshesPerSlot];
            public readonly SurfaceSample[] BakedSurfaces = new SurfaceSample[MaxCapturedMeshesPerSlot];
            public int BakedCount;

            public readonly StaticMeshSnapshot[] StaticMeshes = new StaticMeshSnapshot[MaxStaticMeshesPerSlot];
            public int StaticCount;
        }

        private readonly PerfectDodgeVfxConfig.AfterimageSettings settings;
        private readonly AfterimageSlot[] pool;
        private readonly List<SkinnedMeshRenderer> skinnedScratch = new(40);
        private readonly List<MeshRenderer> staticScratch = new(16);

        private Material material;
        private Material runtimeMaterial;
        private Material depthMaterial;
        private int totalTriggers;
        private int lastCapturedBakedCount;
        private int lastCapturedStaticCount;
        private bool disposed;

        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < pool.Length; i++)
                {
                    if (pool[i].Alive) count++;
                }
                return count;
            }
        }

        public int TotalTriggers => totalTriggers;
        public int LastCapturedBakedCount => lastCapturedBakedCount;
        public int LastCapturedStaticCount => lastCapturedStaticCount;
        public bool HasRenderMaterial => material != null;

        public PerfectDodgeAfterimageModule(PerfectDodgeVfxConfig.AfterimageSettings afterimageSettings)
        {
            settings = afterimageSettings ?? new PerfectDodgeVfxConfig.AfterimageSettings();
            int capacity = Mathf.Clamp(settings.poolSize, 2, 10);
            pool = new AfterimageSlot[capacity];
            for (int i = 0; i < capacity; i++)
            {
                AfterimageSlot slot = new()
                {
                    Mpb = new MaterialPropertyBlock(),
                };
                for (int m = 0; m < MaxCapturedMeshesPerSlot; m++)
                {
                    Mesh dynamicMesh = new() { name = $"AfterimageBaked_{i}_{m}" };
                    dynamicMesh.MarkDynamic();
                    slot.BakedMeshes[m] = dynamicMesh;
                }
                pool[i] = slot;
            }

            EnsureMaterial();
        }

        /// <summary>
        /// Filters out non-silhouette helper renderers (contact shadows, eye decals, hitboxes,
        /// debug wireframes, particles) so the afterimage preserves a clean character silhouette.
        /// </summary>
        public static bool ShouldIncludeRenderer(string objectName, string shaderName)
        {
            if (!string.IsNullOrEmpty(objectName))
            {
                if (objectName.IndexOf("ContactShadow", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("ShadowDisc", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("_Eye", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("_Brow", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Hitbox", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Wireframe", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Particle", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Vfx", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Dust", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("TargetRing", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("LockOn", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Rift", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Gouge", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objectName.IndexOf("Laser", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }
            }

            if (!string.IsNullOrEmpty(shaderName))
            {
                if (shaderName.IndexOf("Contact Shadow", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    shaderName.IndexOf("Character Eyes", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    shaderName.IndexOf("Debug Wireframe", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    shaderName.IndexOf("Afterimage", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    shaderName.IndexOf("Speed Line", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Pure fade and directional sliver-dissolve curve so unit tests can verify timing &amp; opacity bounds directly.
        /// </summary>
        public static void EvaluateFadeAndDissolve(
            float age,
            float lifetime,
            float fadeInSec,
            float peakOpacity,
            float dissolveStartNorm,
            out float alpha,
            out float dissolve)
        {
            float safeLife = Mathf.Max(0.01f, lifetime);
            float t = Mathf.Clamp01(age / safeLife);
            float fadeIn = fadeInSec > 1e-4f
                ? SmoothStep(0f, fadeInSec, age)
                : 1f;
            // Brief crisp hold so the glowing origin pose reads clearly, then smooth fade-out to zero
            float fadeOut = 1f - SmoothStep(0.18f, 1.0f, t);
            alpha = Mathf.Clamp01(peakOpacity) * fadeIn * Mathf.Clamp01(fadeOut);

            float d = SmoothStep(Mathf.Clamp(dissolveStartNorm, 0f, 0.95f), 1f, t);
            dissolve = d * Mathf.Sqrt(d);
        }

        public void Trigger(in PerfectDodgeEvent evt)
        {
            if (disposed || !settings.enabled || evt.CharacterRoot == null) return;

            EnsureMaterial();
            AfterimageSlot slot = AcquireSlot();
            slot.Alive = true;
            slot.Age = 0f;
            slot.Lifetime = Mathf.Max(0.10f, settings.lifetime);
            slot.Seed = ((totalTriggers * 13.37f) % 97f) + 1.13f;
            slot.OriginPosition = evt.OriginPosition;
            slot.DodgeDirection = evt.IsDirectional ? evt.DodgeDirection : Vector3.up;
            slot.BakedCount = 0;
            slot.StaticCount = 0;
            totalTriggers++;

            CaptureCharacterMeshes(evt.CharacterRoot, slot);
            lastCapturedBakedCount = slot.BakedCount;
            lastCapturedStaticCount = slot.StaticCount;
        }

        public void TickAndRender(float dt, Camera activeCamera, int renderLayer)
        {
            if (disposed || !settings.enabled) return;

            float safeDt = Mathf.Max(0f, dt);
            bool canDraw = material != null && activeCamera != null;
            bool useDepthPrepass = canDraw && depthMaterial != null &&
                                   (settings.materialOverride == null ||
                                    (material.shader != null && material.shader.name == "Stylized/Afterimage"));

            float envGain = 1f;
            if (StylizedSceneLighting.Active != null)
            {
                StylizedLightingSample sample = StylizedSceneLighting.Active.CurrentSample;
                // Keep subtle visibility readable across bright sun, overcast storm, and dark night
                envGain = Mathf.Lerp(0.92f, 1.08f, Mathf.Clamp01(sample.Day));
            }

            Color coreCol = settings.coreColor * envGain;
            Color rimCol = settings.rimColor * envGain;
            coreCol.a = 1f;
            rimCol.a = 1f;

            for (int i = 0; i < pool.Length; i++)
            {
                AfterimageSlot slot = pool[i];
                if (!slot.Alive) continue;

                slot.Age += safeDt;
                if (slot.Age >= slot.Lifetime)
                {
                    slot.Alive = false;
                    continue;
                }

                if (!canDraw) continue;

                EvaluateFadeAndDissolve(
                    slot.Age,
                    slot.Lifetime,
                    settings.fadeInSec,
                    settings.peakOpacity,
                    settings.dissolveStartNorm,
                    out float alpha,
                    out float dissolve);
                if (alpha <= 0.005f) continue;

                float norm = Mathf.Clamp01(slot.Age / Mathf.Max(0.01f, slot.Lifetime));
                Vector3 driftOffset = settings.driftDistance > 1e-4f
                    ? slot.DodgeDirection * (settings.driftDistance * norm)
                    : Vector3.zero;
                Matrix4x4 driftMatrix = driftOffset.sqrMagnitude > 1e-8f
                    ? Matrix4x4.Translate(driftOffset)
                    : Matrix4x4.identity;

                float glowTapering = Mathf.Lerp(1.0f, 0.55f, norm * norm);
                slot.Mpb.SetColor(CoreColorId, coreCol);
                slot.Mpb.SetColor(RimColorId, rimCol);
                slot.Mpb.SetFloat(DesaturateId, settings.desaturate);
                slot.Mpb.SetFloat(ColorLiftId, settings.colorLift);
                slot.Mpb.SetFloat(GlowIntensityId, Mathf.Max(0.5f, settings.glowIntensity * glowTapering));
                slot.Mpb.SetFloat(AlphaId, alpha);
                slot.Mpb.SetFloat(CoreFillId, settings.coreFillRatio);
                slot.Mpb.SetFloat(RimPowerId, settings.rimPower);
                slot.Mpb.SetFloat(DissolveId, dissolve);
                slot.Mpb.SetVector(DissolveDirId, new Vector4(slot.DodgeDirection.x, slot.DodgeDirection.y, slot.DodgeDirection.z, 0f));
                slot.Mpb.SetFloat(SeedId, slot.Seed);

                for (int b = 0; b < slot.BakedCount; b++)
                {
                    Mesh mesh = slot.BakedMeshes[b];
                    if (mesh == null || mesh.vertexCount == 0) continue;
                    ApplySurfaceSample(slot.Mpb, slot.BakedSurfaces[b]);
                    Matrix4x4 drawMatrix = driftOffset.sqrMagnitude > 1e-8f
                        ? driftMatrix * slot.BakedMatrices[b]
                        : slot.BakedMatrices[b];
                    int subCount = Mathf.Max(1, mesh.subMeshCount);
                    for (int sub = 0; sub < subCount; sub++)
                    {
                        if (useDepthPrepass)
                        {
                            Graphics.DrawMesh(
                                mesh,
                                drawMatrix,
                                depthMaterial,
                                renderLayer,
                                null,
                                sub,
                                null,
                                ShadowCastingMode.Off,
                                receiveShadows: false,
                                probeAnchor: null,
                                lightProbeUsage: LightProbeUsage.Off);
                        }

                        Graphics.DrawMesh(
                            mesh,
                            drawMatrix,
                            material,
                            renderLayer,
                            null,
                            sub,
                            slot.Mpb,
                            ShadowCastingMode.Off,
                            receiveShadows: false,
                            probeAnchor: null,
                            lightProbeUsage: LightProbeUsage.Off);
                    }
                }

                for (int s = 0; s < slot.StaticCount; s++)
                {
                    StaticMeshSnapshot snap = slot.StaticMeshes[s];
                    if (snap.SharedMesh == null) continue;
                    ApplySurfaceSample(slot.Mpb, snap.Surface);
                    Matrix4x4 drawMatrix = driftOffset.sqrMagnitude > 1e-8f
                        ? driftMatrix * snap.Matrix
                        : snap.Matrix;
                    int subCount = Mathf.Max(1, snap.SharedMesh.subMeshCount);
                    for (int sub = 0; sub < subCount; sub++)
                    {
                        if (useDepthPrepass)
                        {
                            Graphics.DrawMesh(
                                snap.SharedMesh,
                                drawMatrix,
                                depthMaterial,
                                renderLayer,
                                null,
                                sub,
                                null,
                                ShadowCastingMode.Off,
                                receiveShadows: false,
                                probeAnchor: null,
                                lightProbeUsage: LightProbeUsage.Off);
                        }

                        Graphics.DrawMesh(
                            snap.SharedMesh,
                            drawMatrix,
                            material,
                            renderLayer,
                            null,
                            sub,
                            slot.Mpb,
                            ShadowCastingMode.Off,
                            receiveShadows: false,
                            probeAnchor: null,
                            lightProbeUsage: LightProbeUsage.Off);
                    }
                }
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < pool.Length; i++)
            {
                pool[i].Alive = false;
                pool[i].Age = 0f;
                pool[i].BakedCount = 0;
                pool[i].StaticCount = 0;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();

            for (int i = 0; i < pool.Length; i++)
            {
                AfterimageSlot slot = pool[i];
                for (int m = 0; m < MaxCapturedMeshesPerSlot; m++)
                {
                    if (slot.BakedMeshes[m] != null)
                    {
                        DestroyUnityObject(slot.BakedMeshes[m]);
                        slot.BakedMeshes[m] = null;
                    }
                }
            }

            if (runtimeMaterial != null)
            {
                DestroyUnityObject(runtimeMaterial);
                runtimeMaterial = null;
            }
            if (depthMaterial != null)
            {
                DestroyUnityObject(depthMaterial);
                depthMaterial = null;
            }
            material = null;
        }

        private void CaptureCharacterMeshes(Transform characterRoot, AfterimageSlot slot)
        {
            skinnedScratch.Clear();
            characterRoot.GetComponentsInChildren(includeInactive: false, skinnedScratch);
            for (int i = 0; i < skinnedScratch.Count && slot.BakedCount < MaxCapturedMeshesPerSlot; i++)
            {
                SkinnedMeshRenderer smr = skinnedScratch[i];
                if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;

                string shaderName = smr.sharedMaterial != null && smr.sharedMaterial.shader != null
                    ? smr.sharedMaterial.shader.name
                    : null;
                if (!ShouldIncludeRenderer(smr.gameObject.name, shaderName)) continue;

                Mesh targetMesh = slot.BakedMeshes[slot.BakedCount];
                smr.BakeMesh(targetMesh, useScale: true);
                if (targetMesh.vertexCount == 0) continue;
                targetMesh.RecalculateBounds();

                slot.BakedMatrices[slot.BakedCount] = Matrix4x4.TRS(
                    smr.transform.position,
                    smr.transform.rotation,
                    Vector3.one);
                slot.BakedSurfaces[slot.BakedCount] = ExtractSurfaceSample(smr.sharedMaterial);
                slot.BakedCount++;
            }

            staticScratch.Clear();
            characterRoot.GetComponentsInChildren(includeInactive: false, staticScratch);
            for (int i = 0; i < staticScratch.Count && slot.StaticCount < MaxStaticMeshesPerSlot; i++)
            {
                MeshRenderer mr = staticScratch[i];
                if (mr == null || !mr.enabled) continue;

                string shaderName = mr.sharedMaterial != null && mr.sharedMaterial.shader != null
                    ? mr.sharedMaterial.shader.name
                    : null;
                if (!ShouldIncludeRenderer(mr.gameObject.name, shaderName)) continue;

                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount == 0) continue;

                slot.StaticMeshes[slot.StaticCount] = new StaticMeshSnapshot
                {
                    SharedMesh = mf.sharedMesh,
                    Matrix = mr.transform.localToWorldMatrix,
                    Surface = ExtractSurfaceSample(mr.sharedMaterial),
                };
                slot.StaticCount++;
            }
        }

        private static SurfaceSample ExtractSurfaceSample(Material sourceMat)
        {
            SurfaceSample sample = new()
            {
                BaseMap = Texture2D.whiteTexture,
                BaseMapST = new Vector4(1f, 1f, 0f, 0f),
                BaseColor = Color.white,
            };

            if (sourceMat == null) return sample;

            if (sourceMat.HasProperty(BaseMapId))
            {
                Texture tex = sourceMat.GetTexture(BaseMapId);
                if (tex != null) sample.BaseMap = tex;
                Vector2 scale = sourceMat.GetTextureScale(BaseMapId);
                Vector2 offset = sourceMat.GetTextureOffset(BaseMapId);
                sample.BaseMapST = new Vector4(scale.x, scale.y, offset.x, offset.y);
            }
            else if (sourceMat.HasProperty(MainTexId))
            {
                Texture tex = sourceMat.GetTexture(MainTexId);
                if (tex != null) sample.BaseMap = tex;
                Vector2 scale = sourceMat.GetTextureScale(MainTexId);
                Vector2 offset = sourceMat.GetTextureOffset(MainTexId);
                sample.BaseMapST = new Vector4(scale.x, scale.y, offset.x, offset.y);
            }

            if (sourceMat.HasProperty(BaseColorId))
            {
                sample.BaseColor = sourceMat.GetColor(BaseColorId);
            }
            else if (sourceMat.HasProperty(LegacyColorId))
            {
                sample.BaseColor = sourceMat.GetColor(LegacyColorId);
            }

            sample.BaseColor.a = 1f;
            return sample;
        }

        private static void ApplySurfaceSample(MaterialPropertyBlock mpb, in SurfaceSample surface)
        {
            mpb.SetTexture(BaseMapId, surface.BaseMap != null ? surface.BaseMap : Texture2D.whiteTexture);
            mpb.SetVector(BaseMapSTId, surface.BaseMapST);
            mpb.SetColor(BaseColorId, surface.BaseColor);
        }

        private AfterimageSlot AcquireSlot()
        {
            AfterimageSlot oldest = pool[0];
            for (int i = 0; i < pool.Length; i++)
            {
                if (!pool[i].Alive) return pool[i];
                if (pool[i].Age > oldest.Age) oldest = pool[i];
            }
            return oldest;
        }

        private void EnsureMaterial()
        {
            if (depthMaterial == null)
            {
                Shader depthSh = Shader.Find("Stylized/Afterimage Depth");
                if (depthSh != null)
                {
                    depthMaterial = new Material(depthSh) { name = "Runtime_StylizedAfterimageDepth" };
                }
            }

            if (settings.materialOverride != null)
            {
                material = settings.materialOverride;
                return;
            }
            if (material != null) return;

            Shader sh = Shader.Find("Stylized/Afterimage");
            if (sh == null)
            {
                sh = Shader.Find("Universal Render Pipeline/Unlit");
            }
            if (sh != null)
            {
                runtimeMaterial = new Material(sh) { name = "Runtime_StylizedAfterimage" };
                material = runtimeMaterial;
            }
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static void DestroyUnityObject(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
