using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// Reusable knockback spiky character smear &amp; directional motion blur adapted from the GPU
    /// per-bone Quadratic-Bezier smear (<see cref="StylizedSkinnedSmear"/>).
    ///
    /// Renders a single continuous GPU-skinned character smear anchored strictly at <c>t = 0</c>
    /// on the rigged entity (zero detached afterimage copies and zero separate speedline quads),
    /// behind the crisp un-deformed opaque mesh (<c>ZTest LEqual</c>), preceded by an optional
    /// one-sided directional motion blur pass toward the knockback origin.
    /// </summary>
    public sealed class KnockbackSmearVfx
    {
        public const int MaxBones = 80;

        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapSTId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
        private static readonly int SketchInkColorId = Shader.PropertyToID("_SketchInkColor");
        private static readonly int SheenColorId = Shader.PropertyToID("_SheenColor");
        private static readonly int CurrBoneTexId = Shader.PropertyToID("_SmearCurrBoneTex");
        private static readonly int MidBoneTexId = Shader.PropertyToID("_SmearMidBoneTex");
        private static readonly int LagBoneTexId = Shader.PropertyToID("_SmearLagBoneTex");
        private static readonly int BoneWeightsId = Shader.PropertyToID("_KnockbackBoneWeights");
        private static readonly int ParamsAId = Shader.PropertyToID("_KnockbackParamsA");
        private static readonly int ParamsBId = Shader.PropertyToID("_KnockbackParamsB");
        private static readonly int ParamsCId = Shader.PropertyToID("_KnockbackParamsC");
        private static readonly int MotionBlurParamsAId = Shader.PropertyToID("_MotionBlurParamsA");
        private static readonly int MotionBlurParamsBId = Shader.PropertyToID("_MotionBlurParamsB");
        private static readonly int CameraViewDirWSId = Shader.PropertyToID("_CameraViewDirWS");
        private static readonly int ScreenPerpWSId = Shader.PropertyToID("_ScreenPerpWS");
        private static readonly int KnockbackDirWSId = Shader.PropertyToID("_KnockbackDirWS");
        private static readonly int BodyCenterWSId = Shader.PropertyToID("_BodyCenterWS");

        private sealed class BoneLagState
        {
            public Transform Bone;
            public string CleanName;
            public float SmearWeight;
            public float LagCatchupMul;
            public Vector3 CurrPosWS;
            public Quaternion CurrRotWS;
            public Vector3 MidPosWS;
            public Quaternion MidRotWS;
            public Vector3 LagPosWS;
            public Quaternion LagRotWS;
        }

        private SkinnedMeshRenderer sourceRenderer;
        private Mesh annotatedSkinnedMesh;
        private Transform[] smrBones;
        private Matrix4x4[] bindposes;
        private BoneLagState[] boneStates;
        private readonly float[] boneWeightArray = new float[MaxBones];
        private Texture2D currBoneTex;
        private Texture2D midBoneTex;
        private Texture2D lagBoneTex;
        private readonly Color[] currPixels = new Color[4 * MaxBones];
        private readonly Color[] midPixels = new Color[4 * MaxBones];
        private readonly Color[] lagPixels = new Color[4 * MaxBones];

        private Material smearMaterial;
        private Material motionBlurMaterial;
        private readonly MaterialPropertyBlock mpb = new();
        private readonly MaterialPropertyBlock motionBlurMpb = new();

        private bool isBound;
        private bool active;
        private bool disposed;
        private Vector3 knockbackDir = Vector3.back;
        private float impulseScale = 1f;
        private float elapsedSinceImpact;
        private float baseSeed = 1.37f;
        private float currentSteppedSeed = 1.37f;
        private float currentVelocity01;
        private float currentMaxLagDist;
        private float currentStretchValue;
        private float currentMotionBlurSpan;
        private float currentMotionBlurIntensity;
        private int totalTriggers;

        public bool IsBound => isBound;
        public bool IsActive => active;
        public float CurrentVelocity01 => currentVelocity01;
        public float CurrentMaxLagDistance => currentMaxLagDist;
        public float CurrentStretchValue => currentStretchValue;
        public float CurrentMotionBlurSpan => currentMotionBlurSpan;
        public float CurrentMotionBlurIntensity => currentMotionBlurIntensity;
        public float CurrentSteppedSeed => currentSteppedSeed;
        public int TotalTriggers => totalTriggers;
        public bool HasBoneMatrixTextures => currBoneTex != null && midBoneTex != null && lagBoneTex != null;
        public bool HasMotionBlurMaterial => motionBlurMaterial != null;

        /// <summary>
        /// Pure bone-region weight mapping for knockback spiky smears (shoulders, head/horns,
        /// arms, and upper torso launch the longest jagged spears; knees/shins stay moderate;
        /// feet stay light so <see cref="HeavyGroundSkidVfx"/> ground gouges stay clean).
        /// </summary>
        public static float ClassifyKnockbackBoneWeight(string cleanBoneName)
        {
            if (string.IsNullOrEmpty(cleanBoneName)) return 0.55f;
            if (cleanBoneName.Contains("Shoulder") || cleanBoneName == "Spine2") return 1.00f;
            if (cleanBoneName == "Head" || cleanBoneName == "Neck") return 0.96f;
            if (cleanBoneName.Contains("ForeArm") || cleanBoneName.Contains("Hand")) return 0.96f;
            if (cleanBoneName.Contains("Arm")) return 0.98f;
            if (cleanBoneName == "Spine1" || cleanBoneName == "Spine") return 0.88f;
            if (cleanBoneName == "Hips") return 0.82f;
            if (cleanBoneName.Contains("UpLeg")) return 0.78f;
            if (cleanBoneName.EndsWith("Leg")) return 0.54f;
            if (cleanBoneName.Contains("Foot") || cleanBoneName.Contains("Toe")) return 0.22f;
            return 0.65f;
        }

        /// <summary>
        /// Per-bone catch-up rate multiplier: upper silhouette bones trail slightly looser than
        /// scraping feet so spikes angle naturally with the Boss's backward recoil.
        /// </summary>
        public static float ClassifyKnockbackLagCatchupMul(string cleanBoneName)
        {
            if (string.IsNullOrEmpty(cleanBoneName)) return 1.0f;
            if (cleanBoneName.Contains("Shoulder") || cleanBoneName.Contains("Arm") || cleanBoneName.Contains("Hand")) return 0.78f;
            if (cleanBoneName == "Head" || cleanBoneName == "Neck" || cleanBoneName == "Spine2") return 0.84f;
            if (cleanBoneName == "Spine1" || cleanBoneName == "Spine" || cleanBoneName == "Hips") return 0.98f;
            if (cleanBoneName.Contains("UpLeg")) return 1.08f;
            if (cleanBoneName.EndsWith("Leg")) return 1.26f;
            if (cleanBoneName.Contains("Foot") || cleanBoneName.Contains("Toe")) return 1.70f;
            return 1.0f;
        }

        /// <summary>
        /// Pure velocity responsiveness curve: strongest during initial launch &amp; early flight,
        /// tapering smoothly to 0 as knockback decelerates below <paramref name="minSpeed"/>.
        /// </summary>
        public static float EvaluateVelocityStrength(float speed, float minSpeed, float peakSpeed)
        {
            float safeMin = Mathf.Max(0.25f, minSpeed);
            float safePeak = Mathf.Max(safeMin + 1.5f, peakSpeed);
            if (speed <= safeMin * 0.45f) return 0f;
            float norm = Mathf.Clamp01((speed - safeMin * 0.45f) / (safePeak - safeMin * 0.45f));
            return norm * (1.35f - 0.35f * norm);
        }

        public bool Bind(Transform actorRoot)
        {
            if (disposed || actorRoot == null) return false;
            if (isBound && sourceRenderer != null) return true;

            ReleaseMeshAndBoneResources();

            SkinnedMeshRenderer[] smrs = actorRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            SkinnedMeshRenderer best = null;
            int bestVerts = 0;
            for (int i = 0; i < smrs.Length; i++)
            {
                SkinnedMeshRenderer smr = smrs[i];
                if (smr == null || smr.sharedMesh == null || smr.bones == null || smr.bones.Length == 0) continue;
                if (!smr.sharedMesh.isReadable) continue;
                if (!ShouldIncludeActorRenderer(smr.gameObject.name)) continue;

                int vc = smr.sharedMesh.vertexCount;
                if (vc > bestVerts)
                {
                    bestVerts = vc;
                    best = smr;
                }
            }

            if (best == null || best.sharedMesh.bindposes == null || best.sharedMesh.bindposes.Length < best.bones.Length)
            {
                return false;
            }

            sourceRenderer = best;
            Mesh srcMesh = best.sharedMesh;
            smrBones = best.bones;
            bindposes = srcMesh.bindposes;

            int boneCount = Mathf.Min(smrBones.Length, MaxBones);
            boneStates = new BoneLagState[boneCount];
            Array.Clear(boneWeightArray, 0, boneWeightArray.Length);

            for (int i = 0; i < boneCount; i++)
            {
                Transform b = smrBones[i];
                string clean = b != null ? StripMixamo(b.name) : string.Empty;
                float weight = ClassifyKnockbackBoneWeight(clean);
                float lagMul = ClassifyKnockbackLagCatchupMul(clean);
                boneWeightArray[i] = weight;

                Vector3 pos = b != null ? b.position : actorRoot.position;
                Quaternion rot = b != null ? b.rotation : actorRoot.rotation;
                boneStates[i] = new BoneLagState
                {
                    Bone = b,
                    CleanName = clean,
                    SmearWeight = weight,
                    LagCatchupMul = lagMul,
                    CurrPosWS = pos,
                    CurrRotWS = rot,
                    MidPosWS = pos,
                    MidRotWS = rot,
                    LagPosWS = pos,
                    LagRotWS = rot,
                };
            }

            // Build an independent read-only annotated mesh copy (TEXCOORD1=restPos, TEXCOORD2=boneIdx,
            // TEXCOORD3=boneW) — never mutates sourceRenderer.sharedMesh or StylizedSkinnedSmear!
            annotatedSkinnedMesh = BuildAnnotatedMeshCopy(srcMesh);
            currBoneTex = CreateBoneMatrixTexture("KbSmearCurrBoneTex");
            midBoneTex = CreateBoneMatrixTexture("KbSmearMidBoneTex");
            lagBoneTex = CreateBoneMatrixTexture("KbSmearLagBoneTex");

            EnsureMaterial();

            isBound = annotatedSkinnedMesh != null && boneStates.Length > 0;
            return isBound;
        }

        public void OnKnockbackImpact(Transform actorRoot, Vector3 pushDirection, float initialSpeed, float impulse, float bodyScale)
        {
            if (disposed) return;
            if (!isBound && !Bind(actorRoot)) return;

            EnsureMaterial();

            Vector3 flat = new(pushDirection.x, 0f, pushDirection.z);
            knockbackDir = flat.sqrMagnitude > 1e-4f ? flat.normalized : (actorRoot != null ? -actorRoot.forward : Vector3.back);
            impulseScale = Mathf.Clamp(Mathf.Lerp(0.84f, 1.24f, Mathf.InverseLerp(0.60f, 1.45f, impulse)), 0.78f, 1.30f);
            elapsedSinceImpact = 0f;
            totalTriggers++;
            baseSeed = ((totalTriggers * 17.31f) % 83f) + 1.41f;
            currentSteppedSeed = baseSeed;
            active = true;
            currentVelocity01 = 1f;

            // Anchor every bone's world lag pose directly on the Boss's frame-0 impact pose
            for (int i = 0; i < boneStates.Length; i++)
            {
                BoneLagState bs = boneStates[i];
                if (bs.Bone == null) continue;
                bs.CurrPosWS = bs.Bone.position;
                bs.CurrRotWS = bs.Bone.rotation;
                bs.MidPosWS = bs.CurrPosWS;
                bs.MidRotWS = bs.CurrRotWS;
                bs.LagPosWS = bs.CurrPosWS;
                bs.LagRotWS = bs.CurrRotWS;
            }

            currentMaxLagDist = 0f;
            currentStretchValue = 0f;
            currentMotionBlurSpan = 0f;
            currentMotionBlurIntensity = 0f;
        }

        public void StepAndRender(
            float dt,
            Transform actorRoot,
            Vector3 knockbackVelocity,
            Vector3 actorWorldVelocity,
            float bodyScale,
            bool inHitFreeze,
            in KnockbackSmearSettings settings,
            Camera activeCam,
            int renderLayer)
        {
            if (disposed || !active || !isBound || sourceRenderer == null || actorRoot == null) return;
            KnockbackSmearSettings s = settings;
            if (!s.AnyEnabled)
            {
                Clear();
                return;
            }

            float safeDt = Mathf.Clamp(dt, 0f, 0.05f);
            float scale = Mathf.Max(0.6f, bodyScale);
            float minSpeed = s.MinSpeed;
            float peakSpeed = s.PeakSpeed;
            float baseMaxLen = s.MaxLength * scale * impulseScale;
            float baseLagRate = s.LagRate;
            float baseStretch = s.Stretch;
            float noiseScale = s.NoiseScale;
            float noisePower = s.NoisePower;
            float irregularity = s.Irregularity;
            float taperPinch = s.TaperPinch;
            float breakupStr = s.BreakupStrength;
            float inkMix = s.SketchInkMix;
            float sheenStr = s.SheenStrength;
            float peakOpacity = s.PeakOpacity;
            float stepFps = s.SakugaStepFps;
            Color sheenCol = s.RidgeSheenColor;
            Color inkCol = s.InkContourColor;

            float pushSpd = new Vector3(knockbackVelocity.x, 0f, knockbackVelocity.z).magnitude;
            if (pushSpd > 0.25f)
            {
                knockbackDir = new Vector3(knockbackVelocity.x, 0f, knockbackVelocity.z) / pushSpd;
            }
            float actualSpd = new Vector3(actorWorldVelocity.x, 0f, actorWorldVelocity.z).magnitude;
            float effectiveSpeed = inHitFreeze
                ? pushSpd * 0.16f
                : (pushSpd > 0.10f ? Mathf.Max(pushSpd, Mathf.Min(actualSpd, pushSpd * 1.12f)) : 0f);

            float vel01 = EvaluateVelocityStrength(effectiveSpeed, minSpeed, peakSpeed);
            if (!inHitFreeze)
            {
                elapsedSinceImpact += safeDt;
            }

            // Stepped sakuga jitter breaks up "smooth gliding ghost" motion so jagged spikes crackle alive!
            int sakugaStep = Mathf.FloorToInt(elapsedSinceImpact * stepFps);
            currentSteppedSeed = baseSeed + sakugaStep * 3.71f;

            float lagDt = inHitFreeze ? safeDt * 0.08f : safeDt;
            float decelCatchupBoost = Mathf.Lerp(2.55f, 0.78f, vel01);
            float maxObservedLag = 0f;
            Vector3 wakeAxis = -knockbackDir;

            // Early-launch velocity lead ensures frame 1-2 out of hitstop already shoots fierce spikes backward
            float launchLeadFrac = (!inHitFreeze && vel01 > 0.15f)
                ? Mathf.Clamp01(1f - elapsedSinceImpact / 0.16f) * vel01 * 0.52f
                : 0f;
            float targetLeadLen = baseMaxLen * launchLeadFrac;

            for (int i = 0; i < boneStates.Length; i++)
            {
                BoneLagState bs = boneStates[i];
                if (bs.Bone == null) continue;

                bs.CurrPosWS = bs.Bone.position;
                bs.CurrRotWS = bs.Bone.rotation;

                float rate = baseLagRate * bs.LagCatchupMul * decelCatchupBoost;
                float alpha = lagDt > 0f ? (1f - Mathf.Exp(-rate * lagDt)) : 0f;
                bs.LagPosWS = Vector3.Lerp(bs.LagPosWS, bs.CurrPosWS, alpha);
                bs.LagRotWS = Quaternion.Slerp(bs.LagRotWS, bs.CurrRotWS, alpha);

                Vector3 wake = bs.LagPosWS - bs.CurrPosWS;
                float boneMaxLen = baseMaxLen * Mathf.Lerp(0.45f, 1.08f, bs.SmearWeight);
                float wakeMag = wake.magnitude;

                if (targetLeadLen > 0.02f)
                {
                    float desiredLead = targetLeadLen * bs.SmearWeight;
                    if (wakeMag < desiredLead)
                    {
                        Vector3 leadPos = bs.CurrPosWS + wakeAxis * desiredLead;
                        bs.LagPosWS = Vector3.Lerp(bs.LagPosWS, leadPos, 0.68f);
                        wake = bs.LagPosWS - bs.CurrPosWS;
                        wakeMag = wake.magnitude;
                    }
                }

                if (wakeMag > boneMaxLen && boneMaxLen > 0.01f)
                {
                    bs.LagPosWS = bs.CurrPosWS + (wake / wakeMag) * boneMaxLen;
                    wakeMag = boneMaxLen;
                }

                float midArch = Mathf.Min(wakeMag * 0.08f, 0.22f * scale) * bs.SmearWeight * vel01;
                bs.MidPosWS = Vector3.Lerp(bs.CurrPosWS, bs.LagPosWS, 0.5f) + Vector3.up * midArch;
                bs.MidRotWS = Quaternion.Slerp(bs.CurrRotWS, bs.LagRotWS, 0.5f);

                if (wakeMag > maxObservedLag) maxObservedLag = wakeMag;
            }

            currentVelocity01 = vel01;
            currentMaxLagDist = maxObservedLag;
            float speedEnv = inHitFreeze
                ? 0.12f
                : Mathf.Clamp01(Mathf.Max(vel01, Mathf.InverseLerp(0.08f * scale, 0.90f * scale, maxObservedLag) * 0.42f));
            currentStretchValue = s.Enabled ? (baseStretch * Mathf.Lerp(0.30f, 1.0f, vel01) * speedEnv) : 0f;

            // Directional motion blur stays clean during frame-0 hit-freeze so impact frames remain razor-crisp,
            // then catches Screen Impact Beat 3's directional launch blur with a smooth early-launch handoff boost
            // (1.22x -> 1.0x over the first 0.22s) before tapering cleanly to 0 as knockback decelerates!
            float blurEnv = inHitFreeze ? 0f : Mathf.Pow(vel01, 0.82f);
            float handoffT = Mathf.Clamp01(elapsedSinceImpact / 0.22f);
            float handoffEase = handoffT * handoffT * (3f - 2f * handoffT);
            float launchHandoffMul = inHitFreeze ? 1f : Mathf.Lerp(1.22f, 1.0f, handoffEase);
            currentMotionBlurSpan = s.MotionBlurEnabled ? (s.MotionBlurSpan * scale * impulseScale * blurEnv * launchHandoffMul) : 0f;
            currentMotionBlurIntensity = s.MotionBlurEnabled ? Mathf.Clamp01(s.MotionBlurIntensity * blurEnv * Mathf.Lerp(1.12f, 1.0f, handoffEase)) : 0f;

            // Automatically shut off with zero GPU cost once knockback momentum settles
            if (!inHitFreeze && effectiveSpeed < 0.25f && maxObservedLag < 0.06f * scale)
            {
                Clear();
                return;
            }

            bool renderMotionBlur = s.MotionBlurEnabled && motionBlurMaterial != null &&
                                    currentMotionBlurIntensity > 0.01f && currentMotionBlurSpan > 0.02f;
            bool renderSpikySmear = s.Enabled && smearMaterial != null && speedEnv > 0.01f;
            if (activeCam == null || (!renderMotionBlur && !renderSpikySmear))
            {
                return;
            }

            Vector3 camFwd = activeCam.transform.forward;
            Vector3 viewDirWS = (-camFwd).sqrMagnitude > 1e-5f ? (-camFwd).normalized : Vector3.back;
            Vector3 screenPerpWS = Vector3.Cross(camFwd, wakeAxis);
            if (screenPerpWS.sqrMagnitude <= 1e-5f)
            {
                screenPerpWS = activeCam.transform.up;
            }
            screenPerpWS.Normalize();

            Vector3 bodyCenterWS = actorRoot.position + Vector3.up * (1.28f * scale);

            UploadBoneTextures(uploadMidAndLag: renderSpikySmear);

            // Expand mesh bounds around live Boss + elongated spiky wake / blur skirt so frustum culling never clips tips
            float pad = Mathf.Max(Mathf.Max(baseMaxLen * 1.95f, currentMotionBlurSpan * 1.65f), 4.8f * scale);
            annotatedSkinnedMesh.bounds = new Bounds(bodyCenterWS + wakeAxis * Mathf.Max(maxObservedLag * 0.65f, currentMotionBlurSpan * 0.5f), Vector3.one * (pad * 2.5f));

            int subMeshCount = Mathf.Max(1, annotatedSkinnedMesh.subMeshCount);

            // Pass A (Queue = Transparent+4): One-sided directional motion blur streaking back toward where the knockback came from
            if (renderMotionBlur)
            {
                motionBlurMpb.SetTexture(CurrBoneTexId, currBoneTex);
                motionBlurMpb.SetFloatArray(BoneWeightsId, boneWeightArray);
                motionBlurMpb.SetVector(MotionBlurParamsAId, new Vector4(currentMotionBlurSpan, currentMotionBlurIntensity, s.MotionBlurBodyMix, s.MotionBlurWakeTail));
                motionBlurMpb.SetVector(MotionBlurParamsBId, new Vector4(1.10f * scale, vel01, currentSteppedSeed, s.MotionBlurTailOpacity));
                motionBlurMpb.SetVector(CameraViewDirWSId, new Vector4(viewDirWS.x, viewDirWS.y, viewDirWS.z, 0f));
                motionBlurMpb.SetVector(KnockbackDirWSId, new Vector4(knockbackDir.x, knockbackDir.y, knockbackDir.z, scale));
                motionBlurMpb.SetVector(BodyCenterWSId, new Vector4(bodyCenterWS.x, bodyCenterWS.y, bodyCenterWS.z, actorRoot.position.y));

                for (int sub = 0; sub < subMeshCount; sub++)
                {
                    Graphics.DrawMesh(
                        annotatedSkinnedMesh,
                        Matrix4x4.identity,
                        motionBlurMaterial,
                        renderLayer,
                        null,
                        sub,
                        motionBlurMpb,
                        ShadowCastingMode.Off,
                        receiveShadows: false,
                        probeAnchor: null,
                        lightProbeUsage: LightProbeUsage.Off);
                }
            }

            // Pass B (Queue = Transparent+5): Dedicated spiky streak character smear anchored at t=0 on the Boss
            if (renderSpikySmear)
            {
                BindSourceSurface(mpb, sourceRenderer.sharedMaterial);
                mpb.SetTexture(CurrBoneTexId, currBoneTex);
                mpb.SetTexture(MidBoneTexId, midBoneTex);
                mpb.SetTexture(LagBoneTexId, lagBoneTex);
                mpb.SetFloatArray(BoneWeightsId, boneWeightArray);
                mpb.SetVector(ParamsAId, new Vector4(currentStretchValue, noiseScale, noisePower, vel01));
                mpb.SetVector(ParamsBId, new Vector4(irregularity, breakupStr, inkMix, peakOpacity * speedEnv));
                mpb.SetVector(ParamsCId, new Vector4(currentSteppedSeed, taperPinch, sheenStr, 0.92f));
                mpb.SetVector(CameraViewDirWSId, new Vector4(viewDirWS.x, viewDirWS.y, viewDirWS.z, 0f));
                mpb.SetVector(ScreenPerpWSId, new Vector4(screenPerpWS.x, screenPerpWS.y, screenPerpWS.z, 0f));
                mpb.SetVector(KnockbackDirWSId, new Vector4(knockbackDir.x, knockbackDir.y, knockbackDir.z, 0f));
                mpb.SetVector(BodyCenterWSId, new Vector4(bodyCenterWS.x, bodyCenterWS.y, bodyCenterWS.z, scale));
                mpb.SetColor(SketchInkColorId, inkCol);
                mpb.SetColor(SheenColorId, sheenCol);

                for (int sub = 0; sub < subMeshCount; sub++)
                {
                    Graphics.DrawMesh(
                        annotatedSkinnedMesh,
                        Matrix4x4.identity,
                        smearMaterial,
                        renderLayer,
                        null,
                        sub,
                        mpb,
                        ShadowCastingMode.Off,
                        receiveShadows: false,
                        probeAnchor: null,
                        lightProbeUsage: LightProbeUsage.Off);
                }
            }
        }

        public void Clear()
        {
            active = false;
            currentVelocity01 = 0f;
            currentMaxLagDist = 0f;
            currentStretchValue = 0f;
            currentMotionBlurSpan = 0f;
            currentMotionBlurIntensity = 0f;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Clear();
            ReleaseMeshAndBoneResources();
            if (smearMaterial != null)
            {
                DestroySafe(smearMaterial);
                smearMaterial = null;
            }
            if (motionBlurMaterial != null)
            {
                DestroySafe(motionBlurMaterial);
                motionBlurMaterial = null;
            }
        }

        private void ReleaseMeshAndBoneResources()
        {
            if (annotatedSkinnedMesh != null) { DestroySafe(annotatedSkinnedMesh); annotatedSkinnedMesh = null; }
            if (currBoneTex != null) { DestroySafe(currBoneTex); currBoneTex = null; }
            if (midBoneTex != null) { DestroySafe(midBoneTex); midBoneTex = null; }
            if (lagBoneTex != null) { DestroySafe(lagBoneTex); lagBoneTex = null; }
            sourceRenderer = null;
            smrBones = null;
            bindposes = null;
            boneStates = null;
            isBound = false;
        }

        private void UploadBoneTextures(bool uploadMidAndLag)
        {
            int count = boneStates.Length;
            for (int i = 0; i < count; i++)
            {
                BoneLagState bs = boneStates[i];
                Matrix4x4 currM = bs.Bone != null ? (bs.Bone.localToWorldMatrix * bindposes[i]) : Matrix4x4.identity;
                WriteMatrixToPixels(currM, i, currPixels);

                if (uploadMidAndLag)
                {
                    Matrix4x4 midDelta = BuildPivotDeltaMatrix(bs.CurrPosWS, bs.CurrRotWS, bs.MidPosWS, bs.MidRotWS);
                    Matrix4x4 lagDelta = BuildPivotDeltaMatrix(bs.CurrPosWS, bs.CurrRotWS, bs.LagPosWS, bs.LagRotWS);
                    WriteMatrixToPixels(midDelta * currM, i, midPixels);
                    WriteMatrixToPixels(lagDelta * currM, i, lagPixels);
                }
            }

            currBoneTex.SetPixels(currPixels);
            currBoneTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            if (uploadMidAndLag)
            {
                midBoneTex.SetPixels(midPixels);
                midBoneTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                lagBoneTex.SetPixels(lagPixels);
                lagBoneTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            }
        }

        private static Matrix4x4 BuildPivotDeltaMatrix(Vector3 currPos, Quaternion currRot, Vector3 targetPos, Quaternion targetRot)
        {
            Quaternion rotDelta = targetRot * Quaternion.Inverse(currRot);
            Vector3 rotatedNegPivot = rotDelta * (-currPos);
            Matrix4x4 m = Matrix4x4.Rotate(rotDelta);
            m.m03 = targetPos.x + rotatedNegPivot.x;
            m.m13 = targetPos.y + rotatedNegPivot.y;
            m.m23 = targetPos.z + rotatedNegPivot.z;
            return m;
        }

        private static void WriteMatrixToPixels(in Matrix4x4 m, int boneIdx, Color[] pixels)
        {
            int rowBase = boneIdx * 4;
            pixels[rowBase + 0] = new Color(m.m00, m.m01, m.m02, m.m03);
            pixels[rowBase + 1] = new Color(m.m10, m.m11, m.m12, m.m13);
            pixels[rowBase + 2] = new Color(m.m20, m.m21, m.m22, m.m23);
            pixels[rowBase + 3] = new Color(m.m30, m.m31, m.m32, m.m33);
        }

        private void EnsureMaterial()
        {
            if (smearMaterial == null)
            {
                Shader sh = Shader.Find("Stylized/Knockback Spiky Smear");
                if (sh != null)
                {
                    smearMaterial = new Material(sh) { name = "Runtime_KnockbackSpikySmear" };
                }
            }

            if (motionBlurMaterial == null)
            {
                Shader blurSh = Shader.Find("Stylized/Knockback Motion Blur");
                if (blurSh != null)
                {
                    motionBlurMaterial = new Material(blurSh) { name = "Runtime_KnockbackMotionBlur" };
                }
            }
        }

        private static Mesh BuildAnnotatedMeshCopy(Mesh src)
        {
            Mesh copy = UnityEngine.Object.Instantiate(src);
            copy.name = src.name + "_KbSmearRuntime";

            Vector3[] verts = src.vertices;
            BoneWeight[] bws = src.boneWeights;
            int n = verts.Length;

            List<Vector4> uv1 = new(n);
            List<Vector4> uv2 = new(n);
            List<Vector4> uv3 = new(n);
            bool hasWeights = bws != null && bws.Length == n;

            for (int i = 0; i < n; i++)
            {
                Vector3 v = verts[i];
                uv1.Add(new Vector4(v.x, v.y, v.z, 1f));
                if (hasWeights)
                {
                    BoneWeight bw = bws[i];
                    uv2.Add(new Vector4(bw.boneIndex0, bw.boneIndex1, bw.boneIndex2, bw.boneIndex3));
                    uv3.Add(new Vector4(bw.weight0, bw.weight1, bw.weight2, bw.weight3));
                }
                else
                {
                    uv2.Add(Vector4.zero);
                    uv3.Add(Vector4.zero);
                }
            }

            copy.SetUVs(1, uv1);
            copy.SetUVs(2, uv2);
            copy.SetUVs(3, uv3);
            return copy;
        }

        private static Texture2D CreateBoneMatrixTexture(string texName)
        {
            return new Texture2D(4, MaxBones, TextureFormat.RGBAFloat, mipChain: false, linear: true)
            {
                name = texName,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
            };
        }

        private static void BindSourceSurface(MaterialPropertyBlock targetMpb, Material srcMat)
        {
            Texture map = Texture2D.whiteTexture;
            Vector4 st = new(1f, 1f, 0f, 0f);
            Color baseColor = Color.white;

            if (srcMat != null)
            {
                if (srcMat.HasProperty(BaseMapId))
                {
                    Texture t = srcMat.GetTexture(BaseMapId);
                    if (t != null) map = t;
                    Vector2 sc = srcMat.GetTextureScale(BaseMapId);
                    Vector2 off = srcMat.GetTextureOffset(BaseMapId);
                    st = new Vector4(sc.x, sc.y, off.x, off.y);
                }
                else if (srcMat.HasProperty(MainTexId))
                {
                    Texture t = srcMat.GetTexture(MainTexId);
                    if (t != null) map = t;
                    Vector2 sc = srcMat.GetTextureScale(MainTexId);
                    Vector2 off = srcMat.GetTextureOffset(MainTexId);
                    st = new Vector4(sc.x, sc.y, off.x, off.y);
                }

                if (srcMat.HasProperty(BaseColorId)) baseColor = srcMat.GetColor(BaseColorId);
                else if (srcMat.HasProperty(LegacyColorId)) baseColor = srcMat.GetColor(LegacyColorId);
            }

            targetMpb.SetTexture(BaseMapId, map);
            targetMpb.SetVector(BaseMapSTId, st);
            targetMpb.SetColor(BaseColorId, baseColor);
        }

        private static bool ShouldIncludeActorRenderer(string objectName)
        {
            if (string.IsNullOrEmpty(objectName)) return true;
            return objectName.IndexOf("TargetRing", StringComparison.OrdinalIgnoreCase) < 0 &&
                   objectName.IndexOf("LockOn", StringComparison.OrdinalIgnoreCase) < 0 &&
                   objectName.IndexOf("Rift", StringComparison.OrdinalIgnoreCase) < 0 &&
                   objectName.IndexOf("Gouge", StringComparison.OrdinalIgnoreCase) < 0 &&
                   objectName.IndexOf("Shadow", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static string StripMixamo(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            if (name.StartsWith("mixamorig:")) return name.Substring(10);
            if (name.StartsWith("mixamorig1:")) return name.Substring(11);
            if (name.StartsWith("mixamorig2:")) return name.Substring(11);
            return name;
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}
