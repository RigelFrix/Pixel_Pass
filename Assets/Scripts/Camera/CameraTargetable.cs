using UnityEngine;

namespace EtherealStar.CameraRig
{
    [DisallowMultipleComponent]
    public class CameraTargetable : MonoBehaviour
    {
        [Tooltip("Optional. Leave empty to use this object's transform as the focus point.")]
        [SerializeField] private Transform focusPoint;
        [Tooltip("Optional offset applied when the camera frames this target.")]
        [SerializeField] private Vector3 focusOffset;

        public Transform FocusTransform => focusPoint != null ? focusPoint : transform;
        public Vector3 FocusPoint => FocusTransform.position + focusOffset;
    }
}
