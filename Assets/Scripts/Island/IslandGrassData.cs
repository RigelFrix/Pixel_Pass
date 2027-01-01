using System;
using UnityEngine;

namespace EtherealStar.World.Island
{
    /// <summary>
    /// Pre-baked GPU-instanced grass layout for the RigelFrix Island (exact world-island.js scatter).
    /// Raw 32-byte-per-tuft instance payload lives in a compact binary TextAsset so scene load stays
    /// instantaneous (< 5 ms) with zero YAML bloat.
    /// </summary>
    [CreateAssetMenu(menuName = "Ethereal Star/Island/Island Grass Data", fileName = "IslandGrassData")]
    public sealed class IslandGrassData : ScriptableObject
    {
        [Serializable]
        public struct ChunkDesc
        {
            public int StartIndex;
            public int Count;
            public Bounds Bounds;
        }

        [Header("World Space Grid Bounds (Unity XZ)")]
        public Vector2 BoundsMinXZ = new(-44f, -44f);
        public float Span = 88f;
        public float ChunkSize = 12f;
        public int TotalInstanceCount;

        [Header("Packed Binary Payload (32 bytes / instance: posAndSize + colorAndMeta)")]
        public TextAsset PackedInstances;

        [Header("Spatial Frustum-Culling Chunks")]
        public ChunkDesc[] Chunks = Array.Empty<ChunkDesc>();
    }
}
