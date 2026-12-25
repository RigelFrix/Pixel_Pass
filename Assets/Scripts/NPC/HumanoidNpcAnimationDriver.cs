using EtherealStar.Combat;
using UnityEngine;

namespace EtherealStar.Npc
{
    /// <summary>
    /// Thin relay placed automatically on an NPC's child Animator GameObject when an assigned
    /// attack clip uses authored Root Motion, forwarding deltaPosition cleanly to <see cref="HumanoidNpcMotor"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HumanoidNpcRootMotionRelay : MonoBehaviour
    {
        private Animator anim;
        private HumanoidNpcMotor motor;

        public void Bind(Animator targetAnimator, HumanoidNpcMotor targetMotor)
        {
            anim = targetAnimator;
            motor = targetMotor;
        }

        private void OnAnimatorMove()
        {
            if (anim == null || motor == null) return;
            if (!anim.applyRootMotion) return;
            motor.EnqueueAnimatorRootMotion(anim.deltaPosition);
        }
    }

    /// <summary>
    /// Animation presentation layer for humanoid NPCs.
    ///   - Syncs Base Layer 2D directional Humanoid locomotion Blend Tree + Turn-In-Place states directly to
    ///     <see cref="HumanoidNpcMotor"/>'s realized velocity (eliminating foot sliding).
    ///   - Drives Layer 1 (Upper-Body Weapon Stance Guard: 1H / 2H / Dual-Wield) during combat movement and
    ///     cleanly yields full skeletal authority to Layer 0 full-body authored attack clips during strikes.
    ///   - Runs analytical 2-bone Left-Arm Two-Handed Hilt IK in LateUpdate so both hands remain physically
    ///     locked onto the sword handle across Two-Handed stances and attacks regardless of weapon size.
    ///   - Layers crisp hit-impact spring recoil and heavy stagger reaction cleanly on top.
    /// </summary>
    [DefaultExecutionOrder(45)]
    [DisallowMultipleComponent]
    [AddComponentMenu("Ethereal Star/NPC/Humanoid NPC Animation Driver")]
    public sealed class HumanoidNpcAnimationDriver : MonoBehaviour
    {
        public static readonly int ParamMoveX = Animator.StringToHash("MoveX");
        public static readonly int ParamMoveZ = Animator.StringToHash("MoveZ");
        public static readonly int ParamSpeedNorm = Animator.StringToHash("SpeedNorm");
        public static readonly int ParamTurnState = Animator.StringToHash("TurnState");
        public static readonly int ParamLocomotionSpeedMul = Animator.StringToHash("LocomotionSpeedMul");
        public static readonly int ParamWeaponStyle = Animator.StringToHash("WeaponStyle");

        private const int UpperStanceLayerIndex = 1;
        private const string DeflectedRecoilStateName = "React_Deflected";

        [Header("References")]
        [SerializeField] private Animator targetAnimator;
        [SerializeField] private HumanoidNpcMotor motor;
        [SerializeField] private HumanoidWeaponMount weaponMount;
        [SerializeField] private HumanoidNpcCombatConfig config;

        [Header("Presentation Tuning")]
        [Range(0.03f, 0.25f)] [SerializeField] private float blendDampSec = 0.09f;
        [Range(0.70f, 1.00f)] [SerializeField] private float minLocomotionSpeedMul = 0.78f;
        [Range(1.00f, 1.45f)] [SerializeField] private float maxLocomotionSpeedMul = 1.26f;
        [Range(1f, 16f)] [SerializeField] private float combatGuardBlendSpeed = 8.0f;

        // Cached humanoid bones (never overwrites finger phalanges — HumanoidWeaponMount owns finger grip curl)
        private Transform spineBone;
        private Transform chestBone;
        private Transform upperChestBone;
        private Transform headBone;
        private Transform rightShoulderBone;
        private Transform rightUpperArmBone;
        private Transform rightLowerArmBone;
        private Transform rightHandBone;
        private Transform leftShoulderBone;
        private Transform leftUpperArmBone;
        private Transform leftLowerArmBone;
        private Transform leftHandBone;
        private bool bonesCached;

        // Cached rest scales for solid-bodied anime Squash & Stretch (always restored cleanly to rest!)
        private Vector3 restModelScale = Vector3.one;
        private Vector3 restRightLowerArmScale = Vector3.one;
        private Vector3 restRightHandScale = Vector3.one;
        private Vector3 restHeadScale = Vector3.one;
        private bool modelScaleCached;

        // Evaluated anime Squash & Stretch & tension tremble state
        private Vector3 animeBodyScaleMul = Vector3.one;
        private float animeArmStretchMul = 1f;
        private Vector3 animeWindupTrembleEuler;
        private bool animeSquashStretchDirty;

        // Runtime animator parameter & layer cache
        private bool hasParamMoveX;
        private bool hasParamMoveZ;
        private bool hasParamSpeedNorm;
        private bool hasParamTurnState;
        private bool hasParamLocoSpeedMul;
        private bool hasParamWeaponStyle;
        private bool hasUpperStanceLayer;
        private bool paramsChecked;

        private AnimatorOverrideController runtimeOverrideController;
        private AnimationClip activeOverrideClip;
        private string activeNamedStateName;
        private bool playingExternalClip;

