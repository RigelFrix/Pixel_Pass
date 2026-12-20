using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using EtherealStar.Locomotion;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Zero-GC live character smear module implementing <see cref="IPerfectDodgeVfxModule"/>.
    /// During directional Perfect Dodges, extrudes Niko's trailing silhouette along his live motion wake
    /// and slices it per-pixel (<c>Stylized/Dodge Character Smear</c>) into many razor-thin, lengthy,
    /// character-colored anime smear strands while leaving real opaque Niko completely crisp and un-mangled.
    /// </summary>
    public sealed class PerfectDodgeCharacterSmearModule : IPerfectDodgeVfxModule
    {
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapSTId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int SmearVecWSId = Shader.PropertyToID("_SmearVecWS");
        private static readonly int SmearPerpWSId = Shader.PropertyToID("_SmearPerpWS");
        private static readonly int CameraViewDirWSId = Shader.PropertyToID("_CameraViewDirWS");
        private static readonly int StreakDensityId = Shader.PropertyToID("_StreakDensity");
        private static readonly int ThinnessId = Shader.PropertyToID("_Thinness");
        private static readonly int LengthVariationId = Shader.PropertyToID("_LengthVariation");
        private static readonly int TailFadePowerId = Shader.PropertyToID("_TailFadePower");
        private static readonly int DesaturateId = Shader.PropertyToID("_Desaturate");
        private static readonly int TipBrightenId = Shader.PropertyToID("_TipBrighten");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int CameraEdgeModeId = Shader.PropertyToID("_CameraEdgeMode");
        private static readonly int EdgeRimPowerId = Shader.PropertyToID("_EdgeRimPower");
        private static readonly int SketchInkMixId = Shader.PropertyToID("_SketchInkMix");
        private static readonly int SketchInkColorId = Shader.PropertyToID("_SketchInkColor");
        private static readonly int AccentRimColorId = Shader.PropertyToID("_AccentRimColor");
        private static readonly int AccentRimMixId = Shader.PropertyToID("_AccentRimMix");

        private const int MaxBakedMeshes = 40;

        private readonly PerfectDodgeVfxConfig.CharacterSmearSettings settings;
        private readonly Mesh[] scratchBakedMeshes = new Mesh[MaxBakedMeshes];
        private readonly List<SkinnedMeshRenderer> skinnedScratch = new(40);
        private readonly List<MeshRenderer> staticScratch = new(16);
        private readonly MaterialPropertyBlock mpb;

        private Material material;
        private Material runtimeMaterial;
        private bool active;
        private float age;
        private float duration;
        private float seed;
        private Vector3 originPos;
        private Vector3 lagPos;
        private Transform trackedRoot;
        private int totalTriggers;
        private bool disposed;

        public int ActiveCount => active ? 1 : 0;
        public int TotalTriggers => totalTriggers;

        public PerfectDodgeCharacterSmearModule(PerfectDodgeVfxConfig.CharacterSmearSettings smearSettings)
        {
            settings = smearSettings ?? new PerfectDodgeVfxConfig.CharacterSmearSettings();
            mpb = new MaterialPropertyBlock();

            for (int i = 0; i < MaxBakedMeshes; i++)
            {
                Mesh dynamicMesh = new() { name = $"DodgeCharacterSmear_{i}" };
                dynamicMesh.MarkDynamic();
                scratchBakedMeshes[i] = dynamicMesh;
            }

            EnsureMaterial();
        }

        /// <summary>
        /// Pure geometric helper computing the live world-space horizontal backward smear trail vector
        /// and opacity envelope. Ignores vertical Y hops so smears stay anchored in world space when
        /// the character's Y position changes, and returns false below <paramref name="minDisplacement"/>.
        /// </summary>
        public static bool TryResolveSmearVector(
            Vector3 originPos,
            Vector3 currPos,
            Vector3 lagPos,
            float maxLength,
            float minDisplacement,
            float age,
            float duration,
            out Vector3 smearVecWS,
            out float alphaEnvelope)
        {
            smearVecWS = Vector3.zero;
            alphaEnvelope = 0f;

            Vector3 flatDisp = new(currPos.x - originPos.x, 0f, currPos.z - originPos.z);
            if (flatDisp.magnitude < Mathf.Max(0.05f, minDisplacement))
            {
                return false;
            }

            float safeDur = Mathf.Max(0.05f, duration);
            float t = Mathf.Clamp01(age / safeDur);
            if (t >= 1f) return false;

            float fadeIn = SmoothStep(0.0f, 0.06f, t);
            float fadeOut = 1f - SmoothStep(0.50f, 1.0f, t);
            float lengthEnv = fadeIn * (1f - SmoothStep(0.56f, 1.0f, t));

            // Keep smear trail strictly horizontal in world XZ so character Y jumps/bounces never pull smears vertically
            Vector3 trail = new(lagPos.x - currPos.x, 0f, lagPos.z - currPos.z);
            if (trail.sqrMagnitude < 1e-5f)
            {
                trail = -flatDisp;
            }

            float rawLen = trail.magnitude;
            if (rawLen < 1e-4f) return false;

            float desiredLen = Mathf.Min(Mathf.Max(0.2f, maxLength), rawLen * 1.15f) * lengthEnv;
            alphaEnvelope = fadeIn * fadeOut;
            if (desiredLen < 0.05f || alphaEnvelope <= 0.01f)
            {
                return false;
            }

            smearVecWS = (trail / rawLen) * desiredLen;
            return true;
        }

        public void Trigger(in PerfectDodgeEvent evt)
        {
            // Only directional Perfect Dodges produce directional character smears.
            if (disposed || !settings.enabled || !evt.IsDirectional || evt.CharacterRoot == null)
            {
                return;
            }

            EnsureMaterial();
            active = true;
            age = 0f;
            duration = Mathf.Clamp(settings.duration, 0.10f, Mathf.Max(0.15f, evt.ExpectedDuration));
            originPos = evt.OriginPosition;
            lagPos = evt.OriginPosition;
            trackedRoot = evt.CharacterRoot;
            totalTriggers++;
            seed = ((totalTriggers * 19.73f) % 89f) + 1.31f;
        }

        public void TickAndRender(float dt, Camera activeCamera, int renderLayer)
        {
            if (disposed || !settings.enabled || !active) return;

            float safeDt = Mathf.Max(0f, dt);
            age += safeDt;
            if (age >= duration || trackedRoot == null)
            {
                ClearAll();
                return;
            }

            Vector3 currPos = trackedRoot.position;
            float followAlpha = 1f - Mathf.Exp(-Mathf.Max(1.0f, settings.lagFollowRate) * safeDt);
            lagPos = Vector3.Lerp(lagPos, currPos, followAlpha);

            if (!TryResolveSmearVector(
                    originPos,
                    currPos,
                    lagPos,
                    settings.maxLength,
                    settings.minDisplacementToShow,
                    age,
                    duration,
                    out Vector3 smearVecWS,
                    out float alphaEnv))
            {
                return;
            }

            if (material == null || activeCamera == null) return;

            // Precompute world-space screen-perpendicular slicing axis once on CPU (zero per-pixel cross product)
            Vector3 smearDir = smearVecWS.normalized;
            Vector3 screenPerp = Vector3.Cross(activeCamera.transform.forward, smearDir);
            if (screenPerp.sqrMagnitude <= 1e-5f)
            {
                screenPerp = Vector3.up;
            }
            screenPerp.Normalize();

            Vector3 viewDirWS = -activeCamera.transform.forward;
            if (viewDirWS.sqrMagnitude <= 1e-5f) viewDirWS = Vector3.back;
            viewDirWS.Normalize();

            mpb.SetVector(SmearVecWSId, new Vector4(smearVecWS.x, smearVecWS.y, smearVecWS.z, 0f));
            mpb.SetVector(SmearPerpWSId, new Vector4(screenPerp.x, screenPerp.y, screenPerp.z, 0f));
            mpb.SetVector(CameraViewDirWSId, new Vector4(viewDirWS.x, viewDirWS.y, viewDirWS.z, 0f));
            mpb.SetFloat(StreakDensityId, settings.streakDensity);
            mpb.SetFloat(ThinnessId, settings.thinness);
            mpb.SetFloat(LengthVariationId, settings.lengthVariation);
            mpb.SetFloat(TailFadePowerId, settings.tailFadePower);
            mpb.SetFloat(DesaturateId, settings.colorDesaturate);
            mpb.SetFloat(TipBrightenId, settings.tipBrighten);
            mpb.SetFloat(AlphaId, Mathf.Clamp01(settings.peakOpacity * alphaEnv));
            mpb.SetFloat(SeedId, seed);
            mpb.SetFloat(CameraEdgeModeId, Mathf.Clamp01(settings.cameraEdgeSketchMode));
            mpb.SetFloat(EdgeRimPowerId, Mathf.Clamp(settings.edgeRimPower, 0.5f, 4.0f));
            mpb.SetFloat(SketchInkMixId, Mathf.Clamp01(settings.sketchInkMix));
            mpb.SetColor(SketchInkColorId, settings.sketchInkColor);
            mpb.SetColor(AccentRimColorId, settings.accentRimColor);
            mpb.SetFloat(AccentRimMixId, Mathf.Clamp01(settings.accentRimMix));

            float boundsExpand = smearVecWS.magnitude * 2.2f + 0.5f;

            skinnedScratch.Clear();
            trackedRoot.GetComponentsInChildren(includeInactive: false, skinnedScratch);
            int bakedIdx = 0;
            for (int i = 0; i < skinnedScratch.Count && bakedIdx < MaxBakedMeshes; i++)
            {
                SkinnedMeshRenderer smr = skinnedScratch[i];
                if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;

                Material srcMat = smr.sharedMaterial;
                string shaderName = srcMat != null && srcMat.shader != null ? srcMat.shader.name : null;
                if (!PerfectDodgeAfterimageModule.ShouldIncludeRenderer(smr.gameObject.name, shaderName)) continue;

                Mesh targetMesh = scratchBakedMeshes[bakedIdx++];
                smr.BakeMesh(targetMesh, useScale: true);
                if (targetMesh.vertexCount == 0) continue;

                targetMesh.RecalculateBounds();
                Bounds expanded = targetMesh.bounds;
                expanded.Expand(boundsExpand);
                targetMesh.bounds = expanded;

                BindSourceSurface(mpb, srcMat);
                Matrix4x4 drawMatrix = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                int subCount = Mathf.Max(1, targetMesh.subMeshCount);
                for (int sub = 0; sub < subCount; sub++)
                {
                    Graphics.DrawMesh(
                        targetMesh,
                        drawMatrix,
                        material,
                        renderLayer,
                        null,
                        sub,
                        mpb,
                        ShadowCastingMode.Off,
                        receiveShadows: false,
                        probeAnchor: null,
                        lightProbeUsage: LightProbeUsage.Off);
                }
            }

            staticScratch.Clear();
            trackedRoot.GetComponentsInChildren(includeInactive: false, staticScratch);
            for (int i = 0; i < staticScratch.Count; i++)
            {
                MeshRenderer mr = staticScratch[i];
                if (mr == null || !mr.enabled) continue;

                Material srcMat = mr.sharedMaterial;
                string shaderName = srcMat != null && srcMat.shader != null ? srcMat.shader.name : null;
                if (!PerfectDodgeAfterimageModule.ShouldIncludeRenderer(mr.gameObject.name, shaderName)) continue;

                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount == 0) continue;

                BindSourceSurface(mpb, srcMat);
                Matrix4x4 drawMatrix = mr.transform.localToWorldMatrix;
                int subCount = Mathf.Max(1, mf.sharedMesh.subMeshCount);
                for (int sub = 0; sub < subCount; sub++)
                {
                    Graphics.DrawMesh(
                        mf.sharedMesh,
                        drawMatrix,
                        material,
                        renderLayer,
                        null,
                        sub,
                        mpb,
                        ShadowCastingMode.Off,
                        receiveShadows: false,
                        probeAnchor: null,
                        lightProbeUsage: LightProbeUsage.Off);
                }
            }
        }

        public void ClearAll()
        {
            active = false;
            age = 0f;
            trackedRoot = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();

            for (int i = 0; i < scratchBakedMeshes.Length; i++)
            {
                if (scratchBakedMeshes[i] != null)
                {
                    DestroyUnityObject(scratchBakedMeshes[i]);
                    scratchBakedMeshes[i] = null;
                }
            }

            if (runtimeMaterial != null)
            {
                DestroyUnityObject(runtimeMaterial);
                runtimeMaterial = null;
            }
            material = null;
        }

        private void EnsureMaterial()
        {
            if (settings.materialOverride != null)
            {
                material = settings.materialOverride;
                return;
            }
            if (material != null) return;

            Shader sh = Shader.Find("Stylized/Dodge Character Smear");
            if (sh != null)
            {
                runtimeMaterial = new Material(sh) { name = "Runtime_StylizedCharacterDodgeSmear" };
                material = runtimeMaterial;
            }
        }

        private static void BindSourceSurface(MaterialPropertyBlock targetMpb, Material sourceMat)
        {
            Texture tex = Texture2D.whiteTexture;
            Vector4 st = new(1f, 1f, 0f, 0f);
            Color col = Color.white;

            if (sourceMat != null)
            {
                if (sourceMat.HasProperty(BaseMapId))
                {
                    Texture found = sourceMat.GetTexture(BaseMapId);
                    if (found != null) tex = found;
                    Vector2 sc = sourceMat.GetTextureScale(BaseMapId);
                    Vector2 off = sourceMat.GetTextureOffset(BaseMapId);
                    st = new Vector4(sc.x, sc.y, off.x, off.y);
                }
                else if (sourceMat.HasProperty(MainTexId))
                {
                    Texture found = sourceMat.GetTexture(MainTexId);
                    if (found != null) tex = found;
                    Vector2 sc = sourceMat.GetTextureScale(MainTexId);
                    Vector2 off = sourceMat.GetTextureOffset(MainTexId);
                    st = new Vector4(sc.x, sc.y, off.x, off.y);
                }

                if (sourceMat.HasProperty(BaseColorId)) col = sourceMat.GetColor(BaseColorId);
                else if (sourceMat.HasProperty(LegacyColorId)) col = sourceMat.GetColor(LegacyColorId);
            }

            col.a = 1f;
            targetMpb.SetTexture(BaseMapId, tex);
            targetMpb.SetVector(BaseMapSTId, st);
            targetMpb.SetColor(BaseColorId, col);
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
