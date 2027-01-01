using System;
using System.Collections.Generic;
using System.IO;
using EtherealStar.Character;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using EtherealStar.CameraRig;
using EtherealStar.Vfx;

namespace EtherealStar.Locomotion.Editor
{
    /// <summary>
    /// Deterministic native Unity Editor importer converting RigelFrix.github.io authored Niko
    /// JSON animation clips into 27 native Unity Generic AnimationClip (.anim) assets, sagittal
    /// mirrors, cross-clip hemisphere-matched tracks, NikoAnimationLibrary.asset,
    /// DefaultCharacterLocomotionConfig.asset, and SampleScene locomotion wiring.
    /// </summary>
    [InitializeOnLoad]
    public static class NikoJsonClipImporter
    {
        private const string NikoRoot = "Assets/Characters/Niko";
        private const string BodyFbxPath = NikoRoot + "/Models/Niko_Body.fbx";
        private const string NikoPrefabPath = NikoRoot + "/Prefabs/Niko.prefab";
        private const string RestPoseJsonPath = NikoRoot + "/Data/niko-rest-pose.json";
        private const string AnimationsDir = NikoRoot + "/Animations";
        private const string LibraryAssetPath = NikoRoot + "/NikoAnimationLibrary.asset";
        private const string ConfigDir = "Assets/Settings/Locomotion";
        private const string ConfigAssetPath = ConfigDir + "/DefaultCharacterLocomotionConfig.asset";
        private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";

        private const int PoseMatchSampleCount = 48;

        #region Serializable JSON DTOs
#pragma warning disable CS0649

        [Serializable]
        private sealed class RestPoseFileDto
        {
            public float scaleFactor = 2.15501f;
            public RestBoneDto[] bones;
        }

        [Serializable]
        private sealed class RestBoneDto
        {
            public string name;
            public string parent;
            public float[] pos;
            public float[] q;
        }

        [Serializable]
        private sealed class LockOnFileDto
        {
            public ClipFileDto[] clips;
        }

        [Serializable]
        private sealed class ClipFileDto
        {
            public string name;
            public string gait;
            public float x;
            public float y;
            public float duration;
            public float fps;
            public int lastFrame;
            public int apexFrame;
            public int plantFrame;
            public int impactFrame;
            public int holdEndFrame;
            public int cancelFrame;
            public string authoredLead;
            public float yawDeltaDeg;
            public float authoredUpMax;
            public int contactFrame;
            public int pivotFrame;
            public int takeoffFrame;
            public int flipApexFrame;
            public int followThroughFrame;
            public int landFrame;
            public int touchdownFrame;
            public int rollStartFrame;
            public int rollApexFrame;
            public int handPushFrame;
            public int catchFrame;
            public int releaseFrame;
            public string contactFoot;
            public float[] contactLocalOffset;
            public float lipOffsetOut;
            public float lipOffsetY;
            public float topLandingInset;
            public float wallStandOff;
            public float strideMeters;
            public float[] times;
            public float[] root;
            public float[] rootTimes;
            public float[] upCurve;
            public float[] fwdCurve;
            public float[] toeFloor;
            public float[] yawCurve;
            public BoneTrackDto[] bones;
        }

        [Serializable]
        private sealed class BoneTrackDto
        {
            public string name;
            public float[] times;
            public float[] q;
            public float[] posTimes;
            public float[] pos;
        }

#pragma warning restore CS0649
        #endregion

        #region Internal Conversion Structures

        private sealed class UnityBoneRestInfo
        {
            public string Name;
            public string ParentName;
            public string RelativePath;
            public Quaternion RestWorldRot;
            public Quaternion RestLocalRot;
        }

        private sealed class UnityRigRestPose
        {
            public readonly Dictionary<string, UnityBoneRestInfo> Bones = new();
            public Quaternion ArmatureWorldRestRot = Quaternion.identity;
            public Vector3 HipsWorldRestPos = Vector3.zero;
            public Matrix4x4 HipsParentWorldToLocal = Matrix4x4.identity;
        }

        private sealed class ConvertedTrack
        {
            public string BoneName;
            public string RelativePath;
            public float[] Times;
            public Quaternion[] LocalQuats;
        }

        private sealed class ConvertedClipData
        {
            public CharacterClipId ClipId;
            public string AssetFileName;
            public float Duration;
            public float FrameRate;
            public bool Loop;
            public readonly List<ConvertedTrack> BoneTracks = new();
            public readonly Dictionary<string, ConvertedTrack> TrackMap = new();
            public float[] HipsPosTimes;
            public Vector3[] HipsLocalPositions;
            public string HipsRelativePath;
        }

        #endregion

        private const string SessionVerifiedKey = "NikoJsonClipImporter.VerifiedV139";
        private static bool bootstrapScheduled;

        private static bool IsLibraryNewerThanLocalJsonData()
        {
            if (!File.Exists(LibraryAssetPath)) return false;
            string localDataDir = NikoRoot + "/Data";
            if (!Directory.Exists(localDataDir)) return true;

            DateTime libWriteUtc = File.GetLastWriteTimeUtc(LibraryAssetPath);
            string[] jsonFiles = Directory.GetFiles(localDataDir, "*.json", SearchOption.TopDirectoryOnly);
            for (int i = 0; i < jsonFiles.Length; i++)
            {
                if (File.GetLastWriteTimeUtc(jsonFiles[i]) > libWriteUtc)
                {
                    return false;
                }
            }
            return true;
        }

        private static bool HasSmoothPushOffYawCurve(float[] yawCurve)
        {
            if (yawCurve == null || yawCurve.Length < 40) return false;
            for (int i = 1; i < yawCurve.Length; i++)
            {
                if (yawCurve[i] - yawCurve[i - 1] > 0.055f) return false;
            }
            return true;
        }