        // Smoothed telemetry & pose state
        private float smoothedMoveX;
        private float smoothedMoveZ;
        private float smoothedSpeedNorm;
        private float combatStanceWeight01;
        private float upperStanceLayerWeight01;
        private float twoHandedGripIkWeight01;
        private NpcWeaponHandlingStyle weaponStyle = NpcWeaponHandlingStyle.OneHanded;
        private SecondOrderSpring3 recoilSpring;
        private float staggerPoseWeight01;
        private Vector3 staggerHitLocalDir = Vector3.back;
        private float recoilIntensity01;

        // Current combat snapshot fed by HumanoidNpcCombatExecutor / HumanoidNpcBrain
        private bool inCombatStance;
        private NpcCombatPhase activePhase;
        private NpcAttackDefinition activeAttack;
        private float phaseProgress01;
        private float elapsedActionSec;

        public Animator TargetAnimator => targetAnimator;
        public float SmoothedMoveX => smoothedMoveX;
        public float SmoothedMoveZ => smoothedMoveZ;
        public float SmoothedSpeedNorm => smoothedSpeedNorm;
        public float CombatStanceWeight01 => combatStanceWeight01;
        public float TwoHandedGripIkWeight01 => twoHandedGripIkWeight01;
        public NpcWeaponHandlingStyle WeaponStyle => weaponStyle;
        public float CurrentRecoilIntensity01 => recoilIntensity01;
        public bool IsPlayingExternalClip => playingExternalClip;
        public Vector3 CurrentAnimeBodyScaleMultiplier => animeBodyScaleMul;
        public float CurrentAnimeArmStretchMultiplier => animeArmStretchMul;
        public Vector3 CurrentAnimeWindupTrembleEuler => animeWindupTrembleEuler;

        public void Configure(
            Animator animator,
            HumanoidNpcMotor npcMotor,
            HumanoidNpcCombatConfig combatConfig,
            HumanoidWeaponMount mount = null)
        {
            if (animator != null) targetAnimator = animator;
            if (npcMotor != null) motor = npcMotor;
            if (combatConfig != null) config = combatConfig;
            if (mount != null) weaponMount = mount;
            paramsChecked = false;
            bonesCached = false;
            modelScaleCached = false;
            EnsureInitialized();
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            RestoreAnimeSquashStretchRestScales();
        }

        public void EnsureInitialized()
        {
            if (motor == null) motor = GetComponent<HumanoidNpcMotor>();
            if (weaponMount == null) weaponMount = GetComponent<HumanoidWeaponMount>();
            if (targetAnimator == null) targetAnimator = GetComponentInChildren<Animator>(true);

            if (!bonesCached)
            {
                CacheHumanoidBones();
                recoilSpring.Configure(4.6f, 0.44f, 0.85f);
                recoilSpring.Reset(Vector3.zero);
                bonesCached = true;
            }

            if (!modelScaleCached && targetAnimator != null)
            {
                restModelScale = targetAnimator.transform.localScale;
                modelScaleCached = true;
            }

            if (!paramsChecked && targetAnimator != null && targetAnimator.runtimeAnimatorController != null)
            {
                CacheAnimatorParameters();
                EnsureRootMotionRelay();
                paramsChecked = true;
            }
        }

        public void SetCombatStance(bool engaged)
        {
            inCombatStance = engaged;
        }

        public void SetWeaponHandlingStyle(NpcWeaponHandlingStyle style)
        {
            weaponStyle = style;
        }

        public void SetCombatActionPresentation(
            NpcCombatPhase phase,
            NpcAttackDefinition attack,
            float phaseNorm01,
            float actionElapsedSec)
        {
            EnsureInitialized();
            bool stateChanged = activeAttack != attack || activePhase != phase;
            activePhase = phase;
            activeAttack = attack;
            phaseProgress01 = Mathf.Clamp01(phaseNorm01);
            elapsedActionSec = actionElapsedSec;

            bool wantsDeflectedRecoil =
                phase == NpcCombatPhase.DeflectedRecoil &&
                HasNamedState(DeflectedRecoilStateName);

            bool wantsFullBodyClip =
                attack != null &&
                (phase == NpcCombatPhase.Anticipation || phase == NpcCombatPhase.Active || phase == NpcCombatPhase.Recovery) &&
                (attack.overrideClip != null || HasNamedAttackState(attack.attackId));

            if (wantsDeflectedRecoil)
            {
                if (!playingExternalClip || activeNamedStateName != DeflectedRecoilStateName)
                {
                    PlayNamedFullBodyAttackState(DeflectedRecoilStateName, useRootMotion: false, fadeSec: 0.06f);
                }
            }
            else if (wantsFullBodyClip)
            {
                string namedState = $"Attack_{attack.attackId}";
                bool hasNamed = HasNamedAttackState(attack.attackId);

                if (hasNamed && (attack.overrideClip == null || activeOverrideClip == null || activeNamedStateName != namedState))
                {
                    if (!playingExternalClip || activeNamedStateName != namedState)
                    {
                        PlayNamedFullBodyAttackState(namedState, attack.useRootMotionWhenClipAssigned, fadeSec: 0.10f);
                    }
                }
                else if (!hasNamed && attack.overrideClip != null)
                {
                    if (!playingExternalClip || activeOverrideClip != attack.overrideClip)
                    {
                        PlayExternalOverrideClip(attack.overrideClip, attack.useRootMotionWhenClipAssigned);
                    }
                }
            }
            else if (playingExternalClip && stateChanged)
            {
                StopExternalOverrideClip();
            }
        }

