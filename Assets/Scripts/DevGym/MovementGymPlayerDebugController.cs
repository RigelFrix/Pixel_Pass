using EtherealStar.Locomotion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EtherealStar.DevGym
{
    /// <summary>
    /// Separates Movement Gym development/testing hotkeys away from <see cref="CharacterLocomotionController"/>.
    /// Runs at execution order 95 (strictly before locomotion at 100) so triggered inputs execute on the same frame.
    /// Moves the Backflip stunt test from Key.B -> Key.Y to resolve the live collision with
    /// <see cref="CombatSparringDummyController"/>'s DoubleSpinSlash hotkey (Key.B).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(95)]
    [AddComponentMenu("Ethereal Star/Dev Gym/Movement Gym Player Debug Controller")]
    public sealed class MovementGymPlayerDebugController : MonoBehaviour
    {
        [Header("Target")]
        [SerializeField] private CharacterLocomotionController locomotion;

        [Header("DevGym Player Test Hotkeys")]
        [Tooltip("Triggers the 3-Hit Kick Combo (LowKick -> HighKick -> ComboTornadoKick).")]
        [SerializeField] private Key kickComboKey = Key.K;

        [Tooltip("Triggers the Running Flip-Kick / Grounded Tornado Kick test.")]
        [SerializeField] private Key tornadoKickTestKey = Key.U;

        [Tooltip("Triggers the plain Deku Smash Leap Punch without the anime impact-frame effect.")]
        [SerializeField] private Key plainSmashPunchTestKey = Key.J;

        [Tooltip("Triggers the 360 Backflip stunt test (moved off Key.B to avoid Dummy DoubleSpinSlash collision).")]
        [SerializeField] private Key backflipStuntTestKey = Key.Y;

        [SerializeField] private bool enableDebugHotkeys = true;

        public Key KickComboKey => kickComboKey;
        public Key TornadoKickTestKey => tornadoKickTestKey;
        public Key PlainSmashPunchTestKey => plainSmashPunchTestKey;
        public Key BackflipStuntTestKey => backflipStuntTestKey;
        public bool EnableDebugHotkeys { get => enableDebugHotkeys; set => enableDebugHotkeys = value; }

        public void Configure(CharacterLocomotionController loco)
        {
            if (locomotion != null && isActiveAndEnabled)
            {
                locomotion.SetExternalDebugInputDriverActive(false);
            }

            locomotion = loco;

            if (locomotion != null && isActiveAndEnabled)
            {
                locomotion.SetExternalDebugInputDriverActive(true);
            }
        }

        private void Awake()
        {
            ResolveLocomotion();
        }

        private void OnEnable()
        {
            ResolveLocomotion();
            locomotion?.SetExternalDebugInputDriverActive(true);
        }

        private void OnDisable()
        {
            locomotion?.SetExternalDebugInputDriverActive(false);
        }

        private void OnDestroy()
        {
            locomotion?.SetExternalDebugInputDriverActive(false);
        }

        private void Update()
        {
            if (!enableDebugHotkeys) return;
            ResolveLocomotion();
            if (locomotion == null) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kickComboKey != Key.None && kb[kickComboKey].wasPressedThisFrame)
            {
                locomotion.TriggerKickComboInput();
            }
            if (tornadoKickTestKey != Key.None && kb[tornadoKickTestKey].wasPressedThisFrame)
            {
                locomotion.TriggerTornadoKickTestInput();
            }
            if (plainSmashPunchTestKey != Key.None && kb[plainSmashPunchTestKey].wasPressedThisFrame)
            {
                locomotion.TriggerPlainSmashPunchTestInput();
            }
            if (backflipStuntTestKey != Key.None && kb[backflipStuntTestKey].wasPressedThisFrame)
            {
                locomotion.TriggerBackflipStuntTestInput();
            }
        }

        private void ResolveLocomotion()
        {
            if (locomotion == null)
            {
                locomotion = GetComponent<CharacterLocomotionController>() ?? GetComponentInParent<CharacterLocomotionController>();
            }
        }
    }
}
