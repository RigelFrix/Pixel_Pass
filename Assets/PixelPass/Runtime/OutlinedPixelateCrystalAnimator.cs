using UnityEngine;

namespace PixelPass
{
    public sealed class OutlinedPixelateCrystalAnimator : MonoBehaviour
    {
        [SerializeField]
        private float rotationSpeed = 180f;

        [SerializeField]
        private float floatAmplitude = 0.05f;

        [SerializeField]
        private float floatFrequency = 2f;

        [SerializeField]
        private float baseHeight = 0.7f;

        private void Update()
        {
            Vector3 localPosition = transform.localPosition;
            localPosition.y = baseHeight + Mathf.Sin(Time.time * floatFrequency) * floatAmplitude;
            transform.localPosition = localPosition;

            transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.Self);
        }
    }
}
