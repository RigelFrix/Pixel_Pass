using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Single-clock Unity PlayableGraph animation mixer for Niko.
    /// Scrubs every clip explicitly via SetTime() (timeScale = 0) and normalized weights,
    /// guaranteeing 1:1 clock synchronization with root travel, yaw curves, and pose inertia.
    /// </summary>
    public sealed class CharacterAnimationDriver : IDisposable
    {
        private static readonly int ClipCount = Enum.GetValues(typeof(CharacterClipId)).Length;

        private readonly CharacterAnimationLibrary library;
        private readonly Animator animator;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable[] clipPlayables;
        private bool[] hasClip;
        private bool initialized;

        public bool IsReady => initialized && graph.IsValid();
        public CharacterAnimationLibrary Library => library;

        public CharacterAnimationDriver(Animator targetAnimator, CharacterAnimationLibrary animLibrary)
        {
            animator = targetAnimator;
            library = animLibrary;
            InitializeGraph();
        }

        private void InitializeGraph()
        {
            if (animator == null || library == null)
            {
                return;
            }

            // Disable controller-driven evaluation so PlayableGraph has sole, deterministic ownership
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            graph = PlayableGraph.Create("CharacterLocomotionGraph");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);

            mixer = AnimationMixerPlayable.Create(graph, ClipCount);
            clipPlayables = new AnimationClipPlayable[ClipCount];
            hasClip = new bool[ClipCount];

            for (int i = 0; i < ClipCount; i++)
            {
                CharacterClipId id = (CharacterClipId)i;
                AnimationClip clip = library.GetClip(id);
                if (clip == null)
                {
                    continue;
                }

                AnimationClipPlayable playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetApplyFootIK(false);
                playable.SetApplyPlayableIK(false);
                playable.SetSpeed(0.0);
                playable.SetTime(0.0);

                graph.Connect(playable, 0, mixer, i);
                mixer.SetInputWeight(i, id == CharacterClipId.Idle ? 1f : 0f);
                clipPlayables[i] = playable;
                hasClip[i] = true;
            }

            AnimationPlayableOutput output = AnimationPlayableOutput.Create(graph, "CharacterAnimation", animator);
            output.SetSourcePlayable(mixer);
            graph.Play();
            initialized = true;
        }

        public bool HasClip(CharacterClipId id)
        {
            int idx = (int)id;
            return initialized && idx >= 0 && idx < ClipCount && hasClip[idx];
        }

        public float GetClipDuration(CharacterClipId id, float fallback = 0.7f)
        {
            return library != null ? library.GetDuration(id, fallback) : fallback;
        }

        public void ZeroAllWeights()
        {
            if (!IsReady) return;
            for (int i = 0; i < ClipCount; i++)
            {
                if (hasClip[i])
                {
                    mixer.SetInputWeight(i, 0f);
                }
            }
        }

        public void SetClip(CharacterClipId id, float weight, float timeSeconds, bool loop = false)
        {
            if (!IsReady) return;
            int idx = (int)id;
            if (idx < 0 || idx >= ClipCount || !hasClip[idx]) return;

            float dur = GetClipDuration(id, 1f);
            float t = loop
                ? ((timeSeconds % dur) + dur) % dur
                : Mathf.Clamp(timeSeconds, 0f, dur);

            mixer.SetInputWeight(idx, Mathf.Clamp01(weight));
            clipPlayables[idx].SetTime(t);
        }

        public void SetWeightOnly(CharacterClipId id, float weight)
        {
            if (!IsReady) return;
            int idx = (int)id;
            if (idx < 0 || idx >= ClipCount || !hasClip[idx]) return;
            mixer.SetInputWeight(idx, Mathf.Clamp01(weight));
        }

        /// <summary>
        /// Evaluates the PlayableGraph immediately into the skeleton's Transform hierarchy,
        /// allowing post-mixer procedural overlays (baked lift strip, PoseInertia, arc lean,
        /// land cushion, and cloak physics) to run in exact deterministic order.
        /// </summary>
        public void EvaluatePose()
        {
            if (!IsReady) return;
            NormalizeWeightsIfNeeded();
            graph.Evaluate(0f);
        }

        private void NormalizeWeightsIfNeeded()
        {
            float sum = 0f;
            for (int i = 0; i < ClipCount; i++)
            {
                if (hasClip[i]) sum += mixer.GetInputWeight(i);
            }

            if (sum <= 1e-5f)
            {
                if (hasClip[(int)CharacterClipId.Idle])
                {
                    mixer.SetInputWeight((int)CharacterClipId.Idle, 1f);
                }
                return;
            }

            if (Mathf.Abs(sum - 1f) > 0.001f)
            {
                float inv = 1f / sum;
                for (int i = 0; i < ClipCount; i++)
                {
                    if (hasClip[i])
                    {
                        mixer.SetInputWeight(i, mixer.GetInputWeight(i) * inv);
                    }
                }
            }
        }

        public void Dispose()
        {
            if (graph.IsValid())
            {
                graph.Destroy();
            }
            initialized = false;
        }
    }
}
