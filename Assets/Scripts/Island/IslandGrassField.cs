using System;
using System.Runtime.InteropServices;
using EtherealStar.Locomotion;
using EtherealStar.Lighting;
using UnityEngine;

namespace EtherealStar.World.Island
{
    /// <summary>
    /// High-performance 1:1 port of RigelFrix.github.io's world-island.js grass field:
    /// - Single GPU ComputeBuffer uploaded once from pre-baked IslandGrassData binary
    /// - Frustum-culled 12x12 m spatial chunks drawn via Graphics.DrawMeshInstancedIndirect
    ///   (zero per-frame CPU copies, zero GC, works in both Scene View and Play Mode)
    /// - Real-time 256x256 ping-pong RenderTexture foot-trample trail under Niko's soles.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Island/Island Grass Field")]
    public sealed class IslandGrassField : MonoBehaviour
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct GrassInstanceGpu
        {
            public Vector4 PosAndSize;   // xyz = world root, w = tuft scale
            public Vector4 ColorAndMeta; // rgb = linear ground color, a = seed (0..0.999) + kind*2.0
        }

        private static readonly int InstancesId = Shader.PropertyToID("_GrassInstances");
        private static readonly int BaseInstanceId = Shader.PropertyToID("_GrassBaseInstance");
        private static readonly int TrailTexId = Shader.PropertyToID("_GrassTrailTex");
        private static readonly int TrailBoundsId = Shader.PropertyToID("_GrassTrailBounds");
        private static readonly int TrailShaderBoundsId = Shader.PropertyToID("_TrailBounds");
        private static readonly int FootDataId = Shader.PropertyToID("_FootData");
        private static readonly int FootRadiusId = Shader.PropertyToID("_FootRadius");

        [SerializeField] private IslandGrassData grassData;
        [SerializeField] private Material grassMaterial;
        [SerializeField] private Transform trampleTarget;
        [SerializeField] private int trailResolution = 256;
        [SerializeField] private float footRadius = 0.58f;

        private Mesh quadMesh;
        private ComputeBuffer instanceBuffer;
        private ComputeBuffer[] chunkArgsBuffers;
        private MaterialPropertyBlock[] chunkMpbs;
        private int[] chunkCounts;
        private Bounds[] chunkBounds;
        private readonly Plane[] frustumPlanes = new Plane[6];
        private Camera cachedMainCamera;

        // Ping-pong foot trample trail RTs (Play Mode only)
        private RenderTexture trailRead;
        private RenderTexture trailWrite;
        private Material trailMat;
        private Vector3 lastFootPos;
        private bool hasLastFootPos;
        private float trailIdleTime = 99f;

        public void Configure(IslandGrassData data, Material material, Transform target = null)
        {
            grassData = data;
            grassMaterial = material;
            trampleTarget = target;
            if (isActiveAndEnabled)
            {
                RebuildGpuResources();
            }
        }

        private void OnEnable()
        {
            StylizedWindMapGenerator.BindGlobal();
            RebuildGpuResources();
            if (Application.isPlaying)
            {
                InitTrailResources();
            }
        }

        private void OnDisable()
        {
            ReleaseGpuResources();
            ReleaseTrailResources();
        }

        private void Update()
        {
            if (instanceBuffer == null || grassMaterial == null || quadMesh == null || chunkArgsBuffers == null)
            {
                return;
            }

            bool useFrustumCull = false;
            if (Application.isPlaying)
            {
                StepFootTrail(Time.deltaTime);
                if (cachedMainCamera == null || !cachedMainCamera.isActiveAndEnabled)
                {
                    cachedMainCamera = Camera.main;
                }
                if (cachedMainCamera != null)
                {
                    GeometryUtility.CalculateFrustumPlanes(cachedMainCamera, frustumPlanes);
                    useFrustumCull = true;
                }
            }
            else
            {
                Shader.SetGlobalVector(TrailBoundsId, Vector4.zero);
            }

            int layer = gameObject.layer;
            for (int i = 0; i < chunkArgsBuffers.Length; i++)
            {
                if (chunkCounts[i] <= 0) continue;
                if (useFrustumCull && !GeometryUtility.TestPlanesAABB(frustumPlanes, chunkBounds[i])) continue;
                Graphics.DrawMeshInstancedIndirect(
                    quadMesh,
                    0,
                    grassMaterial,
                    chunkBounds[i],
                    chunkArgsBuffers[i],
                    0,
                    chunkMpbs[i],
                    UnityEngine.Rendering.ShadowCastingMode.Off,
                    receiveShadows: true,
                    layer: layer);
            }
        }