        public void TriggerImpactRecoil(Vector3 worldImpactDir, float strength01, bool heavyStagger)
        {
            EnsureInitialized();
            NpcHitReactionProfile hr = config != null ? config.hitReaction : null;
            float maxDeg = hr != null ? hr.maxUpperRecoilDeg : 28f;

            Vector3 localDir = transform.InverseTransformDirection(worldImpactDir);
            localDir.y = 0f;
            if (localDir.sqrMagnitude < 1e-4f) localDir = Vector3.back;
            localDir.Normalize();

            staggerHitLocalDir = localDir;
            Vector3 kickEuler = new Vector3(localDir.z, 0f, -localDir.x) * (maxDeg * 16f * Mathf.Clamp(strength01, 0.35f, 1.6f));
            recoilSpring.AddVelocityImpulse(kickEuler);

            recoilIntensity01 = Mathf.Max(recoilIntensity01, Mathf.Clamp01(0.55f + 0.45f * strength01));
            if (heavyStagger)
            {
                staggerPoseWeight01 = 1f;
            }
        }

        /// <summary>
        /// Updates locomotion Blend Tree parameters, weapon-style upper-body stance weights,
        /// Two-Handed grip IK weight, and spring recoil deterministically (callable in Update &amp; EditMode tests).
        /// </summary>
        public void StepPresentation(float dt)
        {
            if (dt <= 0f) return;
            EnsureInitialized();

            // 1. Velocity-matched 2D directional locomotion mapping
            NpcLocomotionProfile loco = config != null ? config.locomotion : null;
            float walkSpd = loco != null ? Mathf.Max(0.4f, loco.walkSpeed) : 1.75f;
            float runSpd = loco != null ? Mathf.Max(walkSpd + 0.3f, loco.runSpeed) : 4.15f;
            float sprintSpd = loco != null ? Mathf.Max(runSpd + 0.3f, loco.sprintSpeed) : 5.95f;

            Vector3 localVel = motor != null ? motor.LocalVelocity : Vector3.zero;
            Vector2 localPlanar = new(localVel.x, localVel.z);
            float planarSpd = localPlanar.magnitude;

            float targetRadius = MapSpeedToBlendRadius(planarSpd, walkSpd, runSpd, sprintSpd);
            Vector2 targetBlend = planarSpd > 0.04f ? (localPlanar / planarSpd) * targetRadius : Vector2.zero;

            if (motor != null && motor.Authority == NpcMovementAuthority.ImpactKnockback)
            {
                targetBlend = Vector2.zero;
                targetRadius = 0f;
            }

            float dampAlpha = 1f - Mathf.Exp(-dt / Mathf.Max(0.02f, blendDampSec));
            smoothedMoveX = Mathf.Lerp(smoothedMoveX, targetBlend.x, dampAlpha);
            smoothedMoveZ = Mathf.Lerp(smoothedMoveZ, targetBlend.y, dampAlpha);
            smoothedSpeedNorm = Mathf.Lerp(smoothedSpeedNorm, targetRadius, dampAlpha);

            if (Mathf.Abs(smoothedMoveX) < 0.002f) smoothedMoveX = 0f;
            if (Mathf.Abs(smoothedMoveZ) < 0.002f) smoothedMoveZ = 0f;
            if (smoothedSpeedNorm < 0.002f) smoothedSpeedNorm = 0f;

            float speedMul = ComputeStrideMatchMultiplier(planarSpd, targetRadius, walkSpd, runSpd, sprintSpd);
            int turnState = motor != null && motor.IsTurningInPlace && activePhase == NpcCombatPhase.None
                ? motor.TurnInPlaceDirection
                : 0;

            // 2. Smoothly blend Upper-Body Weapon Guard Layer (active during combat locomotion, 0 during full-body attacks & stagger!)
            float targetStance = inCombatStance ? 1f : 0f;
            combatStanceWeight01 = Mathf.MoveTowards(combatStanceWeight01, targetStance, combatGuardBlendSpeed * dt);

            bool fullBodyActionOwnsPose =
                playingExternalClip ||
                activePhase == NpcCombatPhase.HeavyStagger ||
                activePhase == NpcCombatPhase.DeflectedRecoil;
            float targetUpperLayer = (inCombatStance && !fullBodyActionOwnsPose && weaponStyle != NpcWeaponHandlingStyle.Unarmed) ? 1f : 0f;
            float upperRate = fullBodyActionOwnsPose ? 14f : combatGuardBlendSpeed;
            upperStanceLayerWeight01 = Mathf.MoveTowards(upperStanceLayerWeight01, targetUpperLayer, upperRate * dt);

            // 3. Two-Handed Hilt IK weight (locks left hand onto lower sword grip during 2H stances & 2H attacks!)
            bool attackUses2H = activeAttack != null &&
                                (activeAttack.useTwoHandedGripIk || activeAttack.handlingStyle == NpcWeaponHandlingStyle.TwoHanded) &&
                                (activePhase == NpcCombatPhase.Anticipation || activePhase == NpcCombatPhase.Active || activePhase == NpcCombatPhase.Recovery);
            bool stanceUses2H = inCombatStance && activePhase == NpcCombatPhase.None && weaponStyle == NpcWeaponHandlingStyle.TwoHanded;
            bool hasSingleRightSword = weaponMount != null && weaponMount.EquippedRightWeapon != null && weaponMount.EquippedLeftWeapon == null;

            float target2H = (hasSingleRightSword && (attackUses2H || stanceUses2H) &&
                              activePhase != NpcCombatPhase.HeavyStagger &&
                              activePhase != NpcCombatPhase.DeflectedRecoil) ? 1f : 0f;
            twoHandedGripIkWeight01 = Mathf.MoveTowards(twoHandedGripIkWeight01, target2H, 12f * dt);
            weaponMount?.SetSecondaryLeftGripCurlWeight(twoHandedGripIkWeight01);

            PushAnimatorParameters(smoothedMoveX, smoothedMoveZ, smoothedSpeedNorm, turnState, speedMul, (int)weaponStyle, upperStanceLayerWeight01);

            // 4. Step recoil spring and heavy stagger decay
            NpcHitReactionProfile hr = config != null ? config.hitReaction : null;
            float maxDeg = hr != null ? hr.maxUpperRecoilDeg : 28f;

            if (!recoilSpring.IsSettled)
            {
                Vector3 tilt = recoilSpring.Step(dt, Vector3.zero);
                float tiltNorm = maxDeg > 1f ? Mathf.Clamp01(tilt.magnitude / maxDeg) : 0f;
                float slideNorm = motor != null ? Mathf.Clamp01(motor.KnockbackVelocity.magnitude / 9f) : 0f;
                recoilIntensity01 = Mathf.Max(tiltNorm, slideNorm);
            }
            else
            {
                float slideNorm = motor != null ? Mathf.Clamp01(motor.KnockbackVelocity.magnitude / 9f) : 0f;
                recoilIntensity01 = Mathf.MoveTowards(recoilIntensity01, slideNorm, 4.5f * dt);
            }

            bool isHeavyStagger = activePhase == NpcCombatPhase.HeavyStagger;
            float targetStaggerW = isHeavyStagger ? 1f : 0f;
            float staggerRate = isHeavyStagger ? 9.5f : 4.2f;
            staggerPoseWeight01 = Mathf.MoveTowards(staggerPoseWeight01, targetStaggerW, staggerRate * dt);

            // 5. Evaluate solid-bodied anime Squash & Stretch + coiled wind-up tension tremble
            EvaluateAnimeSquashStretch(activePhase, activeAttack, phaseProgress01, elapsedActionSec);
        }

