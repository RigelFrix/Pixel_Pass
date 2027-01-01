using UnityEngine;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Publishes the player's view-space chest position (<c>_PixelPassPlayerViewPos</c>) and cutout
    /// radius (<c>_PixelPassSeeThroughRadius</c>) as global shader properties each frame, preserving
    /// RigelFrix.github.io's scenery see-through dither contract without editing frozen PixelPass lit shaders.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/Camera/Camera Occlusion Broadcaster")]
    public sealed class CameraOcclusionBroadcaster : MonoBehaviour
    {
        private static readonly int PlayerViewPosId = Shader.PropertyToID("_PixelPassPlayerViewPos");
        private static readonly int SeeThroughRadiusId = Shader.PropertyToID("_PixelPassSeeThroughRadius");

        [Header("See-Through Shader Globals")]
        [Tooltip("Height above Player Root reported as the see-through cutout center (RigelFrix: 0.95 m).")]
        [SerializeField] private float chestHeight = 0.95f;
        [Min(0.1f)]
        [Tooltip("Screen-plane cutout radius in meters around the player (RigelFrix: 1.35 m).")]
        [SerializeField] private float seeThroughRadius = 1.35f;

        public float ChestHeight => chestHeight;
        public float SeeThroughRadius => seeThroughRadius;

        private void OnDisable()
        {
            ClearGlobals();
        }

        public void Publish(Camera drivenCamera, Transform playerRoot, bool isPlayerVisible)
        {
            if (!isActiveAndEnabled || drivenCamera == null || playerRoot == null || !isPlayerVisible)
            {
                ClearGlobals();
                return;
            }

            Vector3 chestWorld = playerRoot.position + (Vector3.up * chestHeight);
            Vector3 chestView = drivenCamera.worldToCameraMatrix.MultiplyPoint(chestWorld);
            Shader.SetGlobalVector(PlayerViewPosId, new Vector4(chestView.x, chestView.y, chestView.z, 1f));
            Shader.SetGlobalFloat(SeeThroughRadiusId, seeThroughRadius);
        }

        public static void ClearGlobals()
        {
            Shader.SetGlobalVector(PlayerViewPosId, new Vector4(0f, 0f, -9999f, 0f));
            Shader.SetGlobalFloat(SeeThroughRadiusId, 0f);
        }
    }
}
