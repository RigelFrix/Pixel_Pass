using UnityEngine;

namespace EtherealStar.Locomotion
{
    public class AnimatorLocomotionBridge : MonoBehaviour
    {
        [SerializeField] private float blendSmoothTime = 0.1f;

        private int horizontal;
        private int vertical;
        private int locomotionSpeed;
        private int isLockedOn;
        private Animator animator;
        private bool wasLockedOn;
        private bool delegatedToPlayableGraph;

        private void Awake()
        {
            CharacterLocomotionController loco = GetComponent<CharacterLocomotionController>();
            if (loco != null && loco.enabled)
            {
                delegatedToPlayableGraph = true;
                return;
            }

            animator = ResolveAnimator();
            horizontal = Animator.StringToHash("Horizontal");
            vertical = Animator.StringToHash("Vertical");
            locomotionSpeed = Animator.StringToHash("LocomotionSpeed");
            isLockedOn = Animator.StringToHash("IsLockedOn");
        }

        private Animator ResolveAnimator()
        {
            Animator own = GetComponent<Animator>();
            if (own != null && own.enabled && own.avatar != null)
            {
                return own;
            }

            Animator[] childAnimators = GetComponentsInChildren<Animator>(false);
            for (int i = 0; i < childAnimators.Length; i++)
            {
                if (childAnimators[i] != null && childAnimators[i].enabled)
                {
                    return childAnimators[i];
                }
            }

            return own;
        }

        public void SetLocomotionMode(bool lockedOn)
        {
            if (delegatedToPlayableGraph || animator == null || animator.runtimeAnimatorController == null)
            {
                return;
            }

            if (lockedOn != wasLockedOn)
            {
                animator.SetBool(isLockedOn, lockedOn);
                SnapLockOnParameters(0f, 0f, 0f);
                wasLockedOn = lockedOn;
            }
        }

        public void UpdateFreeRoamAnimatorValues(float verticalMovement)
        {
            if (delegatedToPlayableGraph || animator == null || animator.runtimeAnimatorController == null)
            {
                return;
            }

            float snappedVertical = SnapAxis(verticalMovement);

            animator.SetFloat(horizontal, 0f, blendSmoothTime, Time.deltaTime);
            animator.SetFloat(vertical, snappedVertical, blendSmoothTime, Time.deltaTime);
        }

        public void UpdateLockOnAnimatorValues(float horizontalMovement, float verticalMovement, float speed)
        {
            if (delegatedToPlayableGraph || animator == null || animator.runtimeAnimatorController == null)
            {
                return;
            }

            Vector2 snappedDirection = SnapToEightDirections(new Vector2(horizontalMovement, verticalMovement));

            animator.SetFloat(horizontal, snappedDirection.x, blendSmoothTime, Time.deltaTime);
            animator.SetFloat(vertical, snappedDirection.y, blendSmoothTime, Time.deltaTime);
            animator.SetFloat(locomotionSpeed, speed, blendSmoothTime, Time.deltaTime);
        }

        private static Vector2 SnapToEightDirections(Vector2 direction)
        {
            if (direction.sqrMagnitude < 0.001f)
            {
                return Vector2.zero;
            }

            float angle = Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;
            float snappedAngle = Mathf.Round(angle / 45f) * 45f;
            float radians = snappedAngle * Mathf.Deg2Rad;
            const float diagonal = 0.7071067f;

            float snappedX = Mathf.Sin(radians);
            float snappedY = Mathf.Cos(radians);

            if (Mathf.Approximately(Mathf.Abs(snappedX), diagonal))
            {
                snappedX = Mathf.Sign(snappedX) * diagonal;
            }

            if (Mathf.Approximately(Mathf.Abs(snappedY), diagonal))
            {
                snappedY = Mathf.Sign(snappedY) * diagonal;
            }

            return new Vector2(snappedX, snappedY);
        }

        private void SnapLockOnParameters(float horizontalValue, float verticalValue, float speedValue)
        {
            animator.SetFloat(horizontal, horizontalValue);
            animator.SetFloat(vertical, verticalValue);
            animator.SetFloat(locomotionSpeed, speedValue);
        }

        private static float SnapAxis(float value)
        {
            if (value > 0f && value < 0.55f)
            {
                return 0.5f;
            }

            if (value > 0.55f)
            {
                return 1f;
            }

            if (value < 0f && value > -0.55f)
            {
                return -0.5f;
            }

            if (value < -0.55f)
            {
                return -1f;
            }

            return 0f;
        }
    }
}