        private void LateUpdate()
        {
            if (targetAnimator == null || !bonesCached) return;

            // Only fall back to procedural sword swings when NO full-body AnimationClip & NO UpperStanceLayer exist
            if (!playingExternalClip && !hasUpperStanceLayer)
            {
                ApplyProceduralFallbackGuardAndAttackBones();
            }

            // Lock Left Hand onto lower sword hilt cleanly during Two-Handed stances & Two-Handed attacks!
            if (twoHandedGripIkWeight01 > 0.01f)
            {
                ApplyTwoHandedLeftArmHiltIk(twoHandedGripIkWeight01);
            }

            // Apply solid-bodied anime Squash & Stretch (ground-anchored pivot) + wind-up tension tremble
            ApplyAnimeSquashStretchAndTremble();

            // Always apply crisp hit-impact recoil & heavy stagger on top
            ApplyRecoilAndStaggerBones();
        }

        private void EvaluateAnimeSquashStretch(
            NpcCombatPhase phase,
            NpcAttackDefinition attack,
            float actionNorm01,
            float actionElapsedSec)
        {
            bool isAttackPhase =
                attack != null &&
                attack.enableAnimeSquashStretch &&
                (phase == NpcCombatPhase.Anticipation || phase == NpcCombatPhase.Active || phase == NpcCombatPhase.Recovery);

            if (!isAttackPhase)
            {
                animeBodyScaleMul = Vector3.one;
                animeArmStretchMul = 1f;
                animeWindupTrembleEuler = Vector3.zero;
                return;
            }

            float activeStart = 0.42f;
            float activeEnd = 0.54f;
            if (attack.hitWindows != null && attack.hitWindows.Count > 0 && attack.hitWindows[0] != null)
            {
                activeStart = Mathf.Clamp(attack.hitWindows[0].startNorm01, 0.08f, 0.85f);
                activeEnd = Mathf.Clamp(attack.hitWindows[attack.hitWindows.Count - 1].endNorm01, activeStart + 0.04f, 0.94f);
            }
            else
            {
                float total = Mathf.Max(0.15f, attack.TotalDuration);
                activeStart = Mathf.Clamp(attack.anticipationSec / total, 0.08f, 0.85f);
                activeEnd = Mathf.Clamp((attack.anticipationSec + attack.activeSec) / total, activeStart + 0.04f, 0.94f);
            }

            float norm = Mathf.Clamp01(actionNorm01);
            float squashY = Mathf.Clamp(attack.windupSquashY, 0.90f, 1.00f);
            float stretchY = Mathf.Clamp(attack.swingStretchBodyY, 1.00f, 1.08f);
            float catchY = Mathf.Clamp(attack.catchSquashY, 0.90f, 1.00f);
            float maxArmStretch = Mathf.Clamp(attack.swingStretchArmLength, 1.00f, 1.12f);

            float bodyY = 1f;
            float armStretch = 1f;
            Vector3 tremble = Vector3.zero;

            if (norm < activeStart)
            {
                // Beat 1: Fast snap into coiled wind-up squash, deepening slightly before launch
                float snapIn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.03f, activeStart * 0.45f, norm));
                float deepCoil = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(activeStart * 0.45f, activeStart - 0.02f, norm));
                float targetWindupY = Mathf.Max(0.90f, squashY - 0.012f * deepCoil);
                bodyY = Mathf.Lerp(1f, targetWindupY, snapIn);