        private void RebuildGpuResources()
        {
            ReleaseGpuResources();

            if (grassData == null || grassData.PackedInstances == null || grassData.TotalInstanceCount <= 0 ||
                grassData.Chunks == null || grassData.Chunks.Length == 0)
            {
                return;
            }

            byte[] rawBytes = grassData.PackedInstances.bytes;
            int expectedBytes = grassData.TotalInstanceCount * 32;
            if (rawBytes == null || rawBytes.Length < expectedBytes)
            {
                return;
            }

            quadMesh = CreateGrassCardMesh();

            GrassInstanceGpu[] instances = new GrassInstanceGpu[grassData.TotalInstanceCount];
            GCHandle handle = GCHandle.Alloc(instances, GCHandleType.Pinned);
            try
            {
                Marshal.Copy(rawBytes, 0, handle.AddrOfPinnedObject(), expectedBytes);
            }
            finally
            {
                handle.Free();
            }

            instanceBuffer = new ComputeBuffer(grassData.TotalInstanceCount, 32, ComputeBufferType.Structured);
            instanceBuffer.SetData(instances);

            int chunkCount = grassData.Chunks.Length;
            chunkArgsBuffers = new ComputeBuffer[chunkCount];
            chunkMpbs = new MaterialPropertyBlock[chunkCount];
            chunkCounts = new int[chunkCount];
            chunkBounds = new Bounds[chunkCount];

            uint indexCount = quadMesh.GetIndexCount(0);
            uint[] args = new uint[5];
            args[0] = indexCount;
            args[2] = quadMesh.GetIndexStart(0);
            args[3] = quadMesh.GetBaseVertex(0);
            args[4] = 0;

            for (int i = 0; i < chunkCount; i++)
            {
                IslandGrassData.ChunkDesc c = grassData.Chunks[i];
                chunkCounts[i] = c.Count;
                chunkBounds[i] = c.Bounds;

                args[1] = (uint)Mathf.Max(0, c.Count);
                ComputeBuffer argBuf = new ComputeBuffer(1, 5 * sizeof(uint), ComputeBufferType.IndirectArguments);
                argBuf.SetData(args);
                chunkArgsBuffers[i] = argBuf;

                MaterialPropertyBlock mpb = new MaterialPropertyBlock();
                mpb.SetBuffer(InstancesId, instanceBuffer);
                mpb.SetInt(BaseInstanceId, c.StartIndex);
                chunkMpbs[i] = mpb;
            }
        }

        private void InitTrailResources()
        {
            ReleaseTrailResources();
            Shader trailShader = Shader.Find("Hidden/Stylized/Grass Trail");
            if (trailShader == null) return;

            trailMat = new Material(trailShader) { hideFlags = HideFlags.HideAndDontSave };
            int res = Mathf.Clamp(trailResolution, 64, 512);
            trailRead = CreateTrailRt(res);
            trailWrite = CreateTrailRt(res);
            ClearRt(trailRead);
            ClearRt(trailWrite);

            if (trampleTarget == null)
            {
                CharacterLocomotionController loco = FindAnyObjectByType<CharacterLocomotionController>();
                if (loco != null) trampleTarget = loco.transform;
            }

            PublishTrailGlobals(enabled: true);
        }

        private void StepFootTrail(float dt)
        {
            if (trailMat == null || trailRead == null || trailWrite == null || grassData == null)
            {
                Shader.SetGlobalVector(TrailBoundsId, Vector4.zero);
                return;
            }

            if (trampleTarget == null)
            {
                CharacterLocomotionController loco = FindAnyObjectByType<CharacterLocomotionController>();
                if (loco != null) trampleTarget = loco.transform;
            }

            bool onGround = false;
            Vector2 footXZ = new(9999f, 9999f);
            Vector2 moveXZ = Vector2.zero;

            if (trampleTarget != null)
            {
                Vector3 pos = trampleTarget.position;
                // ThreeToUnity maps Three (x_t, y, z_t) -> Unity (z_t, y, x_t), so Three XZ is (pos.z, pos.x)
                float groundH = IslandMapMath.GroundAtThree(pos.z, pos.x);
                onGround = Mathf.Abs(pos.y - groundH) < 0.45f;

                if (onGround)
                {
                    footXZ = new Vector2(pos.x, pos.z);
                    if (hasLastFootPos && dt > 1e-4f)
                    {
                        float mx = pos.x - lastFootPos.x;
                        float mz = pos.z - lastFootPos.z;
                        float dist = Mathf.Sqrt(mx * mx + mz * mz);
                        float speed = dist / dt;
                        if (speed > 0.3f && speed < 40f && dist > 1e-4f)
                        {
                            float along = Mathf.Min(1f, speed / 4f) / dist;
                            moveXZ = new Vector2(mx * along, mz * along);
                        }
                    }
                    lastFootPos = pos;
                    hasLastFootPos = true;
                }
            }

            trailIdleTime = onGround ? 0f : trailIdleTime + dt;
            if (trailIdleTime > 8f)
            {
                PublishTrailGlobals(enabled: true);
                return;
            }

            float decay = Mathf.Exp(-dt * 0.70f);
            trailMat.SetVector(TrailShaderBoundsId, new Vector4(grassData.BoundsMinXZ.x, grassData.BoundsMinXZ.y, grassData.Span, decay));
            trailMat.SetVector(FootDataId, new Vector4(footXZ.x, footXZ.y, moveXZ.x, moveXZ.y));
            trailMat.SetFloat(FootRadiusId, footRadius);

            Graphics.Blit(trailRead, trailWrite, trailMat);
            (trailRead, trailWrite) = (trailWrite, trailRead);
            PublishTrailGlobals(enabled: true);
        }

