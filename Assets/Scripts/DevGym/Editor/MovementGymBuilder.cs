using System;
using System.Collections.Generic;
using System.IO;
using EtherealStar.Boss.Editor;
using EtherealStar.Character;
using EtherealStar.Locomotion;
using PixelPass.World;
using EtherealStar.Vfx;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using EtherealStar.CameraRig;

namespace EtherealStar.DevGym.Editor
{
    /// <summary>
    /// Builds a dedicated, native Unity Movement Animation Developer Gym scene
    /// (Assets/Scenes/MovementGym.unity) faithfully matching RigelFrix.github.io's
    /// world-dev-map.js layout, screen orientation, Unreal-style graybox PBR materials,
    /// camera bounds/clipping, Training Dummy, and Dev Arena HUD.
    ///
    /// Coordinate parity: Three.js RH (x_t, y_t, z_t) under camYaw=45 deg maps to Unity LH
    /// (x_u, y_u, z_u) = (z_t, y_t, x_t) under RigelFrix Unity yaw=225 deg, preserving exact
    /// screen-left (Drop Towers), screen-right (Wave/Stairs/Slalom), screen-up (Parkour/Boss),
    /// screen-down (Sprint Runway), right-side-up floor decals, and shadow directions.
    /// </summary>
    [InitializeOnLoad]
    public static class MovementGymBuilder
    {
        private const string GymScenePath = "Assets/Scenes/MovementGym.unity";
        private const string GymRootDir = "Assets/DevGym";
        private const string TexturesDir = GymRootDir + "/Textures";
        private const string MaterialsDir = GymRootDir + "/Materials";
        private const string MeshesDir = GymRootDir + "/Meshes";
        private const string GymCameraSettingsPath = GymRootDir + "/MovementGymCameraSettings.asset";
        private const string VersionMarkerPath = GymRootDir + "/.gym-version";
        private const string CurrentGymVersion = "2";

        private const string NikoPrefabPath = "Assets/Characters/Niko/Prefabs/Niko.prefab";
        private const string LightingRigPrefabPath = "Assets/Prefabs/Lighting/RigelFrixLightingRig.prefab";
        private const string VolumeProfilePath = "Assets/Settings/SampleSceneProfile.asset";
        private const string DefaultCameraSettingsPath = "Assets/Settings/Camera/DefaultCameraSettings.asset";
        private const string LocoConfigPath = "Assets/Settings/Locomotion/DefaultCharacterLocomotionConfig.asset";
        private const string AnimLibraryPath = "Assets/Characters/Niko/NikoAnimationLibrary.asset";

        private const float ArenaSize = 180f;

        // Exact floor decal rotation so Texture +U aligns with Three.js +X (+Z_unity) and +V aligns with Three.js -Z (-X_unity).
        private static readonly Quaternion FloorDecalRotation = Quaternion.Euler(90f, -90f, 0f);

        private sealed class GymPalette
        {
            public Texture2D GridTex;
            public Material Floor;
            public Material GridWhite;
            public Material GridWarm;
            public Material GridCool;
            public Material GridMint;
            public Material GridAmber;
            public Material Graybox;
            public Material DarkBox;
            public Material Wall;
            public Material Cobalt;
            public Material Amber;
            public Material Coral;
            public Material Emerald;
            public Material BlueCube;
            public Material PylonOrange;
            public Material PylonWhite;

            public Material Wood;
            public Material WoodDeep;
            public Material Mail;
            public Material Helm;
            public Material ArmLeather;
            public Material VisorSlit;

            public Material DecalCompass;
            public Material DecalBossRing;
            public Material DecalBullseye;
            public Material DecalRunway;
            public Material DecalSlalom;
            public Material DecalBorderRed;
            public Material DecalBorderEmerald;
            public Material DecalBorderBlue;
        }

        private const string SessionVerifiedKey = "MovementGymBuilder.VerifiedV2";

        static MovementGymBuilder()
        {
            if (SessionState.GetBool(SessionVerifiedKey, false) && File.Exists(GymScenePath))
            {
                return;
            }
            EditorApplication.delayCall += TryAutoBootstrapOnce;
        }

        /// <summary>
        /// Exact screen-preserving coordinate mapping from Three.js RH world-dev-map.js (x, y, z)
        /// into Unity LH under RigelFrix default camera yaw = 225 deg: (x_u, y_u, z_u) = (z_t, y_t, x_t).
        /// </summary>
        public static Vector3 ThreeToUnity(float xThree, float yThree, float zThree)
        {
            return new Vector3(zThree, yThree, xThree);
        }

        private static void TryAutoBootstrapOnce()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            bool upToDate = File.Exists(GymScenePath) &&
                            File.Exists(VersionMarkerPath) &&
                            File.ReadAllText(VersionMarkerPath).Trim() == CurrentGymVersion;
            if (upToDate)
            {
                SessionState.SetBool(SessionVerifiedKey, true);
                return;
            }

            if (!File.Exists(NikoPrefabPath) || !File.Exists(LightingRigPrefabPath) || !File.Exists(AnimLibraryPath))
            {
                return;
            }

            Scene active = SceneManager.GetActiveScene();
            bool gymIsActive = active.IsValid() &&
                               string.Equals(active.path, GymScenePath, StringComparison.OrdinalIgnoreCase);
            if (gymIsActive && active.isDirty)
            {
                // Never overwrite unsaved manual edits automatically
                return;
            }

            BuildMovementGymInternal(openAfterBuild: gymIsActive);
        }

        [MenuItem("Tools/Ethereal Star/Build & Open Movement Gym Scene")]
        public static void BuildAndOpenGymMenu()
        {
            BuildMovementGymInternal(openAfterBuild: true);
        }

        [MenuItem("Tools/Ethereal Star/Rebuild Movement Gym Scene (Background)")]
        public static void RebuildGymBackgroundMenu()
        {
            BuildMovementGymInternal(openAfterBuild: false);
        }

        private static void BuildMovementGymInternal(bool openAfterBuild)
        {
            EnsureFolder("Assets/Scenes");
            EnsureFolder(GymRootDir);
            EnsureFolder(TexturesDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(MeshesDir);

            GymPalette palette = BuildGymAssets();
            CameraRigSettings gymCamSettings = EnsureGymCameraSettings();

            Scene previousActive = SceneManager.GetActiveScene();
            bool openAdditive = !openAfterBuild && previousActive.IsValid();

            if (openAfterBuild && previousActive.IsValid() && previousActive.isDirty)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    return;
                }
            }

            Scene gymScene = openAdditive
                ? EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            SceneManager.SetActiveScene(gymScene);