                // Charged high-tension micro-tremble during coiled telegraph hold
                float holdStart = activeStart * 0.42f;
                float holdEnd = activeStart - 0.01f;
                if (norm >= holdStart && norm <= holdEnd && attack.windupTrembleDeg > 0.01f)
                {
                    float holdT = Mathf.InverseLerp(holdStart, holdEnd, norm);
                    float env = Mathf.Sin(holdT * Mathf.PI) * (0.55f + 0.45f * holdT);
                    float osc1 = Mathf.Sin(actionElapsedSec * 62f);
                    float osc2 = Mathf.Cos(actionElapsedSec * 89f);
                    float amp = Mathf.Min(3.0f, attack.windupTrembleDeg) * env;
                    tremble = new Vector3(osc2 * amp * 0.35f, osc1 * amp, osc2 * amp * 0.50f);
                }
            }
            else if (norm <= activeEnd)
            {
                // Beat 2: Explosive 8-frame anime stretch on body + striking forearm whip
                float activeT = Mathf.InverseLerp(activeStart, activeEnd, norm);
                float snapRise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.24f, activeT));
                float peakArc = Mathf.Sin(activeT * Mathf.PI);
                bodyY = Mathf.Lerp(squashY, stretchY, snapRise);
                bodyY = Mathf.Lerp(1f, bodyY, 0.45f + 0.55f * peakArc);
                armStretch = Mathf.Lerp(1f, maxArmStretch, peakArc);
            }
            else
            {
                // Beat 3: Crisp slammed-lock catch squash bounce into clean recovery settle
                float catchPeakNorm = Mathf.Min(0.92f, activeEnd + 0.045f);
                float settleEndNorm = Mathf.Min(0.98f, activeEnd + 0.20f);
                if (norm <= catchPeakNorm)
                {
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(activeEnd, catchPeakNorm, norm));
                    bodyY = Mathf.Lerp(1.015f, catchY, t);
                }
                else if (norm <= settleEndNorm)
                {
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(catchPeakNorm, settleEndNorm, norm));
                    bodyY = Mathf.Lerp(catchY, 1f, t);
                }
                else
                {
                    bodyY = 1f;
                }
            }

            // Hard solid-bodied guardrails (Docs/animation-direction.md: [0.90, 1.13])
            bodyY = Mathf.Clamp(bodyY, 0.90f, 1.08f);
            float bodyXZ = Mathf.Clamp(1f / Mathf.Sqrt(bodyY), 0.94f, 1.07f);
            animeBodyScaleMul = new Vector3(bodyXZ, bodyY, bodyXZ);
            animeArmStretchMul = Mathf.Clamp(armStretch, 0.95f, 1.12f);
            animeWindupTrembleEuler = tremble;
        }

        private void ApplyAnimeSquashStretchAndTremble()
        {
            bool hasDeform =
                (animeBodyScaleMul - Vector3.one).sqrMagnitude > 1e-6f ||
                Mathf.Abs(animeArmStretchMul - 1f) > 1e-4f ||
                animeWindupTrembleEuler.sqrMagnitude > 1e-5f;

            if (!hasDeform)
            {
                if (animeSquashStretchDirty)
                {
                    RestoreAnimeSquashStretchRestScales();
                }
                return;
            }

            animeSquashStretchDirty = true;

            // 1. Ground-anchored body Squash & Stretch on targetAnimator.transform (pivot at Y = 0 keeps feet glued!)
            if (targetAnimator != null && modelScaleCached)
            {
                targetAnimator.transform.localScale = Vector3.Scale(restModelScale, animeBodyScaleMul);
            }

            // 2. Gentle isotropic head compensation so head remains crisp & solid
            if (headBone != null)
            {
                float avgBody = (animeBodyScaleMul.y + animeBodyScaleMul.x) * 0.5f;
                float headComp = Mathf.Clamp(1f / Mathf.Max(0.85f, avgBody), 0.94f, 1.06f);
                headBone.localScale = restHeadScale * headComp;
            }

            // 3. Directional forearm whip stretch during peak active swing (counter-scaled on hand so weapon stays solid!)
            if (rightLowerArmBone != null)
            {
                float armLen = animeArmStretchMul;
                float armThick = Mathf.Clamp(1f / Mathf.Sqrt(armLen), 0.94f, 1.04f);
                rightLowerArmBone.localScale = Vector3.Scale(restRightLowerArmScale, new Vector3(armThick, armLen, armThick));
            }
            if (rightHandBone != null)
            {
                float handComp = Mathf.Clamp(1f / Mathf.Sqrt(animeArmStretchMul), 0.92f, 1.04f);
                rightHandBone.localScale = restRightHandScale * handComp;
            }

            // 4. Coiled high-tension micro-tremble on upper torso & weapon arm right before snap
            if (animeWindupTrembleEuler.sqrMagnitude > 1e-5f)
            {
                ApplyCharSpaceDelta(chestBone != null ? chestBone : upperChestBone, animeWindupTrembleEuler);
                ApplyCharSpaceDelta(rightUpperArmBone, animeWindupTrembleEuler * 0.75f);
            }
        }

        private void RestoreAnimeSquashStretchRestScales()
        {
            if (targetAnimator != null && modelScaleCached)
            {
                targetAnimator.transform.localScale = restModelScale;
            }
            if (headBone != null) headBone.localScale = restHeadScale;
            if (rightLowerArmBone != null) rightLowerArmBone.localScale = restRightLowerArmScale;
            if (rightHandBone != null) rightHandBone.localScale = restRightHandScale;
            animeBodyScaleMul = Vector3.one;
            animeArmStretchMul = 1f;
            animeWindupTrembleEuler = Vector3.zero;
            animeSquashStretchDirty = false;
        }

        /// <summary>
        /// Subtle analytical 2-bone Left Arm IK that seats the Left Palm (<see cref="HumanoidWeaponMount.LeftHandSocket"/>)
        /// snugly onto the Right sword's lower hilt (<c>SecondaryGrip</c>) during Two-Handed stances and attacks.
        /// Safely gated by proximity so it refines grip contact without ever yanking the arm across the body
        /// or breaking wrist alignment during transitions.
        /// </summary>
        private void ApplyTwoHandedLeftArmHiltIk(float weight01)
        {
            if (weaponMount == null || leftUpperArmBone == null || leftLowerArmBone == null || leftHandBone == null)
            {
                return;
            }
            Transform leftSocket = weaponMount.LeftHandSocket;
            if (leftSocket == null) return;

            if (!weaponMount.TryGetSecondaryGripWorldPose(WeaponHandSlot.RightHand, out Vector3 gripPosWS, out Vector3 bladeDirWS, out _))
            {
                return;
            }

            Vector3 curPalmPos = leftSocket.position;
            float palmError = Vector3.Distance(curPalmPos, gripPosWS);

            // Proximity safety gate: only refine grip when the authored 2H pose already brings the off-hand
            // near the hilt (prevents arm contortion during 1H <-> 2H transitions or fallback poses!).
            if (palmError > 0.38f)
            {
                return;
            }

            float proximityFade = 1f - Mathf.SmoothStep(0.24f, 0.38f, palmError);
            float effectiveWeight = weight01 * proximityFade;
            if (effectiveWeight <= 0.01f) return;

            Vector3 shoulderPos = leftUpperArmBone.position;
            Vector3 curElbowPos = leftLowerArmBone.position;
            Vector3 curWristPos = leftHandBone.position;

            float l1 = Vector3.Distance(shoulderPos, curElbowPos);
            float l2 = Vector3.Distance(curElbowPos, curWristPos);
            if (l1 < 0.05f || l2 < 0.05f) return;

            // Offset back from palm socket to wrist joint so the PALM (not the wrist!) lands on the hilt
            Vector3 wristToPalmWS = curPalmPos - curWristPos;
            Vector3 desiredWristWS = gripPosWS - wristToPalmWS;
            Vector3 targetWrist = Vector3.Lerp(curWristPos, desiredWristWS, effectiveWeight);

            Vector3 toTarget = targetWrist - shoulderPos;
            float maxReach = (l1 + l2) * 0.992f;
            float minReach = Mathf.Max(0.06f, Mathf.Abs(l1 - l2) + 0.02f);
            float dist = Mathf.Clamp(toTarget.magnitude, minReach, maxReach);
            Vector3 dir = toTarget.sqrMagnitude > 1e-6f ? toTarget.normalized : transform.forward;

            // Preserve the authored animation's natural elbow bend plane
            Vector3 animPole = curElbowPos - shoulderPos;
            Vector3 pole = Vector3.ProjectOnPlane(animPole, dir);
            if (pole.sqrMagnitude < 1e-5f)
            {
                pole = Vector3.ProjectOnPlane(-transform.right * 0.65f - Vector3.up * 0.55f - transform.forward * 0.35f, dir);
            }
            if (pole.sqrMagnitude < 1e-5f) return;
            pole.Normalize();

            float cosA = Mathf.Clamp((l1 * l1 + dist * dist - l2 * l2) / (2f * l1 * dist), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
            Vector3 solvedElbow = shoulderPos + dir * (l1 * cosA) + pole * (l1 * sinA);
            Vector3 solvedWrist = shoulderPos + dir * dist;

            // 1. Rotate LeftUpperArm -> solvedElbow
            Vector3 curUpperDir = (curElbowPos - shoulderPos).normalized;
            Vector3 newUpperDir = (solvedElbow - shoulderPos).normalized;
            leftUpperArmBone.rotation = Quaternion.FromToRotation(curUpperDir, newUpperDir) * leftUpperArmBone.rotation;

            // 2. Rotate LeftLowerArm -> solvedWrist
            Vector3 updatedElbow = leftLowerArmBone.position;
            Vector3 updatedWrist = leftHandBone.position;
            Vector3 curForeDir = (updatedWrist - updatedElbow).normalized;
            Vector3 newForeDir = (solvedWrist - updatedElbow).normalized;
            leftLowerArmBone.rotation = Quaternion.FromToRotation(curForeDir, newForeDir) * leftLowerArmBone.rotation;

            // 3. Gentle anatomical blade-axis alignment using LeftHandSocket.up (never raw handBone.up!),
            //    clamped strictly within 22 deg so wrists can never twist awkwardly
            if (bladeDirWS.sqrMagnitude > 1e-4f)
            {
                Vector3 curSocketBladeAxis = leftSocket.up;
                float angleDeg = Vector3.Angle(curSocketBladeAxis, bladeDirWS);
                if (angleDeg > 0.5f && angleDeg < 55f)
                {
                    Quaternion fullAlign = Quaternion.FromToRotation(curSocketBladeAxis, bladeDirWS);
                    float maxStep = Mathf.Min(angleDeg, 22f) / angleDeg;
                    leftHandBone.rotation = Quaternion.Slerp(leftHandBone.rotation, fullAlign * leftHandBone.rotation, effectiveWeight * 0.55f * maxStep);
                }
            }
        }

        private void ApplyProceduralFallbackGuardAndAttackBones()
        {
            // Minimal fallback strictly for test setups without authored full-body FBX clips assigned
            float w = combatStanceWeight01 * (1f - staggerPoseWeight01 * 0.82f);
            if (w <= 0.005f) return;

            Vector3 spineEuler = new(7f, 14f, 0f);
            Vector3 chestEuler = new(5f, 12f, 0f);
            Vector3 rUpperEuler = new(-36f, 12f, 14f);
            Vector3 rLowerEuler = new(-46f, -20f, 6f);

            if (activeAttack != null && activePhase == NpcCombatPhase.Active)
            {
                spineEuler = new Vector3(14f, -38f, 4f);
                chestEuler = new Vector3(12f, -32f, 4f);
                rUpperEuler = new Vector3(-72f, -42f, -10f);
                rLowerEuler = new Vector3(-20f, -24f, -6f);
            }

            ApplyCharSpaceDelta(spineBone, spineEuler * (0.45f * w));
            ApplyCharSpaceDelta(chestBone != null ? chestBone : upperChestBone, chestEuler * w);
            ApplyCharSpaceDelta(rightUpperArmBone, rUpperEuler * w);
            ApplyCharSpaceDelta(rightLowerArmBone, rLowerEuler * w);
        }

        private void ApplyRecoilAndStaggerBones()
        {
            NpcHitReactionProfile hr = config != null ? config.hitReaction : null;
            float maxDeg = hr != null ? hr.maxUpperRecoilDeg : 28f;

            Vector3 springTilt = recoilSpring.Value;
            float mag = springTilt.magnitude;
            if (mag > maxDeg) springTilt *= maxDeg / mag;

            Vector3 staggerTilt = new Vector3(staggerHitLocalDir.z, 0f, -staggerHitLocalDir.x) * (maxDeg * 0.85f * staggerPoseWeight01);
            Vector3 totalTilt = springTilt + staggerTilt;

            if (totalTilt.sqrMagnitude > 0.04f)
            {
                ApplyCharSpaceDelta(spineBone, totalTilt * 0.42f);
                ApplyCharSpaceDelta(chestBone != null ? chestBone : upperChestBone, totalTilt * 0.58f);
                ApplyCharSpaceDelta(headBone, new Vector3(totalTilt.x * 0.75f, 0f, totalTilt.z * 0.45f));
            }

            if (staggerPoseWeight01 > 0.01f)
            {
                ApplyCharSpaceDelta(rightUpperArmBone, new Vector3(14f, 16f, 26f) * staggerPoseWeight01);
                ApplyCharSpaceDelta(leftUpperArmBone, new Vector3(12f, -16f, -26f) * staggerPoseWeight01);
            }
        }

        private void ApplyCharSpaceDelta(Transform bone, Vector3 charSpaceEulerDeg)
        {
            if (bone == null || charSpaceEulerDeg.sqrMagnitude < 1e-4f) return;
            Quaternion rootRot = transform.rotation;
            Quaternion charDelta = Quaternion.Euler(charSpaceEulerDeg);
            Quaternion worldDelta = rootRot * charDelta * Quaternion.Inverse(rootRot);
            bone.rotation = worldDelta * bone.rotation;
        }

        private static float MapSpeedToBlendRadius(float speed, float walkSpd, float runSpd, float sprintSpd)
        {
            if (speed <= 0.02f) return 0f;
            if (speed <= walkSpd) return 0.5f * (speed / walkSpd);
            if (speed <= runSpd) return 0.5f + 0.5f * ((speed - walkSpd) / Mathf.Max(0.1f, runSpd - walkSpd));
            return 1.0f + 0.45f * Mathf.Clamp01((speed - runSpd) / Mathf.Max(0.1f, sprintSpd - runSpd));
        }

        private float ComputeStrideMatchMultiplier(float actualSpeed, float blendRadius, float walkSpd, float runSpd, float sprintSpd)
        {
            if (actualSpeed < 0.08f || blendRadius < 0.04f) return 1.0f;

            float authoredSpeed;
            if (blendRadius <= 0.5f)
            {
                authoredSpeed = Mathf.Lerp(walkSpd * 0.55f, walkSpd, blendRadius / 0.5f);
            }
            else if (blendRadius <= 1.0f)
            {
                authoredSpeed = Mathf.Lerp(walkSpd, runSpd, (blendRadius - 0.5f) / 0.5f);
            }
            else
            {
                authoredSpeed = Mathf.Lerp(runSpd, sprintSpd, Mathf.Clamp01((blendRadius - 1.0f) / 0.45f));
            }

            if (authoredSpeed <= 0.05f) return 1.0f;
            return Mathf.Clamp(actualSpeed / authoredSpeed, minLocomotionSpeedMul, maxLocomotionSpeedMul);
        }

        private void PushAnimatorParameters(
            float moveX,
            float moveZ,
            float speedNorm,
            int turnState,
            float speedMul,
            int styleInt,
            float stanceLayerWeight)
        {
            if (targetAnimator == null || !targetAnimator.isActiveAndEnabled) return;
            if (hasParamMoveX) targetAnimator.SetFloat(ParamMoveX, moveX);
            if (hasParamMoveZ) targetAnimator.SetFloat(ParamMoveZ, moveZ);
            if (hasParamSpeedNorm) targetAnimator.SetFloat(ParamSpeedNorm, speedNorm);
            if (hasParamTurnState) targetAnimator.SetInteger(ParamTurnState, turnState);
            if (hasParamLocoSpeedMul) targetAnimator.SetFloat(ParamLocomotionSpeedMul, speedMul);
            if (hasParamWeaponStyle) targetAnimator.SetInteger(ParamWeaponStyle, styleInt);
            if (hasUpperStanceLayer) targetAnimator.SetLayerWeight(UpperStanceLayerIndex, stanceLayerWeight);
        }

        private bool HasNamedState(string stateName)
        {
            if (targetAnimator == null || string.IsNullOrEmpty(stateName)) return false;
            return targetAnimator.HasState(0, Animator.StringToHash(stateName));
        }

        private bool HasNamedAttackState(string attackId)
        {
            if (targetAnimator == null || string.IsNullOrEmpty(attackId)) return false;
            return targetAnimator.HasState(0, Animator.StringToHash($"Attack_{attackId}"));
        }

        private void PlayNamedFullBodyAttackState(string stateName, bool useRootMotion, float fadeSec = 0.10f)
        {
            if (targetAnimator == null || string.IsNullOrEmpty(stateName)) return;
            targetAnimator.applyRootMotion = useRootMotion;
            targetAnimator.CrossFadeInFixedTime(stateName, fadeSec, 0, 0f);
            activeNamedStateName = stateName;
            activeOverrideClip = null;
            playingExternalClip = true;
        }

        private void PlayExternalOverrideClip(AnimationClip clip, bool useRootMotion)
        {
            if (targetAnimator == null || clip == null) return;
            if (runtimeOverrideController == null && targetAnimator.runtimeAnimatorController != null)
            {
                runtimeOverrideController = new AnimatorOverrideController(targetAnimator.runtimeAnimatorController);
                targetAnimator.runtimeAnimatorController = runtimeOverrideController;
            }

            if (runtimeOverrideController != null)
            {
                runtimeOverrideController["Npc_ActionOverrideSlot"] = clip;
                targetAnimator.applyRootMotion = useRootMotion;
                targetAnimator.CrossFadeInFixedTime("ActionOverride", 0.08f, 0, 0f);
                activeNamedStateName = null;
                activeOverrideClip = clip;
                playingExternalClip = true;
            }
        }

        private void StopExternalOverrideClip()
        {
            playingExternalClip = false;
            activeOverrideClip = null;
            activeNamedStateName = null;
            if (targetAnimator != null)
            {
                targetAnimator.applyRootMotion = false;
                if (targetAnimator.HasState(0, Animator.StringToHash("Locomotion")))
                {
                    targetAnimator.CrossFadeInFixedTime("Locomotion", 0.16f, 0);
                }
            }
        }

        private void CacheHumanoidBones()
        {
            if (targetAnimator == null || !targetAnimator.isHuman) return;
            spineBone = targetAnimator.GetBoneTransform(HumanBodyBones.Spine);
            chestBone = targetAnimator.GetBoneTransform(HumanBodyBones.Chest);
            upperChestBone = targetAnimator.GetBoneTransform(HumanBodyBones.UpperChest);
            headBone = targetAnimator.GetBoneTransform(HumanBodyBones.Head);
            rightShoulderBone = targetAnimator.GetBoneTransform(HumanBodyBones.RightShoulder);
            rightUpperArmBone = targetAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            rightLowerArmBone = targetAnimator.GetBoneTransform(HumanBodyBones.RightLowerArm);
            rightHandBone = targetAnimator.GetBoneTransform(HumanBodyBones.RightHand);
            leftShoulderBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftShoulder);
            leftUpperArmBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            leftLowerArmBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            leftHandBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftHand);

            if (headBone != null) restHeadScale = headBone.localScale;
            if (rightLowerArmBone != null) restRightLowerArmScale = rightLowerArmBone.localScale;
            if (rightHandBone != null) restRightHandScale = rightHandBone.localScale;
        }

        private void CacheAnimatorParameters()
        {
            hasParamMoveX = false;
            hasParamMoveZ = false;
            hasParamSpeedNorm = false;
            hasParamTurnState = false;
            hasParamLocoSpeedMul = false;
            hasParamWeaponStyle = false;
            hasUpperStanceLayer = targetAnimator.layerCount > UpperStanceLayerIndex;

            AnimatorControllerParameter[] parameters = targetAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                if (hash == ParamMoveX) hasParamMoveX = true;
                else if (hash == ParamMoveZ) hasParamMoveZ = true;
                else if (hash == ParamSpeedNorm) hasParamSpeedNorm = true;
                else if (hash == ParamTurnState) hasParamTurnState = true;
                else if (hash == ParamLocomotionSpeedMul) hasParamLocoSpeedMul = true;
                else if (hash == ParamWeaponStyle) hasParamWeaponStyle = true;
            }
        }

        private void EnsureRootMotionRelay()
        {
            if (targetAnimator == null || motor == null) return;
            HumanoidNpcRootMotionRelay relay = targetAnimator.GetComponent<HumanoidNpcRootMotionRelay>();
            if (relay == null) relay = targetAnimator.gameObject.AddComponent<HumanoidNpcRootMotionRelay>();
            relay.Bind(targetAnimator, motor);
        }
    }
}
