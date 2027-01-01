using System.Collections.Generic;
using UnityEngine;

namespace PixelPass.Grass
{
    /// <summary>
    /// Collects grass displacers and feeds character positions to the grass material each tick.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Pixel Pass/Grass Character Driver")]
    public class PixelPassGrassCharacterDriver : MonoBehaviour
    {
        public const int MaxCharacters = 64;

        [SerializeField] private PixelPassGrassField grassField;
        [SerializeField] private float updateFramerate = 10f;

        private readonly Vector4[] m_Positions = new Vector4[MaxCharacters];
        private float m_Timer;

        private void Awake()
        {
            if (grassField == null)
                grassField = GetComponentInChildren<PixelPassGrassField>();
        }

        private void Update()
        {
            if (grassField == null || !grassField.isActiveAndEnabled)
                return;

            float interval = 1f / Mathf.Max(updateFramerate, 0.001f);
            m_Timer += Time.deltaTime;
            if (m_Timer < interval)
                return;

            m_Timer -= interval;
            PublishCharacters();
        }

        private void PublishCharacters()
        {
            int count = PixelPassGrassDisplacementRegistry.CopyActiveTo(m_Positions, MaxCharacters);
            grassField.SetCharacterPositions(m_Positions, count);
        }
    }
}
