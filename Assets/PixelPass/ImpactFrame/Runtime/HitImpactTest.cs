using UnityEngine;

namespace PixelPass
{
    /// <summary>
    /// Optional play-mode helper. Attach near the player and press H to fire a test hit.
    /// </summary>
    public sealed class HitImpactTest : MonoBehaviour
    {
        [SerializeField] private HitImpactPlayer player;
        [SerializeField] private Transform testTarget;
        [SerializeField] private float testDamage = 40f;
        [SerializeField] private bool testCrit;

        private void Reset()
        {
            player = GetComponent<HitImpactPlayer>();
            testTarget = transform;
        }

        private void Update()
        {
            if (player == null)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.H))
            {
                player.PlayHit(testDamage, testTarget != null ? testTarget : transform, testCrit);
            }
        }
    }
}
