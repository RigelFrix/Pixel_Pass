using System.Collections.Generic;
using EtherealStar.Character;
using UnityEngine;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Snapshot-to-live-clip slerp transition bridge + phase matcher (loco/pose-inertia.js).
    /// Mutable-bone safe: skips auxiliary cape bones and validates bone Transform identity
    /// before writing so mid-locomotion wardrobe swaps never throw NullReferenceExceptions.
    /// </summary>
    public sealed class PoseInertiaBridge
    {
        private readonly Dictionary<string, Quaternion> snapshotQuats = new(72);
        private bool hasHipsPos;
        private Vector3 snapshotHipsPos;

        public bool Active { get; private set; }
        public string Kind { get; private set; }
        public float Elapsed { get; private set; }
        public float Duration { get; private set; } = 0.2f;
        public bool FreezeSprint { get; private set; }

        public Dictionary<string, Quaternion> SnapshotQuats => snapshotQuats;

        private static bool IsLegBone(string name)
        {
            return name.Contains("UpLeg") || name.Contains("Leg") || name.Contains("Foot") || name.Contains("Toe");
        }

        private static bool IsAuxiliaryWardrobeBone(string name)
        {
            return name.StartsWith("Cape");
        }

        public void CaptureLive(CharacterRigController rig)
        {
            snapshotQuats.Clear();
            hasHipsPos = false;
            if (rig == null || rig.ArmatureRoot == null) return;

            Transform[] bones = rig.ArmatureRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < bones.Length; i++)
            {
                Transform b = bones[i];
                if (b == null || b == rig.ArmatureRoot || IsAuxiliaryWardrobeBone(b.name)) continue;
                if (b == rig.HairTransform || b.name.EndsWith("_Hair", System.StringComparison.OrdinalIgnoreCase)) continue;
                if (!snapshotQuats.ContainsKey(b.name))
                {
                    snapshotQuats.Add(b.name, b.localRotation);
                }
                if (b.name == "Hips")
                {
                    snapshotHipsPos = b.localPosition;
                    hasHipsPos = true;
                }
            }
        }

        public Dictionary<string, Quaternion> ReadLiveMatchQuats(CharacterRigController rig, Dictionary<string, Quaternion> target = null)
        {
            Dictionary<string, Quaternion> map = target ?? new Dictionary<string, Quaternion>(16);
            map.Clear();
            if (rig == null) return map;

            string[] matchNames = CharacterAnimationLibrary.MatchBoneNames;
            for (int i = 0; i < matchNames.Length; i++)
            {
                if (rig.TryGetBone(matchNames[i], out Transform b) && b != null)
                {
                    map[matchNames[i]] = b.localRotation;
                }
            }
            return map;
        }

        public bool CaptureClipEnd(CharacterAnimationLibrary library, CharacterClipId clipId)
        {
            snapshotQuats.Clear();
            hasHipsPos = false;
            if (library == null) return false;

            ClipPoseSamples table = library.GetPoseSamples(clipId);
            if (table == null || table.endBoneNames == null || table.endBoneQuats == null)
            {
                return false;
            }

            int count = Mathf.Min(table.endBoneNames.Length, table.endBoneQuats.Length);
            for (int i = 0; i < count; i++)
            {
                string name = table.endBoneNames[i];
                if (!string.IsNullOrEmpty(name) && !IsAuxiliaryWardrobeBone(name))
                {
                    snapshotQuats[name] = table.endBoneQuats[i];
                }
            }

            snapshotHipsPos = table.endHipsPos;
            hasHipsPos = true;
            return snapshotQuats.Count >= 8;
        }

        public float MatchClipPhase(CharacterAnimationLibrary library, CharacterClipId targetClip, Dictionary<string, Quaternion> sourceQuats)
        {
            if (library == null || sourceQuats == null || sourceQuats.Count == 0) return 0f;
            ClipPoseSamples table = library.GetPoseSamples(targetClip);
            if (table == null || table.sampleCount <= 0 || table.matchQuats == null) return 0f;

            string[] matchNames = CharacterAnimationLibrary.MatchBoneNames;
            int boneCount = matchNames.Length;
            float bestPhase = 0f;
            float bestScore = float.PositiveInfinity;

            for (int s = 0; s < table.sampleCount; s++)
            {
                float score = 0f;
                float weightSum = 0f;
                int baseIdx = s * boneCount;

                for (int b = 0; b < boneCount; b++)
                {
                    if (!sourceQuats.TryGetValue(matchNames[b], out Quaternion a)) continue;
                    Quaternion targetQ = table.matchQuats[baseIdx + b];
                    float dist = 1f - Mathf.Min(1f, Mathf.Abs(Quaternion.Dot(a, targetQ)));
                    float w = IsLegBone(matchNames[b]) ? 2.4f : 1f;
                    score += dist * w;
                    weightSum += w;
                }

                if (weightSum > 0f)
                {
                    float avg = score / weightSum;
                    if (avg < bestScore)
                    {
                        bestScore = avg;
                        bestPhase = s / (float)table.sampleCount;
                    }
                }
            }

            return bestPhase;
        }

        public void Play(string kind, float dur, bool freezeSprint = false)
        {
            if (snapshotQuats.Count < 8)
            {
                Active = false;
                return;
            }

            Kind = kind;
            Elapsed = 0f;
            Duration = Mathf.Max(0.05f, dur > 0f ? dur : 0.2f);
            FreezeSprint = freezeSprint;
            Active = true;
        }

        public void Cancel()
        {
            Active = false;
            Kind = null;
            FreezeSprint = false;
        }

        public void ClampRemainingDuration(float maxRemaining)
        {
            if (!Active) return;
            Duration = Mathf.Min(Duration, Elapsed + Mathf.Max(0.01f, maxRemaining));
        }

        public void Apply(CharacterRigController rig, float dt)
        {
            if (!Active || rig == null || snapshotQuats.Count == 0) return;

            Elapsed += dt;
            float u = Mathf.Clamp01(Elapsed / Duration);
            float s = u * u * (3f - 2f * u);
            bool isFastIn = Kind == "jump-in" || Kind == "roll-in" || Kind == "dodge-in" ||
                            Kind == "dodge-step-in" || Kind == "block-in" || Kind == "dodge-cancel" ||
                            Kind == "attack-in" || Kind == "counter-in" || Kind == "counter-throw" || Kind == "counter-slip";
            bool isLinearSmooth = Kind == "jump-out" || Kind == "roll-out" || Kind == "lock-roll-in" || Kind == "dive-flip-in" ||
                                  Kind == "corkscrew-in" || Kind == "corkscrew-out" || Kind == "stop-in" ||
                                  Kind == "stop-out" || Kind == "move-in" || Kind == "climb-in" ||
                                  Kind == "medland-in" || Kind == "medland-out" || Kind == "hardland-in" ||
                                  Kind == "hardland-out" || Kind == "dodge-out" || Kind == "lock-in" ||
                                  Kind == "lock-out" || Kind == "lock-move-in" || Kind == "lock-dir" ||
                                  Kind == "lock-idle" || Kind == "stunt-in" || Kind == "stunt-out" ||
                                  Kind == "attack-out" || Kind == "counter-out" || Kind == "counter-fall" ||
                                  Kind == "dodge-to-roll";
            float fastOut = 1f - (1f - u) * (1f - u);
            float wBody = isFastIn ? fastOut : (isLinearSmooth ? s : s * s * (3f - 2f * s));
            float wLeg = isFastIn ? fastOut : (isLinearSmooth ? s : Mathf.Pow(s, 1.55f));

            foreach (KeyValuePair<string, Quaternion> kv in snapshotQuats)
            {
                if (!rig.TryGetBone(kv.Key, out Transform bone) || bone == null) continue;
                Quaternion snap = kv.Value;
                Quaternion dest = bone.localRotation;
                if (Quaternion.Dot(snap, dest) < 0f)
                {
                    dest = new Quaternion(-dest.x, -dest.y, -dest.z, -dest.w);
                }

                float w = IsLegBone(kv.Key) ? wLeg : wBody;
                bone.localRotation = Quaternion.Slerp(snap, dest, w);
            }

            if (hasHipsPos && rig.TryGetBone("Hips", out Transform hips) && hips != null)
            {
                hips.localPosition = Vector3.Lerp(snapshotHipsPos, hips.localPosition, wBody);
            }

            if (u >= 1f)
            {
                Cancel();
            }
        }
    }

    /// <summary>
    /// Master phase-locked stride clock keeping Jog, Run, and Sprint aligned via circular
    /// phase offsets computed once from CharacterAnimationLibrary (loco/pose-inertia.js createStrideClock).
    /// </summary>
    public sealed class CharacterStrideClock
    {
        private readonly PoseInertiaBridge poseInertia;
        private readonly CharacterLocomotionState state;
        private readonly CharacterAnimationLibrary library;

        private bool offsetsComputed;
        private float runOffset;
        private float sprintOffset;

        public CharacterStrideClock(PoseInertiaBridge inertia, CharacterLocomotionState locoState, CharacterAnimationLibrary animLibrary)
        {
            poseInertia = inertia;
            state = locoState;
            library = animLibrary;
        }

        private void EnsureOffsets()
        {
            if (offsetsComputed || library == null) return;
            offsetsComputed = true;
            runOffset = ComputeCircularOffset(CharacterClipId.Jog, CharacterClipId.Run);
            sprintOffset = ComputeCircularOffset(CharacterClipId.Jog, CharacterClipId.Sprint);
        }

        private float ComputeCircularOffset(CharacterClipId srcId, CharacterClipId dstId)
        {
            ClipPoseSamples src = library.GetPoseSamples(srcId);
            ClipPoseSamples dst = library.GetPoseSamples(dstId);
            if (src == null || dst == null || src.sampleCount <= 0 || dst.sampleCount <= 0) return 0f;

            string[] matchNames = CharacterAnimationLibrary.MatchBoneNames;
            int boneCount = matchNames.Length;
            Dictionary<string, Quaternion> tmpQuats = new(boneCount);

            float sinSum = 0f;
            float cosSum = 0f;
            const int probes = 8;
            for (int i = 0; i < probes; i++)
            {
                float u = i / (float)probes;
                int srcIdx = Mathf.Clamp(Mathf.FloorToInt(u * src.sampleCount), 0, src.sampleCount - 1);
                tmpQuats.Clear();
                int baseIdx = srcIdx * boneCount;
                for (int b = 0; b < boneCount; b++)
                {
                    tmpQuats[matchNames[b]] = src.matchQuats[baseIdx + b];
                }

                float v = poseInertia.MatchClipPhase(library, dstId, tmpQuats);
                float diff = (((v - u) % 1f) + 1.5f) % 1f - 0.5f;
                sinSum += Mathf.Sin(diff * Mathf.PI * 2f);
                cosSum += Mathf.Cos(diff * Mathf.PI * 2f);
            }

            float mean = Mathf.Atan2(sinSum, cosSum) / (Mathf.PI * 2f);
            return ((mean % 1f) + 1f) % 1f;
        }

        private void SyncPhases()
        {
            state.JogAnimPhase = state.LocoStridePhase;
            state.RunAnimPhase = (state.LocoStridePhase + runOffset) % 1f;
            state.SprintAnimPhase = (state.LocoStridePhase + sprintOffset) % 1f;
        }

        public void SyncStridesFrom(LocomotionGaitTier sourceGait, float phase)
        {
            EnsureOffsets();
            float p = ((phase % 1f) + 1f) % 1f;
            if (sourceGait == LocomotionGaitTier.Sprint)
            {
                state.LocoStridePhase = (((p - sprintOffset) % 1f) + 1f) % 1f;
            }
            else if (sourceGait == LocomotionGaitTier.Run)
            {
                state.LocoStridePhase = (((p - runOffset) % 1f) + 1f) % 1f;
            }
            else
            {
                state.LocoStridePhase = p;
            }
            SyncPhases();
        }

        public void Advance(float dt, bool moving, float speed, float baseSpeed, float pace, float masterFreq, bool inTurnBody)
        {
            EnsureOffsets();
            if ((moving && pace > 0.001f) || (state.Stopping && speed > baseSpeed))
            {
                float paceStep = moving ? pace : Mathf.Max(0.6f, pace);
                if (inTurnBody || (poseInertia.Active && poseInertia.FreezeSprint))
                {
                    SyncStridesFrom(LocomotionGaitTier.Sprint, state.Turn180SprintPhase);
                }
                else
                {
                    state.LocoStridePhase = (state.LocoStridePhase + dt * masterFreq * paceStep) % 1f;
                    if (state.Turning180)
                    {
                        state.Turn180SprintPhase = (state.LocoStridePhase + sprintOffset) % 1f;
                    }
                }
            }
            else if (!moving && !state.Stopping && state.Walk > 0.02f)
            {
                float decelScale = Mathf.Clamp01(speed / Mathf.Max(0.01f, baseSpeed));
                state.LocoStridePhase = (state.LocoStridePhase + dt * masterFreq * decelScale) % 1f;
            }

            SyncPhases();
        }
    }
}
