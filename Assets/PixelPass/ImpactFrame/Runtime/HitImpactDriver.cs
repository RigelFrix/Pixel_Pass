using UnityEngine;

namespace PixelPass
{
    [DefaultExecutionOrder(-100)]
    public sealed class HitImpactDriver : MonoBehaviour
    {
        private void Update()
        {
            HitImpactService.Tick();
        }
    }
}