        private void PublishTrailGlobals(bool enabled)
        {
            if (!enabled || grassData == null || trailRead == null)
            {
                Shader.SetGlobalVector(TrailBoundsId, Vector4.zero);
                return;
            }

            Shader.SetGlobalTexture(TrailTexId, trailRead);
            Shader.SetGlobalVector(TrailBoundsId, new Vector4(
                grassData.BoundsMinXZ.x,
                grassData.BoundsMinXZ.y,
                1f / Mathf.Max(grassData.Span, 1f),
                1f));
        }

        private static RenderTexture CreateTrailRt(int res)
        {
            RenderTexture rt = new RenderTexture(res, res, 0, RenderTextureFormat.ARGBHalf)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                autoGenerateMips = false,
                hideFlags = HideFlags.HideAndDontSave
            };
            rt.Create();
            return rt;
        }

        private static void ClearRt(RenderTexture rt)
        {
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = prev;
        }

        private static Mesh CreateGrassCardMesh()
        {
            // 3-segment curved blade card (x in [-0.5, 0.5], y in [0, 1]) so quadratic wind bending
            // arches blades smoothly along the 3D wind vector instead of rotating like a rigid plane.
            const int segs = 3;
            Vector3[] verts = new Vector3[(segs + 1) * 2];
            Vector2[] uvs = new Vector2[(segs + 1) * 2];
            int[] tris = new int[segs * 6];

            for (int row = 0; row <= segs; row++)
            {
                float v = row / (float)segs;
                int vi = row * 2;
                verts[vi] = new Vector3(-0.5f, v, 0f);
                verts[vi + 1] = new Vector3(0.5f, v, 0f);
                uvs[vi] = new Vector2(0f, v);
                uvs[vi + 1] = new Vector2(1f, v);

                if (row < segs)
                {
                    int ti = row * 6;
                    tris[ti] = vi;
                    tris[ti + 1] = vi + 3;
                    tris[ti + 2] = vi + 1;
                    tris[ti + 3] = vi;
                    tris[ti + 4] = vi + 2;
                    tris[ti + 5] = vi + 3;
                }
            }

            Mesh m = new Mesh { name = "Island_GrassCurvedCard", hideFlags = HideFlags.HideAndDontSave };
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        private void ReleaseGpuResources()
        {
            if (instanceBuffer != null)
            {
                instanceBuffer.Release();
                instanceBuffer = null;
            }

            if (chunkArgsBuffers != null)
            {
                for (int i = 0; i < chunkArgsBuffers.Length; i++)
                {
                    chunkArgsBuffers[i]?.Release();
                }
                chunkArgsBuffers = null;
            }

            chunkMpbs = null;
            chunkCounts = null;
            chunkBounds = null;

            if (quadMesh != null)
            {
                if (Application.isPlaying) Destroy(quadMesh);
                else DestroyImmediate(quadMesh);
                quadMesh = null;
            }
        }

        private void ReleaseTrailResources()
        {
            if (trailRead != null)
            {
                trailRead.Release();
                DestroyImmediate(trailRead);
                trailRead = null;
            }

            if (trailWrite != null)
            {
                trailWrite.Release();
                DestroyImmediate(trailWrite);
                trailWrite = null;
            }

            if (trailMat != null)
            {
                DestroyImmediate(trailMat);
                trailMat = null;
            }

            Shader.SetGlobalVector(TrailBoundsId, Vector4.zero);
        }
    }
}
