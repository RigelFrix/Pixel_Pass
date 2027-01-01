using UnityEngine;

namespace PixelPass.Grass
{
    /// <summary>
    /// Add to characters that should push grass aside. Radius is world units (Dylearn grass_displacement_size).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Pixel Pass/Grass Displacement")]
    public class PixelPassGrassDisplacement : MonoBehaviour
    {
        [SerializeField] private float displacementRadius = 0.5f;

        public float DisplacementRadius => displacementRadius;

        public Vector4 ToShaderVector()
        {
            Vector3 position = transform.position;
            return new Vector4(position.x, position.y, position.z, displacementRadius);
        }

        private void OnEnable()
        {
            PixelPassGrassDisplacementRegistry.Register(this);
        }

        private void OnDisable()
        {
            PixelPassGrassDisplacementRegistry.Unregister(this);
        }
    }
}
