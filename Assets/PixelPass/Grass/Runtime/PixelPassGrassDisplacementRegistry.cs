using System.Collections.Generic;
using UnityEngine;

namespace PixelPass.Grass
{
    /// <summary>
    /// Avoids FindObjectsByType when publishing character positions to grass.
    /// </summary>
    internal static class PixelPassGrassDisplacementRegistry
    {
        private static readonly List<PixelPassGrassDisplacement> s_Active = new();

        internal static void Register(PixelPassGrassDisplacement displacement)
        {
            if (displacement == null || s_Active.Contains(displacement))
                return;

            s_Active.Add(displacement);
        }

        internal static void Unregister(PixelPassGrassDisplacement displacement)
        {
            if (displacement == null)
                return;

            s_Active.Remove(displacement);
        }

        internal static int CopyActiveTo(Vector4[] scratch, int maxCount)
        {
            int count = 0;
            for (int i = s_Active.Count - 1; i >= 0; i--)
            {
                PixelPassGrassDisplacement displacement = s_Active[i];
                if (displacement == null)
                {
                    s_Active.RemoveAt(i);
                    continue;
                }

                if (!displacement.isActiveAndEnabled)
                    continue;

                if (count >= maxCount)
                    break;

                scratch[count++] = displacement.ToShaderVector();
            }

            return count;
        }
    }
}
