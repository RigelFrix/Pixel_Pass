using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Character
{
    /// <summary>
    /// Computes area-weighted, position-welded smooth normals matching RigelFrix world-niko.js
    /// (buildSmoothInkAttributes) and stores them in <see cref="Mesh.tangents"/> so Unity's
    /// SkinnedMeshRenderer skins them automatically and Stylized/Character Lit's Outline pass
    /// never cracks apart at UV or hard-edge seams.
    /// </summary>
    public static class SmoothOutlineNormals
    {
        private readonly struct PosKey : IEquatable<PosKey>
        {
            public readonly int X;
            public readonly int Y;
            public readonly int Z;

            public PosKey(Vector3 v)
            {
                X = Mathf.RoundToInt(v.x * 10000f);
                Y = Mathf.RoundToInt(v.y * 10000f);
                Z = Mathf.RoundToInt(v.z * 10000f);
            }

            public bool Equals(PosKey other) => X == other.X && Y == other.Y && Z == other.Z;
            public override bool Equals(object obj) => obj is PosKey other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        }

        private static readonly HashSet<int> BakedMeshInstanceIds = new();

        public static void BakeHierarchy(Transform root)
        {
            if (root == null) return;

            SkinnedMeshRenderer[] skinned = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < skinned.Length; i++)
            {
                SkinnedMeshRenderer smr = skinned[i];
                if (smr == null || IsDecalName(smr.name)) continue;
                BakeIntoTangents(smr.sharedMesh);
            }

            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || IsDecalName(mf.name)) continue;
                BakeIntoTangents(mf.sharedMesh);
            }
        }

        public static bool BakeIntoTangents(Mesh mesh)
        {
            if (mesh == null || !mesh.isReadable) return false;
            int id = mesh.GetInstanceID();
            if (BakedMeshInstanceIds.Contains(id)) return false;

            Vector3[] verts = mesh.vertices;
            int count = verts != null ? verts.Length : 0;
            if (count < 3) return false;

            Vector3[] normals = mesh.normals;
            Vector4[] existingTangents = mesh.tangents;
            if (normals != null && normals.Length == count && existingTangents != null && existingTangents.Length == count)
            {
                int aligned = 0;
                int probeStep = Mathf.Max(1, count / 16);
                int probed = 0;
                for (int i = 0; i < count; i += probeStep)
                {
                    Vector3 t = new Vector3(existingTangents[i].x, existingTangents[i].y, existingTangents[i].z);
                    if (Vector3.Dot(normals[i], t) > 0.25f) aligned++;
                    probed++;
                }
                if (probed > 0 && aligned * 2 >= probed)
                {
                    BakedMeshInstanceIds.Add(id);
                    return false;
                }
            }

            Dictionary<PosKey, Vector3> sums = new(count);
            int subMeshCount = mesh.subMeshCount;
            for (int sm = 0; sm < subMeshCount; sm++)
            {
                int[] tris = mesh.GetTriangles(sm);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];
                    Vector3 a = verts[i0];
                    Vector3 b = verts[i1];
                    Vector3 c = verts[i2];
                    Vector3 fn = Vector3.Cross(b - a, c - a);

                    Accumulate(sums, new PosKey(a), fn);
                    Accumulate(sums, new PosKey(b), fn);
                    Accumulate(sums, new PosKey(c), fn);
                }
            }

            Vector4[] smoothTangents = new Vector4[count];
            bool hasNormals = normals != null && normals.Length == count;
            for (int i = 0; i < count; i++)
            {
                Vector3 sn;
                if (sums.TryGetValue(new PosKey(verts[i]), out Vector3 sum) && sum.sqrMagnitude > 1e-10f)
                {
                    sn = sum.normalized;
                }
                else
                {
                    sn = hasNormals ? normals[i] : Vector3.up;
                }

                // Keep welded smooth normal in the same hemisphere as the vertex normal so the shader's
                // self-detecting dot(normalOS, tangentOS.xyz) > 0.25 check always selects it cleanly.
                if (hasNormals && Vector3.Dot(sn, normals[i]) < 0.28f)
                {
                    sn = (sn + normals[i]).normalized;
                }

                smoothTangents[i] = new Vector4(sn.x, sn.y, sn.z, 1f);
            }

            mesh.tangents = smoothTangents;
            BakedMeshInstanceIds.Add(id);
            return true;
        }

        private static void Accumulate(Dictionary<PosKey, Vector3> sums, PosKey key, Vector3 faceNormal)
        {
            if (sums.TryGetValue(key, out Vector3 prev))
            {
                sums[key] = prev + faceNormal;
            }
            else
            {
                sums.Add(key, faceNormal);
            }
        }

        private static bool IsDecalName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("Brow", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
