using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Zero-GC pooled colorized manga contour echo renderer (<c>Stylized/Manga Contour Echo</c>).
    /// Captures short-lived baked snapshots of Niko's actual posed meshes along his trajectory during
    /// directional Perfect Dodges, attacks, and aerial maneuvers, rendering them as jagged, directional
    /// colorized manga smear frames that preserve Niko's clothing/hair/skin palette.
    /// </summary>
    public sealed class MangaContourEchoRenderer
    {
        private const int MaxEchoSlots = 4;
        private const int MaxSkinnedMeshesPerEcho = 18;
        private const int MaxStaticMeshesPerEcho = 8;

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapSTId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int AccentColorId = Shader.PropertyToID("_AccentColor");
        private static readonly int InkColorId = Shader.PropertyToID("_InkColor");
        private static readonly int MotionDirWSId = Shader.PropertyToID("_MotionDirWS");
        private static readonly int PivotWSId = Shader.PropertyToID("_PivotWS");
        private static readonly int DeformParamsId = Shader.PropertyToID("_DeformParams");
        private static readonly int AnimParamsId = Shader.PropertyToID("_AnimParams");

        private struct BakedEntry
        {
            public Mesh Mesh;
            public Matrix4x4 Matrix;
            public Texture MainTex;
            public Vector4 MainTexST;
            public Color BaseColor;
            public int SubMeshCount;
        }

        private sealed class EchoSlot
        {
            public bool Alive;
            public float Age;
            public float Duration;
            public float Opacity;
            public float Seed;
            public float Stretch;
            public float SpikeAmp;
            public float ColorBlend;
            public float HatchStrength;
            public Color AccentColor;
            public Color InkColor;
            public Vector3 MotionDirWS;
            public Vector3 PivotWS;
            public float CharHeight;
            public int BakedCount;
            public int StaticCount;
            public readonly BakedEntry[] Baked = new BakedEntry[MaxSkinnedMeshesPerEcho];
            public readonly BakedEntry[] Statics = new BakedEntry[MaxStaticMeshesPerEcho];
            public MaterialPropertyBlock Mpb;
        }

        private readonly EchoSlot[] slots = new EchoSlot[MaxEchoSlots];
        private readonly List<SkinnedMeshRenderer> skinnedScratch = new(24);
        private readonly List<MeshRenderer> staticScratch = new(16);
        private Material echoMaterial;
        private int totalEchoesSpawned;
        private bool disposed;

        public int ActiveEchoCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null && slots[i].Alive) c++;
                }
                return c;
            }
        }

        public int TotalEchoesSpawned => totalEchoesSpawned;
        public bool HasRenderMaterial => echoMaterial != null;

        public MangaContourEchoRenderer()
        {
            for (int i = 0; i < MaxEchoSlots; i++)
            {
                EchoSlot slot = new()
                {
                    Mpb = new MaterialPropertyBlock()
                };
                for (int m = 0; m < MaxSkinnedMeshesPerEcho; m++)
                {
                    Mesh mesh = new() { name = $"MangaContourEcho_{i}_{m}" };
                    mesh.MarkDynamic();
                    slot.Baked[m].Mesh = mesh;
                }
                slots[i] = slot;
            }
            EnsureMaterial();
        }

        /// <summary>
        /// Captures one colorized contour echo snapshot of <paramref name="characterRoot"/> at its
        /// current posed world transform without modifying the character rig or materials.
        /// </summary>
        public bool CaptureEcho(
            Transform characterRoot,
            Vector3 pivotWS,
            float charHeight,
            Vector3 motionDirWS,
            MangaMotionDeformConfig.ActionProfile profile,
            float intensityScale)
        {
            if (disposed || characterRoot == null || profile == null) return false;
            EnsureMaterial();

            EchoSlot slot = AllocateSlot();
            slot.Alive = true;
            slot.Age = 0f;
            slot.Duration = Mathf.Clamp(profile.echoDuration, 0.06f, 0.45f);
            slot.Opacity = Mathf.Clamp01(profile.echoOpacity * Mathf.Clamp(intensityScale, 0.25f, 1.35f));
            slot.Seed = 1.3f + ((++totalEchoesSpawned * 17.37f) % 83f);
            slot.Stretch = profile.directionalStretch * 0.85f * Mathf.Clamp(intensityScale, 0.4f, 1.3f);
            slot.SpikeAmp = profile.contourDisplacement * 0.95f * Mathf.Clamp(intensityScale, 0.4f, 1.3f);
            slot.ColorBlend = profile.colorBlend;
            slot.HatchStrength = profile.hatchStrength;
            slot.AccentColor = profile.accentColor;
            slot.InkColor = profile.inkColor;
            slot.MotionDirWS = motionDirWS.sqrMagnitude > 1e-4f ? motionDirWS.normalized : characterRoot.forward;
            slot.PivotWS = pivotWS;
            slot.CharHeight = Mathf.Max(0.65f, charHeight);
            slot.BakedCount = 0;
            slot.StaticCount = 0;

            float boundsExpand = slot.Stretch * 2.2f + slot.SpikeAmp * 2.5f + 0.5f;

            skinnedScratch.Clear();
            characterRoot.GetComponentsInChildren(includeInactive: false, skinnedScratch);
            for (int i = 0; i < skinnedScratch.Count && slot.BakedCount < MaxSkinnedMeshesPerEcho; i++)
            {
                SkinnedMeshRenderer smr = skinnedScratch[i];
                if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;

                Material srcMat = smr.sharedMaterial;
                string shaderName = srcMat != null && srcMat.shader != null ? srcMat.shader.name : null;
                if (!PerfectDodgeAfterimageModule.ShouldIncludeRenderer(smr.gameObject.name, shaderName)) continue;

                int idx = slot.BakedCount;
                Mesh mesh = slot.Baked[idx].Mesh;
                smr.BakeMesh(mesh, useScale: true);
                if (mesh.vertexCount == 0) continue;

                mesh.RecalculateBounds();
                Bounds b = mesh.bounds;
                b.Expand(boundsExpand);
                mesh.bounds = b;

                ExtractSurface(srcMat, out Texture tex, out Vector4 st, out Color col);
                slot.Baked[idx].Matrix = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                slot.Baked[idx].MainTex = tex;
                slot.Baked[idx].MainTexST = st;
                slot.Baked[idx].BaseColor = col;
                slot.Baked[idx].SubMeshCount = Mathf.Max(1, mesh.subMeshCount);
                slot.BakedCount++;
            }

            staticScratch.Clear();
            characterRoot.GetComponentsInChildren(includeInactive: false, staticScratch);
            for (int i = 0; i < staticScratch.Count && slot.StaticCount < MaxStaticMeshesPerEcho; i++)
            {
                MeshRenderer mr = staticScratch[i];
                if (mr == null || !mr.enabled) continue;

                Material srcMat = mr.sharedMaterial;
                string shaderName = srcMat != null && srcMat.shader != null ? srcMat.shader.name : null;
                if (!PerfectDodgeAfterimageModule.ShouldIncludeRenderer(mr.gameObject.name, shaderName)) continue;

                MeshFilter mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount == 0) continue;

                ExtractSurface(srcMat, out Texture tex, out Vector4 st, out Color col);
                int idx = slot.StaticCount++;
                slot.Statics[idx] = new BakedEntry
                {
                    Mesh = mf.sharedMesh,
                    Matrix = mr.transform.localToWorldMatrix,
                    MainTex = tex,
                    MainTexST = st,
                    BaseColor = col,
                    SubMeshCount = Mathf.Max(1, mf.sharedMesh.subMeshCount)
                };
            }

            if (slot.BakedCount == 0 && slot.StaticCount == 0)
            {
                slot.Alive = false;
                return false;
            }
            return true;
        }

        public void TickAndRender(float dt, float animPhase, Camera activeCamera, int renderLayer)
        {
            if (disposed || dt < 0f) return;

            bool canDraw = echoMaterial != null && activeCamera != null;
            for (int i = 0; i < slots.Length; i++)
            {
                EchoSlot s = slots[i];
                if (s == null || !s.Alive) continue;

                s.Age += dt;
                float u = s.Age / Mathf.Max(0.04f, s.Duration);
                if (u >= 1f)
                {
                    s.Alive = false;
                    continue;
                }

                if (!canDraw) continue;

                s.Mpb.SetColor(AccentColorId, s.AccentColor);
                s.Mpb.SetColor(InkColorId, s.InkColor);
                s.Mpb.SetVector(MotionDirWSId, new Vector4(s.MotionDirWS.x, s.MotionDirWS.y, s.MotionDirWS.z, 0f));
                s.Mpb.SetVector(PivotWSId, new Vector4(s.PivotWS.x, s.PivotWS.y, s.PivotWS.z, s.CharHeight));
                s.Mpb.SetVector(DeformParamsId, new Vector4(s.Stretch, s.SpikeAmp, s.ColorBlend, s.HatchStrength));
                s.Mpb.SetVector(AnimParamsId, new Vector4(u, s.Opacity, s.Seed, animPhase));

                for (int b = 0; b < s.BakedCount; b++)
                {
                    DrawEntry(in s.Baked[b], s.Mpb, renderLayer, activeCamera);
                }
                for (int st = 0; st < s.StaticCount; st++)
                {
                    DrawEntry(in s.Statics[st], s.Mpb, renderLayer, activeCamera);
                }
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null)
                {
                    slots[i].Alive = false;
                    slots[i].Age = 0f;
                    slots[i].BakedCount = 0;
                    slots[i].StaticCount = 0;
                }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            ClearAll();
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) continue;
                for (int m = 0; m < MaxSkinnedMeshesPerEcho; m++)
                {
                    if (slots[i].Baked[m].Mesh != null)
                    {
                        SafeDestroy(slots[i].Baked[m].Mesh);
                        slots[i].Baked[m].Mesh = null;
                    }
                }
            }
            if (echoMaterial != null) SafeDestroy(echoMaterial);
            echoMaterial = null;
        }

        private void DrawEntry(in BakedEntry e, MaterialPropertyBlock mpb, int layer, Camera cam)
        {
            if (e.Mesh == null) return;
            mpb.SetTexture(BaseMapId, e.MainTex != null ? e.MainTex : Texture2D.whiteTexture);
            mpb.SetVector(BaseMapSTId, e.MainTexST);
            mpb.SetColor(BaseColorId, e.BaseColor);

            for (int sub = 0; sub < e.SubMeshCount; sub++)
            {
                Graphics.DrawMesh(
                    e.Mesh,
                    e.Matrix,
                    echoMaterial,
                    layer,
                    cam,
                    sub,
                    mpb,
                    ShadowCastingMode.Off,
                    receiveShadows: false,
                    probeAnchor: null,
                    lightProbeUsage: LightProbeUsage.Off);
            }
        }

        private EchoSlot AllocateSlot()
        {
            EchoSlot oldest = slots[0];
            float bestAge = -1f;
            for (int i = 0; i < slots.Length; i++)
            {
                if (!slots[i].Alive) return slots[i];
                if (slots[i].Age > bestAge)
                {
                    bestAge = slots[i].Age;
                    oldest = slots[i];
                }
            }
            return oldest;
        }

        private void EnsureMaterial()
        {
            if (echoMaterial != null) return;
            Shader sh = Shader.Find("Stylized/Manga Contour Echo");
            if (sh != null)
            {
                echoMaterial = new Material(sh) { name = "Runtime_StylizedMangaContourEcho" };
            }
        }

        private static void ExtractSurface(Material srcMat, out Texture tex, out Vector4 st, out Color col)
        {
            tex = Texture2D.whiteTexture;
            st = new Vector4(1f, 1f, 0f, 0f);
            col = Color.white;
            if (srcMat == null) return;

            if (srcMat.HasProperty(BaseMapId))
            {
                Texture t = srcMat.GetTexture(BaseMapId);
                if (t != null) tex = t;
                Vector2 sc = srcMat.GetTextureScale(BaseMapId);
                Vector2 of = srcMat.GetTextureOffset(BaseMapId);
                st = new Vector4(sc.x, sc.y, of.x, of.y);
            }
            else if (srcMat.HasProperty(MainTexId))
            {
                Texture t = srcMat.GetTexture(MainTexId);
                if (t != null) tex = t;
            }

            if (srcMat.HasProperty(BaseColorId)) col = srcMat.GetColor(BaseColorId);
            else if (srcMat.HasProperty(LegacyColorId)) col = srcMat.GetColor(LegacyColorId);
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
