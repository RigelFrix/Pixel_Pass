using EtherealStar.Character;
using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Full-body character-space weapon stance, 3-hit sword slash, and dedicated Sekiro Parry / Deflection
    /// animation pose layer for Niko (or any Mixamo-rigged character using <see cref="CharacterRigController"/>).
    /// Runs at execution order 132 (strictly AFTER CharacterLocomotionController PlayableGraph at 100, and
    /// strictly BEFORE HumanoidWeaponMount finger curl at 150 and CharacterCloakPhysics at 200).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(132)]
    [AddComponentMenu("Ethereal Star/Combat/Character Sword Pose Driver")]
    public sealed class CharacterSwordPoseDriver : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private CharacterRigController rigController;
        [SerializeField] private CharacterEquipmentController equipment;
        [SerializeField] private CharacterParryController parryController;
        [SerializeField] private CharacterWeaponCombatController weaponCombat;

        private Transform hipsBone;
        private Transform spineBone;
        private Transform spine1Bone;
        private Transform spine2Bone;
        private Transform headBone;
        private Transform rShoulder;
        private Transform rArm;
        private Transform rForeArm;
        private Transform rHand;
        private Transform lShoulder;
        private Transform lArm;
        private Transform lForeArm;
        private Transform lHand;
        private bool bonesCached;

        private float armedBlend01;
        private float parryBlend01;
        private float swingBlend01;

        public void Configure(
            CharacterRigController rig,
            CharacterEquipmentController equip,
            CharacterParryController parry,
            CharacterWeaponCombatController combat)
        {
            if (rig != null) rigController = rig;
            if (equip != null) equipment = equip;
            if (parry != null) parryController = parry;
            if (combat != null) weaponCombat = combat;
            bonesCached = false;
        }

        private void Awake()
        {
            if (rigController == null) rigController = GetComponentInChildren<CharacterRigController>(true);
            if (equipment == null) equipment = GetComponent<CharacterEquipmentController>();
            if (parryController == null) parryController = GetComponent<CharacterParryController>();
            if (weaponCombat == null) weaponCombat = GetComponent<CharacterWeaponCombatController>();
        }

        private void LateUpdate()
        {
            if (equipment == null) return;
            EnsureBones();
            if (spineBone == null || rArm == null) return;

            float dt = Time.deltaTime;
            bool armed = equipment.HasEquippedWeapon;
            bool parrying = parryController != null && parryController.IsParryPoseActive;
            bool swinging = weaponCombat != null && weaponCombat.IsSwinging;

            armedBlend01 = Mathf.MoveTowards(armedBlend01, armed ? 1f : 0f, 8f * dt);
            parryBlend01 = Mathf.MoveTowards(parryBlend01, parrying ? 1f : 0f, (parrying ? 24f : 11f) * dt);
            swingBlend01 = Mathf.MoveTowards(swingBlend01, swinging ? 1f : 0f, (swinging ? 20f : 10f) * dt);

            if (armedBlend01 <= 0.005f && parryBlend01 <= 0.005f && swingBlend01 <= 0.005f) return;

            // Default armed combat carry pose (clean diagonal sword readiness while preserving Niko's locomotion!)
            float hipDrop = 0f;
            Vector3 hipEuler = Vector3.zero;
            Vector3 spineEuler = new(6f, 10f, 0f);
            Vector3 chestEuler = new(4f, 12f, 0f);
            Vector3 headEuler = new(-4f, -14f, 0f);
            Vector3 rArmEuler = new(-32f, 16f, 18f);
            Vector3 rForeEuler = new(-38f, -16f, 4f);
            Vector3 rHandEuler = new(-6f, -8f, -10f);
            Vector3 lArmEuler = new(-18f, -8f, -12f);
            Vector3 lForeEuler = new(-30f, 18f, 0f);

            // Override with active 3-hit Sword Slash choreography
            if (swingBlend01 > 0.01f && weaponCombat != null && weaponCombat.ActiveAttack != PlayerSwordAttackKind.None)
            {
                EvaluateSwordSlashPose(
                    weaponCombat.ActiveAttack,
                    weaponCombat.AttackNorm01,
                    out float sHipDrop,
                    out Vector3 sHip, out Vector3 sSpine, out Vector3 sChest, out Vector3 sHead,
                    out Vector3 sRArm, out Vector3 sRFore, out Vector3 sRHand,
                    out Vector3 sLArm, out Vector3 sLFore);

                hipDrop = Mathf.Lerp(hipDrop, sHipDrop, swingBlend01);
                hipEuler = Vector3.Lerp(hipEuler, sHip, swingBlend01);
                spineEuler = Vector3.Lerp(spineEuler, sSpine, swingBlend01);
                chestEuler = Vector3.Lerp(chestEuler, sChest, swingBlend01);
                headEuler = Vector3.Lerp(headEuler, sHead, swingBlend01);
                rArmEuler = Vector3.Lerp(rArmEuler, sRArm, swingBlend01);
                rForeEuler = Vector3.Lerp(rForeEuler, sRFore, swingBlend01);
                rHandEuler = Vector3.Lerp(rHandEuler, sRHand, swingBlend01);
                lArmEuler = Vector3.Lerp(lArmEuler, sLArm, swingBlend01);
                lForeEuler = Vector3.Lerp(lForeEuler, sLFore, swingBlend01);
            }

            // Dedicated Sekiro Precision Parry Raise & Confirmed Deflection Pose takes top priority!
            if (parryBlend01 > 0.01f && parryController != null)
            {
                EvaluateParryAndDeflectPose(
                    parryController.Phase,
                    parryController.PhaseProgress01,
                    parryController.LastDeflectWasHeavy,
                    out float pHipDrop,
                    out Vector3 pHip, out Vector3 pSpine, out Vector3 pChest, out Vector3 pHead,
                    out Vector3 pRArm, out Vector3 pRFore, out Vector3 pRHand,
                    out Vector3 pLArm, out Vector3 pLFore);

                hipDrop = Mathf.Lerp(hipDrop, pHipDrop, parryBlend01);
                hipEuler = Vector3.Lerp(hipEuler, pHip, parryBlend01);
                spineEuler = Vector3.Lerp(spineEuler, pSpine, parryBlend01);
                chestEuler = Vector3.Lerp(chestEuler, pChest, parryBlend01);
                headEuler = Vector3.Lerp(headEuler, pHead, parryBlend01);
                rArmEuler = Vector3.Lerp(rArmEuler, pRArm, parryBlend01);
                rForeEuler = Vector3.Lerp(rForeEuler, pRFore, parryBlend01);
                rHandEuler = Vector3.Lerp(rHandEuler, pRHand, parryBlend01);
                lArmEuler = Vector3.Lerp(lArmEuler, pLArm, parryBlend01);
                lForeEuler = Vector3.Lerp(lForeEuler, pLFore, parryBlend01);
            }

            float w = Mathf.Max(armedBlend01, Mathf.Max(parryBlend01, swingBlend01));

            // Apply full-body hip weight drop & rotation during active deflections and sword attacks
            if (hipsBone != null && (Mathf.Abs(hipDrop) > 0.001f || hipEuler.sqrMagnitude > 0.05f))
            {
                hipsBone.position += Vector3.down * (hipDrop * w);
                ApplyCharSpaceDelta(hipsBone, hipEuler * w);
            }

            ApplyCharSpaceDelta(spineBone, spineEuler * (0.55f * w));
            ApplyCharSpaceDelta(spine1Bone, spineEuler * (0.45f * w));
            ApplyCharSpaceDelta(spine2Bone, chestEuler * w);
            ApplyCharSpaceDelta(headBone, headEuler * w);

            ApplyCharSpaceDelta(rShoulder, new Vector3(rArmEuler.x * 0.16f, rArmEuler.y * 0.16f, rArmEuler.z * 0.16f) * w);
            ApplyCharSpaceDelta(rArm, rArmEuler * w);
            ApplyCharSpaceDelta(rForeArm, rForeEuler * w);
            ApplyCharSpaceDelta(rHand, rHandEuler * w);

            ApplyCharSpaceDelta(lShoulder, new Vector3(lArmEuler.x * 0.14f, lArmEuler.y * 0.14f, lArmEuler.z * 0.14f) * w);
            ApplyCharSpaceDelta(lArm, lArmEuler * w);
            ApplyCharSpaceDelta(lForeArm, lForeEuler * w);
        }

        private static void EvaluateParryAndDeflectPose(
            ParryPhase phase,
            float p,
            bool heavyDeflect,
            out float hipDrop,
            out Vector3 hip,
            out Vector3 spine,
            out Vector3 chest,
            out Vector3 head,
            out Vector3 rArm,
            out Vector3 rFore,
            out Vector3 rHand,
            out Vector3 lArm,
            out Vector3 lFore)
        {
            // Sekiro Parry Guard Raise: grounded crouch, sword snapped diagonally across upper chest,
            // left hand bracing wrist/spine ready to meet incoming steel!
            Vector3 raiseHip = new(8f, -14f, -3f);
            Vector3 raiseSpine = new(10f, -16f, -4f);
            Vector3 raiseChest = new(6f, -12f, -3f);
            Vector3 raiseHead = new(-10f, 24f, 4f);
            Vector3 raiseRArm = new(-76f, -34f, 16f);
            Vector3 raiseRFore = new(-58f, -34f, -14f);
            Vector3 raiseRHand = new(-24f, 16f, -34f);
            Vector3 raiseLArm = new(-62f, 28f, -10f);
            Vector3 raiseLFore = new(-56f, 38f, 10f);

            if (phase == ParryPhase.PerfectWindow)
            {
                float snap = 1f - (1f - Mathf.Clamp01(p * 3.5f)) * (1f - Mathf.Clamp01(p * 3.5f));
                hipDrop = 0.085f * snap;
                hip = raiseHip * snap;
                spine = raiseSpine * snap;
                chest = raiseChest * snap;
                head = raiseHead * snap;
                rArm = raiseRArm * snap;
                rFore = raiseRFore * snap;
                rHand = raiseRHand * snap;
                lArm = raiseLArm * snap;
                lFore = raiseLFore * snap;
                return;
            }

            if (phase == ParryPhase.LateGuardWindow || phase == ParryPhase.LateGuardRecoil)
            {
                // Lowering/recoil imperfect guard — visibly compressed backward under weight
                float recoil = phase == ParryPhase.LateGuardRecoil ? Mathf.Sin(p * Mathf.PI) : (1f - p * 0.45f);
                hipDrop = 0.11f;
                hip = raiseHip + new Vector3(-6f * recoil, 8f * recoil, 0f);
                spine = raiseSpine + new Vector3(-12f * recoil, 10f * recoil, 0f);
                chest = raiseChest + new Vector3(-10f * recoil, 10f * recoil, 0f);
                head = raiseHead + new Vector3(-6f * recoil, 0f, 0f);
                rArm = raiseRArm + new Vector3(14f * recoil, 12f * recoil, 0f);
                rFore = raiseRFore;
                rHand = raiseRHand;
                lArm = raiseLArm;
                lFore = raiseLFore;
                return;
            }

            // CONFIRMED SEKIRO DEFLECTION:
            // Explosive counter-drive pushing the attacker's blade diagonally UP & RIGHT with braced full-body resistance!
            float heavyMul = heavyDeflect ? 1.32f : 1.0f;
            float snapOut = 1f - Mathf.Pow(1f - Mathf.Clamp01(p / 0.24f), 3f);
            float settle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((p - 0.35f) / 0.65f));

            Vector3 deflectHip = new(14f * heavyMul, 24f * heavyMul, 6f);
            Vector3 deflectSpine = new(12f * heavyMul, 26f * heavyMul, 8f);
            Vector3 deflectChest = new(-8f * heavyMul, 20f * heavyMul, 6f);
            Vector3 deflectHead = new(-10f, -34f, -6f);
            // Sword snaps boldly upward-right deflecting enemy steel away with dramatic silhouette!
            Vector3 deflectRArm = new(-102f, 28f, 34f * heavyMul);
            Vector3 deflectRFore = new(-28f, -14f, 8f);
            Vector3 deflectRHand = new(-16f, -24f, 18f);
            // Left hand either braces hard into chest/hilt (heavy) or whips back into counter-torque hikite!
            Vector3 deflectLArm = heavyDeflect ? new(-74f, 32f, -6f) : new(18f, -26f, -26f);
            Vector3 deflectLFore = heavyDeflect ? new(-64f, 44f, 8f) : new(-56f, 26f, 0f);

            float peakDrop = heavyDeflect ? 0.16f : 0.11f;
            hipDrop = Mathf.Lerp(Mathf.Lerp(0.08f, peakDrop, snapOut), 0.03f, settle);
            hip = Vector3.Lerp(Vector3.Lerp(raiseHip, deflectHip, snapOut), Vector3.zero, settle);
            spine = Vector3.Lerp(Vector3.Lerp(raiseSpine, deflectSpine, snapOut), new Vector3(6f, 10f, 0f), settle);
            chest = Vector3.Lerp(Vector3.Lerp(raiseChest, deflectChest, snapOut), new Vector3(4f, 12f, 0f), settle);
            head = Vector3.Lerp(Vector3.Lerp(raiseHead, deflectHead, snapOut), new Vector3(-4f, -14f, 0f), settle);
            rArm = Vector3.Lerp(Vector3.Lerp(raiseRArm, deflectRArm, snapOut), new Vector3(-32f, 16f, 18f), settle);
            rFore = Vector3.Lerp(Vector3.Lerp(raiseRFore, deflectRFore, snapOut), new Vector3(-38f, -16f, 4f), settle);
            rHand = Vector3.Lerp(Vector3.Lerp(raiseRHand, deflectRHand, snapOut), new Vector3(-6f, -8f, -10f), settle);
            lArm = Vector3.Lerp(Vector3.Lerp(raiseLArm, deflectLArm, snapOut), new Vector3(-18f, -8f, -12f), settle);
            lFore = Vector3.Lerp(Vector3.Lerp(raiseLFore, deflectLFore, snapOut), new Vector3(-30f, 18f, 0f), settle);
        }

        private static void EvaluateSwordSlashPose(
            PlayerSwordAttackKind kind,
            float norm,
            out float hipDrop,
            out Vector3 hip,
            out Vector3 spine,
            out Vector3 chest,
            out Vector3 head,
            out Vector3 rArm,
            out Vector3 rFore,
            out Vector3 rHand,
            out Vector3 lArm,
            out Vector3 lFore)
        {
            // Phase split: windup [0..0.28], explosive strike [0.28..0.54], overshoot+recovery [0.54..1.0]
            float windEnd = kind == PlayerSwordAttackKind.HeavyOverheadFinisher ? 0.36f : 0.25f;
            float hitEnd = kind == PlayerSwordAttackKind.HeavyOverheadFinisher ? 0.56f : 0.50f;

            Vector3 wHip, wSpine, wChest, wHead, wRArm, wRFore, wRHand, wLArm, wLFore;
            Vector3 eHip, eSpine, eChest, eHead, eRArm, eRFore, eRHand, eLArm, eLFore;
            float wDrop, eDrop;

            switch (kind)
            {
                case PlayerSwordAttackKind.SlashRisingBackhand:
                    wDrop = 0.12f; eDrop = 0.06f;
                    wHip = new Vector3(14f, -34f, -6f); wSpine = new Vector3(16f, -36f, -8f); wChest = new Vector3(10f, -26f, -6f);
                    wHead = new Vector3(-12f, 48f, 0f);
                    wRArm = new Vector3(-28f, -44f, -12f); wRFore = new Vector3(-34f, -24f, 0f); wRHand = new Vector3(14f, -16f, 20f);
                    wLArm = new Vector3(16f, -22f, -22f); wLFore = new Vector3(-42f, 22f, 0f);

                    eHip = new Vector3(8f, 42f, 6f); eSpine = new Vector3(4f, 42f, 8f); eChest = new Vector3(-6f, 32f, 8f);
                    eHead = new Vector3(-4f, -54f, 0f);
                    eRArm = new Vector3(-108f, 46f, 36f); eRFore = new Vector3(-16f, 12f, 8f); eRHand = new Vector3(-14f, 18f, -18f);
                    eLArm = new Vector3(-28f, 18f, -14f); eLFore = new Vector3(-44f, 28f, 0f);
                    break;

                case PlayerSwordAttackKind.HeavyOverheadFinisher:
                    wDrop = 0.04f; eDrop = 0.20f;
                    wHip = new Vector3(-6f, 16f, 0f); wSpine = new Vector3(-14f, 16f, 0f); wChest = new Vector3(-16f, 12f, 0f);
                    wHead = new Vector3(14f, -20f, 0f);
                    wRArm = new Vector3(-146f, 12f, 14f); wRFore = new Vector3(-36f, -14f, 0f); wRHand = new Vector3(-24f, 0f, 0f);
                    wLArm = new Vector3(-126f, 24f, -10f); wLFore = new Vector3(-42f, 32f, 0f);

                    eHip = new Vector3(24f, -22f, -4f); eSpine = new Vector3(26f, -20f, -4f); eChest = new Vector3(22f, -16f, 0f);
                    eHead = new Vector3(-22f, 28f, 0f);
                    eRArm = new Vector3(-12f, -22f, -4f); eRFore = new Vector3(-14f, -12f, 0f); eRHand = new Vector3(32f, -8f, -8f);
                    eLArm = new Vector3(-18f, 28f, -14f); eLFore = new Vector3(-24f, 24f, 0f);
                    break;

                default: // SlashRightToLeft & DeflectCounterSlash
                    wDrop = 0.11f; eDrop = 0.13f;
                    wHip = new Vector3(12f, 38f, 6f); wSpine = new Vector3(12f, 38f, 6f); wChest = new Vector3(8f, 28f, 6f);
                    wHead = new Vector3(-10f, -52f, 0f);
                    wRArm = new Vector3(-26f, 44f, 52f); wRFore = new Vector3(-32f, -12f, 6f); wRHand = new Vector3(-12f, 14f, -14f);
                    wLArm = new Vector3(-34f, 14f, -16f); wLFore = new Vector3(-40f, 24f, 0f);

                    eHip = new Vector3(16f, -40f, -6f); eSpine = new Vector3(14f, -42f, -8f); eChest = new Vector3(10f, -32f, -6f);
                    eHead = new Vector3(-10f, 56f, 0f);
                    eRArm = new Vector3(-76f, -48f, -10f); eRFore = new Vector3(-18f, -26f, -6f); eRHand = new Vector3(20f, -22f, -14f);
                    eLArm = new Vector3(24f, -28f, -24f); eLFore = new Vector3(-52f, 22f, 0f);
                    break;
            }

            if (norm < windEnd)
            {
                float t = Mathf.SmoothStep(0f, 1f, norm / windEnd);
                hipDrop = wDrop * t;
                hip = wHip * t; spine = wSpine * t; chest = wChest * t; head = wHead * t;
                rArm = wRArm * t; rFore = wRFore * t; rHand = wRHand * t; lArm = wLArm * t; lFore = wLFore * t;
            }
            else if (norm < hitEnd)
            {
                float raw = (norm - windEnd) / Mathf.Max(0.05f, hitEnd - windEnd);
                float snap = 1f - (1f - raw) * (1f - raw) * (1f - raw);
                hipDrop = Mathf.Lerp(wDrop, eDrop, snap);
                hip = Vector3.Lerp(wHip, eHip, snap); spine = Vector3.Lerp(wSpine, eSpine, snap);
                chest = Vector3.Lerp(wChest, eChest, snap); head = Vector3.Lerp(wHead, eHead, snap);
                rArm = Vector3.Lerp(wRArm, eRArm, snap); rFore = Vector3.Lerp(wRFore, eRFore, snap);
                rHand = Vector3.Lerp(wRHand, eRHand, snap); lArm = Vector3.Lerp(wLArm, eLArm, snap); lFore = Vector3.Lerp(wLFore, eLFore, snap);
            }
            else
            {
                float rec = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((norm - hitEnd - 0.08f) / Mathf.Max(0.08f, 1f - hitEnd - 0.08f)));
                hipDrop = Mathf.Lerp(eDrop, 0f, rec);
                hip = Vector3.Lerp(eHip, Vector3.zero, rec);
                spine = Vector3.Lerp(eSpine, new Vector3(6f, 10f, 0f), rec);
                chest = Vector3.Lerp(eChest, new Vector3(4f, 12f, 0f), rec);
                head = Vector3.Lerp(eHead, new Vector3(-4f, -14f, 0f), rec);
                rArm = Vector3.Lerp(eRArm, new Vector3(-32f, 16f, 18f), rec);
                rFore = Vector3.Lerp(eRFore, new Vector3(-38f, -16f, 4f), rec);
                rHand = Vector3.Lerp(eRHand, new Vector3(-6f, -8f, -10f), rec);
                lArm = Vector3.Lerp(eLArm, new Vector3(-18f, -8f, -12f), rec);
                lFore = Vector3.Lerp(eLFore, new Vector3(-30f, 18f, 0f), rec);
            }
        }

        private void ApplyCharSpaceDelta(Transform bone, Vector3 charSpaceEulerDeg)
        {
            if (bone == null || charSpaceEulerDeg.sqrMagnitude < 1e-4f) return;
            Quaternion rootRot = transform.rotation;
            Quaternion worldDelta = rootRot * Quaternion.Euler(charSpaceEulerDeg) * Quaternion.Inverse(rootRot);
            bone.rotation = worldDelta * bone.rotation;
        }

        private void EnsureBones()
        {
            if (bonesCached && spineBone != null) return;
            if (rigController == null) rigController = GetComponentInChildren<CharacterRigController>(true);
            if (rigController == null) return;

            rigController.TryGetBone("Hips", out hipsBone);
            rigController.TryGetBone("Spine", out spineBone);
            rigController.TryGetBone("Spine1", out spine1Bone);
            rigController.TryGetBone("Spine2", out spine2Bone);
            rigController.TryGetBone("Head", out headBone);
            rigController.TryGetBone("RightShoulder", out rShoulder);
            rigController.TryGetBone("RightArm", out rArm);
            rigController.TryGetBone("RightForeArm", out rForeArm);
            rigController.TryGetBone("RightHand", out rHand);
            rigController.TryGetBone("LeftShoulder", out lShoulder);
            rigController.TryGetBone("LeftArm", out lArm);
            rigController.TryGetBone("LeftForeArm", out lForeArm);
            rigController.TryGetBone("LeftHand", out lHand);
            bonesCached = spineBone != null;
        }
    }
}