            try
            {
                PopulateScene(palette, gymCamSettings);
                EditorSceneManager.SaveScene(gymScene, GymScenePath);
                EnsureSceneInBuildSettings(GymScenePath);
                File.WriteAllText(VersionMarkerPath, CurrentGymVersion);
            }
            finally
            {
                if (openAdditive)
                {
                    if (previousActive.IsValid())
                    {
                        SceneManager.SetActiveScene(previousActive);
                    }
                    EditorSceneManager.CloseScene(gymScene, true);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[MovementGymBuilder] Built exact RigelFrix Movement Gym v{CurrentGymVersion} at {GymScenePath}.");
        }

        #region Asset Generation (Textures, URP Lit Graybox Materials, Camera Settings)

        private static CameraRigSettings EnsureGymCameraSettings()
        {
            CameraRigSettings settings = AssetDatabase.LoadAssetAtPath<CameraRigSettings>(GymCameraSettingsPath);
            CameraRigSettings source = AssetDatabase.LoadAssetAtPath<CameraRigSettings>(DefaultCameraSettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<CameraRigSettings>();
                if (source != null)
                {
                    EditorUtility.CopySerialized(source, settings);
                }
                AssetDatabase.CreateAsset(settings, GymCameraSettingsPath);
            }
            else if (source != null)
            {
                EditorUtility.CopySerialized(source, settings);
            }

            SerializedObject so = new(settings);
            so.FindProperty("pitchDegrees").floatValue = CameraOrbitMath.DefaultPitchDegrees;
            so.FindProperty("initialYawDegrees").floatValue = 225f;
            so.FindProperty("fallbackOrthographicSize").floatValue = 7.75f;
            so.FindProperty("nearClipPlane").floatValue = -40f;
            so.FindProperty("farClipPlane").floatValue = 160f;
            so.FindProperty("useWorldBounds").boolValue = true;
            so.FindProperty("worldBoundsCenter").vector2Value = Vector2.zero;
            so.FindProperty("worldBoundsHalfExtents").vector2Value = new Vector2(85f, 85f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            return settings;
        }

        private static GymPalette BuildGymAssets()
        {
            Texture2D gridTex = BuildGridTextureAsset();

            Texture2D compassTex = BuildDecalPng("Decal_CompassHub.png", 512, 512, DrawCompassDecal);
            Texture2D bossRingTex = BuildDecalPng("Decal_BossRing.png", 512, 512, DrawBossRingDecal);
            Texture2D bullseyeTex = BuildDecalPng("Decal_Bullseye.png", 512, 512, DrawBullseyeDecal);
            Texture2D runwayTex = BuildDecalPng("Decal_SprintRunway.png", 512, 1024, DrawRunwayDecal);
            Texture2D slalomTex = BuildDecalPng("Decal_SlalomWave.png", 1024, 256, DrawSlalomDecal);
            Texture2D borderTex = BuildDecalPng("Decal_ZoneBorder.png", 512, 512, DrawDashedBorderDecal);

            AssetDatabase.Refresh();

            // Clean Unreal-style PBR graybox materials matching world-dev-map.js MeshStandardMaterial specs
            GymPalette p = new()
            {
                GridTex = gridTex,
                Floor = CreatePbrMaterial("Gym_Floor.mat", Hex("#ffffff"), gridTex, new Vector2(18f, 18f), smoothness: 0.28f, metallic: 0.05f),
                GridWhite = CreatePbrMaterial("Gym_GridWhite.mat", Hex("#ffffff"), gridTex, Vector2.one, smoothness: 0.28f, metallic: 0.05f),
                GridWarm = CreatePbrMaterial("Gym_GridWarm.mat", Hex("#f5efe6"), gridTex, Vector2.one, smoothness: 0.28f, metallic: 0.05f),
                GridCool = CreatePbrMaterial("Gym_GridCool.mat", Hex("#e8edff"), gridTex, Vector2.one, smoothness: 0.28f, metallic: 0.05f),
                GridMint = CreatePbrMaterial("Gym_GridMint.mat", Hex("#e6fff5"), gridTex, Vector2.one, smoothness: 0.28f, metallic: 0.05f),
                GridAmber = CreatePbrMaterial("Gym_GridAmber.mat", Hex("#fff4d6"), gridTex, Vector2.one, smoothness: 0.28f, metallic: 0.05f),

                Graybox = CreatePbrMaterial("Gym_Graybox.mat", Hex("#9c9ca6"), null, Vector2.one, smoothness: 0.34f, metallic: 0.08f),
                DarkBox = CreatePbrMaterial("Gym_DarkBox.mat", Hex("#787884"), null, Vector2.one, smoothness: 0.30f, metallic: 0.08f),
                Wall = CreatePbrMaterial("Gym_Wall.mat", Hex("#888892"), null, Vector2.one, smoothness: 0.30f, metallic: 0.05f),
                Cobalt = CreatePbrMaterial("Gym_Cobalt.mat", Hex("#2430e6"), null, Vector2.one, smoothness: 0.58f, metallic: 0.14f),
                Amber = CreatePbrMaterial("Gym_Amber.mat", Hex("#f59e0b"), null, Vector2.one, smoothness: 0.58f, metallic: 0.12f),
                Coral = CreatePbrMaterial("Gym_Coral.mat", Hex("#ef4444"), null, Vector2.one, smoothness: 0.58f, metallic: 0.12f),
                Emerald = CreatePbrMaterial("Gym_Emerald.mat", Hex("#10b981"), null, Vector2.one, smoothness: 0.56f, metallic: 0.12f),
                BlueCube = CreatePbrMaterial("Gym_BlueCube.mat", Hex("#0070f3"), null, Vector2.one, smoothness: 0.65f, metallic: 0.15f),
                PylonOrange = CreatePbrMaterial("Gym_PylonOrange.mat", Hex("#f97316"), null, Vector2.one, smoothness: 0.58f, metallic: 0.08f),
                PylonWhite = CreatePbrMaterial("Gym_PylonWhite.mat", Hex("#f4f4f6"), null, Vector2.one, smoothness: 0.50f, metallic: 0.04f),

                // Training dummy palette from world-stops.js
                Wood = CreatePbrMaterial("Gym_Dummy_Wood.mat", Hex("#9b6f47"), null, Vector2.one, smoothness: 0.25f, metallic: 0.0f),
                WoodDeep = CreatePbrMaterial("Gym_Dummy_WoodDeep.mat", Hex("#6e4c2e"), null, Vector2.one, smoothness: 0.22f, metallic: 0.0f),
                Mail = CreatePbrMaterial("Gym_Dummy_Mail.mat", Hex("#8e94a1"), null, Vector2.one, smoothness: 0.42f, metallic: 0.25f),
                Helm = CreatePbrMaterial("Gym_Dummy_Helm.mat", Hex("#c5ccd4"), null, Vector2.one, smoothness: 0.55f, metallic: 0.35f),
                ArmLeather = CreatePbrMaterial("Gym_Dummy_Arm.mat", Hex("#c4895a"), null, Vector2.one, smoothness: 0.30f, metallic: 0.0f),
                VisorSlit = CreatePbrMaterial("Gym_Dummy_Slit.mat", Hex("#2a241c"), null, Vector2.one, smoothness: 0.15f, metallic: 0.0f),

                DecalCompass = CreateDecalMaterial("Gym_Decal_Compass.mat", compassTex, Color.white),
                DecalBossRing = CreateDecalMaterial("Gym_Decal_BossRing.mat", bossRingTex, Color.white),
                DecalBullseye = CreateDecalMaterial("Gym_Decal_Bullseye.mat", bullseyeTex, Color.white),
                DecalRunway = CreateDecalMaterial("Gym_Decal_Runway.mat", runwayTex, Color.white),
                DecalSlalom = CreateDecalMaterial("Gym_Decal_Slalom.mat", slalomTex, Color.white),
                DecalBorderRed = CreateDecalMaterial("Gym_Decal_BorderRed.mat", borderTex, new Color(0.94f, 0.27f, 0.27f, 0.72f)),
                DecalBorderEmerald = CreateDecalMaterial("Gym_Decal_BorderEmerald.mat", borderTex, new Color(0.06f, 0.72f, 0.51f, 0.65f)),
                DecalBorderBlue = CreateDecalMaterial("Gym_Decal_BorderBlue.mat", borderTex, new Color(0.14f, 0.19f, 0.90f, 0.50f)),
            };

            return p;
        }

        private static Texture2D BuildGridTextureAsset()
        {
            string path = $"{TexturesDir}/GymGrid.png";
            const int size = 512;
            Texture2D tex = new(size, size, TextureFormat.RGBA32, false);
            Color32 cellA = Hex32("#bcbcc2");
            Color32 cellB = Hex32("#b5b5ba");
            Color32 minorLine = Hex32("#94949e");
            Color32 midLine = Hex32("#62626e");
            Color32 borderLine = Hex32("#303038");

            Color32[] px = new Color32[size * size];
            float cell = size / 10f;

            for (int y = 0; y < size; y++)
            {
                int cy = Mathf.Min(9, Mathf.FloorToInt(y / cell));
                for (int x = 0; x < size; x++)
                {
                    int cx = Mathf.Min(9, Mathf.FloorToInt(x / cell));
                    Color32 col = ((cx + cy) % 2 == 0) ? cellA : cellB;

                    float lx = x - cx * cell;
                    float ly = y - cy * cell;
                    if (lx < 1f || ly < 1f) col = minorLine;

                    int mid = size / 2;
                    if (Mathf.Abs(x - mid) <= 1 || Mathf.Abs(y - mid) <= 1) col = midLine;
                    if (x < 3 || y < 3 || x >= size - 3 || y >= size - 3) col = borderLine;

                    px[y * size + x] = col;
                }
            }

            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Texture2D BuildDecalPng(string fileName, int w, int h, Action<Color32[], int, int> drawFn)
        {
            string path = $"{TexturesDir}/{fileName}";
            Color32[] pixels = new Color32[w * h];
            drawFn(pixels, w, h);

            Texture2D tex = new(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.sRGBTexture = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 8;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material CreatePbrMaterial(string fileName, Color color, Texture2D map, Vector2 tiling, float smoothness, float metallic)
        {
            string path = $"{MaterialsDir}/{fileName}";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", color);
            mat.SetTexture("_BaseMap", map);
            if (map != null)
            {
                mat.SetTextureScale("_BaseMap", tiling);
                mat.SetTextureOffset("_BaseMap", Vector2.zero);
            }

            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0.5f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateDecalMaterial(string fileName, Texture2D map, Color tint)
        {
            string path = $"{MaterialsDir}/{fileName}";
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetTexture("_BaseMap", map);
            mat.SetColor("_BaseColor", tint);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        #endregion

        #region Scene Population

        private static void PopulateScene(GymPalette palette, CameraRigSettings gymCamSettings)
        {
            // 1. Lighting Rig (disable cloud shade in dev gym to match clean Unreal graybox look in world.js)
            GameObject lightingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LightingRigPrefabPath);
            if (lightingPrefab != null)
            {
                GameObject lightingInst = PrefabUtility.InstantiatePrefab(lightingPrefab) as GameObject;
                if (lightingInst != null)
                {
                    lightingInst.name = "RigelFrixLightingRig";
                    PixelPassWorldLighting clouds = lightingInst.GetComponentInChildren<PixelPassWorldLighting>(true);
                    if (clouds != null) clouds.enabled = false;
                }
            }

            GameObject volGo = new("Global Volume");
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);

            // 2. Player + Niko.prefab at exact Spawn: Three (0, 0, 5) -> Unity (5, 0, 0), facing NW toward dummy/camera-up
            Vector3 spawnPos = ThreeToUnity(0f, 0f, 5f);
            GameObject player = CreatePlayer(spawnPos, -135f, out Transform playerModel, out CharacterRigController rig, out Animator nikoAnimator);

            // 3. Main Camera + CameraRig (using MovementGymCameraSettings.asset: near -40, far 160, bounds 85)
            CameraImpulseFeedback impulse = CreateCameraAndRig(player, playerModel, gymCamSettings);

            // Wire CharacterLocomotionController
            CharacterLocomotionController loco = player.GetComponent<CharacterLocomotionController>();
            CharacterLocomotionConfig locoConfig = AssetDatabase.LoadAssetAtPath<CharacterLocomotionConfig>(LocoConfigPath);
            CharacterAnimationLibrary animLib = AssetDatabase.LoadAssetAtPath<CharacterAnimationLibrary>(AnimLibraryPath);
            CameraTargeting targeting = player.GetComponent<CameraTargeting>();
            loco.Configure(locoConfig, animLib, rig, nikoAnimator, targeting, impulse);

            // Attach Dev Arena HUD (speed bar + 180 marker + 1-click station warps)
            GameObject hudGo = new("MovementGymHUD");
            MovementGymHud hud = hudGo.AddComponent<MovementGymHud>();
            SerializedObject hudSo = new(hud);
            hudSo.FindProperty("locomotion").objectReferenceValue = loco;
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            // 4. Training Dummy (exact world-stops.js offset: landing - SQRT1_2 * 3.2 on X and Z, facing Niko)
            Transform actorsRoot = new GameObject("GymActors").transform;
            float dOff = Mathf.Sqrt(0.5f) * 3.2f;
            Vector3 dummyPos = ThreeToUnity(-dOff, 0f, 5f - dOff);
            CreateRigelFrixTrainingDummy(actorsRoot, "TrainingDummy_Hub", dummyPos, spawnPos, palette);

            // 4a. Sample Miorine, BaseFemale & weapon-ready X Bot Combat Sparring Dummy around the spawn hub
            EtherealStar.Character.Editor.MiorineSampleSetupTool.WireIntoActiveScene(actorsRoot);
            EtherealStar.Character.Editor.BaseFemaleSampleSetupTool.WireIntoActiveScene(actorsRoot);
            CombatDummySetupTool.WireIntoActiveScene(actorsRoot);

            // 4b. Colossus Boss in Painted Boss Spar Ring: Three (0, 0, -28) -> Unity (-28, 0, 0)
            Vector3 bossPos = ThreeToUnity(0f, 0f, -28f);
            GameObject bossInst = ColossusBossSetupTool.WireBossIntoActiveScene(bossPos, spawnPos);
            if (bossInst != null)
            {
                bossInst.transform.SetParent(actorsRoot, true);
            }

            // 4c. Test Missile Drone on SE Open Flat Motion Pad: Unity (44.5, 1.95, 36.5) for dodge-mechanic testing
            TestMissileDroneSetupTool.WireDroneIntoActiveScene(actorsRoot);

            // 4d. Heavy Gunner Robot on SW Open Flat Range: Unity (48.0, 0.0, -34.0) firing fast medium cube bullets
            TestGunnerRobotSetupTool.WireGunnerIntoActiveScene(actorsRoot);

            // 5. Gym Environment Zones (exact world-dev-map.js coordinates mapped via ThreeToUnity)
            Transform envRoot = new GameObject("GymEnvironment").transform;
            BuildZone1_ArenaFloorAndHub(envRoot, palette);
            BuildZone2_WestDropTowers(envRoot, palette);
            BuildZone3_NorthEastParkour(envRoot, palette);
            BuildZone4_EastSlopesStairsSlalom(envRoot, palette);
            BuildZone5_SouthRunwayAndPrecision(envRoot, palette);
        }

        private static GameObject CreatePlayer(
            Vector3 spawnPos,
            float yawDeg,
            out Transform playerModel,
            out CharacterRigController rig,
            out Animator nikoAnimator)
        {
            GameObject player = new("Player");
            player.tag = "Player";
            player.transform.SetPositionAndRotation(spawnPos, Quaternion.Euler(0f, yawDeg, 0f));

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = 2.15f;
            cc.radius = 0.36f;
            cc.skinWidth = 0.02f;
            cc.center = new Vector3(0f, 1.075f + cc.skinWidth, 0f);
            cc.stepOffset = 0.45f;
            cc.slopeLimit = 55f;
            cc.minMoveDistance = 0f;
            cc.enabled = false; // CharacterMoveCollider owns flat-bottom cylinder movement collision

            player.AddComponent<CharacterMoveCollider>();
            player.AddComponent<CharacterHitboxes>();
            StylizedSkinnedSmear nikoSmear = player.AddComponent<StylizedSkinnedSmear>();
            nikoSmear.Configure(8.0f, 15.6f, 2.4f, 1.45f, new Color(0.28f, 0.09f, 0.02f, 1f));
            player.AddComponent<CameraTargeting>();
            player.AddComponent<PlayerMotor>();
            player.AddComponent<FootDustVfx>();
            player.AddComponent<SprintWindTearVfx>();
            player.AddComponent<CharacterLocomotionController>();

            GameObject modelHolder = new("PlayerModel");
            modelHolder.transform.SetParent(player.transform, false);
            playerModel = modelHolder.transform;

            rig = null;
            nikoAnimator = null;

            GameObject nikoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NikoPrefabPath);
            if (nikoPrefab != null)
            {
                GameObject nikoInst = PrefabUtility.InstantiatePrefab(nikoPrefab, modelHolder.transform) as GameObject;
                if (nikoInst != null)
                {
                    nikoInst.name = "Niko";
                    nikoInst.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    nikoInst.transform.localScale = Vector3.one;
                    rig = nikoInst.GetComponent<CharacterRigController>();
                    nikoAnimator = nikoInst.GetComponent<Animator>();
                    if (nikoAnimator != null)
                    {
                        nikoAnimator.runtimeAnimatorController = null;
                        nikoAnimator.applyRootMotion = false;
                        nikoAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    }
                }
            }

            return player;
        }

        private static CameraImpulseFeedback CreateCameraAndRig(GameObject player, Transform playerModel, CameraRigSettings gymCamSettings)
        {
            GameObject camGo = new("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.75f;
            cam.nearClipPlane = -40f;
            cam.farClipPlane = 160f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            // Clean RigelFrix daytime sky blue behind the 180m arena
            cam.backgroundColor = new Color(0.55f, 0.76f, 0.94f, 1f);
            cam.allowMSAA = true;
            cam.allowHDR = true;
            camGo.AddComponent<AudioListener>();

            UniversalAdditionalCameraData urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.None;

            Vector3 initOffset = CameraOrbitMath.ComputeOrbitOffset(225f, CameraOrbitMath.DefaultPitchDegrees, 16f);
            camGo.transform.position = player.transform.position + initOffset;
            camGo.transform.rotation = CameraOrbitMath.ComputeOrbitRotation(225f, CameraOrbitMath.DefaultPitchDegrees, Vector3.zero);

            GameObject rigGo = new("CameraRig");
            CameraInputHandler inputHandler = rigGo.AddComponent<CameraInputHandler>();
            CameraImpulseFeedback impulse = rigGo.AddComponent<CameraImpulseFeedback>();
            CameraOcclusionBroadcaster occlusion = rigGo.AddComponent<CameraOcclusionBroadcaster>();
            CameraZoomController zoom = rigGo.AddComponent<CameraZoomController>();
            GameCameraController controller = rigGo.AddComponent<GameCameraController>();

            CameraTargeting targeting = player.GetComponent<CameraTargeting>();
            PlayerMotor motor = player.GetComponent<PlayerMotor>();

            SerializedObject ctrlSo = new(controller);
            ctrlSo.FindProperty("settings").objectReferenceValue = gymCamSettings;
            ctrlSo.FindProperty("followTarget").objectReferenceValue = playerModel;
            ctrlSo.FindProperty("playerRoot").objectReferenceValue = player.transform;
            ctrlSo.FindProperty("drivenCamera").objectReferenceValue = cam;
            ctrlSo.FindProperty("targeting").objectReferenceValue = targeting;
            ctrlSo.FindProperty("playerMotor").objectReferenceValue = motor;
            ctrlSo.FindProperty("inputHandler").objectReferenceValue = inputHandler;
            ctrlSo.FindProperty("impulseFeedback").objectReferenceValue = impulse;
            ctrlSo.FindProperty("occlusionBroadcaster").objectReferenceValue = occlusion;
            ctrlSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject zoomSo = new(zoom);
            zoomSo.FindProperty("targetCamera").objectReferenceValue = cam;
            zoomSo.FindProperty("inputHandler").objectReferenceValue = inputHandler;
            zoomSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject tgtSo = new(targeting);
            tgtSo.FindProperty("targetingCamera").objectReferenceValue = cam;
            tgtSo.FindProperty("inputHandler").objectReferenceValue = inputHandler;
            tgtSo.ApplyModifiedPropertiesWithoutUndo();

            return impulse;
        }

        private static void CreateRigelFrixTrainingDummy(Transform parent, string name, Vector3 pos, Vector3 faceTarget, GymPalette p)
        {
            GameObject root = new(name);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;
            Vector3 toTarget = faceTarget - pos;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 1e-4f)
            {
                root.transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            }

            CapsuleCollider col = root.AddComponent<CapsuleCollider>();
            col.radius = 0.45f;
            col.height = 1.95f;
            col.center = new Vector3(0f, 0.975f, 0f);

            Transform focus = new GameObject("FocusPoint").transform;
            focus.SetParent(root.transform, false);
            focus.localPosition = new Vector3(0f, 1.45f, 0f);

            CameraTargetable targetable = root.AddComponent<CameraTargetable>();
            SerializedObject so = new(targetable);
            so.FindProperty("focusPoint").objectReferenceValue = focus;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Wooden cross-base, upright post, chainmail torso, crossbar arms, metal helm + visor slit (world-stops.js)
            CreatePrimitive(PrimitiveType.Cube, "BaseBarX", root.transform, new Vector3(0f, 0.06f, 0f), new Vector3(1.20f, 0.10f, 0.16f), p.WoodDeep, keepCollider: false);
            CreatePrimitive(PrimitiveType.Cube, "BaseBarZ", root.transform, new Vector3(0f, 0.10f, 0f), new Vector3(0.16f, 0.10f, 1.20f), p.WoodDeep, keepCollider: false);
            CreatePrimitive(PrimitiveType.Cylinder, "Post", root.transform, new Vector3(0f, 0.72f, 0f), new Vector3(0.14f, 0.68f, 0.14f), p.Wood, keepCollider: false);
            CreatePrimitive(PrimitiveType.Capsule, "MailTorso", root.transform, new Vector3(0f, 1.22f, 0f), new Vector3(0.56f, 0.42f, 0.46f), p.Mail, keepCollider: false);
            CreatePrimitive(PrimitiveType.Cube, "Crossbar", root.transform, new Vector3(0f, 1.38f, 0f), new Vector3(1.18f, 0.14f, 0.14f), p.ArmLeather, keepCollider: false);
            CreatePrimitive(PrimitiveType.Cylinder, "Helm", root.transform, new Vector3(0f, 1.78f, 0f), new Vector3(0.36f, 0.21f, 0.36f), p.Helm, keepCollider: false);
            CreatePrimitive(PrimitiveType.Cube, "VisorSlit", root.transform, new Vector3(0f, 1.80f, 0.17f), new Vector3(0.24f, 0.05f, 0.04f), p.VisorSlit, keepCollider: false);
        }

        private static void BuildZone1_ArenaFloorAndHub(Transform envRoot, GymPalette p)
        {
            Transform zone = new GameObject("01_ArenaFloor_And_Hub").transform;
            zone.SetParent(envRoot, false);

            // Massive 180m x 180m solid floor (top at Y = 0.0)
            GameObject floor = CreatePrimitive(
                PrimitiveType.Cube,
                "DevArenaFloor",
                zone,
                new Vector3(0f, -0.5f, 0f),
                new Vector3(ArenaSize, 1.0f, ArenaSize),
                p.Floor,
                keepCollider: true);
            floor.isStatic = true;

            // Invisible perimeter boundary colliders at +-89m (keeps open horizon matching world-dev-map.js)
            CreateInvisibleBoundary(zone, "Boundary_North", new Vector3(-89.5f, 5f, 0f), new Vector3(1f, 12f, ArenaSize));
            CreateInvisibleBoundary(zone, "Boundary_South", new Vector3(89.5f, 5f, 0f), new Vector3(1f, 12f, ArenaSize));
            CreateInvisibleBoundary(zone, "Boundary_West", new Vector3(0f, 5f, -89.5f), new Vector3(ArenaSize, 12f, 1f));
            CreateInvisibleBoundary(zone, "Boundary_East", new Vector3(0f, 5f, 89.5f), new Vector3(ArenaSize, 12f, 1f));

            // Center Hub Compass Decal & Directional Labels around Spawn: Three (0, 0, 5)
            CreateDecalThree(zone, "Hub_CompassDecal", 0f, 0f, 5f, 13f, 13f, p.DecalCompass);
            CreateFloorLabelThree(zone, "Label_HubTitle", 0f, 0f, 1.1f, "DEV MOVEMENT GYM", 0.34f, Hex("#0e0c2b"));
            CreateFloorLabelThree(zone, "Label_HubWest", -3.8f, 0f, 5f, "← DROP TOWERS\n+2.6 / +5.4 / +8.5m", 0.22f, Hex("#ef4444"));
            CreateFloorLabelThree(zone, "Label_HubEast", 3.8f, 0f, 5f, "SLOPES & IK →\nWAVE · STAIRS · SLALOM", 0.22f, Hex("#2430e6"));
            CreateFloorLabelThree(zone, "Label_HubNorth", 0f, 0f, -0.9f, "↑ PARKOUR & BOSS\nHURDLES · GAPS · SPAR", 0.22f, Hex("#10b981"));
            CreateFloorLabelThree(zone, "Label_HubSouth", 0f, 0f, 10.6f, "↓ SPRINT RUNWAY\nEVOLVE · STOP · 180° · ROLL", 0.22f, Hex("#d97706"));

            // Painted Boss Spar Ring at Three (0, 0, -28)
            CreateDecalThree(zone, "Hub_BossSparRing", 0f, 0f, -28f, 21f, 21f, p.DecalBossRing);
            CreateFloorLabelThree(zone, "Label_BossRing", 0f, 0f, -36.5f, "COMBAT / LOCK-ON RING [T]", 0.28f, Hex("#ef4444"));
        }

        private static void BuildZone2_WestDropTowers(Transform envRoot, GymPalette p)
        {
            Transform zone = new GameObject("02_West_DropTowers").transform;
            zone.SetParent(envRoot, false);

            const float platH = 2.6f;
            const float tier2H = 5.4f;
            const float tier3H = 8.5f;

            // Tier 1 Main Terrace: Three X[-44..-12], Z[-36..0] @ +2.6m
            CreateDeckThree(zone, "Tier1_Terrace_2.6m", -44f, -12f, -36f, 0f, 0f, platH, p.Graybox, p.GridWhite);
            CreateTrimThree(zone, "Tier1_TrimEast", -12.12f, platH, -18f, 0.24f, 36f, p.Amber);
            CreateTrimThree(zone, "Tier1_TrimWest", -43.88f, platH, -18f, 0.24f, 36f, p.Amber);
            CreateFloorLabelThree(zone, "Label_Tier1", -17f, platH, -24f, "+2.6m LEDGE →\nHARD LAND THRESHOLD", 0.28f, Hex("#d97706"));

            // South Access Ramp (0 -> +2.6m): Three X[-26..-18], Z[10 -> 0]
            CreateRampZThree(zone, "Ramp_DropTier1", -26f, -18f, 10f, 0f, 0f, platH, p.GridCool, p.Wall);
            CreateFloorLabelThree(zone, "Label_DropRamp", -22f, 0f, 12.5f, "▲ DROP TOWER RAMP", 0.28f, Hex("#2430e6"));

            // East Stepped Blocks (0.85 / 1.70 / 2.55m): Three X[-11.5..-7.5], Z[-18.2..-8.0]
            float[] stepHeights = { 0.85f, 1.70f, 2.55f };
            for (int i = 0; i < stepHeights.Length; i++)
            {
                float h = stepHeights[i];
                float cz = -16.5f + i * 3.4f;
                CreateDeckThree(zone, $"StepBlock_{h:F2}m", -11.5f, -7.5f, cz - 1.6f, cz + 1.6f, 0f, h, p.Graybox, p.GridWarm);
                CreateTrimThree(zone, $"StepBlock_Trim_{i}", -9.5f, h, cz - 1.5f, 4.0f, 0.18f, p.Amber);
            }
            CreateDecalThree(zone, "Steps_Border", -4.5f, 0f, -13f, 5.2f, 8.8f, p.DecalBorderEmerald);
            CreateFloorLabelThree(zone, "Label_Steps", -4.5f, 0f, -13f, "STEP BLOCKS\n0.85 / 1.70 / 2.55m\n← WALL +5.4m", 0.22f, Hex("#047857"));

            // Tier 2 High Cliff (+5.4m): Three X[-44..-28], Z[-36..-18]
            CreateDeckThree(zone, "Tier2_Cliff_5.4m", -44f, -28f, -36f, -18f, platH, tier2H, p.DarkBox, p.GridWarm);
            CreateTrimThree(zone, "Tier2_TrimEast", -28.12f, tier2H, -27f, 0.24f, 18f, p.Coral);
            CreateTrimThree(zone, "Tier2_TrimWest", -43.88f, tier2H, -27f, 0.24f, 18f, p.Coral);
            CreateRampZThree(zone, "Ramp_DropTier2", -35f, -29f, -8f, -18f, platH, tier2H, p.GridCool, p.Wall);
            CreateFloorLabelThree(zone, "Label_Tier2", -31.5f, tier2H, -23f, "+5.4m CLIFF\nFALL-IDLE / FALL-RUN", 0.26f, Hex("#ef4444"));

            CreateDecalThree(zone, "DropZone_5.4m", -50f, 0f, -27f, 9f, 14f, p.DecalBorderRed);
            CreateFloorLabelThree(zone, "Label_Drop54", -50f, 0f, -27f, "5.4m\nDROP ZONE", 0.32f, Hex("#ef4444"));

            // Tier 3 Sky-Drop Spire (+8.5m) + North Launch Promontory
            CreateDeckThree(zone, "Tier3_Spire_8.5m", -44f, -34f, -36f, -28f, tier2H, tier3H, p.DarkBox, p.GridCool);
            CreateDeckThree(zone, "Tier3_LaunchPlank_8.5m", -41.5f, -36.5f, -42f, -36f, 0f, tier3H, p.DarkBox, p.GridAmber);
            CreateTrimThree(zone, "Tier3_TrimLaunch", -39f, tier3H, -41.82f, 5.0f, 0.36f, p.Coral);
            CreateRampZThree(zone, "Ramp_DropTier3", -43f, -37f, -19f, -28f, tier2H, tier3H, p.GridCool, p.Wall);
            CreateFloorLabelThree(zone, "Label_Tier3", -39f, tier3H, -39f, "▲\n+8.5m\nSKY DROP", 0.26f, Hex("#ef4444"));

            // Bullseye Drop Target North of Sky-Drop Plank: Three (-39, 0, -49)
            CreateDecalThree(zone, "Bullseye_8.5m", -39f, 0f, -49f, 13f, 13f, p.DecalBullseye);
            CreateFloorLabelThree(zone, "Label_Bullseye", -39f, 0f, -54.5f, "8.5m HARD LAND TARGET", 0.26f, Hex("#0e0c2b"));

            // Classic Blue Scale Reference Cube (1.2m) on Tier 1 NE corner: Three (-13, 2.6, -34)
            GameObject blueCube = CreatePrimitive(
                PrimitiveType.Cube,
                "DevBlueCube_1.2m",
                zone,
                ThreeToUnity(-13f, platH + 0.6f, -34f),
                Vector3.one * 1.2f,
                p.BlueCube,
                keepCollider: true);
            blueCube.isStatic = true;
        }

        private static void BuildZone3_NorthEastParkour(Transform envRoot, GymPalette p)
        {
            Transform zone = new GameObject("03_NorthEast_Parkour").transform;
            zone.SetParent(envRoot, false);

            // 3A. Progressive Jump Hurdles: Three X[15..21], Z=-35/-39.5/-44/-48.5
            (float z, float h, string label)[] hurdles =
            {
                (-35.0f, 0.50f, "0.50m HOP"),
                (-39.5f, 0.85f, "0.85m WALK"),
                (-44.0f, 1.15f, "1.15m RUN"),
                (-48.5f, 1.40f, "1.40m MAX"),
            };
            for (int i = 0; i < hurdles.Length; i++)
            {
                var hd = hurdles[i];
                CreateDeckThree(zone, $"Hurdle_{hd.h:F2}m", 15f, 21f, hd.z - 0.9f, hd.z + 0.9f, 0f, hd.h, p.Graybox, p.GridAmber);
                CreateTrimThree(zone, $"Hurdle_Trim_{i}", 18f, hd.h, hd.z + 0.82f, 6.0f, 0.16f, p.Amber, 0.08f);
                CreateFloorLabelThree(zone, $"Label_Hurdle_{i}", 18f, 0f, hd.z + 1.8f, hd.label, 0.26f, Hex("#0e0c2b"));
            }

            // 3B. Horizontal Gap-Jump Course (+1.4m): Three X[32..42], Z[-62..-20]
            const float gapH = 1.4f;
            CreateRampZThree(zone, "Ramp_GapEntry", 34f, 40f, -20f, -26f, 0f, gapH, p.GridMint, p.Wall);
            (float z0, float z1, string label, Material trim)[] gapDecks =
            {
                (-32.0f, -26.0f, "GAP RUN-UP ▲", p.Emerald),
                (-39.6f, -34.6f, "2.6m WALK GAP", p.Emerald),
                (-49.0f, -44.0f, "4.4m RUN GAP", p.Amber),
                (-62.0f, -55.2f, "6.2m SPRINT LEAP ★", p.Coral),
            };
            for (int i = 0; i < gapDecks.Length; i++)
            {
                var gd = gapDecks[i];
                CreateDeckThree(zone, $"GapDeck_{i}", 32f, 42f, gd.z0, gd.z1, 0f, gapH, p.Graybox, p.GridMint);
                CreateTrimThree(zone, $"GapTrimN_{i}", 37f, gapH, gd.z0 + 0.14f, 10f, 0.28f, gd.trim);
                CreateTrimThree(zone, $"GapTrimS_{i}", 37f, gapH, gd.z1 - 0.14f, 10f, 0.28f, gd.trim);
                CreateFloorLabelThree(zone, $"Label_Gap_{i}", 37f, gapH, (gd.z0 + gd.z1) * 0.5f, gd.label, 0.28f, Hex("#0e0c2b"));
            }
            CreateRampXThree(zone, "Ramp_GapExit", -61f, -56f, 48f, 42f, 0f, gapH, p.GridMint, p.Wall);

            // 3C. Staggered Stepping-Stone Ascent: Three X[23..30], Z[-58..-36]
            (float x, float z, float h)[] stones =
            {
                (25.0f, -38.0f, 0.90f),
                (28.0f, -43.5f, 1.70f),
                (24.5f, -49.0f, 2.50f),
                (28.0f, -55.0f, 3.30f),
            };
            for (int i = 0; i < stones.Length; i++)
            {
                var st = stones[i];
                CreateDeckThree(zone, $"SteppingStone_{st.h:F2}m", st.x - 1.5f, st.x + 1.5f, st.z - 1.5f, st.z + 1.5f, 0f, st.h, p.Graybox, p.GridCool);
                CreateTrimThree(zone, $"StoneTrim_{i}", st.x, st.h, st.z, 3.0f, 0.20f, p.Cobalt, 0.08f);
            }
        }

        private static void BuildZone4_EastSlopesStairsSlalom(Transform envRoot, GymPalette p)
        {
            Transform zone = new GameObject("04_East_Slopes_Stairs_Slalom").transform;
            zone.SetParent(envRoot, false);

            // 4A. NE Pillar Cluster
            (float x, float z, float r, float h)[] pillars =
            {
                (14f, -16f, 0.85f, 5.5f),
                (21f, -22f, 0.90f, 7.2f),
                (28f, -26f, 0.95f, 8.0f),
                (18f, -10f, 0.70f, 4.2f),
                (24f, -14f, 0.80f, 5.2f),
                (11f, -12f, 0.65f, 3.0f),
            };
            for (int i = 0; i < pillars.Length; i++)
            {
                var pl = pillars[i];
                GameObject cyl = CreatePrimitive(
                    PrimitiveType.Cylinder,
                    $"DevPillar_{i}",
                    zone,
                    ThreeToUnity(pl.x, pl.h * 0.5f, pl.z),
                    new Vector3(pl.r * 2f, pl.h * 0.5f, pl.r * 2f),
                    p.Graybox,
                    keepCollider: true);
                cyl.isStatic = true;
            }

            // Faceted 8-sided Spiral Pillar at Three (15, 0, -26)
            Mesh spiralMesh = BuildFacetedSpiralPillarMesh("Gym_SpiralPillar", 0.88f, 5.2f, 14, 8);
            GameObject spiralGo = new("DevSpiralPillar");
            spiralGo.transform.SetParent(zone, false);
            spiralGo.transform.position = ThreeToUnity(15f, 0f, -26f);
            spiralGo.AddComponent<MeshFilter>().sharedMesh = spiralMesh;
            MeshRenderer spiralMr = spiralGo.AddComponent<MeshRenderer>();
            spiralMr.sharedMaterial = p.Graybox;
            spiralMr.shadowCastingMode = ShadowCastingMode.On;
            spiralMr.receiveShadows = true;
            CapsuleCollider spiralCol = spiralGo.AddComponent<CapsuleCollider>();
            spiralCol.radius = 0.92f;
            spiralCol.height = 5.2f;
            spiralCol.center = new Vector3(0f, 2.6f, 0f);
            spiralGo.isStatic = true;

            // 4B. Foot-IK Smooth Cosine Wave Hill: Three X[40..48], Z[-18..6], peak +1.9m
            BuildWaveHillThree(zone, 40f, 48f, -18f, 6f, 1.9f, p.GridCool, p.Wall);
            CreateFloorLabelThree(zone, "Label_WaveHill", 44f, 0f, 8.2f, "▲ FOOT-IK WAVE", 0.28f, Hex("#2430e6"));

            // 4C. Fine Foot-IK Staircase (10 x 0.22m): Three X[52..58], Z[-10..2] -> Top Deck Z[-16..-10] @ 2.2m -> North Ramp Z[-24..-16]
            const int stairSteps = 10;
            const float stepH = 0.22f;
            const float topH = stairSteps * stepH;
            const float tread = 1.2f;
            for (int s = 0; s < stairSteps; s++)
            {
                float h = (s + 1) * stepH;
                float zMax = 2.0f - s * tread;
                float zMin = zMax - tread;
                CreateDeckThree(zone, $"Stair_{s + 1:D2}", 52f, 58f, zMin, zMax, 0f, h, p.Graybox, s % 2 == 0 ? p.GridCool : p.GridWhite);
            }
            CreateDeckThree(zone, "Stair_TopDeck_2.2m", 52f, 58f, -16f, -10f, 0f, topH, p.Graybox, p.GridCool);
            CreateTrimThree(zone, "Stair_TopTrim", 55f, topH, -10.12f, 6f, 0.22f, p.Cobalt);
            CreateRampZThree(zone, "Ramp_StairExit", 52f, 58f, -24f, -16f, 0f, topH, p.GridCool, p.Wall);
            CreateFloorLabelThree(zone, "Label_Stairs", 55f, 0f, 4.2f, "▲ 0.22m STAIRS", 0.28f, Hex("#2430e6"));

            // 4D. 6-Cone Sprint Slalom & Arc-Banking Lane: Three X[20..47.5], Z[12.2..15.8]
            Mesh coneBodyMesh = BuildTaperedConeMesh("Gym_TrafficCone_Body", 0.34f, 0.04f, 1.18f, 16);
            Mesh coneStripeMesh = BuildTaperedConeMesh("Gym_TrafficCone_Stripe", 0.23f, 0.17f, 0.24f, 16);
            Vector2[] slalomCones =
            {
                new(20.0f, 12.2f),
                new(25.5f, 15.8f),
                new(31.0f, 12.2f),
                new(36.5f, 15.8f),
                new(42.0f, 12.2f),
                new(47.5f, 15.8f),
            };
            for (int i = 0; i < slalomCones.Length; i++)
            {
                CreateSlalomCone(zone, $"SlalomCone_{i}", ThreeToUnity(slalomCones[i].x, 0f, slalomCones[i].y), coneBodyMesh, coneStripeMesh, p);
            }
            CreateDecalThree(zone, "Slalom_PathDecal", 33.75f, 0f, 14f, 32f, 7.5f, p.DecalSlalom);
            CreateFloorLabelThree(zone, "Label_Slalom", 33.75f, 0f, 10.6f, "SPRINT SLALOM · ARC BANK & CHEST TWIST", 0.26f, Hex("#ea580c"));
        }

        private static void BuildZone5_SouthRunwayAndPrecision(Transform envRoot, GymPalette p)
        {
            Transform zone = new GameObject("05_South_Runway_And_Precision").transform;
            zone.SetParent(envRoot, false);

            // Divided 1.4m Low Walls at Three Z=22
            const float wallH = 1.4f;
            const float wallD = 1.2f;
            CreateBoxThree(zone, "SouthWall_Left_1.4m", -22f, -3f, 22f - wallD * 0.5f, 22f + wallD * 0.5f, 0f, wallH, p.Wall);
            CreateTrimThree(zone, "SouthWall_LeftTrim", -12.5f, wallH, 22f, 19f, wallD, p.Amber, 0.08f);
            CreateBoxThree(zone, "SouthWall_Right_1.4m", 3f, 22f, 22f - wallD * 0.5f, 22f + wallD * 0.5f, 0f, wallH, p.Wall);
            CreateTrimThree(zone, "SouthWall_RightTrim", 12.5f, wallH, 22f, 19f, wallD, p.Amber, 0.08f);

            // 40m Calibrated Sprint / Stop / 180 / Roll Runway: Three X[-6..6], Z[25..65]
            CreateDecalThree(zone, "SprintRunway_40m", 0f, 0f, 45f, 12f, 40f, p.DecalRunway);
            CreateFloorLabelThree(zone, "Label_RunwayTitle", 0f, 0f, 28.5f, "SPRINT · STOP · 180° · ROLL [R]", 0.28f, Hex("#d97706"));
            CreateFloorLabelThree(zone, "Label_RunwayEvolve", 0f, 0f, 39.0f, "▼ 0.65s EVOLVE ZONE ▼", 0.26f, Hex("#2430e6"));
            CreateFloorLabelThree(zone, "Label_RunwayTurn", 0f, 0f, 54.0f, "BRAKE / 180° TURN LINE", 0.26f, Hex("#ef4444"));
            for (int m = 0; m <= 40; m += 10)
            {
                float zThree = 26.2f + (m / 40f) * 37.6f;
                CreateFloorLabelThree(zone, $"Label_Runway_{m}m", -3.4f, 0f, zThree, $"{m}m", 0.24f, Hex("#0e0c2b"));
            }

            // SE Open Flat Motion Pad: Three (40, 0, 48) — 100% flat & collider-free
            CreateDecalThree(zone, "OpenFlatPad_Border", 40f, 0f, 48f, 26f, 26f, p.DecalBorderBlue);
            CreateFloorLabelThree(zone, "Label_FlatPad", 40f, 0f, 37.0f, "OPEN FLAT MOTION PAD", 0.28f, Hex("#2430e6"));

            // SW Small-Platform Precision Balance Course
            CreateRampZThree(zone, "Ramp_PrecisionEntry", -29.1f, -26.9f, 16.0f, 20.9f, 0f, 1.1f, p.GridMint, p.Wall);
            CreateFloorLabelThree(zone, "Label_PrecisionEntry", -28f, 0f, 14.3f, "▼ PRECISION PADS", 0.26f, Hex("#10b981"));
            CreateDecalThree(zone, "PrecisionCourse_Border", -34.2f, 0f, 27.2f, 16.5f, 14.5f, p.DecalBorderEmerald);
            CreateFloorLabelThree(zone, "Label_PrecisionCourse", -34.2f, 0f, 33.4f, "SMALL PLATFORM PRECISION COURSE", 0.22f, Hex("#10b981"));

            (float x, float z, float s, float h, string label)[] pads =
            {
                (-28.0f, 22.0f, 2.2f, 1.10f, "PAD 1\n+1.1m"),
                (-30.6f, 24.4f, 1.8f, 1.35f, "PAD 2\n+1.4m"),
                (-34.6f, 22.0f, 1.6f, 1.10f, "PAD 3\n+1.1m"),
                (-37.8f, 25.0f, 1.6f, 1.60f, "PAD 4\n+1.6m"),
                (-34.6f, 28.6f, 1.8f, 1.90f, "PAD 5\n+1.9m"),
                (-30.6f, 31.2f, 2.2f, 1.20f, "PAD 6\n+1.2m"),
            };
            for (int i = 0; i < pads.Length; i++)
            {
                var pd = pads[i];
                float hs = pd.s * 0.5f;
                CreateDeckThree(zone, $"PrecisionPad_{i + 1}_{pd.h:F2}m", pd.x - hs, pd.x + hs, pd.z - hs, pd.z + hs, 0f, pd.h, p.DarkBox, p.GridMint);
                CreateTrimThree(zone, $"PadTrimN_{i}", pd.x, pd.h, pd.z - hs + 0.08f, pd.s, 0.16f, p.Emerald, 0.08f);
                CreateTrimThree(zone, $"PadTrimS_{i}", pd.x, pd.h, pd.z + hs - 0.08f, pd.s, 0.16f, p.Emerald, 0.08f);
                CreateFloorLabelThree(zone, $"Label_Pad_{i + 1}", pd.x, pd.h, pd.z, pd.label, 0.16f, Hex("#0e0c2b"));
            }
        }

        #endregion

        #region Three-to-Unity Geometry Helpers

        private static GameObject CreateBoxThree(Transform parent, string name, float x0t, float x1t, float z0t, float z1t, float y0, float y1, Material mat)
        {
            float ux0 = Mathf.Min(z0t, z1t);
            float ux1 = Mathf.Max(z0t, z1t);
            float uz0 = Mathf.Min(x0t, x1t);
            float uz1 = Mathf.Max(x0t, x1t);
            Vector3 center = new((ux0 + ux1) * 0.5f, (y0 + y1) * 0.5f, (uz0 + uz1) * 0.5f);
            Vector3 size = new(ux1 - ux0, Mathf.Abs(y1 - y0), uz1 - uz0);
            GameObject go = CreatePrimitive(PrimitiveType.Cube, name, parent, center, size, mat, keepCollider: true);
            go.isStatic = true;
            return go;
        }

        private static void CreateDeckThree(Transform parent, string name, float x0t, float x1t, float z0t, float z1t, float y0, float y1, Material sideMat, Material topGridMat)
        {
            CreateBoxThree(parent, name, x0t, x1t, z0t, z1t, y0, y1, sideMat);

            float uxW = Mathf.Abs(z1t - z0t);
            float uzD = Mathf.Abs(x1t - x0t);
            Mesh capMesh = BuildWorldUvQuadMesh($"DeckTop_{name}", uxW, uzD);
            GameObject cap = new($"{name}_Top");
            cap.transform.SetParent(parent, false);
            cap.transform.position = new Vector3((z0t + z1t) * 0.5f, y1 + 0.006f, (x0t + x1t) * 0.5f);
            cap.AddComponent<MeshFilter>().sharedMesh = capMesh;
            MeshRenderer mr = cap.AddComponent<MeshRenderer>();
            mr.sharedMaterial = topGridMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            cap.isStatic = true;
        }

        private static void CreateTrimThree(Transform parent, string name, float xt, float topY, float zt, float wThree, float dThree, Material mat, float h = 0.12f)
        {
            // wThree spans Three.js X (= Unity Z); dThree spans Three.js Z (= Unity X)
            GameObject go = CreatePrimitive(
                PrimitiveType.Cube,
                name,
                parent,
                new Vector3(zt, topY - h * 0.5f + 0.015f, xt),
                new Vector3(dThree, h, wThree),
                mat,
                keepCollider: false);
            go.isStatic = true;
        }

        // Three.js Z-ramp (slopes along Z_t) -> Unity X-ramp (slopes along X_u, spans Z_u = [x0t..x1t])
        private static void CreateRampZThree(Transform parent, string name, float x0t, float x1t, float zLowT, float zHighT, float yLow, float yHigh, Material topMat, Material sideMat)
        {
            Mesh mesh = BuildSolidRampMeshX(name, x0t, x1t, zLowT, zHighT, yLow, yHigh);
            CreateMeshObject(parent, name, mesh, topMat, sideMat);
        }

        // Three.js X-ramp (slopes along X_t) -> Unity Z-ramp (slopes along Z_u, spans X_u = [z0t..z1t])
        private static void CreateRampXThree(Transform parent, string name, float z0t, float z1t, float xLowT, float xHighT, float yLow, float yHigh, Material topMat, Material sideMat)
        {
            Mesh mesh = BuildSolidRampMeshZ(name, z0t, z1t, xLowT, xHighT, yLow, yHigh);
            CreateMeshObject(parent, name, mesh, topMat, sideMat);
        }

        // Three.js Wave Hill along Z_t -> Unity Wave Hill along X_u = [z0t..z1t], spanning Z_u = [x0t..x1t]
        private static void BuildWaveHillThree(Transform parent, float x0t, float x1t, float z0t, float z1t, float peakH, Material topMat, Material sideMat)
        {
            Mesh mesh = BuildSolidWaveHillMeshX("Gym_WaveHill", z0t, z1t, x0t, x1t, peakH, 48);
            CreateMeshObject(parent, "FootIK_WaveHill_1.9m", mesh, topMat, sideMat);
        }

        private static void CreateMeshObject(Transform parent, string name, Mesh mesh, Material topMat, Material sideMat)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { topMat, sideMat };
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            MeshCollider col = go.AddComponent<MeshCollider>();
            col.sharedMesh = mesh;
            go.isStatic = true;
        }

        private static void CreateSlalomCone(Transform parent, string name, Vector3 pos, Mesh bodyMesh, Mesh stripeMesh, GymPalette p)
        {
            GameObject root = new(name);
            root.transform.SetParent(parent, false);
            root.transform.position = pos;

            CapsuleCollider col = root.AddComponent<CapsuleCollider>();
            col.radius = 0.42f;
            col.height = 1.32f;
            col.center = new Vector3(0f, 0.66f, 0f);

            CreatePrimitive(PrimitiveType.Cube, "Base", root.transform, new Vector3(0f, 0.07f, 0f), new Vector3(0.85f, 0.14f, 0.85f), p.DarkBox, keepCollider: false).isStatic = true;

            GameObject body = new("ConeBody");
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            body.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
            MeshRenderer bMr = body.AddComponent<MeshRenderer>();
            bMr.sharedMaterial = p.PylonOrange;
            bMr.shadowCastingMode = ShadowCastingMode.On;
            bMr.receiveShadows = true;
            body.isStatic = true;

            GameObject stripe = new("Stripe");
            stripe.transform.SetParent(root.transform, false);
            stripe.transform.localPosition = new Vector3(0f, 0.66f, 0f);
            stripe.AddComponent<MeshFilter>().sharedMesh = stripeMesh;
            MeshRenderer sMr = stripe.AddComponent<MeshRenderer>();
            sMr.sharedMaterial = p.PylonWhite;
            sMr.shadowCastingMode = ShadowCastingMode.Off;
            sMr.receiveShadows = true;
            stripe.isStatic = true;

            root.isStatic = true;
        }

        private static void CreateDecalThree(Transform parent, string name, float xt, float y, float zt, float wThree, float dThree, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(zt, y + 0.018f, xt);
            go.transform.rotation = FloorDecalRotation;
            go.transform.localScale = new Vector3(wThree, dThree, 1f);
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.isStatic = true;
        }

        private static void CreateFloorLabelThree(Transform parent, string name, float xt, float y, float zt, string text, float charSize, Color color)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(zt, y + 0.032f, xt);
            go.transform.rotation = FloorDecalRotation;

            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.fontSize = 64;
            tm.characterSize = charSize * 0.16f;
            tm.fontStyle = FontStyle.Bold;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
        }

        private static void CreateInvisibleBoundary(Transform parent, string name, Vector3 center, Vector3 size)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            go.isStatic = true;
        }

        private static GameObject CreatePrimitive(
            PrimitiveType type,
            string name,
            Transform parent,
            Vector3 localOrWorldPos,
            Vector3 scale,
            Material mat,
            bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localOrWorldPos;
            go.transform.localScale = scale;
            if (!keepCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.DestroyImmediate(col);
            }
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
                if (parent != null && IsUnderEnvironmentRoot(parent))
                {
                    mr.renderingLayerMask |= (1u << 2); // "Ground Decal" isolation layer
                }
            }
            return go;
        }