        static NikoJsonClipImporter()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            if (SessionState.GetBool(SessionVerifiedKey, false) && File.Exists(LibraryAssetPath))
            {
                return;
            }
            ScheduleAutoBootstrap();
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode &&
                (!SessionState.GetBool(SessionVerifiedKey, false) || !File.Exists(LibraryAssetPath)))
            {
                ScheduleAutoBootstrap();
            }
        }

        private static void ScheduleAutoBootstrap()
        {
            if (bootstrapScheduled) return;
            bootstrapScheduled = true;
            EditorApplication.delayCall += TryAutoBootstrapOnce;
        }

        private static void TryAutoBootstrapOnce()
        {
            bootstrapScheduled = false;

            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // Will automatically re-trigger in OnPlayModeStateChanged(EnteredEditMode).
                return;
            }

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                // Never drop an import when Unity is still compiling/refreshing on focus — retry next editor tick.
                ScheduleAutoBootstrap();
                return;
            }

            if (!File.Exists(NikoPrefabPath) || !File.Exists(RestPoseJsonPath))
            {
                return;
            }

            if (!Directory.Exists(ResolveSourceAnimDir()))
            {
                return;
            }

            if (File.Exists(LibraryAssetPath))
            {
                CharacterAnimationLibrary existingLib = AssetDatabase.LoadAssetAtPath<CharacterAnimationLibrary>(LibraryAssetPath);
                if (existingLib != null &&
                    existingLib.climbHang != null &&
                    Mathf.Abs(existingLib.climbHang.length - 2.4f) < 0.05f &&
                    existingLib.climbHangOneHandL != null &&
                    existingLib.climbHangOneHandR != null &&
                    existingLib.climbUp != null &&
                    Mathf.Abs(existingLib.climbUp.length - 1.35f) < 0.05f &&
                    existingLib.climbVault != null &&
                    existingLib.climbWall != null &&
                    existingLib.climbShimmyLeft != null &&
                    existingLib.ledgePushOff != null &&
                    existingLib.ledgePushOffMirror != null &&
                    HasSmoothPushOffYawCurve(existingLib.ledgePushOffYawCurve) &&
                    existingLib.runningFlipKick != null &&
                    existingLib.runningFlipKickAlt != null &&
                    existingLib.runningFlipKickLastFrame == 44 &&
                    existingLib.runningFlipKickTakeoffFrame == 4 &&
                    existingLib.runningFlipKickContactFrame == 18 &&
                    existingLib.runningFlipKickContactLocalOffset.z > 0.88f &&
                    Mathf.Abs(existingLib.runningFlipKickContactLocalOffset.y - 2.1172f) < 0.05f &&
                    Mathf.Abs(existingLib.runningFlipKickContactLocalOffset.x) < 0.35f &&
                    Mathf.Abs(existingLib.runningFlipKick.length - 0.7333f) < 0.05f &&
                    Mathf.Abs(existingLib.runningFlipKickAlt.length - 0.7333f) < 0.05f &&
                    existingLib.groundedTornadoKick != null &&
                    existingLib.groundedTornadoKickAlt != null &&
                    existingLib.groundedTornadoKickLastFrame == 67 &&
                    existingLib.groundedTornadoKickTakeoffFrame == 28 &&
                    existingLib.groundedTornadoKickContactFrame == 40 &&
                    existingLib.groundedTornadoKickContactLocalOffset.z > 0.88f &&
                    Mathf.Abs(existingLib.groundedTornadoKickContactLocalOffset.y - 2.1172f) < 0.05f &&
                    Mathf.Abs(existingLib.groundedTornadoKick.length - 1.1167f) < 0.05f &&
                    Mathf.Abs(existingLib.groundedTornadoKickAlt.length - 1.1167f) < 0.05f &&
                    existingLib.flipKickRecovery != null &&
                    existingLib.flipKickRecoveryLastFrame == 45 &&
                    existingLib.flipKickRecoveryRollStartFrame == 7 &&
                    existingLib.flipKickRecoveryRollApexFrame == 18 &&
                    existingLib.flipKickRecoveryHandPushFrame == 29 &&
                    existingLib.flipKickRecoveryCancelFrame == 37 &&
                    existingLib.dekuSmashPunch != null &&
                    existingLib.dekuSmashPunchLastFrame == 83 &&
                    existingLib.dekuSmashPunchTakeoffFrame == 18 &&
                    existingLib.dekuSmashPunchContactFrame == 48 &&
                    existingLib.dekuSmashPunchContactLocalOffset.z > 0.95f &&
                    Mathf.Abs(existingLib.dekuSmashPunchContactLocalOffset.y - 1.2054f) < 0.08f &&
                    Mathf.Abs(existingLib.dekuSmashPunch.length - 1.3833f) < 0.05f &&
                    existingLib.GetClip(CharacterClipId.LowKick) != null &&
                    Mathf.Abs(existingLib.lowKick.clip.length - 0.9500f) < 0.04f &&
                    existingLib.lowKick.chainTime > 0.48f &&
                    existingLib.lowKick.contactLocalOffset.z > 1.05f &&
                    existingLib.lowKick.contactLocalOffset.y < 0.85f &&
                    existingLib.GetClip(CharacterClipId.HighKick) != null &&
                    Mathf.Abs(existingLib.highKick.clip.length - 0.9333f) < 0.04f &&
                    existingLib.highKick.chainTime > 0.55f &&
                    existingLib.highKick.contactLocalOffset.y > 1.65f &&
                    existingLib.highKick.contactLocalOffset.y < 1.85f &&
                    existingLib.highKick.contactLocalOffset.z > 0.95f &&
                    existingLib.lowKick.root?.Length > 1 &&
                    existingLib.highKick.root?.Length > 1 &&
                    existingLib.comboTornadoKick != null &&
                    existingLib.comboTornadoKickLastFrame == 81 &&
                    existingLib.comboTornadoKickTakeoffFrame == 18 &&
                    existingLib.comboTornadoKickContactFrame == 29 &&
                    existingLib.comboTornadoKickLandFrame == 47 &&
                    Mathf.Abs(existingLib.comboTornadoKick.length - 1.3500f) < 0.05f &&
                    existingLib.backflip360 != null &&
                    Mathf.Abs(existingLib.backflip360.length - 1.8333f) < 0.05f &&
                    existingLib.dodgeDuck != null &&
                    existingLib.dodgeDuckMirror != null &&
                    Mathf.Abs(existingLib.dodgeDuck.length - 1.3000f) < 0.05f &&
                    existingLib.dodgeDuckLastFrame == 78 &&
                    existingLib.dodgeDuckCancelFrame == 10 &&
                    existingLib.dodgeDuckRoot?.Length > 1 &&
                    existingLib.dodgeDuckAlt != null &&
                    existingLib.dodgeDuckAltMirror != null &&
                    Mathf.Abs(existingLib.dodgeDuckAlt.length - 1.3000f) < 0.05f &&
                    existingLib.dodgeDuckAltLastFrame == 78 &&
                    existingLib.dodgeDuckAltCancelFrame == 10 &&
                    existingLib.dodgeDuckAltRoot?.Length > 1 &&
                    existingLib.dodgeSkid != null &&
                    existingLib.dodgeSkidMirror != null &&
                    Mathf.Abs(existingLib.dodgeSkid.length - 1.3000f) < 0.05f &&
                    existingLib.dodgeSkidLastFrame == 78 &&
                    existingLib.dodgeSkidCancelFrame == 10 &&
                    existingLib.dodgeSkidRoot?.Length > 1 &&
                    existingLib.dodgeSkidAlt != null &&
                    existingLib.dodgeSkidAltMirror != null &&
                    Mathf.Abs(existingLib.dodgeSkidAlt.length - 1.3000f) < 0.05f &&
                    existingLib.dodgeSkidAltLastFrame == 78 &&
                    existingLib.dodgeSkidAltCancelFrame == 10 &&
                    existingLib.dodgeSkidAltRoot?.Length > 1 &&
                    existingLib.dodgeSkidFwd != null &&
                    existingLib.dodgeSkidFwdMirror != null &&
                    Mathf.Abs(existingLib.dodgeSkidFwd.length - 1.3000f) < 0.05f &&
                    existingLib.dodgeSkidFwdLastFrame == 78 &&
                    existingLib.dodgeSkidFwdCancelFrame == 10 &&
                    existingLib.dodgeSkidFwdRoot?.Length > 1 &&
                    existingLib.dodgeSkidBackDiag != null &&
                    existingLib.dodgeSkidBackDiagMirror != null &&
                    Mathf.Abs(existingLib.dodgeSkidBackDiag.length - 1.3000f) < 0.05f &&
                    existingLib.dodgeSkidBackDiagLastFrame == 78 &&
                    existingLib.dodgeSkidBackDiagCancelFrame == 10 &&
                    existingLib.dodgeSkidBackDiagRoot?.Length > 1 &&
                    existingLib.dodgeMacaco != null &&
                    existingLib.dodgeMacacoMirror != null &&
                    Mathf.Abs(existingLib.dodgeMacaco.length - 0.9167f) < 0.05f &&
                    existingLib.dodgeMacacoLastFrame == 55 &&
                    existingLib.dodgeMacacoCancelFrame == 30 &&
                    existingLib.dodgeMacacoRoot?.Length > 1 &&
                    Mathf.Abs(existingLib.dodgeMacacoYawDeltaDeg) < 1f &&
                    existingLib.lockDiveRoll != null &&
                    Mathf.Abs(existingLib.lockDiveRoll.length - 1.0500f) < 0.05f &&
                    existingLib.lockDiveRollLastFrame == 63 &&
                    existingLib.lockDiveRollCancelFrame == 50 &&
                    existingLib.lockDiveRollRoot?.Length > 1 &&
                    existingLib.lockDiveTwistFlip != null &&
                    Mathf.Abs(existingLib.lockDiveTwistFlip.length - 0.8833f) < 0.05f &&
                    existingLib.lockDiveTwistFlipLastFrame == 53 &&
                    existingLib.lockDiveTwistFlipCancelFrame == 39 &&
                    existingLib.lockDiveTwistFlipRoot?.Length > 1 &&
                    existingLib.lockPerfectJump != null &&
                    Mathf.Abs(existingLib.lockPerfectJump.length - 0.8500f) < 0.05f &&
                    existingLib.lockPerfectJumpLastFrame == 51 &&
                    existingLib.lockPerfectJumpCancelFrame == 37 &&
                    existingLib.lockAirCorkscrewStart != null &&
                    Mathf.Abs(existingLib.lockAirCorkscrewStart.length - 0.2167f) < 0.04f &&
                    existingLib.lockAirCorkscrewStartLastFrame == 13 &&
                    existingLib.lockAirCorkscrew != null &&
                    Mathf.Abs(existingLib.lockAirCorkscrew.length - 0.2000f) < 0.04f &&
                    existingLib.lockAirCorkscrewLastFrame == 12 &&
                    existingLib.lockAirCorkscrew.isLooping &&
                    existingLib.lockAirCorkscrewLand != null &&
                    Mathf.Abs(existingLib.lockAirCorkscrewLand.length - 0.5667f) < 0.05f &&
                    existingLib.lockAirCorkscrewLandLastFrame == 34 &&
                    existingLib.lockAirCorkscrewLandTouchdownFrame == 14 &&
                    existingLib.lockAirCorkscrewLandCancelFrame == 23 &&
                    existingLib.lockAirEvade != null &&
                    Mathf.Abs(existingLib.lockAirEvade.length - 0.7667f) < 0.05f &&
                    existingLib.lockAirEvadeLastFrame == 46 &&
                    existingLib.lockAirEvadeCancelFrame == 34 &&
                    existingLib.perfectCounterThrow != null &&
                    existingLib.perfectCounterThrowMirror != null &&
                    Mathf.Abs(existingLib.perfectCounterThrow.length - 0.9833f) < 0.05f &&
                    existingLib.perfectCounterThrowLastFrame == 59 &&
                    existingLib.perfectCounterThrowCatchFrame == 8 &&
                    existingLib.perfectCounterThrowReleaseFrame == 36 &&
                    existingLib.perfectCounterThrowCancelFrame == 50 &&
                    existingLib.perfectCounterSlip != null &&
                    existingLib.perfectCounterSlipMirror != null &&
                    Mathf.Abs(existingLib.perfectCounterSlip.length - 0.6500f) < 0.05f &&
                    existingLib.perfectCounterSlipLastFrame == 39 &&
                    existingLib.perfectCounterSlipCancelFrame == 30 &&
                    existingLib.dodgeLimbo != null &&
                    existingLib.dodgeLimboMirror != null &&
                    Mathf.Abs(existingLib.dodgeLimbo.length - 1.3000f) < 0.05f &&
                    existingLib.dodgeLimboLastFrame == 78 &&
                    existingLib.dodgeLimboCancelFrame == 10 &&
                    existingLib.dodgeLimboRoot?.Length > 1 &&
                    existingLib.blockCenter != null &&
                    Mathf.Abs(existingLib.blockCenter.length - 0.5833f) < 0.04f &&
                    existingLib.blockCenterLastFrame == 35 &&
                    existingLib.blockCenterRoot?.Length > 1 &&
                    existingLib.dodgeStep != null &&
                    existingLib.dodgeStepMirror != null &&
                    Mathf.Abs(existingLib.dodgeStep.length - 1.3000f) < 0.05f &&
                    existingLib.dodgeStepLastFrame == 78 &&
                    existingLib.dodgeStepCancelFrame == 10 &&
                    existingLib.dodgeStepRoot?.Length > 1 &&
                    existingLib.dodgeStepBack != null &&
                    existingLib.dodgeStepBackMirror != null &&
                    Mathf.Abs(existingLib.dodgeStepBack.length - 0.6333f) < 0.04f &&
                    existingLib.dodgeStepBackLastFrame == 38 &&
                    existingLib.dodgeStepBackCancelFrame == 18 &&
                    existingLib.dodgeStepBackRoot?.Length > 1 &&
                    existingLib.dodgeStepFwd != null &&
                    existingLib.dodgeStepFwdMirror != null &&
                    Mathf.Abs(existingLib.dodgeStepFwd.length - 0.6333f) < 0.04f &&
                    existingLib.dodgeStepFwdLastFrame == 38 &&
                    existingLib.dodgeStepFwdCancelFrame == 18 &&
                    existingLib.dodgeStepFwdRoot?.Length > 1 &&
                    existingLib.dodgeStepFreeFwd != null &&
                    Mathf.Abs(existingLib.dodgeStepFreeFwd.length - 0.6333f) < 0.04f &&
                    existingLib.dodgeStepFreeFwdLastFrame == 38 &&
                    existingLib.dodgeStepFreeFwdCancelFrame == 18 &&
                    existingLib.dodgeStepFreeFwdRoot?.Length > 1 &&
                    existingLib.dodgeStepLeft != null &&
                    existingLib.dodgeStepRight != null &&
                    Mathf.Abs(existingLib.dodgeStepLeft.length - 0.6333f) < 0.04f &&
                    Mathf.Abs(existingLib.dodgeStepRight.length - 0.6333f) < 0.04f &&
                    existingLib.dodgeStepLeftLastFrame == 38 &&
                    existingLib.dodgeStepLeftCancelFrame == 18 &&
                    existingLib.dodgeStepLeftRoot?.Length > 1 &&
                    existingLib.dodgeStepFwdDiag != null &&
                    existingLib.dodgeStepFwdDiagMirror != null &&
                    Mathf.Abs(existingLib.dodgeStepFwdDiag.length - 0.6333f) < 0.04f &&
                    existingLib.dodgeStepFwdDiagLastFrame == 38 &&
                    existingLib.dodgeStepFwdDiagCancelFrame == 18 &&
                    existingLib.dodgeStepFwdDiagRoot?.Length > 1 &&
                    existingLib.lockIdle != null &&
                    Mathf.Abs(existingLib.lockIdle.length - 2.0000f) < 0.05f &&
                    existingLib.lockJogB != null &&
                    existingLib.lockJogL != null &&
                    existingLib.lockJogR != null &&
                    existingLib.lockJogFL != null &&
                    existingLib.lockJogFR != null &&
                    existingLib.lockJogBL != null &&
                    existingLib.lockJogBR != null &&
                    existingLib.lockRunL != null &&
                    existingLib.lockRunR != null &&
                    existingLib.lockRunB != null &&
                    existingLib.poseSamples != null &&
                    existingLib.poseSamples.Count >= 74 &&
                    IsLibraryNewerThanLocalJsonData())
                {
                    SessionState.SetBool(SessionVerifiedKey, true);
                    return;
                }

                // Existing library predates latest clip set: reimport clips & populate library without switching scenes.
                ImportAllInternal(wireScene: false, saveScene: false);
                SessionState.SetBool(SessionVerifiedKey, true);
                return;
            }

            ImportAllInternal(wireScene: true, saveScene: true);
            SessionState.SetBool(SessionVerifiedKey, true);
        }

        [MenuItem("Tools/Ethereal Star/Import Niko Animations & Wire Locomotion")]
        public static void ImportAndWireMenu()
        {
            ImportAllInternal(wireScene: true, saveScene: true);
        }

        [MenuItem("Tools/Ethereal Star/Reimport Niko Animation Clips Only")]
        public static void ReimportClipsOnlyMenu()
        {
            ImportAllInternal(wireScene: false, saveScene: false);
        }

        #region Public Pure Coordinate Math (Unit-Tested)

        /// <summary>
        /// Converts a glTF world-space rotation delta (Right-Handed: +X forward, +Y up, +Z right)
        /// into the exact equivalent Unity world-space rotation delta (Left-Handed: +Z forward, +Y up, +X right).
        /// Derived from improper reflection M:(x,y,z)->(z,y,x) with det(M)=-1, axial map det(M)*M = (-z,-y,-x).
        /// </summary>
        public static Quaternion GltfWorldDeltaToUnity(Quaternion gltfWorldDelta)
        {
            Quaternion q = NormalizeQuat(gltfWorldDelta);
            return NormalizeQuat(new Quaternion(-q.z, -q.y, -q.x, q.w));
        }

        /// <summary>
        /// Mirrors a glTF world-space rotation delta across Niko's sagittal plane (Z = 0 in glTF,
        /// S = diag(1, 1, -1), det(S) = -1, axial map det(S)*S = (-x, -y, +z)).
        /// </summary>
        public static Quaternion MirrorGltfWorldDelta(Quaternion gltfWorldDelta)
        {
            Quaternion q = NormalizeQuat(gltfWorldDelta);
            return NormalizeQuat(new Quaternion(-q.x, -q.y, q.z, q.w));
        }

        /// <summary>
        /// Converts a glTF world-space Hips displacement delta into Unity world space, scaled to Niko.prefab height.
        /// </summary>
        public static Vector3 GltfHipDeltaToUnityWorld(Vector3 gltfDelta, float scaleFactor)
        {
            return new Vector3(gltfDelta.z, gltfDelta.y, gltfDelta.x) * scaleFactor;
        }

        /// <summary>
        /// Swaps Mixamo Left/Right bone prefixes for sagittal mirroring.
        /// </summary>
        public static string SwapLeftRightBoneName(string boneName)
        {
            if (string.IsNullOrEmpty(boneName)) return boneName;
            if (boneName.StartsWith("Left")) return "Right" + boneName.Substring(4);
            if (boneName.StartsWith("Right")) return "Left" + boneName.Substring(5);
            return boneName;
        }

        #endregion

        private static string ResolveSourceAnimDir()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.GetFullPath(Path.Combine(projectRoot, "..", "RigelFrix.github.io", "assets", "niko"));
        }

        private static void ImportAllInternal(bool wireScene, bool saveScene)
        {
            string sourceDir = ResolveSourceAnimDir();
            if (!Directory.Exists(sourceDir))
            {
                Debug.LogError($"[NikoJsonClipImporter] Source animation directory not found: {sourceDir}");
                return;
            }

            if (!File.Exists(RestPoseJsonPath))
            {
                Debug.LogError($"[NikoJsonClipImporter] Rest pose JSON missing: {RestPoseJsonPath}");
                return;
            }

            EnsureFolder(AnimationsDir);
            EnsureFolder(ConfigDir);

            // 1. Ensure Niko_Body.fbx imports as Generic and Niko.prefab uses its Generic Avatar
            EnsureGenericBodyRigAndPrefab();

            // 2. Load glTF rest pose & inspect Niko.prefab's actual Unity rest hierarchy
            RestPoseFileDto gltfRest = JsonUtility.FromJson<RestPoseFileDto>(File.ReadAllText(RestPoseJsonPath));
            UnityRigRestPose unityRest = CaptureUnityRestPoseFromPrefab();
            if (gltfRest == null || gltfRest.bones == null || unityRest == null)
            {
                Debug.LogError("[NikoJsonClipImporter] Failed to read glTF or Unity rest pose.");
                return;
            }

            // Precompute glTF rest world quaternions & hip position
            Dictionary<string, Quaternion> gltfRestLocalQ = new();
            Dictionary<string, Quaternion> gltfRestWorldQ = new();
            Dictionary<string, string> gltfParents = new();
            List<string> topoOrder = new();
            Vector3 gltfRestHipPos = Vector3.zero;

            for (int i = 0; i < gltfRest.bones.Length; i++)
            {
                RestBoneDto b = gltfRest.bones[i];
                Quaternion lq = NormalizeQuat(new Quaternion(b.q[0], b.q[1], b.q[2], b.q[3]));
                gltfRestLocalQ[b.name] = lq;
                gltfParents[b.name] = b.parent ?? string.Empty;
                topoOrder.Add(b.name);
                if (b.name == "Hips" && b.pos != null && b.pos.Length >= 3)
                {
                    gltfRestHipPos = new Vector3(b.pos[0], b.pos[1], b.pos[2]);
                }
            }

            for (int i = 0; i < topoOrder.Count; i++)
            {
                string name = topoOrder[i];
                string parent = gltfParents[name];
                Quaternion pq = !string.IsNullOrEmpty(parent) && gltfRestWorldQ.TryGetValue(parent, out Quaternion w)
                    ? w
                    : Quaternion.identity;
                gltfRestWorldQ[name] = NormalizeQuat(pq * gltfRestLocalQ[name]);
            }

            // 3. Read all 20 RigelFrix JSON locomotion clips
            ClipFileDto idleDto = LoadClipDto(sourceDir, "idle.json");
            ClipFileDto jogDto = LoadClipDto(sourceDir, "jog.json");
            ClipFileDto runDto = LoadClipDto(sourceDir, "run.json");
            ClipFileDto sprintDto = LoadClipDto(sourceDir, "sprint.json");
            ClipFileDto stopDto = LoadClipDto(sourceDir, "stop.json");
            ClipFileDto stopMirrorDto = LoadClipDto(sourceDir, "stop-mirror.json");
            ClipFileDto turn180Dto = LoadClipDto(sourceDir, "turn-180.json");
            ClipFileDto jumpDto = LoadClipDto(sourceDir, "jump.json");
            ClipFileDto jumpBigDto = LoadClipDto(sourceDir, "jump-big.json");
            ClipFileDto jumpIdleDto = LoadClipDto(sourceDir, "jump-idle.json");
            ClipFileDto jumpWalkDto = LoadClipDto(sourceDir, "jump-walk.json");
            ClipFileDto fallIdleDto = LoadClipDto(sourceDir, "fall-idle.json");
            ClipFileDto fallRunDto = LoadClipDto(sourceDir, "fall-run.json");
            ClipFileDto medLandDto = LoadClipDto(sourceDir, "medium-land.json");
            ClipFileDto hardLandDto = LoadClipDto(sourceDir, "hard-land.json");
            ClipFileDto rollDto = LoadClipDto(sourceDir, "roll.json");

            string localDataDir = Path.Combine(Application.dataPath, "Characters", "Niko", "Data");
            LockOnFileDto lockOnFile = JsonUtility.FromJson<LockOnFileDto>(File.ReadAllText(Path.Combine(sourceDir, "lockon.json")));
            ClipFileDto lockIdleDto = LoadClipDto(localDataDir, "lock-idle.json") ?? idleDto;
            ClipFileDto lockJogBDto = LoadClipDto(localDataDir, "lock-jog-b.json") ?? FindLockClip(lockOnFile, "runB");
            ClipFileDto lockJogLDto = LoadClipDto(localDataDir, "lock-jog-l.json") ?? FindLockClip(lockOnFile, "runL");
            ClipFileDto lockJogRDto = LoadClipDto(localDataDir, "lock-jog-r.json") ?? FindLockClip(lockOnFile, "runR");
            ClipFileDto lockJogFLDto = LoadClipDto(localDataDir, "lock-jog-fl.json") ?? jogDto;
            ClipFileDto lockJogFRDto = LoadClipDto(localDataDir, "lock-jog-fr.json") ?? jogDto;
            ClipFileDto lockJogBLDto = LoadClipDto(localDataDir, "lock-jog-bl.json") ?? lockJogBDto;
            ClipFileDto lockJogBRDto = LoadClipDto(localDataDir, "lock-jog-br.json") ?? lockJogBDto;
            ClipFileDto lockRunFDto = runDto ?? FindLockClip(lockOnFile, "runF");
            ClipFileDto lockRunBDto = LoadClipDto(localDataDir, "lock-run-b.json") ?? FindLockClip(lockOnFile, "runB");
            ClipFileDto lockRunLDto = LoadClipDto(localDataDir, "lock-run-l.json") ?? FindLockClip(lockOnFile, "runL");
            ClipFileDto lockRunRDto = LoadClipDto(localDataDir, "lock-run-r.json") ?? FindLockClip(lockOnFile, "runR");

            // 12 authored RigelFrix climbing, hanging, shimmy & vault clips
            // (with local refined derivatives for climb-hang & climb-up preserving original assets)
            ClipFileDto climbGrabDto = LoadClipDto(sourceDir, "climb-grab.json");
            ClipFileDto climbWallGrabDto = LoadClipDto(sourceDir, "climb-wall-grab.json");
            ClipFileDto climbHangDto = LoadClipDto(localDataDir, "climb-hang-refined.json") ?? LoadClipDto(sourceDir, "climb-hang.json");
            ClipFileDto climbHangOneHandLDto = LoadClipDto(localDataDir, "climb-hang-onehand-left.json");
            ClipFileDto climbUpDto = LoadClipDto(localDataDir, "climb-up-refined.json") ?? LoadClipDto(sourceDir, "climb-up.json");
            ClipFileDto climbVaultDto = LoadClipDto(sourceDir, "climb-vault.json");
            ClipFileDto climbIdleDto = LoadClipDto(sourceDir, "climb-idle.json");
            ClipFileDto climbWallDto = LoadClipDto(sourceDir, "climb-wall.json");
            ClipFileDto climbWallDownDto = LoadClipDto(sourceDir, "climb-wall-down.json");
            ClipFileDto climbWallLeftDto = LoadClipDto(sourceDir, "climb-wall-left.json");
            ClipFileDto climbWallRightDto = LoadClipDto(sourceDir, "climb-wall-right.json");
            ClipFileDto climbShimmyLeftDto = LoadClipDto(sourceDir, "climb-shimmy-left.json");
            ClipFileDto climbShimmyRightDto = LoadClipDto(sourceDir, "climb-shimmy-right.json");
            ClipFileDto ledgePushOffDto = LoadClipDto(localDataDir, "ledge-push-off.json");
            ClipFileDto runningFlipKickDto = LoadClipDto(localDataDir, "running-flip-kick.json");
            ClipFileDto runningFlipKickAltDto = LoadClipDto(localDataDir, "running-flip-kick-alt.json");
            ClipFileDto groundedTornadoKickDto = LoadClipDto(localDataDir, "grounded-tornado-kick.json");
            ClipFileDto groundedTornadoKickAltDto = LoadClipDto(localDataDir, "grounded-tornado-kick-alt.json");
            ClipFileDto flipKickRecoveryDto = LoadClipDto(localDataDir, "flip-kick-recovery.json");
            ClipFileDto dekuSmashPunchDto = LoadClipDto(localDataDir, "deku-smash-punch.json");
            ClipFileDto lowKickDto = LoadClipDto(localDataDir, "low-kick.json");
            ClipFileDto highKickDto = LoadClipDto(localDataDir, "high-kick.json");
            ClipFileDto comboTornadoKickDto = LoadClipDto(localDataDir, "combo-tornado-kick.json");
            ClipFileDto backflip360Dto = LoadClipDto(localDataDir, "backflip-360.json");
            ClipFileDto dodgeDuckDto = LoadClipDto(localDataDir, "dodge-duck.json");
            ClipFileDto dodgeDuckAltDto = LoadClipDto(localDataDir, "dodge-duck-alt.json");
            ClipFileDto dodgeSkidDto = LoadClipDto(localDataDir, "dodge-skid.json");
            ClipFileDto dodgeSkidAltDto = LoadClipDto(localDataDir, "dodge-skid-alt.json");
            ClipFileDto dodgeSkidFwdDto = LoadClipDto(localDataDir, "dodge-skid-fwd.json");
            ClipFileDto dodgeSkidBackDiagDto = LoadClipDto(localDataDir, "dodge-skid-back-diag.json");
            ClipFileDto dodgeMacacoDto = LoadClipDto(localDataDir, "dodge-macaco.json");
            ClipFileDto lockDiveRollDto = LoadClipDto(localDataDir, "lock-dive-roll.json");
            ClipFileDto lockDiveTwistFlipDto = LoadClipDto(localDataDir, "lock-dive-twist-flip.json");
            ClipFileDto lockPerfectJumpDto = LoadClipDto(localDataDir, "lock-perfect-jump.json");
            ClipFileDto lockAirCorkscrewStartDto = LoadClipDto(localDataDir, "lock-air-corkscrew-start.json");
            ClipFileDto lockAirCorkscrewDto = LoadClipDto(localDataDir, "lock-air-corkscrew.json");
            ClipFileDto lockAirCorkscrewLandDto = LoadClipDto(localDataDir, "lock-air-corkscrew-land.json");
            ClipFileDto lockAirEvadeDto = LoadClipDto(localDataDir, "lock-air-evade.json");
            ClipFileDto perfectCounterThrowDto = LoadClipDto(localDataDir, "perfect-counter-throw.json");
            ClipFileDto perfectCounterSlipDto = LoadClipDto(localDataDir, "perfect-counter-slip.json");
            ClipFileDto dodgeLimboDto = LoadClipDto(localDataDir, "dodge-limbo.json");
            ClipFileDto blockCenterDto = LoadClipDto(localDataDir, "block-center.json");
            ClipFileDto dodgeStepDto = LoadClipDto(localDataDir, "dodge-step.json");
            ClipFileDto dodgeStepBackDto = LoadClipDto(localDataDir, "dodge-step-back.json");
            ClipFileDto dodgeStepFwdDto = LoadClipDto(localDataDir, "dodge-step-fwd.json");
            ClipFileDto dodgeStepFreeFwdDto = LoadClipDto(localDataDir, "dodge-step-free-fwd.json");
            ClipFileDto dodgeStepLeftDto = LoadClipDto(localDataDir, "dodge-step-left.json");
            ClipFileDto dodgeStepRightDto = LoadClipDto(localDataDir, "dodge-step-right.json");
            ClipFileDto dodgeStepFwdDiagDto = LoadClipDto(localDataDir, "dodge-step-fwd-diag.json");

            // 4. Convert all 41 clips (33 authored + 8 sagittal mirrors) in memory
            Dictionary<CharacterClipId, ConvertedClipData> converted = new();

            void AddClip(CharacterClipId id, string fileName, ClipFileDto dto, bool loop, bool mirror = false)
            {
                if (dto == null)
                {
                    Debug.LogWarning($"[NikoJsonClipImporter] Missing JSON for {id} ({fileName})");
                    return;
                }
                converted[id] = ConvertClip(
                    id, fileName, dto, loop, mirror,
                    gltfRest.scaleFactor, gltfRestHipPos,
                    topoOrder, gltfParents, gltfRestLocalQ, gltfRestWorldQ, unityRest);
            }

            AddClip(CharacterClipId.Idle, "Niko_Idle", idleDto, loop: true);
            AddClip(CharacterClipId.Jog, "Niko_Jog", jogDto, loop: true);
            AddClip(CharacterClipId.Run, "Niko_Run", runDto, loop: true);
            AddClip(CharacterClipId.Sprint, "Niko_Sprint", sprintDto, loop: true);

            AddClip(CharacterClipId.LockIdle, "Niko_LockIdle", lockIdleDto, loop: true);
            AddClip(CharacterClipId.LockJogB, "Niko_LockJogB", lockJogBDto, loop: true);
            AddClip(CharacterClipId.LockJogL, "Niko_LockJogL", lockJogLDto, loop: true);
            AddClip(CharacterClipId.LockJogR, "Niko_LockJogR", lockJogRDto, loop: true);
            AddClip(CharacterClipId.LockJogFL, "Niko_LockJogFL", lockJogFLDto, loop: true);
            AddClip(CharacterClipId.LockJogFR, "Niko_LockJogFR", lockJogFRDto, loop: true);
            AddClip(CharacterClipId.LockJogBL, "Niko_LockJogBL", lockJogBLDto, loop: true);
            AddClip(CharacterClipId.LockJogBR, "Niko_LockJogBR", lockJogBRDto, loop: true);
            AddClip(CharacterClipId.LockRunF, "Niko_LockRunF", lockRunFDto, loop: true);
            AddClip(CharacterClipId.LockRunB, "Niko_LockRunB", lockRunBDto, loop: true);
            AddClip(CharacterClipId.LockRunL, "Niko_LockRunL", lockRunLDto, loop: true);
            AddClip(CharacterClipId.LockRunR, "Niko_LockRunR", lockRunRDto, loop: true);

            AddClip(CharacterClipId.Stop, "Niko_Stop", stopDto, loop: false);
            AddClip(CharacterClipId.StopMirror, "Niko_StopMirror", stopMirrorDto, loop: false);
            AddClip(CharacterClipId.Turn180, "Niko_Turn180", turn180Dto, loop: false);

            AddClip(CharacterClipId.Jump, "Niko_Jump", jumpDto, loop: false, mirror: false);
            AddClip(CharacterClipId.JumpMirror, "Niko_JumpMirror", jumpDto, loop: false, mirror: true);
            AddClip(CharacterClipId.JumpBig, "Niko_JumpBig", jumpBigDto, loop: false, mirror: false);
            AddClip(CharacterClipId.JumpBigMirror, "Niko_JumpBigMirror", jumpBigDto, loop: false, mirror: true);
            AddClip(CharacterClipId.JumpIdle, "Niko_JumpIdle", jumpIdleDto, loop: false, mirror: false);
            AddClip(CharacterClipId.JumpIdleMirror, "Niko_JumpIdleMirror", jumpIdleDto, loop: false, mirror: true);
            AddClip(CharacterClipId.JumpWalk, "Niko_JumpWalk", jumpWalkDto, loop: false, mirror: false);
            AddClip(CharacterClipId.JumpWalkMirror, "Niko_JumpWalkMirror", jumpWalkDto, loop: false, mirror: true);

            AddClip(CharacterClipId.FallIdle, "Niko_FallIdle", fallIdleDto, loop: true, mirror: false);
            AddClip(CharacterClipId.FallIdleMirror, "Niko_FallIdleMirror", fallIdleDto, loop: true, mirror: true);
            AddClip(CharacterClipId.FallRun, "Niko_FallRun", fallRunDto, loop: true, mirror: false);
            AddClip(CharacterClipId.FallRunMirror, "Niko_FallRunMirror", fallRunDto, loop: true, mirror: true);

            AddClip(CharacterClipId.MediumLand, "Niko_MediumLand", medLandDto, loop: false, mirror: false);
            AddClip(CharacterClipId.MediumLandMirror, "Niko_MediumLandMirror", medLandDto, loop: false, mirror: true);
            AddClip(CharacterClipId.HardLand, "Niko_HardLand", hardLandDto, loop: false, mirror: false);
            AddClip(CharacterClipId.Roll, "Niko_Roll", rollDto, loop: false, mirror: false);

            AddClip(CharacterClipId.ClimbGrab, "Niko_ClimbGrab", climbGrabDto, loop: false, mirror: false);
            AddClip(CharacterClipId.ClimbWallGrab, "Niko_ClimbWallGrab", climbWallGrabDto, loop: false, mirror: false);
            AddClip(CharacterClipId.ClimbHang, "Niko_ClimbHang", climbHangDto, loop: true, mirror: false);
            AddClip(CharacterClipId.ClimbHangOneHandL, "Niko_ClimbHangOneHandL", climbHangOneHandLDto, loop: true, mirror: false);
            AddClip(CharacterClipId.ClimbHangOneHandR, "Niko_ClimbHangOneHandR", climbHangOneHandLDto, loop: true, mirror: true);
            AddClip(CharacterClipId.ClimbUp, "Niko_ClimbUp", climbUpDto, loop: false, mirror: false);
            AddClip(CharacterClipId.ClimbVault, "Niko_ClimbVault", climbVaultDto, loop: false, mirror: false);
            AddClip(CharacterClipId.ClimbIdle, "Niko_ClimbIdle", climbIdleDto, loop: true, mirror: false);
            AddClip(CharacterClipId.ClimbWall, "Niko_ClimbWall", climbWallDto, loop: true, mirror: false);
            AddClip(CharacterClipId.ClimbWallDown, "Niko_ClimbWallDown", climbWallDownDto, loop: true, mirror: false);
            AddClip(CharacterClipId.ClimbWallLeft, "Niko_ClimbWallLeft", climbWallLeftDto, loop: true, mirror: false);
            AddClip(CharacterClipId.ClimbWallRight, "Niko_ClimbWallRight", climbWallRightDto, loop: true, mirror: false);
            AddClip(CharacterClipId.ClimbShimmyLeft, "Niko_ClimbShimmyLeft", climbShimmyLeftDto, loop: true, mirror: false);
            AddClip(CharacterClipId.ClimbShimmyRight, "Niko_ClimbShimmyRight", climbShimmyRightDto, loop: true, mirror: false);
            AddClip(CharacterClipId.LedgePushOff, "Niko_LedgePushOff", ledgePushOffDto, loop: false, mirror: false);
            AddClip(CharacterClipId.LedgePushOffMirror, "Niko_LedgePushOffMirror", ledgePushOffDto, loop: false, mirror: true);
            AddClip(CharacterClipId.RunningFlipKick, "Niko_RunningFlipKick", runningFlipKickDto, loop: false, mirror: false);
            AddClip(CharacterClipId.RunningFlipKickAlt, "Niko_RunningFlipKickAlt", runningFlipKickAltDto, loop: false, mirror: false);
            AddClip(CharacterClipId.GroundedTornadoKick, "Niko_GroundedTornadoKick", groundedTornadoKickDto, loop: false, mirror: false);
            AddClip(CharacterClipId.GroundedTornadoKickAlt, "Niko_GroundedTornadoKickAlt", groundedTornadoKickAltDto, loop: false, mirror: false);
            AddClip(CharacterClipId.FlipKickRecovery, "Niko_FlipKickRecovery", flipKickRecoveryDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DekuSmashPunch, "Niko_DekuSmashPunch", dekuSmashPunchDto, loop: false, mirror: false);
            AddClip(CharacterClipId.LowKick, "Niko_LowKick", lowKickDto, loop: false, mirror: false);
            AddClip(CharacterClipId.HighKick, "Niko_HighKick", highKickDto, loop: false, mirror: false);
            AddClip(CharacterClipId.ComboTornadoKick, "Niko_ComboTornadoKick", comboTornadoKickDto, loop: false, mirror: false);
            AddClip(CharacterClipId.Backflip360, "Niko_Backflip360", backflip360Dto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeDuck, "Niko_DodgeDuck", dodgeDuckDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeDuckMirror, "Niko_DodgeDuckMirror", dodgeDuckDto, loop: false, mirror: true);
            AddClip(CharacterClipId.DodgeDuckAlt, "Niko_DodgeDuckAlt", dodgeDuckAltDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeDuckAltMirror, "Niko_DodgeDuckAltMirror", dodgeDuckAltDto, loop: false, mirror: true);
            AddClip(CharacterClipId.DodgeSkid, "Niko_DodgeSkid", dodgeSkidDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeSkidMirror, "Niko_DodgeSkidMirror", dodgeSkidDto, loop: false, mirror: true);
            AddClip(CharacterClipId.DodgeSkidAlt, "Niko_DodgeSkidAlt", dodgeSkidAltDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeSkidAltMirror, "Niko_DodgeSkidAltMirror", dodgeSkidAltDto, loop: false, mirror: true);
            AddClip(CharacterClipId.DodgeSkidFwd, "Niko_DodgeSkidFwd", dodgeSkidFwdDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeSkidFwdMirror, "Niko_DodgeSkidFwdMirror", dodgeSkidFwdDto, loop: false, mirror: true);
            AddClip(CharacterClipId.DodgeSkidBackDiag, "Niko_DodgeSkidBackDiag", dodgeSkidBackDiagDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeSkidBackDiagMirror, "Niko_DodgeSkidBackDiagMirror", dodgeSkidBackDiagDto, loop: false, mirror: true);
            AddClip(CharacterClipId.DodgeMacaco, "Niko_DodgeMacaco", dodgeMacacoDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeMacacoMirror, "Niko_DodgeMacacoMirror", dodgeMacacoDto, loop: false, mirror: true);
            AddClip(CharacterClipId.LockDiveRoll, "Niko_LockDiveRoll", lockDiveRollDto, loop: false, mirror: false);
            AddClip(CharacterClipId.LockDiveTwistFlip, "Niko_LockDiveTwistFlip", lockDiveTwistFlipDto, loop: false, mirror: false);
            AddClip(CharacterClipId.LockPerfectJump, "Niko_LockPerfectJump", lockPerfectJumpDto, loop: false, mirror: false);
            AddClip(CharacterClipId.LockAirCorkscrewStart, "Niko_LockAirCorkscrewStart", lockAirCorkscrewStartDto, loop: false, mirror: false);
            AddClip(CharacterClipId.LockAirCorkscrew, "Niko_LockAirCorkscrew", lockAirCorkscrewDto, loop: true, mirror: false);
            AddClip(CharacterClipId.LockAirCorkscrewLand, "Niko_LockAirCorkscrewLand", lockAirCorkscrewLandDto, loop: false, mirror: false);
            AddClip(CharacterClipId.LockAirEvade, "Niko_LockAirEvade", lockAirEvadeDto, loop: false, mirror: false);
            AddClip(CharacterClipId.PerfectCounterThrow, "Niko_PerfectCounterThrow", perfectCounterThrowDto, loop: false, mirror: false);
            AddClip(CharacterClipId.PerfectCounterThrowMirror, "Niko_PerfectCounterThrowMirror", perfectCounterThrowDto, loop: false, mirror: true);
            AddClip(CharacterClipId.PerfectCounterSlip, "Niko_PerfectCounterSlip", perfectCounterSlipDto, loop: false, mirror: false);
            AddClip(CharacterClipId.PerfectCounterSlipMirror, "Niko_PerfectCounterSlipMirror", perfectCounterSlipDto, loop: false, mirror: true);
            AddClip(CharacterClipId.DodgeLimbo, "Niko_DodgeLimbo", dodgeLimboDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeLimboMirror, "Niko_DodgeLimboMirror", dodgeLimboDto, loop: false, mirror: true);
            AddClip(CharacterClipId.BlockCenter, "Niko_BlockCenter", blockCenterDto, loop: false, mirror: false);
            // step-side.fbx natively steps Right: un-mirrored -> DodgeStepMirror (D+F Right), sagittal mirror -> DodgeStep (A+F Left)
            AddClip(CharacterClipId.DodgeStep, "Niko_DodgeStep", dodgeStepDto, loop: false, mirror: true);
            AddClip(CharacterClipId.DodgeStepMirror, "Niko_DodgeStepMirror", dodgeStepDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeStepBack, "Niko_DodgeStepBack", dodgeStepBackDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeStepBackMirror, "Niko_DodgeStepBackMirror", dodgeStepBackDto, loop: false, mirror: true);
            AddClip(CharacterClipId.DodgeStepFwd, "Niko_DodgeStepFwd", dodgeStepFwdDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeStepFwdMirror, "Niko_DodgeStepFwdMirror", dodgeStepFwdDto, loop: false, mirror: true);
            AddClip(CharacterClipId.DodgeStepFreeFwd, "Niko_DodgeStepFreeFwd", dodgeStepFreeFwdDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeStepLeft, "Niko_DodgeStepLeft", dodgeStepLeftDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeStepRight, "Niko_DodgeStepRight", dodgeStepRightDto ?? dodgeStepLeftDto, loop: false, mirror: dodgeStepRightDto == null);
            // Original 60fps Forward-Diagonal Anime Carve Dash natively carves Forward-Right (W+D):
            // un-mirrored -> DodgeStepFwdDiag (W+D Right), sagittal mirror -> DodgeStepFwdDiagMirror (W+A Left)
            AddClip(CharacterClipId.DodgeStepFwdDiag, "Niko_DodgeStepFwdDiag", dodgeStepFwdDiagDto, loop: false, mirror: false);
            AddClip(CharacterClipId.DodgeStepFwdDiagMirror, "Niko_DodgeStepFwdDiagMirror", dodgeStepFwdDiagDto, loop: false, mirror: true);

            // 5. Cross-clip quaternion hemisphere matching (1:1 with world-niko.js lines 1805-1865)
            MatchHemispherePair(converted, CharacterClipId.Jog, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.Run, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.Sprint, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.LockIdle, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.LockJogB, CharacterClipId.Jog);
            MatchHemispherePair(converted, CharacterClipId.LockJogL, CharacterClipId.Jog);
            MatchHemispherePair(converted, CharacterClipId.LockJogR, CharacterClipId.Jog);
            MatchHemispherePair(converted, CharacterClipId.LockJogFL, CharacterClipId.Jog);
            MatchHemispherePair(converted, CharacterClipId.LockJogFR, CharacterClipId.Jog);
            MatchHemispherePair(converted, CharacterClipId.LockJogBL, CharacterClipId.Jog);
            MatchHemispherePair(converted, CharacterClipId.LockJogBR, CharacterClipId.Jog);
            MatchHemispherePair(converted, CharacterClipId.LockRunF, CharacterClipId.Run);
            MatchHemispherePair(converted, CharacterClipId.LockRunB, CharacterClipId.Run);
            MatchHemispherePair(converted, CharacterClipId.LockRunL, CharacterClipId.Run);
            MatchHemispherePair(converted, CharacterClipId.LockRunR, CharacterClipId.Run);
            MatchHemispherePair(converted, CharacterClipId.Stop, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.StopMirror, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.Turn180, CharacterClipId.Sprint);
            MatchHemispherePair(converted, CharacterClipId.Jump, CharacterClipId.Run);
            MatchHemispherePair(converted, CharacterClipId.JumpMirror, CharacterClipId.Run);
            MatchHemispherePair(converted, CharacterClipId.JumpBig, CharacterClipId.Sprint);
            MatchHemispherePair(converted, CharacterClipId.JumpBigMirror, CharacterClipId.Sprint);
            MatchHemispherePair(converted, CharacterClipId.JumpIdle, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.JumpIdleMirror, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.JumpWalk, CharacterClipId.Jog);
            MatchHemispherePair(converted, CharacterClipId.JumpWalkMirror, CharacterClipId.Jog);
            MatchHemispherePair(converted, CharacterClipId.FallIdle, CharacterClipId.JumpWalk);
            MatchHemispherePair(converted, CharacterClipId.FallIdleMirror, CharacterClipId.JumpWalkMirror);
            MatchHemispherePair(converted, CharacterClipId.FallRun, CharacterClipId.FallIdle);
            MatchHemispherePair(converted, CharacterClipId.FallRunMirror, CharacterClipId.FallIdleMirror);
            MatchHemispherePair(converted, CharacterClipId.MediumLand, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.MediumLandMirror, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.HardLand, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.Roll, CharacterClipId.Run);

            // Climb cross-clip hemisphere matching (exact world-niko.js lines 1781-1883)
            MatchHemispherePair(converted, CharacterClipId.ClimbHang, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.ClimbVault, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.ClimbIdle, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.ClimbGrab, CharacterClipId.ClimbHang);
            MatchHemispherePair(converted, CharacterClipId.ClimbUp, CharacterClipId.ClimbHang);
            MatchHemispherePair(converted, CharacterClipId.ClimbWall, CharacterClipId.ClimbIdle);
            MatchHemispherePair(converted, CharacterClipId.ClimbWallGrab, CharacterClipId.ClimbWall);
            MatchHemispherePair(converted, CharacterClipId.ClimbWallDown, CharacterClipId.ClimbWall);
            MatchHemispherePair(converted, CharacterClipId.ClimbWallLeft, CharacterClipId.ClimbWall);
            MatchHemispherePair(converted, CharacterClipId.ClimbWallRight, CharacterClipId.ClimbWall);
            MatchHemispherePair(converted, CharacterClipId.ClimbShimmyLeft, CharacterClipId.ClimbHang);
            MatchHemispherePair(converted, CharacterClipId.ClimbShimmyRight, CharacterClipId.ClimbHang);
            MatchHemispherePair(converted, CharacterClipId.ClimbHangOneHandL, CharacterClipId.ClimbHang);
            MatchHemispherePair(converted, CharacterClipId.ClimbHangOneHandR, CharacterClipId.ClimbHang);
            MatchHemispherePair(converted, CharacterClipId.LedgePushOff, CharacterClipId.ClimbHang);
            MatchHemispherePair(converted, CharacterClipId.LedgePushOffMirror, CharacterClipId.ClimbHang);
            MatchHemispherePair(converted, CharacterClipId.RunningFlipKick, CharacterClipId.Run);
            MatchHemispherePair(converted, CharacterClipId.RunningFlipKickAlt, CharacterClipId.Run);
            MatchHemispherePair(converted, CharacterClipId.GroundedTornadoKick, CharacterClipId.Sprint);
            MatchHemispherePair(converted, CharacterClipId.GroundedTornadoKickAlt, CharacterClipId.Sprint);
            MatchHemispherePair(converted, CharacterClipId.FlipKickRecovery, CharacterClipId.RunningFlipKick);
            MatchHemispherePair(converted, CharacterClipId.DekuSmashPunch, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.LowKick, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.HighKick, CharacterClipId.LowKick);
            MatchHemispherePair(converted, CharacterClipId.ComboTornadoKick, CharacterClipId.HighKick);
            MatchHemispherePair(converted, CharacterClipId.Backflip360, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.DodgeDuck, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeDuckMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeDuckAlt, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeDuckAltMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeSkid, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeSkidMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeSkidAlt, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeSkidAltMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeSkidFwd, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeSkidFwdMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeSkidBackDiag, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeSkidBackDiagMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeMacaco, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeMacacoMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.LockDiveRoll, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.LockDiveTwistFlip, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.LockPerfectJump, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.LockAirCorkscrewStart, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.LockAirCorkscrew, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.LockAirCorkscrewLand, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.LockAirEvade, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.PerfectCounterThrow, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.PerfectCounterThrowMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.PerfectCounterSlip, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.PerfectCounterSlipMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeLimbo, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeLimboMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.BlockCenter, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStep, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStepMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStepBack, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStepBackMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStepFwd, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStepFwdMirror, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStepFreeFwd, CharacterClipId.Idle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStepLeft, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStepRight, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStepFwdDiag, CharacterClipId.LockIdle);
            MatchHemispherePair(converted, CharacterClipId.DodgeStepFwdDiagMirror, CharacterClipId.LockIdle);

            // 6. Write all 27 native Unity .anim assets and bake pose-match tables
            Dictionary<CharacterClipId, AnimationClip> savedClips = new();
            List<ClipPoseSamples> poseTables = new();

            foreach (KeyValuePair<CharacterClipId, ConvertedClipData> kv in converted)
            {
                AnimationClip clipAsset = WriteAnimationClipAsset(kv.Value);
                savedClips[kv.Key] = clipAsset;
                poseTables.Add(BakePoseSamples(kv.Value));
            }

            // 7. Create/update NikoAnimationLibrary.asset
            CharacterAnimationLibrary library = LoadOrCreateAsset<CharacterAnimationLibrary>(LibraryAssetPath);
            library.modelToWorldScale = gltfRest.scaleFactor;

            library.idle = GetSaved(savedClips, CharacterClipId.Idle);
            library.jog = GetSaved(savedClips, CharacterClipId.Jog);
            library.run = GetSaved(savedClips, CharacterClipId.Run);
            library.sprint = GetSaved(savedClips, CharacterClipId.Sprint);
            library.lockIdle = GetSaved(savedClips, CharacterClipId.LockIdle);
            library.lockJogB = GetSaved(savedClips, CharacterClipId.LockJogB);
            library.lockJogL = GetSaved(savedClips, CharacterClipId.LockJogL);
            library.lockJogR = GetSaved(savedClips, CharacterClipId.LockJogR);
            library.lockJogFL = GetSaved(savedClips, CharacterClipId.LockJogFL);
            library.lockJogFR = GetSaved(savedClips, CharacterClipId.LockJogFR);
            library.lockJogBL = GetSaved(savedClips, CharacterClipId.LockJogBL);
            library.lockJogBR = GetSaved(savedClips, CharacterClipId.LockJogBR);
            library.lockRunF = GetSaved(savedClips, CharacterClipId.LockRunF);
            library.lockRunB = GetSaved(savedClips, CharacterClipId.LockRunB);
            library.lockRunL = GetSaved(savedClips, CharacterClipId.LockRunL);
            library.lockRunR = GetSaved(savedClips, CharacterClipId.LockRunR);

            library.stop = GetSaved(savedClips, CharacterClipId.Stop);
            library.stopMirror = GetSaved(savedClips, CharacterClipId.StopMirror);
            library.stopRoot = ExtractRoot2D(stopDto?.root);
            library.stopRootMirror = ExtractRoot2D(stopMirrorDto?.root);
            library.stopPlantFrame = stopDto != null && stopDto.plantFrame > 0 ? stopDto.plantFrame : 10;
            library.stopLastFrame = stopDto != null && stopDto.lastFrame > 0 ? stopDto.lastFrame : 39;
            library.stopAuthoredLead = !string.IsNullOrEmpty(stopDto?.authoredLead) ? stopDto.authoredLead : "L";

            library.turn180 = GetSaved(savedClips, CharacterClipId.Turn180);
            library.turn180Root = ExtractRoot2D(turn180Dto?.root);
            library.turn180YawCurve = turn180Dto?.yawCurve ?? Array.Empty<float>();
            library.turn180ApexFrame = turn180Dto != null && turn180Dto.apexFrame > 0 ? turn180Dto.apexFrame : 25;
            library.turn180LastFrame = turn180Dto != null && turn180Dto.lastFrame > 0 ? turn180Dto.lastFrame : 40;
            library.turn180YawDeltaDeg = turn180Dto != null && Mathf.Abs(turn180Dto.yawDeltaDeg) > 1f ? turn180Dto.yawDeltaDeg : -180f;

            library.jump = GetSaved(savedClips, CharacterClipId.Jump);
            library.jumpMirror = GetSaved(savedClips, CharacterClipId.JumpMirror);
            library.jumpBig = GetSaved(savedClips, CharacterClipId.JumpBig);
            library.jumpBigMirror = GetSaved(savedClips, CharacterClipId.JumpBigMirror);
            library.jumpIdle = GetSaved(savedClips, CharacterClipId.JumpIdle);
            library.jumpIdleMirror = GetSaved(savedClips, CharacterClipId.JumpIdleMirror);
            library.jumpWalk = GetSaved(savedClips, CharacterClipId.JumpWalk);
            library.jumpWalkMirror = GetSaved(savedClips, CharacterClipId.JumpWalkMirror);

            library.jumpRootUp = ExtractRootUp3D(jumpDto?.root, out float jMax);
            library.jumpBigRootUp = ExtractRootUp3D(jumpBigDto?.root, out float jbMax);
            library.jumpIdleRootUp = ExtractRootUp3D(jumpIdleDto?.root, out float jiMax);
            library.jumpWalkRootUp = ExtractRootUp3D(jumpWalkDto?.root, out float jwMax);
            library.jumpAuthoredUpMax = jMax > 0.05f ? jMax : 0.58f;
            library.jumpBigAuthoredUpMax = jbMax > 0.05f ? jbMax : 0.58f;
            library.jumpIdleAuthoredUpMax = jiMax > 0.05f ? jiMax : 0.50f;
            library.jumpWalkAuthoredUpMax = jumpWalkDto != null && jumpWalkDto.authoredUpMax > 0.05f
                ? jumpWalkDto.authoredUpMax
                : (jwMax > 0.05f ? jwMax : 0.52f);
            library.jumpLastFrame = jumpDto != null && jumpDto.lastFrame > 0 ? jumpDto.lastFrame : 40;
            library.jumpIdleLastFrame = jumpIdleDto != null && jumpIdleDto.lastFrame > 0 ? jumpIdleDto.lastFrame : 38;
            library.jumpWalkLastFrame = jumpWalkDto != null && jumpWalkDto.lastFrame > 0 ? jumpWalkDto.lastFrame : 28;

            library.fallIdle = GetSaved(savedClips, CharacterClipId.FallIdle);
            library.fallIdleMirror = GetSaved(savedClips, CharacterClipId.FallIdleMirror);
            library.fallRun = GetSaved(savedClips, CharacterClipId.FallRun);
            library.fallRunMirror = GetSaved(savedClips, CharacterClipId.FallRunMirror);

            library.mediumLand = GetSaved(savedClips, CharacterClipId.MediumLand);
            library.mediumLandMirror = GetSaved(savedClips, CharacterClipId.MediumLandMirror);
            library.hardLand = GetSaved(savedClips, CharacterClipId.HardLand);
            library.mediumLandLastFrame = medLandDto != null && medLandDto.lastFrame > 0 ? medLandDto.lastFrame : 21;
            library.mediumLandCancelFrame = medLandDto != null && medLandDto.cancelFrame > 0 ? medLandDto.cancelFrame : 9;
            library.hardLandLastFrame = hardLandDto != null && hardLandDto.lastFrame > 0 ? hardLandDto.lastFrame : 37;
            library.hardLandCancelFrame = hardLandDto != null && hardLandDto.cancelFrame > 0 ? hardLandDto.cancelFrame : 22;

            library.roll = GetSaved(savedClips, CharacterClipId.Roll);
            library.rollLastFrame = rollDto != null && rollDto.lastFrame > 0 ? rollDto.lastFrame : 35;

            library.climbGrab = GetSaved(savedClips, CharacterClipId.ClimbGrab);
            library.climbWallGrab = GetSaved(savedClips, CharacterClipId.ClimbWallGrab);
            library.climbHang = GetSaved(savedClips, CharacterClipId.ClimbHang);
            library.climbHangOneHandL = GetSaved(savedClips, CharacterClipId.ClimbHangOneHandL);
            library.climbHangOneHandR = GetSaved(savedClips, CharacterClipId.ClimbHangOneHandR);
            library.climbUp = GetSaved(savedClips, CharacterClipId.ClimbUp);
            library.climbVault = GetSaved(savedClips, CharacterClipId.ClimbVault);
            library.climbIdle = GetSaved(savedClips, CharacterClipId.ClimbIdle);
            library.climbWall = GetSaved(savedClips, CharacterClipId.ClimbWall);
            library.climbWallDown = GetSaved(savedClips, CharacterClipId.ClimbWallDown);
            library.climbWallLeft = GetSaved(savedClips, CharacterClipId.ClimbWallLeft);
            library.climbWallRight = GetSaved(savedClips, CharacterClipId.ClimbWallRight);
            library.climbShimmyLeft = GetSaved(savedClips, CharacterClipId.ClimbShimmyLeft);
            library.climbShimmyRight = GetSaved(savedClips, CharacterClipId.ClimbShimmyRight);

            library.climbGrabContactTime = (climbGrabDto != null && climbGrabDto.fps > 1f && climbGrabDto.contactFrame > 0)
                ? climbGrabDto.contactFrame / climbGrabDto.fps
                : 7f / 30f;
            library.climbLipOffsetOut = (climbUpDto != null && climbUpDto.lipOffsetOut > 0.05f) ? climbUpDto.lipOffsetOut : 0.3644f;
            library.climbLipOffsetY = (climbUpDto != null && climbUpDto.lipOffsetY > 0.2f) ? climbUpDto.lipOffsetY : 1.7335f;
            library.climbTopLandingInset = (climbUpDto != null && climbUpDto.topLandingInset > 0.05f) ? climbUpDto.topLandingInset : 0.4527f;
            library.climbWallStandOff = (climbWallDto != null && climbWallDto.wallStandOff > 0.05f) ? climbWallDto.wallStandOff : 0.40f;
            library.climbWallStrideMeters = (climbWallDto != null && climbWallDto.strideMeters > 0.1f) ? climbWallDto.strideMeters : 1.4604f;
            library.climbSideStrideMeters = (climbWallLeftDto != null && climbWallLeftDto.strideMeters > 0.1f) ? climbWallLeftDto.strideMeters : 0.541f;

            library.climbUpLastFrame = climbUpDto != null && climbUpDto.lastFrame > 0 ? climbUpDto.lastFrame : 92;
            library.climbUpRootTimes = climbUpDto?.rootTimes ?? Array.Empty<float>();
            library.climbUpCurve = climbUpDto?.upCurve ?? Array.Empty<float>();
            library.climbFwdCurve = climbUpDto?.fwdCurve ?? Array.Empty<float>();
            library.climbToeFloor = climbUpDto?.toeFloor ?? Array.Empty<float>();

            library.climbVaultLastFrame = climbVaultDto != null && climbVaultDto.lastFrame > 0 ? climbVaultDto.lastFrame : 34;
            library.climbVaultUpCurve = climbVaultDto?.upCurve ?? Array.Empty<float>();
            library.climbVaultFwdCurve = climbVaultDto?.fwdCurve ?? Array.Empty<float>();

            library.ledgePushOff = GetSaved(savedClips, CharacterClipId.LedgePushOff);
            library.ledgePushOffMirror = GetSaved(savedClips, CharacterClipId.LedgePushOffMirror);
            library.ledgePushOffYawCurve = ledgePushOffDto?.yawCurve ?? Array.Empty<float>();
            library.ledgePushOffYawDeltaDeg = ledgePushOffDto != null && Mathf.Abs(ledgePushOffDto.yawDeltaDeg) > 1f
                ? ledgePushOffDto.yawDeltaDeg
                : -180f;

            library.runningFlipKick = GetSaved(savedClips, CharacterClipId.RunningFlipKick);
            library.runningFlipKickAlt = GetSaved(savedClips, CharacterClipId.RunningFlipKickAlt);
            library.runningFlipKickLastFrame = runningFlipKickDto != null && runningFlipKickDto.lastFrame > 0 ? runningFlipKickDto.lastFrame : 44;
            library.runningFlipKickTakeoffFrame = runningFlipKickDto != null && runningFlipKickDto.takeoffFrame > 0 ? runningFlipKickDto.takeoffFrame : 4;
            library.runningFlipKickFlipApexFrame = runningFlipKickDto != null && runningFlipKickDto.flipApexFrame > 0 ? runningFlipKickDto.flipApexFrame : 11;
            library.runningFlipKickContactFrame = runningFlipKickDto != null && runningFlipKickDto.contactFrame > 0 ? runningFlipKickDto.contactFrame : 18;
            library.runningFlipKickFollowThroughFrame = runningFlipKickDto != null && runningFlipKickDto.followThroughFrame > 0 ? runningFlipKickDto.followThroughFrame : 27;
            library.runningFlipKickLandFrame = runningFlipKickDto != null && runningFlipKickDto.landFrame > 0 ? runningFlipKickDto.landFrame : 39;
            library.runningFlipKickAuthoredUpMax = runningFlipKickDto != null && runningFlipKickDto.authoredUpMax > 0.05f ? runningFlipKickDto.authoredUpMax : 0.495f;
            library.runningFlipKickContactLocalOffset = (runningFlipKickDto?.contactLocalOffset != null && runningFlipKickDto.contactLocalOffset.Length >= 3)
                ? new Vector3(runningFlipKickDto.contactLocalOffset[0], runningFlipKickDto.contactLocalOffset[1], runningFlipKickDto.contactLocalOffset[2])
                : new Vector3(-0.2184f, 2.1172f, 0.9143f);
            library.runningFlipKickAltContactLocalOffset = (runningFlipKickAltDto?.contactLocalOffset != null && runningFlipKickAltDto.contactLocalOffset.Length >= 3)
                ? new Vector3(runningFlipKickAltDto.contactLocalOffset[0], runningFlipKickAltDto.contactLocalOffset[1], runningFlipKickAltDto.contactLocalOffset[2])
                : new Vector3(-0.2940f, 2.0489f, 0.8503f);
            library.runningFlipKickRoot = ExtractRoot2D(runningFlipKickDto?.root);
            library.runningFlipKickAltRoot = ExtractRoot2D(runningFlipKickAltDto?.root);
            library.runningFlipKickUpCurve = runningFlipKickDto?.upCurve ?? Array.Empty<float>();

            library.groundedTornadoKick = GetSaved(savedClips, CharacterClipId.GroundedTornadoKick);
            library.groundedTornadoKickAlt = GetSaved(savedClips, CharacterClipId.GroundedTornadoKickAlt);
            library.groundedTornadoKickLastFrame = groundedTornadoKickDto != null && groundedTornadoKickDto.lastFrame > 0 ? groundedTornadoKickDto.lastFrame : 67;
            library.groundedTornadoKickPivotFrame = groundedTornadoKickDto != null && groundedTornadoKickDto.pivotFrame > 0 ? groundedTornadoKickDto.pivotFrame : 10;
            library.groundedTornadoKickTakeoffFrame = groundedTornadoKickDto != null && groundedTornadoKickDto.takeoffFrame > 0 ? groundedTornadoKickDto.takeoffFrame : 28;
            library.groundedTornadoKickContactFrame = groundedTornadoKickDto != null && groundedTornadoKickDto.contactFrame > 0 ? groundedTornadoKickDto.contactFrame : 40;
            library.groundedTornadoKickFollowThroughFrame = groundedTornadoKickDto != null && groundedTornadoKickDto.followThroughFrame > 0 ? groundedTornadoKickDto.followThroughFrame : 48;
            library.groundedTornadoKickLandFrame = groundedTornadoKickDto != null && groundedTornadoKickDto.landFrame > 0 ? groundedTornadoKickDto.landFrame : 60;
            library.groundedTornadoKickContactLocalOffset = (groundedTornadoKickDto?.contactLocalOffset != null && groundedTornadoKickDto.contactLocalOffset.Length >= 3)
                ? new Vector3(groundedTornadoKickDto.contactLocalOffset[0], groundedTornadoKickDto.contactLocalOffset[1], groundedTornadoKickDto.contactLocalOffset[2])
                : new Vector3(-0.2184f, 2.1172f, 0.9143f);
            library.groundedTornadoKickAltContactLocalOffset = (groundedTornadoKickAltDto?.contactLocalOffset != null && groundedTornadoKickAltDto.contactLocalOffset.Length >= 3)
                ? new Vector3(groundedTornadoKickAltDto.contactLocalOffset[0], groundedTornadoKickAltDto.contactLocalOffset[1], groundedTornadoKickAltDto.contactLocalOffset[2])
                : new Vector3(-0.2940f, 2.0489f, 0.8503f);
            library.groundedTornadoKickRoot = ExtractRoot2D(groundedTornadoKickDto?.root);
            library.groundedTornadoKickAltRoot = ExtractRoot2D(groundedTornadoKickAltDto?.root);

            library.flipKickRecovery = GetSaved(savedClips, CharacterClipId.FlipKickRecovery);
            library.flipKickRecoveryLastFrame = flipKickRecoveryDto != null && flipKickRecoveryDto.lastFrame > 0 ? flipKickRecoveryDto.lastFrame : 55;
            library.flipKickRecoveryRollStartFrame = flipKickRecoveryDto != null && flipKickRecoveryDto.rollStartFrame > 0 ? flipKickRecoveryDto.rollStartFrame : 9;
            library.flipKickRecoveryRollApexFrame = flipKickRecoveryDto != null && flipKickRecoveryDto.rollApexFrame > 0 ? flipKickRecoveryDto.rollApexFrame : 19;
            library.flipKickRecoveryHandPushFrame = flipKickRecoveryDto != null && flipKickRecoveryDto.handPushFrame > 0 ? flipKickRecoveryDto.handPushFrame : 35;
            library.flipKickRecoveryCancelFrame = flipKickRecoveryDto != null && flipKickRecoveryDto.cancelFrame > 0 ? flipKickRecoveryDto.cancelFrame : 44;
            library.flipKickRecoveryRoot = ExtractRoot2D(flipKickRecoveryDto?.root);

            library.dekuSmashPunch = GetSaved(savedClips, CharacterClipId.DekuSmashPunch);
            library.dekuSmashPunchLastFrame = dekuSmashPunchDto != null && dekuSmashPunchDto.lastFrame > 0 ? dekuSmashPunchDto.lastFrame : 83;
            library.dekuSmashPunchCrouchFrame = dekuSmashPunchDto != null && dekuSmashPunchDto.pivotFrame > 0 ? dekuSmashPunchDto.pivotFrame : 11;
            library.dekuSmashPunchTakeoffFrame = dekuSmashPunchDto != null && dekuSmashPunchDto.takeoffFrame > 0 ? dekuSmashPunchDto.takeoffFrame : 18;
            library.dekuSmashPunchWindupApexFrame = dekuSmashPunchDto != null && dekuSmashPunchDto.flipApexFrame > 0 ? dekuSmashPunchDto.flipApexFrame : 40;
            library.dekuSmashPunchContactFrame = dekuSmashPunchDto != null && dekuSmashPunchDto.contactFrame > 0 ? dekuSmashPunchDto.contactFrame : 48;
            library.dekuSmashPunchFollowThroughFrame = dekuSmashPunchDto != null && dekuSmashPunchDto.followThroughFrame > 0 ? dekuSmashPunchDto.followThroughFrame : 56;
            library.dekuSmashPunchLandFrame = dekuSmashPunchDto != null && dekuSmashPunchDto.landFrame > 0 ? dekuSmashPunchDto.landFrame : 74;
            library.dekuSmashPunchContactLocalOffset = (dekuSmashPunchDto?.contactLocalOffset != null && dekuSmashPunchDto.contactLocalOffset.Length >= 3)
                ? new Vector3(dekuSmashPunchDto.contactLocalOffset[0], dekuSmashPunchDto.contactLocalOffset[1], dekuSmashPunchDto.contactLocalOffset[2])
                : new Vector3(0.0313f, 1.2042f, 1.0098f);
            library.dekuSmashPunchRoot = ExtractRoot2D(dekuSmashPunchDto?.root);
            library.lowKick = BuildGroundKick(GetSaved(savedClips, CharacterClipId.LowKick), lowKickDto);
            library.highKick = BuildGroundKick(GetSaved(savedClips, CharacterClipId.HighKick), highKickDto);
            library.comboTornadoKick = GetSaved(savedClips, CharacterClipId.ComboTornadoKick);
            library.comboTornadoKickLastFrame = comboTornadoKickDto != null && comboTornadoKickDto.lastFrame > 0 ? comboTornadoKickDto.lastFrame : 81;
            library.comboTornadoKickPivotFrame = comboTornadoKickDto != null && comboTornadoKickDto.pivotFrame > 0 ? comboTornadoKickDto.pivotFrame : 6;
            library.comboTornadoKickTakeoffFrame = comboTornadoKickDto != null && comboTornadoKickDto.takeoffFrame > 0 ? comboTornadoKickDto.takeoffFrame : 18;
            library.comboTornadoKickContactFrame = comboTornadoKickDto != null && comboTornadoKickDto.contactFrame > 0 ? comboTornadoKickDto.contactFrame : 29;
            library.comboTornadoKickFollowThroughFrame = comboTornadoKickDto != null && comboTornadoKickDto.followThroughFrame > 0 ? comboTornadoKickDto.followThroughFrame : 37;
            library.comboTornadoKickLandFrame = comboTornadoKickDto != null && comboTornadoKickDto.landFrame > 0 ? comboTornadoKickDto.landFrame : 47;
            library.comboTornadoKickContactLocalOffset = (comboTornadoKickDto?.contactLocalOffset != null && comboTornadoKickDto.contactLocalOffset.Length >= 3)
                ? new Vector3(comboTornadoKickDto.contactLocalOffset[0], comboTornadoKickDto.contactLocalOffset[1], comboTornadoKickDto.contactLocalOffset[2])
                : new Vector3(-0.3351f, 2.1419f, 0.8501f);
            library.comboTornadoKickRoot = ExtractRoot2D(comboTornadoKickDto?.root);
            library.backflip360 = GetSaved(savedClips, CharacterClipId.Backflip360);
            library.dodgeDuck = GetSaved(savedClips, CharacterClipId.DodgeDuck);
            library.dodgeDuckMirror = GetSaved(savedClips, CharacterClipId.DodgeDuckMirror);
            library.dodgeDuckLastFrame = dodgeDuckDto != null && dodgeDuckDto.lastFrame > 0 ? dodgeDuckDto.lastFrame : 78;
            library.dodgeDuckCancelFrame = dodgeDuckDto != null && dodgeDuckDto.cancelFrame > 0 ? dodgeDuckDto.cancelFrame : 10;
            library.dodgeDuckRoot = ExtractRoot2D(dodgeDuckDto?.root);
            library.dodgeDuckAlt = GetSaved(savedClips, CharacterClipId.DodgeDuckAlt);
            library.dodgeDuckAltMirror = GetSaved(savedClips, CharacterClipId.DodgeDuckAltMirror);
            library.dodgeDuckAltLastFrame = dodgeDuckAltDto != null && dodgeDuckAltDto.lastFrame > 0 ? dodgeDuckAltDto.lastFrame : 78;
            library.dodgeDuckAltCancelFrame = dodgeDuckAltDto != null && dodgeDuckAltDto.cancelFrame > 0 ? dodgeDuckAltDto.cancelFrame : 10;
            library.dodgeDuckAltRoot = ExtractRoot2D(dodgeDuckAltDto?.root);
            library.dodgeSkid = GetSaved(savedClips, CharacterClipId.DodgeSkid);
            library.dodgeSkidMirror = GetSaved(savedClips, CharacterClipId.DodgeSkidMirror);
            library.dodgeSkidLastFrame = dodgeSkidDto != null && dodgeSkidDto.lastFrame > 0 ? dodgeSkidDto.lastFrame : 78;
            library.dodgeSkidCancelFrame = dodgeSkidDto != null && dodgeSkidDto.cancelFrame > 0 ? dodgeSkidDto.cancelFrame : 10;
            library.dodgeSkidRoot = ExtractRoot2D(dodgeSkidDto?.root);
            library.dodgeSkidAlt = GetSaved(savedClips, CharacterClipId.DodgeSkidAlt);
            library.dodgeSkidAltMirror = GetSaved(savedClips, CharacterClipId.DodgeSkidAltMirror);
            library.dodgeSkidAltLastFrame = dodgeSkidAltDto != null && dodgeSkidAltDto.lastFrame > 0 ? dodgeSkidAltDto.lastFrame : 78;
            library.dodgeSkidAltCancelFrame = dodgeSkidAltDto != null && dodgeSkidAltDto.cancelFrame > 0 ? dodgeSkidAltDto.cancelFrame : 10;
            library.dodgeSkidAltRoot = ExtractRoot2D(dodgeSkidAltDto?.root);
            library.dodgeSkidFwd = GetSaved(savedClips, CharacterClipId.DodgeSkidFwd);
            library.dodgeSkidFwdMirror = GetSaved(savedClips, CharacterClipId.DodgeSkidFwdMirror);
            library.dodgeSkidFwdLastFrame = dodgeSkidFwdDto != null && dodgeSkidFwdDto.lastFrame > 0 ? dodgeSkidFwdDto.lastFrame : 78;
            library.dodgeSkidFwdCancelFrame = dodgeSkidFwdDto != null && dodgeSkidFwdDto.cancelFrame > 0 ? dodgeSkidFwdDto.cancelFrame : 10;
            library.dodgeSkidFwdRoot = ExtractRoot2D(dodgeSkidFwdDto?.root);
            library.dodgeSkidBackDiag = GetSaved(savedClips, CharacterClipId.DodgeSkidBackDiag);
            library.dodgeSkidBackDiagMirror = GetSaved(savedClips, CharacterClipId.DodgeSkidBackDiagMirror);
            library.dodgeSkidBackDiagLastFrame = dodgeSkidBackDiagDto != null && dodgeSkidBackDiagDto.lastFrame > 0 ? dodgeSkidBackDiagDto.lastFrame : 78;
            library.dodgeSkidBackDiagCancelFrame = dodgeSkidBackDiagDto != null && dodgeSkidBackDiagDto.cancelFrame > 0 ? dodgeSkidBackDiagDto.cancelFrame : 10;
            library.dodgeSkidBackDiagRoot = ExtractRoot2D(dodgeSkidBackDiagDto?.root);
            library.dodgeMacaco = GetSaved(savedClips, CharacterClipId.DodgeMacaco);
            library.dodgeMacacoMirror = GetSaved(savedClips, CharacterClipId.DodgeMacacoMirror);
            library.dodgeMacacoLastFrame = dodgeMacacoDto != null && dodgeMacacoDto.lastFrame > 0 ? dodgeMacacoDto.lastFrame : 55;
            library.dodgeMacacoCancelFrame = dodgeMacacoDto != null && dodgeMacacoDto.cancelFrame > 0 ? dodgeMacacoDto.cancelFrame : 30;
            library.dodgeMacacoRoot = ExtractRoot2D(dodgeMacacoDto?.root);
            library.dodgeMacacoYawCurve = dodgeMacacoDto?.yawCurve ?? Array.Empty<float>();
            library.dodgeMacacoYawDeltaDeg = dodgeMacacoDto != null ? dodgeMacacoDto.yawDeltaDeg : 0f;
            library.lockDiveRoll = GetSaved(savedClips, CharacterClipId.LockDiveRoll);
            library.lockDiveRollLastFrame = lockDiveRollDto != null && lockDiveRollDto.lastFrame > 0 ? lockDiveRollDto.lastFrame : 63;
            library.lockDiveRollCancelFrame = lockDiveRollDto != null && lockDiveRollDto.cancelFrame > 0 ? lockDiveRollDto.cancelFrame : 50;
            library.lockDiveRollRoot = ExtractRoot2D(lockDiveRollDto?.root);
            library.lockDiveTwistFlip = GetSaved(savedClips, CharacterClipId.LockDiveTwistFlip);
            library.lockDiveTwistFlipLastFrame = lockDiveTwistFlipDto != null && lockDiveTwistFlipDto.lastFrame > 0 ? lockDiveTwistFlipDto.lastFrame : 53;
            library.lockDiveTwistFlipCancelFrame = lockDiveTwistFlipDto != null && lockDiveTwistFlipDto.cancelFrame > 0 ? lockDiveTwistFlipDto.cancelFrame : 39;
            library.lockDiveTwistFlipRoot = ExtractRoot2D(lockDiveTwistFlipDto?.root);
            library.lockPerfectJump = GetSaved(savedClips, CharacterClipId.LockPerfectJump);
            library.lockPerfectJumpLastFrame = lockPerfectJumpDto != null && lockPerfectJumpDto.lastFrame > 0 ? lockPerfectJumpDto.lastFrame : 51;
            library.lockPerfectJumpCancelFrame = lockPerfectJumpDto != null && lockPerfectJumpDto.cancelFrame > 0 ? lockPerfectJumpDto.cancelFrame : 37;
            library.lockAirCorkscrewStart = GetSaved(savedClips, CharacterClipId.LockAirCorkscrewStart);
            library.lockAirCorkscrewStartLastFrame = lockAirCorkscrewStartDto != null && lockAirCorkscrewStartDto.lastFrame > 0 ? lockAirCorkscrewStartDto.lastFrame : 13;
            library.lockAirCorkscrew = GetSaved(savedClips, CharacterClipId.LockAirCorkscrew);
            library.lockAirCorkscrewLastFrame = lockAirCorkscrewDto != null && lockAirCorkscrewDto.lastFrame > 0 ? lockAirCorkscrewDto.lastFrame : 12;
            library.lockAirCorkscrewCancelFrame = 0;
            library.lockAirCorkscrewRoot = ExtractRoot2D(lockAirCorkscrewDto?.root);
            library.lockAirCorkscrewLand = GetSaved(savedClips, CharacterClipId.LockAirCorkscrewLand);
            library.lockAirCorkscrewLandLastFrame = lockAirCorkscrewLandDto != null && lockAirCorkscrewLandDto.lastFrame > 0 ? lockAirCorkscrewLandDto.lastFrame : 34;
            library.lockAirCorkscrewLandTouchdownFrame = lockAirCorkscrewLandDto != null && lockAirCorkscrewLandDto.touchdownFrame > 0 ? lockAirCorkscrewLandDto.touchdownFrame : 14;
            library.lockAirCorkscrewLandCancelFrame = lockAirCorkscrewLandDto != null && lockAirCorkscrewLandDto.cancelFrame > 0 ? lockAirCorkscrewLandDto.cancelFrame : 23;
            library.lockAirEvade = GetSaved(savedClips, CharacterClipId.LockAirEvade);
            library.lockAirEvadeLastFrame = lockAirEvadeDto != null && lockAirEvadeDto.lastFrame > 0 ? lockAirEvadeDto.lastFrame : 46;
            library.lockAirEvadeCancelFrame = lockAirEvadeDto != null && lockAirEvadeDto.cancelFrame > 0 ? lockAirEvadeDto.cancelFrame : 34;
            library.lockAirEvadeRoot = ExtractRoot2D(lockAirEvadeDto?.root);
            library.perfectCounterThrow = GetSaved(savedClips, CharacterClipId.PerfectCounterThrow);
            library.perfectCounterThrowMirror = GetSaved(savedClips, CharacterClipId.PerfectCounterThrowMirror);
            library.perfectCounterThrowLastFrame = perfectCounterThrowDto != null && perfectCounterThrowDto.lastFrame > 0 ? perfectCounterThrowDto.lastFrame : 59;
            library.perfectCounterThrowCatchFrame = perfectCounterThrowDto != null && perfectCounterThrowDto.catchFrame > 0 ? perfectCounterThrowDto.catchFrame : 8;
            library.perfectCounterThrowReleaseFrame = perfectCounterThrowDto != null && perfectCounterThrowDto.releaseFrame > 0 ? perfectCounterThrowDto.releaseFrame : 36;
            library.perfectCounterThrowCancelFrame = perfectCounterThrowDto != null && perfectCounterThrowDto.cancelFrame > 0 ? perfectCounterThrowDto.cancelFrame : 50;
            library.perfectCounterThrowRoot = ExtractRoot2D(perfectCounterThrowDto?.root);
            library.perfectCounterSlip = GetSaved(savedClips, CharacterClipId.PerfectCounterSlip);
            library.perfectCounterSlipMirror = GetSaved(savedClips, CharacterClipId.PerfectCounterSlipMirror);
            library.perfectCounterSlipLastFrame = perfectCounterSlipDto != null && perfectCounterSlipDto.lastFrame > 0 ? perfectCounterSlipDto.lastFrame : 39;
            library.perfectCounterSlipCancelFrame = perfectCounterSlipDto != null && perfectCounterSlipDto.cancelFrame > 0 ? perfectCounterSlipDto.cancelFrame : 30;
            library.perfectCounterSlipRoot = ExtractRoot2D(perfectCounterSlipDto?.root);
            library.dodgeLimbo = GetSaved(savedClips, CharacterClipId.DodgeLimbo);
            library.dodgeLimboMirror = GetSaved(savedClips, CharacterClipId.DodgeLimboMirror);
            library.dodgeLimboLastFrame = dodgeLimboDto != null && dodgeLimboDto.lastFrame > 0 ? dodgeLimboDto.lastFrame : 78;
            library.dodgeLimboCancelFrame = dodgeLimboDto != null && dodgeLimboDto.cancelFrame > 0 ? dodgeLimboDto.cancelFrame : 10;
            library.dodgeLimboRoot = ExtractRoot2D(dodgeLimboDto?.root);
            library.blockCenter = GetSaved(savedClips, CharacterClipId.BlockCenter);
            library.blockCenterLastFrame = blockCenterDto != null && blockCenterDto.lastFrame > 0 ? blockCenterDto.lastFrame : 35;
            library.blockCenterCancelFrame = blockCenterDto != null && blockCenterDto.cancelFrame > 0 ? blockCenterDto.cancelFrame : 20;
            library.blockCenterRoot = ExtractRoot2D(blockCenterDto?.root);
            library.dodgeStep = GetSaved(savedClips, CharacterClipId.DodgeStep);
            library.dodgeStepMirror = GetSaved(savedClips, CharacterClipId.DodgeStepMirror);
            library.dodgeStepLastFrame = dodgeStepDto != null && dodgeStepDto.lastFrame > 0 ? dodgeStepDto.lastFrame : 78;
            library.dodgeStepCancelFrame = dodgeStepDto != null && dodgeStepDto.cancelFrame > 0 ? dodgeStepDto.cancelFrame : 10;
            library.dodgeStepRoot = ExtractRoot2D(dodgeStepDto?.root);
            library.dodgeStepBack = GetSaved(savedClips, CharacterClipId.DodgeStepBack);
            library.dodgeStepBackMirror = GetSaved(savedClips, CharacterClipId.DodgeStepBackMirror);
            library.dodgeStepBackLastFrame = dodgeStepBackDto != null && dodgeStepBackDto.lastFrame > 0 ? dodgeStepBackDto.lastFrame : 38;
            library.dodgeStepBackCancelFrame = dodgeStepBackDto != null && dodgeStepBackDto.cancelFrame > 0 ? dodgeStepBackDto.cancelFrame : 18;
            library.dodgeStepBackRoot = ExtractRoot2D(dodgeStepBackDto?.root);
            library.dodgeStepFwd = GetSaved(savedClips, CharacterClipId.DodgeStepFwd);
            library.dodgeStepFwdMirror = GetSaved(savedClips, CharacterClipId.DodgeStepFwdMirror);
            library.dodgeStepFwdLastFrame = dodgeStepFwdDto != null && dodgeStepFwdDto.lastFrame > 0 ? dodgeStepFwdDto.lastFrame : 38;
            library.dodgeStepFwdCancelFrame = dodgeStepFwdDto != null && dodgeStepFwdDto.cancelFrame > 0 ? dodgeStepFwdDto.cancelFrame : 18;
            library.dodgeStepFwdRoot = ExtractRoot2D(dodgeStepFwdDto?.root);
            library.dodgeStepFreeFwd = GetSaved(savedClips, CharacterClipId.DodgeStepFreeFwd);
            library.dodgeStepFreeFwdLastFrame = dodgeStepFreeFwdDto != null && dodgeStepFreeFwdDto.lastFrame > 0 ? dodgeStepFreeFwdDto.lastFrame : 38;
            library.dodgeStepFreeFwdCancelFrame = dodgeStepFreeFwdDto != null && dodgeStepFreeFwdDto.cancelFrame > 0 ? dodgeStepFreeFwdDto.cancelFrame : 18;
            library.dodgeStepFreeFwdRoot = ExtractRoot2D(dodgeStepFreeFwdDto?.root);
            library.dodgeStepLeft = GetSaved(savedClips, CharacterClipId.DodgeStepLeft);
            library.dodgeStepRight = GetSaved(savedClips, CharacterClipId.DodgeStepRight);
            library.dodgeStepLeftLastFrame = dodgeStepLeftDto != null && dodgeStepLeftDto.lastFrame > 0 ? dodgeStepLeftDto.lastFrame : 38;
            library.dodgeStepLeftCancelFrame = dodgeStepLeftDto != null && dodgeStepLeftDto.cancelFrame > 0 ? dodgeStepLeftDto.cancelFrame : 18;
            library.dodgeStepLeftRoot = ExtractRoot2D(dodgeStepLeftDto?.root);
            library.dodgeStepFwdDiag = GetSaved(savedClips, CharacterClipId.DodgeStepFwdDiag);
            library.dodgeStepFwdDiagMirror = GetSaved(savedClips, CharacterClipId.DodgeStepFwdDiagMirror);
            library.dodgeStepFwdDiagLastFrame = dodgeStepFwdDiagDto != null && dodgeStepFwdDiagDto.lastFrame > 0 ? dodgeStepFwdDiagDto.lastFrame : 38;
            library.dodgeStepFwdDiagCancelFrame = dodgeStepFwdDiagDto != null && dodgeStepFwdDiagDto.cancelFrame > 0 ? dodgeStepFwdDiagDto.cancelFrame : 18;
            library.dodgeStepFwdDiagRoot = ExtractRoot2D(dodgeStepFwdDiagDto?.root);

            library.poseSamples = poseTables;
            library.InvalidateCache();
            EditorUtility.SetDirty(library);

            // 8. Ensure DefaultCharacterLocomotionConfig.asset exists (preserve user edits if already created)
            CharacterLocomotionConfig locoConfig = AssetDatabase.LoadAssetAtPath<CharacterLocomotionConfig>(ConfigAssetPath);
            if (locoConfig == null)
            {
                locoConfig = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
                AssetDatabase.CreateAsset(locoConfig, ConfigAssetPath);
                EditorUtility.SetDirty(locoConfig);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (wireScene)
            {
                WireIntoSampleScene(locoConfig, library, saveScene);
            }

            Debug.Log($"[NikoJsonClipImporter] Imported {savedClips.Count} native Generic .anim clips into {AnimationsDir}, built {LibraryAssetPath}, and configured {ConfigAssetPath}.");
        }

        private static void EnsureGenericBodyRigAndPrefab()
        {
            ModelImporter importer = AssetImporter.GetAtPath(BodyFbxPath) as ModelImporter;
            if (importer != null)
            {
                if (importer.animationType != ModelImporterAnimationType.Generic ||
                    importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
                {
                    importer.animationType = ModelImporterAnimationType.Generic;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    importer.SaveAndReimport();
                }
            }

            Avatar genericAvatar = null;
            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(BodyFbxPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Avatar av)
                {
                    genericAvatar = av;
                    break;
                }
            }

            if (genericAvatar == null || !File.Exists(NikoPrefabPath))
            {
                return;
            }

            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(NikoPrefabPath);
            try
            {
                Animator anim = prefabRoot.GetComponent<Animator>();
                if (anim == null) anim = prefabRoot.AddComponent<Animator>();
                bool changed = anim.avatar != genericAvatar ||
                               anim.runtimeAnimatorController != null ||
                               anim.applyRootMotion ||
                               anim.cullingMode != AnimatorCullingMode.AlwaysAnimate;
                if (changed)
                {
                    anim.avatar = genericAvatar;
                    anim.runtimeAnimatorController = null;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, NikoPrefabPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
        }

        private static UnityRigRestPose CaptureUnityRestPoseFromPrefab()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(NikoPrefabPath);
            if (prefab == null) return null;

            GameObject instance = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            if (instance == null) return null;

            try
            {
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                instance.transform.localScale = Vector3.one;

                Animator anim = instance.GetComponent<Animator>() ?? instance.GetComponentInChildren<Animator>(true);
                Transform animRoot = anim != null ? anim.transform : instance.transform;
                Transform armature = instance.transform.Find("Armature") ?? instance.transform;

                UnityRigRestPose pose = new();
                Transform[] all = armature.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < all.Length; i++)
                {
                    Transform t = all[i];
                    if (t == null || t == armature || t.name == "Niko_Hair" || t.name.StartsWith("Cape"))
                    {
                        continue;
                    }

                    if (!pose.Bones.ContainsKey(t.name))
                    {
                        pose.Bones.Add(t.name, new UnityBoneRestInfo
                        {
                            Name = t.name,
                            ParentName = t.parent != null && t.parent != armature ? t.parent.name : string.Empty,
                            RelativePath = AnimationUtility.CalculateTransformPath(t, animRoot),
                            RestWorldRot = NormalizeQuat(t.rotation),
                            RestLocalRot = NormalizeQuat(t.localRotation),
                        });
                    }

                    if (t.name == "Hips" && t.parent != null)
                    {
                        pose.HipsWorldRestPos = t.position;
                        pose.HipsParentWorldToLocal = t.parent.worldToLocalMatrix;
                        pose.ArmatureWorldRestRot = NormalizeQuat(t.parent.rotation);
                    }
                }

                return pose;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static ConvertedClipData ConvertClip(
            CharacterClipId clipId,
            string assetFileName,
            ClipFileDto dto,
            bool loop,
            bool mirror,
            float scaleFactor,
            Vector3 gltfRestHipPos,
            List<string> topoOrder,
            Dictionary<string, string> gltfParents,
            Dictionary<string, Quaternion> gltfRestLocalQ,
            Dictionary<string, Quaternion> gltfRestWorldQ,
            UnityRigRestPose unityRest)
        {
            ConvertedClipData result = new()
            {
                ClipId = clipId,
                AssetFileName = assetFileName,
                Duration = dto.duration > 1e-4f ? dto.duration : 1f,
                FrameRate = (clipId == CharacterClipId.LowKick || clipId == CharacterClipId.HighKick) && dto.fps > 0f ? dto.fps : 60f,
                Loop = loop,
            };

            Dictionary<string, BoneTrackDto> srcTrackByBone = new();
            float[] masterTimes = dto.times;
            if (dto.bones != null)
            {
                for (int i = 0; i < dto.bones.Length; i++)
                {
                    BoneTrackDto bt = dto.bones[i];
                    if (bt == null || string.IsNullOrEmpty(bt.name)) continue;
                    srcTrackByBone[bt.name] = bt;
                    if ((masterTimes == null || masterTimes.Length == 0) && bt.times != null && bt.times.Length > 0)
                    {
                        masterTimes = bt.times;
                    }
                }
            }

            if (masterTimes == null || masterTimes.Length == 0)
            {
                masterTimes = new[] { 0f, result.Duration };
            }

            int frameCount = masterTimes.Length;

            // Determine which bones are animated (including mirrored partners when mirroring)
            HashSet<string> animatedBones = new();
            foreach (string name in srcTrackByBone.Keys)
            {
                if (unityRest.Bones.ContainsKey(name))
                {
                    animatedBones.Add(name);
                }
                if (mirror)
                {
                    string partner = SwapLeftRightBoneName(name);
                    if (unityRest.Bones.ContainsKey(partner))
                    {
                        animatedBones.Add(partner);
                    }
                }
            }

            // Allocate output tracks
            foreach (string boneName in topoOrder)
            {
                if (!animatedBones.Contains(boneName)) continue;
                if (!unityRest.Bones.TryGetValue(boneName, out UnityBoneRestInfo uInfo)) continue;

                ConvertedTrack track = new()
                {
                    BoneName = boneName,
                    RelativePath = uInfo.RelativePath,
                    Times = (float[])masterTimes.Clone(),
                    LocalQuats = new Quaternion[frameCount],
                };
                result.BoneTracks.Add(track);
                result.TrackMap[boneName] = track;
            }

            // Compute FK + world-delta + optional sagittal mirror + Unity conversion per frame
            Dictionary<string, Quaternion> gltfWorldPoseQ = new(topoOrder.Count);
            Dictionary<string, Quaternion> gltfWorldDelta = new(topoOrder.Count);
            Dictionary<string, Quaternion> unityWorldPoseQ = new(topoOrder.Count);

            for (int f = 0; f < frameCount; f++)
            {
                float t = masterTimes[f];
                gltfWorldPoseQ.Clear();
                gltfWorldDelta.Clear();
                unityWorldPoseQ.Clear();

                // Step A: glTF FK world pose and world delta for all 65 bones
                for (int b = 0; b < topoOrder.Count; b++)
                {
                    string name = topoOrder[b];
                    string parent = gltfParents[name];
                    Quaternion localQ = gltfRestLocalQ[name];

                    if (srcTrackByBone.TryGetValue(name, out BoneTrackDto bt) && bt.q != null && bt.q.Length >= 4)
                    {
                        float[] bTimes = (bt.times != null && bt.times.Length > 0) ? bt.times : masterTimes;
                        localQ = SampleQuatTrack(bTimes, bt.q, t, f);
                    }

                    Quaternion parentWorld = !string.IsNullOrEmpty(parent) && gltfWorldPoseQ.TryGetValue(parent, out Quaternion pw)
                        ? pw
                        : Quaternion.identity;
                    Quaternion worldQ = NormalizeQuat(parentWorld * localQ);
                    gltfWorldPoseQ[name] = worldQ;
                    gltfWorldDelta[name] = NormalizeQuat(worldQ * Quaternion.Inverse(gltfRestWorldQ[name]));
                }

                // Step B: Convert each bone's world delta (mirrored if requested) into Unity world & local rotation
                for (int b = 0; b < topoOrder.Count; b++)
                {
                    string name = topoOrder[b];
                    if (!unityRest.Bones.TryGetValue(name, out UnityBoneRestInfo uInfo)) continue;

                    Quaternion deltaGltf;
                    if (mirror)
                    {
                        string partner = SwapLeftRightBoneName(name);
                        Quaternion partnerDelta = gltfWorldDelta.TryGetValue(partner, out Quaternion pd)
                            ? pd
                            : Quaternion.identity;
                        deltaGltf = MirrorGltfWorldDelta(partnerDelta);
                    }
                    else
                    {
                        deltaGltf = gltfWorldDelta[name];
                    }

                    Quaternion deltaUnity = GltfWorldDeltaToUnity(deltaGltf);
                    Quaternion uWorldPose = NormalizeQuat(deltaUnity * uInfo.RestWorldRot);
                    unityWorldPoseQ[name] = uWorldPose;

                    if (result.TrackMap.TryGetValue(name, out ConvertedTrack outTrack))
                    {
                        Quaternion parentUnityWorld = !string.IsNullOrEmpty(uInfo.ParentName) &&
                                                      unityWorldPoseQ.TryGetValue(uInfo.ParentName, out Quaternion puw)
                            ? puw
                            : unityRest.ArmatureWorldRestRot;
                        Quaternion uLocal = NormalizeQuat(Quaternion.Inverse(parentUnityWorld) * uWorldPose);

                        // Per-track sign continuity
                        if (f > 0 && Quaternion.Dot(uLocal, outTrack.LocalQuats[f - 1]) < 0f)
                        {
                            uLocal = new Quaternion(-uLocal.x, -uLocal.y, -uLocal.z, -uLocal.w);
                        }
                        outTrack.LocalQuats[f] = uLocal;
                    }
                }
            }

            // Step C: Convert Hips position track
            if (srcTrackByBone.TryGetValue("Hips", out BoneTrackDto hipsDto) &&
                hipsDto.pos != null && hipsDto.pos.Length >= 3 &&
                unityRest.Bones.TryGetValue("Hips", out UnityBoneRestInfo hipsRestInfo))
            {
                float[] pTimes = (hipsDto.posTimes != null && hipsDto.posTimes.Length > 0)
                    ? hipsDto.posTimes
                    : ((hipsDto.times != null && hipsDto.times.Length > 0) ? hipsDto.times : masterTimes);
                int pCount = Mathf.Min(pTimes.Length, hipsDto.pos.Length / 3);
                result.HipsRelativePath = hipsRestInfo.RelativePath;
                result.HipsPosTimes = new float[pCount];
                result.HipsLocalPositions = new Vector3[pCount];

                for (int i = 0; i < pCount; i++)
                {
                    result.HipsPosTimes[i] = pTimes[i];
                    Vector3 pGltf = new(hipsDto.pos[i * 3], hipsDto.pos[i * 3 + 1], hipsDto.pos[i * 3 + 2]);
                    Vector3 dpGltf = pGltf - gltfRestHipPos;
                    if (mirror)
                    {
                        dpGltf.z = -dpGltf.z;
                    }

                    Vector3 deltaUnityWorld = GltfHipDeltaToUnityWorld(dpGltf, scaleFactor);
                    Vector3 hipsUnityWorld = unityRest.HipsWorldRestPos + deltaUnityWorld;
                    result.HipsLocalPositions[i] = unityRest.HipsParentWorldToLocal.MultiplyPoint3x4(hipsUnityWorld);
                }
            }

            return result;
        }

        private static void MatchHemispherePair(
            Dictionary<CharacterClipId, ConvertedClipData> clips,
            CharacterClipId targetId,
            CharacterClipId referenceId)
        {
            if (!clips.TryGetValue(targetId, out ConvertedClipData target)) return;
            if (!clips.TryGetValue(referenceId, out ConvertedClipData reference)) return;

            const int samples = 8;
            for (int i = 0; i < target.BoneTracks.Count; i++)
            {
                ConvertedTrack track = target.BoneTracks[i];
                if (!reference.TrackMap.TryGetValue(track.BoneName, out ConvertedTrack refTrack)) continue;
                if (track.LocalQuats.Length == 0 || refTrack.LocalQuats.Length == 0) continue;

                Quaternion refQ = refTrack.LocalQuats[0];
                int neg = 0;
                int pos = 0;
                for (int s = 0; s < samples; s++)
                {
                    float u = s / (float)samples;
                    int idx = Mathf.Clamp(Mathf.RoundToInt(u * (track.LocalQuats.Length - 1)), 0, track.LocalQuats.Length - 1);
                    if (Quaternion.Dot(track.LocalQuats[idx], refQ) < 0f) neg++;
                    else pos++;
                }

                if (neg > pos)
                {
                    for (int k = 0; k < track.LocalQuats.Length; k++)
                    {
                        Quaternion q = track.LocalQuats[k];
                        track.LocalQuats[k] = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                    }
                }
            }
        }

        private static AnimationClip WriteAnimationClipAsset(ConvertedClipData data)
        {
            AnimationClip tempClip = new()
            {
                name = data.AssetFileName,
                frameRate = data.FrameRate,
                legacy = false,
            };

            for (int i = 0; i < data.BoneTracks.Count; i++)
            {
                ConvertedTrack t = data.BoneTracks[i];
                int n = t.Times.Length;
                Keyframe[] kx = new Keyframe[n];
                Keyframe[] ky = new Keyframe[n];
                Keyframe[] kz = new Keyframe[n];
                Keyframe[] kw = new Keyframe[n];

                for (int f = 0; f < n; f++)
                {
                    float time = t.Times[f];
                    Quaternion q = t.LocalQuats[f];
                    kx[f] = new Keyframe(time, q.x);
                    ky[f] = new Keyframe(time, q.y);
                    kz[f] = new Keyframe(time, q.z);
                    kw[f] = new Keyframe(time, q.w);
                }

                SetLinearCurve(tempClip, t.RelativePath, "m_LocalRotation.x", kx);
                SetLinearCurve(tempClip, t.RelativePath, "m_LocalRotation.y", ky);
                SetLinearCurve(tempClip, t.RelativePath, "m_LocalRotation.z", kz);
                SetLinearCurve(tempClip, t.RelativePath, "m_LocalRotation.w", kw);
            }

            if (data.HipsPosTimes != null && data.HipsPosTimes.Length > 0 && !string.IsNullOrEmpty(data.HipsRelativePath))
            {
                int n = data.HipsPosTimes.Length;
                Keyframe[] px = new Keyframe[n];
                Keyframe[] py = new Keyframe[n];
                Keyframe[] pz = new Keyframe[n];

                for (int f = 0; f < n; f++)
                {
                    float time = data.HipsPosTimes[f];
                    Vector3 p = data.HipsLocalPositions[f];
                    px[f] = new Keyframe(time, p.x);
                    py[f] = new Keyframe(time, p.y);
                    pz[f] = new Keyframe(time, p.z);
                }

                SetLinearCurve(tempClip, data.HipsRelativePath, "m_LocalPosition.x", px);
                SetLinearCurve(tempClip, data.HipsRelativePath, "m_LocalPosition.y", py);
                SetLinearCurve(tempClip, data.HipsRelativePath, "m_LocalPosition.z", pz);
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(tempClip);
            settings.loopTime = data.Loop;
            settings.stopTime = data.Duration;
            AnimationUtility.SetAnimationClipSettings(tempClip, settings);

            string assetPath = $"{AnimationsDir}/{data.AssetFileName}.anim";
            AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(tempClip, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(tempClip);
                return existing;
            }

            AssetDatabase.CreateAsset(tempClip, assetPath);
            return tempClip;
        }

        private static void SetLinearCurve(AnimationClip clip, string relativePath, string propertyName, Keyframe[] keys)
        {
            AnimationCurve curve = new(keys);
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }

            EditorCurveBinding binding = EditorCurveBinding.FloatCurve(relativePath, typeof(Transform), propertyName);
            AnimationUtility.SetEditorCurve(clip, binding, curve);
        }

        private static ClipPoseSamples BakePoseSamples(ConvertedClipData data)
        {
            string[] matchNames = CharacterAnimationLibrary.MatchBoneNames;
            int matchCount = matchNames.Length;

            ClipPoseSamples table = new()
            {
                clipId = data.ClipId,
                duration = data.Duration,
                sampleCount = PoseMatchSampleCount,
                matchQuats = new Quaternion[PoseMatchSampleCount * matchCount],
                hipsPositions = new Vector3[PoseMatchSampleCount],
            };

            for (int s = 0; s < PoseMatchSampleCount; s++)
            {
                float t = (s / (float)PoseMatchSampleCount) * data.Duration;
                int baseIdx = s * matchCount;
                for (int b = 0; b < matchCount; b++)
                {
                    if (data.TrackMap.TryGetValue(matchNames[b], out ConvertedTrack track))
                    {
                        table.matchQuats[baseIdx + b] = EvaluateTrackQuat(track, t);
                    }
                    else
                    {
                        table.matchQuats[baseIdx + b] = Quaternion.identity;
                    }
                }

                table.hipsPositions[s] = EvaluateHipsPos(data, t);
            }

            // Exact end-frame all-bone snapshot for PoseInertiaBridge.CaptureClipEnd
            int boneCount = data.BoneTracks.Count;
            table.endBoneNames = new string[boneCount];
            table.endBoneQuats = new Quaternion[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                ConvertedTrack track = data.BoneTracks[i];
                table.endBoneNames[i] = track.BoneName;
                table.endBoneQuats[i] = track.LocalQuats[track.LocalQuats.Length - 1];
            }

            table.endHipsPos = (data.HipsLocalPositions != null && data.HipsLocalPositions.Length > 0)
                ? data.HipsLocalPositions[data.HipsLocalPositions.Length - 1]
                : Vector3.zero;

            return table;
        }

        private static void WireIntoSampleScene(CharacterLocomotionConfig locoConfig, CharacterAnimationLibrary library, bool saveScene)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || activeScene.path != SampleScenePath)
            {
                if (File.Exists(SampleScenePath) && !EditorSceneManager.GetActiveScene().isDirty)
                {
                    activeScene = EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
                }
                else
                {
                    Debug.LogWarning("[NikoJsonClipImporter] SampleScene is not active (or current scene is dirty); skipped scene wiring.");
                    return;
                }
            }

            GameObject player = GameObject.Find("Player");
            if (player == null)
            {
                Debug.LogWarning("[NikoJsonClipImporter] Could not find 'Player' GameObject in SampleScene.");
                return;
            }

            CharacterLocomotionController loco = player.GetComponent<CharacterLocomotionController>();
            if (loco == null)
            {
                loco = player.AddComponent<CharacterLocomotionController>();
            }

            CharacterRigController rig = player.GetComponentInChildren<CharacterRigController>(true);
            Animator nikoAnimator = rig != null ? rig.GetComponent<Animator>() : null;
            if (nikoAnimator != null)
            {
                nikoAnimator.runtimeAnimatorController = null;
                nikoAnimator.applyRootMotion = false;
                nikoAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                EditorUtility.SetDirty(nikoAnimator);
            }

            CameraTargeting targeting = player.GetComponent<CameraTargeting>();
            CameraImpulseFeedback impulse = UnityEngine.Object.FindAnyObjectByType<CameraImpulseFeedback>();
            loco.Configure(locoConfig, library, rig, nikoAnimator, targeting, impulse);
            EditorUtility.SetDirty(loco);

            CharacterController cc = player.GetComponent<CharacterController>();
            if (cc != null)
            {
                cc.height = 2.15f;
                cc.radius = 0.38f;
                cc.skinWidth = 0.02f;
                cc.center = new Vector3(0f, 1.075f + cc.skinWidth, 0f);
                cc.stepOffset = 0.45f;
                cc.minMoveDistance = 0f;
                EditorUtility.SetDirty(cc);
            }

            if (player.GetComponent<FootDustVfx>() == null)
            {
                player.AddComponent<FootDustVfx>();
            }
            if (player.GetComponent<SprintWindTearVfx>() == null)
            {
                player.AddComponent<SprintWindTearVfx>();
            }

            AnimatorLocomotionBridge legacyAnim = player.GetComponent<AnimatorLocomotionBridge>();
            if (legacyAnim != null && legacyAnim.enabled)
            {
                legacyAnim.enabled = false;
                EditorUtility.SetDirty(legacyAnim);
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            if (saveScene)
            {
                EditorSceneManager.SaveScene(activeScene);
            }
        }

        #region Helpers

        private static ClipFileDto LoadClipDto(string dir, string fileName)
        {
            string path = Path.Combine(dir, fileName);
            if (!File.Exists(path)) return null;
            return JsonUtility.FromJson<ClipFileDto>(File.ReadAllText(path));
        }

        private static ClipFileDto FindLockClip(LockOnFileDto file, string clipName)
        {
            if (file?.clips == null) return null;
            for (int i = 0; i < file.clips.Length; i++)
            {
                if (file.clips[i] != null && file.clips[i].name == clipName)
                {
                    return file.clips[i];
                }
            }
            return null;
        }

        private static AnimationClip GetSaved(Dictionary<CharacterClipId, AnimationClip> map, CharacterClipId id)
        {
            return map.TryGetValue(id, out AnimationClip clip) ? clip : null;
        }

        private static GroundKickClipData BuildGroundKick(AnimationClip clip, ClipFileDto dto)
        {
            if (clip == null || dto?.times == null || dto.contactFrame < 0 ||
                dto.contactFrame >= dto.times.Length || dto.contactLocalOffset?.Length != 3)
            {
                return new GroundKickClipData();
            }

            float chainTime = dto.cancelFrame > 0 && dto.cancelFrame < dto.times.Length
                ? dto.times[dto.cancelFrame]
                : clip.length;

            return new GroundKickClipData
            {
                clip = clip,
                contactTime = dto.times[dto.contactFrame],
                chainTime = chainTime,
                contactLocalOffset = new Vector3(
                    dto.contactLocalOffset[0], dto.contactLocalOffset[1], dto.contactLocalOffset[2]),
                root = ExtractRoot2D(dto.root),
            };
        }

        private static Vector2[] ExtractRoot2D(float[] raw)
        {
            if (raw == null || raw.Length < 2) return Array.Empty<Vector2>();
            int count = raw.Length / 2;
            Vector2[] result = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = new Vector2(raw[i * 2], raw[i * 2 + 1]);
            }
            return result;
        }

        private static float[] ExtractRootUp3D(float[] raw, out float maxVal)
        {
            maxVal = 0f;
            if (raw == null || raw.Length < 3) return Array.Empty<float>();
            int count = raw.Length / 3;
            float[] result = new float[count];
            for (int i = 0; i < count; i++)
            {
                float up = raw[i * 3 + 2];
                result[i] = up;
                if (up > maxVal) maxVal = up;
            }
            return result;
        }

        private static Quaternion SampleQuatTrack(float[] times, float[] qVals, float t, int hintIndex)
        {
            int count = Mathf.Min(times.Length, qVals.Length / 4);
            if (count <= 0) return Quaternion.identity;
            if (hintIndex >= 0 && hintIndex < count && Mathf.Abs(times[hintIndex] - t) < 1e-4f)
            {
                return ReadQuat(qVals, hintIndex);
            }

            if (t <= times[0]) return ReadQuat(qVals, 0);
            if (t >= times[count - 1]) return ReadQuat(qVals, count - 1);

            int i0 = 0;
            while (i0 < count - 2 && times[i0 + 1] < t) i0++;
            int i1 = i0 + 1;
            float span = Mathf.Max(1e-6f, times[i1] - times[i0]);
            float u = Mathf.Clamp01((t - times[i0]) / span);
            return Quaternion.Slerp(ReadQuat(qVals, i0), ReadQuat(qVals, i1), u);
        }

        private static Quaternion ReadQuat(float[] vals, int index)
        {
            int o = index * 4;
            return NormalizeQuat(new Quaternion(vals[o], vals[o + 1], vals[o + 2], vals[o + 3]));
        }

        private static Quaternion EvaluateTrackQuat(ConvertedTrack track, float t)
        {
            int n = track.Times.Length;
            if (n == 0) return Quaternion.identity;
            if (n == 1 || t <= track.Times[0]) return track.LocalQuats[0];
            if (t >= track.Times[n - 1]) return track.LocalQuats[n - 1];

            int i0 = 0;
            while (i0 < n - 2 && track.Times[i0 + 1] < t) i0++;
            float span = Mathf.Max(1e-6f, track.Times[i0 + 1] - track.Times[i0]);
            float u = Mathf.Clamp01((t - track.Times[i0]) / span);
            return Quaternion.Slerp(track.LocalQuats[i0], track.LocalQuats[i0 + 1], u);
        }

        private static Vector3 EvaluateHipsPos(ConvertedClipData data, float t)
        {
            if (data.HipsPosTimes == null || data.HipsPosTimes.Length == 0) return Vector3.zero;
            int n = data.HipsPosTimes.Length;
            if (n == 1 || t <= data.HipsPosTimes[0]) return data.HipsLocalPositions[0];
            if (t >= data.HipsPosTimes[n - 1]) return data.HipsLocalPositions[n - 1];

            int i0 = 0;
            while (i0 < n - 2 && data.HipsPosTimes[i0 + 1] < t) i0++;
            float span = Mathf.Max(1e-6f, data.HipsPosTimes[i0 + 1] - data.HipsPosTimes[i0]);
            float u = Mathf.Clamp01((t - data.HipsPosTimes[i0]) / span);
            return Vector3.Lerp(data.HipsLocalPositions[i0], data.HipsLocalPositions[i0 + 1], u);
        }

        private static Quaternion NormalizeQuat(Quaternion q)
        {
            float len = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (len < 1e-6f) return Quaternion.identity;
            float inv = 1f / len;
            return new Quaternion(q.x * inv, q.y * inv, q.z * inv, q.w * inv);
        }

        private static T LoadOrCreateAsset<T>(string path) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            T created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        #endregion
    }
}