        private static bool IsUnderEnvironmentRoot(Transform t)
        {
            while (t != null)
            {
                if (t.name == "GymEnvironment") return true;
                t = t.parent;
            }
            return false;
        }

        #endregion

        #region Serialized Procedural Mesh Assets

        private static Mesh BuildWorldUvQuadMesh(string assetName, float wX, float dZ)
        {
            float hx = wX * 0.5f;
            float hz = dZ * 0.5f;
            Mesh m = new()
            {
                name = assetName,
                vertices = new[]
                {
                    new Vector3(-hx, 0f, -hz),
                    new Vector3(-hx, 0f, hz),
                    new Vector3(hx, 0f, hz),
                    new Vector3(hx, 0f, -hz),
                },
                normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up },
                uv = new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(0f, dZ / 10f),
                    new Vector2(wX / 10f, dZ / 10f),
                    new Vector2(wX / 10f, 0f),
                },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
            };
            m.RecalculateBounds();
            return SaveMeshAsset(assetName, m);
        }

        private static Mesh BuildSolidRampMeshZ(string assetName, float x0, float x1, float zLow, float zHigh, float yLow, float yHigh)
        {
            float w = Mathf.Abs(x1 - x0);
            float hyp = Mathf.Sqrt((zHigh - zLow) * (zHigh - zLow) + (yHigh - yLow) * (yHigh - yLow));
            float xmin = Mathf.Min(x0, x1);
            float xmax = Mathf.Max(x0, x1);

            List<Vector3> verts = new();
            List<Vector2> uvs = new();
            List<int> topTris = new();
            List<int> sideTris = new();

            Vector3 p00 = new(xmin, yLow, zLow);
            Vector3 p10 = new(xmax, yLow, zLow);
            Vector3 p11 = new(xmax, yHigh, zHigh);
            Vector3 p01 = new(xmin, yHigh, zHigh);
            AddQuadUp(verts, uvs, topTris, p00, p10, p11, p01, w / 10f, hyp / 10f);

            Vector3 b0 = new(xmin, yLow, zHigh);
            Vector3 b1 = new(xmax, yLow, zHigh);
            AddTriOutward(verts, uvs, sideTris, p00, p01, b0, Vector3.left);
            AddTriOutward(verts, uvs, sideTris, p10, b1, p11, Vector3.right);
            Vector3 backNormal = zHigh > zLow ? Vector3.forward : Vector3.back;
            AddQuadOutward(verts, uvs, sideTris, b0, b1, p11, p01, backNormal);

            Mesh mesh = new() { name = assetName, subMeshCount = 2 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(topTris, 0);
            mesh.SetTriangles(sideTris, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveMeshAsset(assetName, mesh);
        }

        private static Mesh BuildSolidRampMeshX(string assetName, float z0, float z1, float xLow, float xHigh, float yLow, float yHigh)
        {
            float d = Mathf.Abs(z1 - z0);
            float hyp = Mathf.Sqrt((xHigh - xLow) * (xHigh - xLow) + (yHigh - yLow) * (yHigh - yLow));
            float zmin = Mathf.Min(z0, z1);
            float zmax = Mathf.Max(z0, z1);

            List<Vector3> verts = new();
            List<Vector2> uvs = new();
            List<int> topTris = new();
            List<int> sideTris = new();

            Vector3 p00 = new(xLow, yLow, zmin);
            Vector3 p10 = new(xLow, yLow, zmax);
            Vector3 p11 = new(xHigh, yHigh, zmax);
            Vector3 p01 = new(xHigh, yHigh, zmin);
            AddQuadUp(verts, uvs, topTris, p00, p10, p11, p01, d / 10f, hyp / 10f);

            Vector3 b0 = new(xHigh, yLow, zmin);
            Vector3 b1 = new(xHigh, yLow, zmax);
            AddTriOutward(verts, uvs, sideTris, p00, b0, p01, Vector3.back);
            AddTriOutward(verts, uvs, sideTris, p10, p11, b1, Vector3.forward);
            Vector3 backNormal = xHigh > xLow ? Vector3.right : Vector3.left;
            AddQuadOutward(verts, uvs, sideTris, b0, b1, p11, p01, backNormal);

            Mesh mesh = new() { name = assetName, subMeshCount = 2 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(topTris, 0);
            mesh.SetTriangles(sideTris, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveMeshAsset(assetName, mesh);
        }

        private static Mesh BuildSolidWaveHillMeshX(string assetName, float x0, float x1, float z0, float z1, float peakH, int segs)
        {
            float lenX = x1 - x0;
            float wZ = z1 - z0;
            List<Vector3> verts = new();
            List<Vector2> uvs = new();
            List<int> topTris = new();
            List<int> sideTris = new();

            float WaveH(float x)
            {
                float u = Mathf.Clamp01((x - x0) / lenX);
                return peakH * 0.5f * (1f - Mathf.Cos(Mathf.PI * 2f * u));
            }

            int topStart = verts.Count;
            for (int i = 0; i <= segs; i++)
            {
                float u = i / (float)segs;
                float x = x0 + lenX * u;
                float y = WaveH(x) + 0.006f;
                verts.Add(new Vector3(x, y, z0));
                uvs.Add(new Vector2((x - x0) / 10f, 0f));
                verts.Add(new Vector3(x, y, z1));
                uvs.Add(new Vector2((x - x0) / 10f, wZ / 10f));
            }
            for (int i = 0; i < segs; i++)
            {
                int a = topStart + i * 2;
                int b = a + 1;
                int c = a + 2;
                int d = a + 3;
                // Ensure +Y upward normal
                Vector3 n = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
                if (n.y >= 0f)
                {
                    topTris.Add(a); topTris.Add(b); topTris.Add(d);
                    topTris.Add(a); topTris.Add(d); topTris.Add(c);
                }
                else
                {
                    topTris.Add(a); topTris.Add(d); topTris.Add(b);
                    topTris.Add(a); topTris.Add(c); topTris.Add(d);
                }
            }

            for (int i = 0; i < segs; i++)
            {
                float xa = x0 + (lenX * i) / segs;
                float xb = x0 + (lenX * (i + 1)) / segs;
                float ha = WaveH(xa) + 0.006f;
                float hb = WaveH(xb) + 0.006f;
                AddQuadOutward(verts, uvs, sideTris, new Vector3(xa, 0f, z0), new Vector3(xb, 0f, z0), new Vector3(xb, hb, z0), new Vector3(xa, ha, z0), Vector3.back);
                AddQuadOutward(verts, uvs, sideTris, new Vector3(xa, 0f, z1), new Vector3(xb, 0f, z1), new Vector3(xb, hb, z1), new Vector3(xa, ha, z1), Vector3.forward);
            }

            Mesh mesh = new() { name = assetName, subMeshCount = 2 };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(topTris, 0);
            mesh.SetTriangles(sideTris, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return SaveMeshAsset(assetName, mesh);
        }

        private static Mesh BuildTaperedConeMesh(string assetName, float rBot, float rTop, float height, int sides)
        {
            List<Vector3> verts = new();
            List<int> tris = new();

            for (int i = 0; i < sides; i++)
            {
                float a0 = (i / (float)sides) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)sides) * Mathf.PI * 2f;
                Vector3 b0 = new(Mathf.Cos(a0) * rBot, 0f, Mathf.Sin(a0) * rBot);
                Vector3 b1 = new(Mathf.Cos(a1) * rBot, 0f, Mathf.Sin(a1) * rBot);
                Vector3 t0 = new(Mathf.Cos(a0) * rTop, height, Mathf.Sin(a0) * rTop);
                Vector3 t1 = new(Mathf.Cos(a1) * rTop, height, Mathf.Sin(a1) * rTop);

                Vector3 outN = new(Mathf.Cos((a0 + a1) * 0.5f), 0.2f, Mathf.Sin((a0 + a1) * 0.5f));
                AddQuadNoUv(verts, tris, b0, b1, t1, t0, outN);
            }

            // Top cap
            Vector3 topCenter = new(0f, height, 0f);
            for (int i = 0; i < sides; i++)
            {
                float a0 = (i / (float)sides) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)sides) * Mathf.PI * 2f;
                Vector3 t0 = new(Mathf.Cos(a0) * rTop, height, Mathf.Sin(a0) * rTop);
                Vector3 t1 = new(Mathf.Cos(a1) * rTop, height, Mathf.Sin(a1) * rTop);
                AddTriNoUv(verts, tris, topCenter, t1, t0, Vector3.up);
            }

            Mesh m = new() { name = assetName };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return SaveMeshAsset(assetName, m);
        }

        private static Mesh BuildFacetedSpiralPillarMesh(string assetName, float baseR, float totalH, int discs, int sides)
        {
            List<Vector3> verts = new();
            List<int> tris = new();
            float discH = totalH / discs;

            for (int d = 0; d < discs; d++)
            {
                float y0 = d * discH;
                float y1 = (d + 1) * discH;
                float rTop = baseR * (d % 2 == 0 ? 1.0f : 0.88f);
                float rBot = baseR * (d % 2 == 0 ? 0.88f : 1.0f);
                float rot = d * (Mathf.PI / sides);

                for (int i = 0; i < sides; i++)
                {
                    float a0 = rot + (i / (float)sides) * Mathf.PI * 2f;
                    float a1 = rot + ((i + 1) / (float)sides) * Mathf.PI * 2f;
                    Vector3 b0 = new(Mathf.Cos(a0) * rBot, y0, Mathf.Sin(a0) * rBot);
                    Vector3 b1 = new(Mathf.Cos(a1) * rBot, y0, Mathf.Sin(a1) * rBot);
                    Vector3 t0 = new(Mathf.Cos(a0) * rTop, y1, Mathf.Sin(a0) * rTop);
                    Vector3 t1 = new(Mathf.Cos(a1) * rTop, y1, Mathf.Sin(a1) * rTop);

                    Vector3 outN = new(Mathf.Cos((a0 + a1) * 0.5f), 0f, Mathf.Sin((a0 + a1) * 0.5f));
                    AddQuadNoUv(verts, tris, b0, b1, t1, t0, outN);
                }

                if (d == discs - 1)
                {
                    Vector3 tc = new(0f, y1, 0f);
                    for (int i = 0; i < sides; i++)
                    {
                        float a0 = rot + (i / (float)sides) * Mathf.PI * 2f;
                        float a1 = rot + ((i + 1) / (float)sides) * Mathf.PI * 2f;
                        Vector3 t0 = new(Mathf.Cos(a0) * rTop, y1, Mathf.Sin(a0) * rTop);
                        Vector3 t1 = new(Mathf.Cos(a1) * rTop, y1, Mathf.Sin(a1) * rTop);
                        AddTriNoUv(verts, tris, tc, t1, t0, Vector3.up);
                    }
                }
            }

            Mesh m = new() { name = assetName };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return SaveMeshAsset(assetName, m);
        }

        private static void AddQuadUp(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uMax, float vMax)
        {
            int idx = verts.Count;
            verts.Add(a); uvs.Add(new Vector2(0f, 0f));
            verts.Add(b); uvs.Add(new Vector2(uMax, 0f));
            verts.Add(c); uvs.Add(new Vector2(uMax, vMax));
            verts.Add(d); uvs.Add(new Vector2(0f, vMax));

            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.y >= 0f)
            {
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }
            else
            {
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
            }
        }

        private static void AddTriOutward(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 desiredNormal)
        {
            int idx = verts.Count;
            verts.Add(a); uvs.Add(Vector2.zero);
            verts.Add(b); uvs.Add(Vector2.right);
            verts.Add(c); uvs.Add(Vector2.up);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, desiredNormal) >= 0f)
            {
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            }
            else
            {
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
            }
        }

        private static void AddQuadOutward(List<Vector3> verts, List<Vector2> uvs, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 desiredNormal)
        {
            int idx = verts.Count;
            verts.Add(a); uvs.Add(Vector2.zero);
            verts.Add(b); uvs.Add(Vector2.right);
            verts.Add(c); uvs.Add(Vector2.one);
            verts.Add(d); uvs.Add(Vector2.up);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, desiredNormal) >= 0f)
            {
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }
            else
            {
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
            }
        }

        private static void AddQuadNoUv(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 desiredNormal)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, desiredNormal) >= 0f)
            {
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }
            else
            {
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
            }
        }

        private static void AddTriNoUv(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c, Vector3 desiredNormal)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, desiredNormal) >= 0f)
            {
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
            }
            else
            {
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
            }
        }

        private static Mesh SaveMeshAsset(string assetName, Mesh tempMesh)
        {
            string safe = assetName.Replace(" ", "_");
            string path = $"{MeshesDir}/{safe}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(tempMesh, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(tempMesh);
                return existing;
            }

            AssetDatabase.CreateAsset(tempMesh, path);
            return tempMesh;
        }

        #endregion

        #region Procedural Decal Drawings

        private static void DrawCompassDecal(Color32[] px, int w, int h)
        {
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            Color32 blueRing = new(36, 48, 230, 140);
            Color32 outerDash = new(14, 12, 43, 85);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = x - cx;
                    float dy = y - cy;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (Mathf.Abs(r - 120f) <= 3.5f)
                    {
                        px[y * w + x] = blueRing;
                    }
                    else if (Mathf.Abs(r - 210f) <= 2.5f)
                    {
                        float ang = Mathf.Atan2(dy, dx) + Mathf.PI;
                        if (((int)(ang / 0.16f)) % 2 == 0) px[y * w + x] = outerDash;
                    }
                }
            }
        }

        private static void DrawBossRingDecal(Color32[] px, int w, int h)
        {
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            Color32 red = new(239, 68, 68, 130);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float r = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (Mathf.Abs(r - 232f) <= 4.5f) px[y * w + x] = red;
                }
            }
        }

        private static void DrawBullseyeDecal(Color32[] px, int w, int h)
        {
            float cx = w * 0.5f;
            float cy = h * 0.5f;
            Color32 red = new(239, 68, 68, 175);
            Color32 amber = new(245, 158, 11, 165);
            Color32 centerFill = new(239, 68, 68, 85);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float r = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (Mathf.Abs(r - 235f) <= 5f || Mathf.Abs(r - 95f) <= 4.5f) px[y * w + x] = red;
                    else if (Mathf.Abs(r - 165f) <= 4.5f) px[y * w + x] = amber;
                    else if (r <= 40f) px[y * w + x] = centerFill;
                }
            }
        }

        private static void DrawRunwayDecal(Color32[] px, int w, int h)
        {
            Color32 amber = new(217, 119, 6, 170);
            Color32 dark = new(14, 12, 43, 140);
            Color32 spine = new(14, 12, 43, 85);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool border = (x >= 20 && x <= 30) || (x >= w - 31 && x <= w - 21) ||
                                  (y >= 12 && y <= 22) || (y >= h - 23 && y <= h - 13);
                    if (border && x >= 20 && x <= w - 21 && y >= 12 && y <= h - 13)
                    {
                        px[y * w + x] = amber;
                        continue;
                    }

                    if (Mathf.Abs(x - w / 2) <= 3 && (y / 28) % 2 == 0 && y > 26 && y < h - 26)
                    {
                        px[y * w + x] = spine;
                    }
                }
            }

            // 5m / 10m calibration ticks across 40m (y = h - 32 is North 0m, y = 32 is South 40m)
            int span = h - 64;
            for (int m = 0; m <= 40; m += 5)
            {
                int cy = (h - 32) - Mathf.RoundToInt((m / 40f) * span);
                bool major = m % 10 == 0;
                int tickLen = major ? 96 : 56;
                int halfThick = major ? 3 : 2;
                for (int dy = -halfThick; dy <= halfThick; dy++)
                {
                    int py = Mathf.Clamp(cy + dy, 0, h - 1);
                    for (int x = 32; x < 32 + tickLen; x++) px[py * w + x] = dark;
                    for (int x = w - 32 - tickLen; x < w - 32; x++) px[py * w + x] = dark;
                }
            }
        }

        private static void DrawSlalomDecal(Color32[] px, int w, int h)
        {
            Color32 orange = new(249, 115, 22, 165);
            for (int x = 32; x < w - 32; x++)
            {
                if (((x - 32) / 22) % 2 != 0) continue;
                float u = (x - 32f) / (w - 64f);
                float cy = h * 0.5f + Mathf.Sin(u * Mathf.PI * 5f) * (h * 0.28f);
                for (int dy = -4; dy <= 4; dy++)
                {
                    int py = Mathf.Clamp(Mathf.RoundToInt(cy) + dy, 0, h - 1);
                    px[py * w + x] = orange;
                }
            }
        }

        private static void DrawDashedBorderDecal(Color32[] px, int w, int h)
        {
            Color32 white = new(255, 255, 255, 220);
            const int pad = 16;
            const int thick = 8;
            for (int y = pad; y < h - pad; y++)
            {
                for (int x = pad; x < w - pad; x++)
                {
                    bool onHoriz = y < pad + thick || y >= h - pad - thick;
                    bool onVert = x < pad + thick || x >= w - pad - thick;
                    if (onHoriz && ((x / 20) % 2 == 0)) px[y * w + x] = white;
                    else if (onVert && ((y / 20) % 2 == 0)) px[y * w + x] = white;
                }
            }
        }

        #endregion

        #region Utilities

        private static void EnsureSceneInBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = new(EditorBuildSettings.scenes);
            for (int i = 0; i < scenes.Count; i++)
            {
                if (string.Equals(scenes[i].path, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    scenes[i].enabled = true;
                    EditorBuildSettings.scenes = scenes.ToArray();
                    return;
                }
            }

            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }

        private static Color32 Hex32(string hex) => Hex(hex);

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
