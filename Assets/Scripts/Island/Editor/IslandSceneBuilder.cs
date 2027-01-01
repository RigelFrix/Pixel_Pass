using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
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
using EtherealStar.Diagnostics;

namespace EtherealStar.World.Island.Editor
{
    /// <summary>
    /// Builds the dedicated native Unity Island scene (Assets/Scenes/Island.unity) recreating
    /// RigelFrix.github.io's full floating island using individual modular Prefab instances,
    /// Materials, and Meshes under Assets/Island/.
    ///
    /// - Leaves grass unspawned intentionally (so the user can plug in their own PixelPass grass
    ///   later using the baked Assets/Island/Textures/Island_GrassMask.png).
    /// - Places Niko at spots.landing, ColossusBoss at spots.cove, RigelFrixLightingRig with live
    ///   weather & cloud shade, and IslandEnvironmentAnimator for floating rocks, lanterns, fire,
    ///   waterfalls, and Star Shrine beacon.
    /// </summary>
    [InitializeOnLoad]
    public static class IslandSceneBuilder
    {
        public const string IslandScenePath = "Assets/Scenes/Island.unity";
        private const string IslandCameraSettingsPath = IslandAssetLibraryBuilder.RootDir + "/IslandCameraSettings.asset";
        private const string VersionMarkerPath = IslandAssetLibraryBuilder.RootDir + "/.island-version";
        private const string CurrentIslandVersion = "8";
        private const string SessionVerifiedKey = "IslandSceneBuilder.VerifiedV8";
        private const string GrassDataAssetPath = IslandAssetLibraryBuilder.RootDir + "/IslandGrassData.asset";
        private const string GrassBinaryAssetPath = IslandAssetLibraryBuilder.RootDir + "/Island_GrassInstances.bytes";

        private const string NikoPrefabPath = "Assets/Characters/Niko/Prefabs/Niko.prefab";
        private const string LightingRigPrefabPath = "Assets/Prefabs/Lighting/RigelFrixLightingRig.prefab";
        private const string VolumeProfilePath = "Assets/Settings/SampleSceneProfile.asset";
        private const string DefaultCameraSettingsPath = "Assets/Settings/Camera/DefaultCameraSettings.asset";
        private const string LocoConfigPath = "Assets/Settings/Locomotion/DefaultCharacterLocomotionConfig.asset";
        private const string AnimLibraryPath = "Assets/Characters/Niko/NikoAnimationLibrary.asset";

        private static bool pendingAutoBuild;

        static IslandSceneBuilder()
        {
            if (SessionState.GetBool(SessionVerifiedKey, false) && File.Exists(IslandScenePath))
            {
                return;
            }
            ScheduleAutoBuildIfMissing();
        }

        private static void ScheduleAutoBuildIfMissing()
        {
            if (pendingAutoBuild) return;
            pendingAutoBuild = true;
            EditorApplication.update -= PollAutoBuild;
            EditorApplication.update += PollAutoBuild;
        }

        private static void PollAutoBuild()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            bool upToDate = File.Exists(IslandScenePath) &&
                            File.Exists(VersionMarkerPath) &&
                            File.ReadAllText(VersionMarkerPath).Trim() == CurrentIslandVersion;
            if (upToDate)
            {
                SessionState.SetBool(SessionVerifiedKey, true);
                pendingAutoBuild = false;
                EditorApplication.update -= PollAutoBuild;
                return;
            }

            if (!File.Exists(NikoPrefabPath) || !File.Exists(LightingRigPrefabPath) || !File.Exists(AnimLibraryPath))
            {
                return;
            }

            pendingAutoBuild = false;
            EditorApplication.update -= PollAutoBuild;

            Scene active = SceneManager.GetActiveScene();
            bool islandIsActive = active.IsValid() &&
                                  string.Equals(active.path, IslandScenePath, StringComparison.OrdinalIgnoreCase);
            bool untitledActive = !active.IsValid() || string.IsNullOrEmpty(active.path);
            if (islandIsActive && active.isDirty)
            {
                return;
            }

            BuildIslandInternal(openAfterBuild: islandIsActive || untitledActive);
        }

        [MenuItem("Tools/Ethereal Star/Build & Open Island Scene")]
        public static void BuildAndOpenIslandMenu()
        {
            BuildIslandInternal(openAfterBuild: true);
        }

        [MenuItem("Tools/Ethereal Star/Rebuild Island Assets & Prefabs Only")]
        public static void RebuildIslandAssetsOnlyMenu()
        {
            IslandAssetLibraryBuilder.BuildAll();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[IslandSceneBuilder] Rebuilt all Island meshes, materials, textures, and prefabs under Assets/Island/.");
        }

        private static void BuildIslandInternal(bool openAfterBuild)
        {
            IslandAssetLibraryBuilder.EnsureFolder("Assets/Scenes");
            IslandAssetLibrary lib = IslandAssetLibraryBuilder.BuildAll();
            CameraRigSettings camSettings = EnsureIslandCameraSettings();

            Scene previousActive = SceneManager.GetActiveScene();
            bool hasSavedPrevious = previousActive.IsValid() && !string.IsNullOrEmpty(previousActive.path);
            bool openAdditive = !openAfterBuild && hasSavedPrevious;

            if (openAfterBuild && hasSavedPrevious && previousActive.isDirty)
            {
                EditorSceneManager.SaveScene(previousActive);
            }

            Scene islandScene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                openAdditive ? NewSceneMode.Additive : NewSceneMode.Single);
            SceneManager.SetActiveScene(islandScene);

            try
            {
                PopulateIslandScene(lib, camSettings);
                EditorSceneManager.SaveScene(islandScene, IslandScenePath);
                File.WriteAllText(VersionMarkerPath, CurrentIslandVersion);
                SessionState.SetBool(SessionVerifiedKey, true);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                DevLog.Action("IslandScene", "Built", IslandScenePath);
                Debug.Log("[IslandSceneBuilder] Built modular Island.unity scene (v8: full grass, sky gradient, atmosphere sheen, pollen motes, halos, Rigel star & contact shadow).");
            }
            finally
            {
                if (openAdditive)
                {
                    if (previousActive.IsValid() && previousActive.isLoaded)
                    {
                        SceneManager.SetActiveScene(previousActive);
                    }
                    EditorSceneManager.CloseScene(islandScene, true);
                }
            }
        }

        private static CameraRigSettings EnsureIslandCameraSettings()
        {
            CameraRigSettings settings = AssetDatabase.LoadAssetAtPath<CameraRigSettings>(IslandCameraSettingsPath);
            if (settings == null)
            {
                CameraRigSettings defaultAsset = AssetDatabase.LoadAssetAtPath<CameraRigSettings>(DefaultCameraSettingsPath);
                settings = defaultAsset != null
                    ? UnityEngine.Object.Instantiate(defaultAsset)
                    : ScriptableObject.CreateInstance<CameraRigSettings>();
                AssetDatabase.CreateAsset(settings, IslandCameraSettingsPath);
            }

            SerializedObject so = new(settings);
            SerializedProperty nearProp = so.FindProperty("nearClipPlane");
            if (nearProp != null) nearProp.floatValue = -45f;
            SerializedProperty farProp = so.FindProperty("farClipPlane");
            if (farProp != null) farProp.floatValue = 180f;
            SerializedProperty useBoundsProp = so.FindProperty("useWorldBounds");
            if (useBoundsProp != null) useBoundsProp.boolValue = true;
            SerializedProperty boundsCenterProp = so.FindProperty("worldBoundsCenter");
            if (boundsCenterProp != null) boundsCenterProp.vector2Value = Vector2.zero;
            SerializedProperty boundsHalfProp = so.FindProperty("worldBoundsHalfExtents");
            if (boundsHalfProp != null) boundsHalfProp.vector2Value = new Vector2(46f, 46f);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
            return settings;
        }

        // ------------------------------------------------------------------
        // Scene Assembly (100% Modular Prefab Instances)
        // ------------------------------------------------------------------

        private static void PopulateIslandScene(IslandAssetLibrary lib, CameraRigSettings camSettings)
        {
            // 1. Lighting Rig (cloud shade ENABLED on outdoor Island!) + ACES Global Volume
            GameObject lightingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(LightingRigPrefabPath);
            if (lightingPrefab != null)
            {
                GameObject lightingInst = (GameObject)PrefabUtility.InstantiatePrefab(lightingPrefab);
                lightingInst.name = "RigelFrixLightingRig";
                PixelPassWorldLighting clouds = lightingInst.GetComponentInChildren<PixelPassWorldLighting>(true);
                if (clouds != null) clouds.enabled = true;
            }

            GameObject volGo = new("Global Volume");
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);

            // 1b. Sky Gradient Backdrop (works natively on Orthographic cameras via screen-space UV)
            if (lib.MatSkyGradient != null)
            {
                RenderSettings.skybox = lib.MatSkyGradient;
            }

            // 2. Environment Containers
            Transform envRoot = new GameObject("IslandEnvironment").transform;
            Transform tTerrain = CreateGroup(envRoot, "01_Terrain_And_Cliffs");
            Transform tWater = CreateGroup(envRoot, "02_River_And_Waterfalls");
            Transform tArch = CreateGroup(envRoot, "03_Stairs_Bridge_Flagstones");
            Transform tLandmarks = CreateGroup(envRoot, "04_Landmarks_Shrine_Camp_Stall");
            Transform tRuins = CreateGroup(envRoot, "05_Ruins_And_Pillars");
            Transform tLamps = CreateGroup(envRoot, "06_Lamps_And_Lights");
            Transform tNature = CreateGroup(envRoot, "07_Trees_Bushes_Rocks_Flowers");
            Transform tFloaters = CreateGroup(envRoot, "08_FloatingRocks");

            List<IslandEnvironmentAnimator.FloaterEntry> floaterAnims = new();
            List<IslandEnvironmentAnimator.FoamPuffEntry> foamAnims = new();
            List<IslandEnvironmentAnimator.LampEntry> lampAnims = new();
            List<Transform> flameAnims = new();
            List<Transform> fireHaloAnims = new();
            Renderer shrineBeamRend = null;
            Transform rigelStarFlareT = null;

            // Blockers list (Three.js XZ) so tree/bush/rock scatter stays clear of props & paths
            List<Vector3> blockersThree = new(); // (xT, zT, radius)
            void BlockThree(float xT, float zT, float r) => blockersThree.Add(new Vector3(xT, zT, r));

            // 2a. Terrain Mesh + MeshCollider
            GameObject terrainGo = new("Island_Terrain");
            terrainGo.transform.SetParent(tTerrain, false);
            terrainGo.isStatic = true;
            terrainGo.AddComponent<MeshFilter>().sharedMesh = lib.TerrainMesh;
            MeshRenderer terrainMr = terrainGo.AddComponent<MeshRenderer>();
            terrainMr.sharedMaterial = lib.MatTerrain;
            terrainMr.shadowCastingMode = ShadowCastingMode.On;
            terrainMr.receiveShadows = true;
            MeshCollider terrainMc = terrainGo.AddComponent<MeshCollider>();
            terrainMc.cookingOptions = MeshColliderCookingOptions.UseFastMidphase;
            terrainMc.sharedMesh = lib.TerrainMesh;

            // 2b. Cliff Rock Columns along every elevation drop (exact world-island.js lines 1561-1604)
            PlaceCliffColumns(tTerrain, lib);

            // 2c. Stream + Waterfalls + Splash Foam Puffs
            GameObject streamGo = new("Island_Stream");
            streamGo.transform.SetParent(tWater, false);
            streamGo.AddComponent<MeshFilter>().sharedMesh = lib.StreamMesh;
            MeshRenderer streamMr = streamGo.AddComponent<MeshRenderer>();
            streamMr.sharedMaterial = lib.MatStreamWater;
            streamMr.shadowCastingMode = ShadowCastingMode.Off;
            streamMr.receiveShadows = false;

            for (int s = 0; s < lib.WaterfallSplashes.Count; s++)
            {
                Vector3 sp = lib.WaterfallSplashes[s];
                for (int k = 0; k < 6; k++)
                {
                    float a = (k / 6f) * Mathf.PI * 2f + s;
                    Vector3 p = new(sp.x + Mathf.Cos(a) * 0.55f, sp.y + 0.10f, sp.z + Mathf.Sin(a) * 0.55f);
                    float sz = 0.22f + IslandMapMath.Rand(k, s) * 0.16f;
                    GameObject puff = SpawnPrefab(lib.PfWaterfallFoamPuff, tWater, $"FoamPuff_{s}_{k}", p, Quaternion.identity, Vector3.one * sz);
                    foamAnims.Add(new IslandEnvironmentAnimator.FoamPuffEntry { Target = puff.transform, Phase = k * 1.1f + s, BaseSize = sz });
                }
            }

            // 2d. Stairs, Cheek Blocks, Stair Arches, Flagstones & Wooden Bridge
            PlaceStairsAndArches(tArch, lib, BlockThree);
            PlaceFlagstones(tArch, lib);
            PlaceBridge(tArch, lib);

            // 2e. Star Shrine + Standing Stone Ring + Rigel Star Flare
            shrineBeamRend = PlaceStarShrine(tLandmarks, lib, BlockThree, out rigelStarFlareT);

            // 2f. Plateau Camp (Campfire + Fence + Crates + Barrels), Market Stall, Path Lanterns
            PlaceCampAndStall(tLandmarks, tLamps, lib, BlockThree, lampAnims, flameAnims, fireHaloAnims);

            // 2g. Lower-Island Hand-Placed Props (world-ground.js) + Upper Shrine Ruins
            PlaceGroundPropsAndRuins(tRuins, tLamps, tNature, lib, BlockThree, lampAnims);

            // 2h. Trees (Round & Pine), Bushes, Rocks, & Flower Patches
            PlaceNatureScatter(tNature, lib, blockersThree);

            // 2i. 5 Floating Rocks Drifting Around the Island
            PlaceFloatingRocks(tFloaters, lib, floaterAnims);

            // 2j. Runtime Environment Animator (floaters, foam, flames, lamp pools, halos, Rigel star)
            IslandEnvironmentAnimator envAnim = envRoot.gameObject.AddComponent<IslandEnvironmentAnimator>();
            envAnim.Configure(floaterAnims, foamAnims, lampAnims, flameAnims, shrineBeamRend, fireHaloAnims, rigelStarFlareT);

            // 2k. 140 Drifting Golden Pollen Motes (world-stops.js:706-734)
            GameObject pollenGo = new("10_PollenMotes");
            pollenGo.transform.SetParent(envRoot, false);
            IslandPollenMotes pollen = pollenGo.AddComponent<IslandPollenMotes>();
            pollen.Configure(lib.MatPollenMotes, 140);

            // 3. Player (Niko) at exact spots.landing (+ soft ground contact shadow)
            Vector3 landingPos = IslandMapMath.SpotUnityPos(IslandMapMath.SpotLandingUV);
            GameObject player = CreatePlayer(landingPos, -135f, lib.MatContactShadow, out Transform playerModel, out CharacterRigController rig, out Animator nikoAnimator);

            // 3b. Full RigelFrix GPU-Instanced Grass Field (1:1 world-island.js lines 2165-2502)
            BuildAndAttachIslandGrass(envRoot, lib, blockersThree, player.transform);

            // 4. Main Camera + CameraRig (IslandCameraSettings.asset + Skybox + Atmosphere Sun Sheen)
            CameraImpulseFeedback impulse = CreateCameraAndRig(player, playerModel, camSettings, lib.MatAtmosphereGrade);

            CharacterLocomotionController loco = player.GetComponent<CharacterLocomotionController>();
            CharacterLocomotionConfig locoConfig = AssetDatabase.LoadAssetAtPath<CharacterLocomotionConfig>(LocoConfigPath);
            CharacterAnimationLibrary animLib = AssetDatabase.LoadAssetAtPath<CharacterAnimationLibrary>(AnimLibraryPath);
            CameraTargeting targeting = player.GetComponent<CameraTargeting>();
            loco.Configure(locoConfig, animLib, rig, nikoAnimator, targeting, impulse);

            // 5. Colossus Boss at exact Northern Cove (spots.cove: [-17.4, 2.6])
            Transform actorsRoot = new GameObject("IslandActors").transform;
            Vector3 covePos = IslandMapMath.SpotUnityPos(IslandMapMath.SpotCoveUV);
            GameObject bossInst = ColossusBossSetupTool.WireBossIntoScene(SceneManager.GetActiveScene(), covePos, landingPos);
            if (bossInst != null)
            {
                bossInst.transform.SetParent(actorsRoot, true);
            }
        }

        private static void PlaceCliffColumns(Transform parent, IslandAssetLibrary lib)
        {
            const int size = IslandMapMath.GridSize;
            const float min = IslandMapMath.GridMin;
            const float cell = IslandMapMath.GridCell;

            float HAt(int i, int j) => lib.HeightGrid[Mathf.Clamp(j, 0, size - 1) * size + Mathf.Clamp(i, 0, size - 1)];

            List<Vector2> placed = new();
            int idx = 0;

            for (int j = 0; j < size; j++)
            {
                for (int i = 0; i < size; i++)
                {
                    float h = lib.HeightGrid[j * size + i];
                    if (h < 0.35f) continue;

                    float low = h;
                    int di = 0, dj = 0;
                    for (int y = -1; y <= 1; y++)
                    {
                        for (int x = -1; x <= 1; x++)
                        {
                            float nh = HAt(i + x, j + y);
                            if (nh < low) { low = nh; di = x; dj = y; }
                        }
                    }

                    if (h - low < 0.9f) continue;
                    if (h < 0.6f && low > -1f) continue;
                    int ni = Mathf.Clamp(i + di, 0, size - 1);
                    int nj = Mathf.Clamp(j + dj, 0, size - 1);
                    if (lib.StairGrid[nj * size + ni]) continue;

                    float xT = min + (i + 0.5f) * cell;
                    float zT = min + (j + 0.5f) * cell;
                    Vector2 uv = IslandMapMath.ThreeXZToUV(xT, zT);
                    if (IslandMapMath.RiverDist(uv.x, uv.y) < IslandMapMath.RiverWidth + 1.1f) continue;

                    double len = System.Math.Sqrt(di * di + dj * dj);
                    double cx = xT + (di / len) * 0.3 + (IslandMapMath.Rand((double)xT, (double)zT) - 0.5) * 0.3;
                    double cz = zT + (dj / len) * 0.3 + (IslandMapMath.Rand((double)zT, (double)xT) - 0.5) * 0.3;

                    bool tooClose = false;
                    for (int p = 0; p < placed.Count; p++)
                    {
                        float dxp = placed[p].x - (float)cx;
                        float dzp = placed[p].y - (float)cz;
                        if (dxp * dxp + dzp * dzp < 1.0f) { tooClose = true; break; }
                    }
                    if (tooClose) continue;
                    placed.Add(new Vector2((float)cx, (float)cz));

                    float far = HAt(i + di * 3, j + dj * 3);
                    float minLow = Mathf.Min(low, far);
                    float bottom = minLow - (minLow < 0.2f ? 1.6f : 0.7f);
                    if (low < -1f) bottom = Mathf.Max(bottom, h - 3.4f);

                    float r = 0.58f + (float)IslandMapMath.Rand(cx * 2.0, cz) * 0.45f;
                    float top = h - 0.10f - (float)IslandMapMath.Rand(cz, cx * 2.0) * 0.45f + (IslandMapMath.Rand(cx, cz * 3.0) > 0.96 ? 0.3f : 0f);
                    float colH = Mathf.Max(0.4f, top - bottom);
                    int k = Mathf.FloorToInt((float)IslandMapMath.Rand(cx * 5.0, cz * 5.0) * 4f) % 4;

                    Vector3 posU = IslandMapMath.ThreeToUnity((float)cx, (top + bottom) * 0.5f, (float)cz);
                    float yawDeg = -(float)(IslandMapMath.Rand(cx, cz) * 6.0) * Mathf.Rad2Deg;
                    // BuildCliffColumn uses unit diameter (radius 0.5), whereas world-island.js basalt(rx, h, rz) uses rx/rz as radius -> multiply XZ by 2.
                    Vector3 scl = new(r * 2f * (0.85f + (float)IslandMapMath.Rand(cz, 1.0) * 0.3f), colH, r * 2f);
                    GameObject col = SpawnPrefab(lib.PfCliffColumns[k], parent, $"Cliff_{idx++}", posU, Quaternion.Euler(0f, yawDeg, 0f), scl);
                    col.isStatic = true;
                }
            }
        }

        private static void PlaceStairsAndArches(Transform parent, IslandAssetLibrary lib, Action<float, float, float> blockThree)
        {
            for (int index = 0; index < IslandMapMath.Stairs.Length; index++)
            {
                IslandMapMath.StairDef s = IslandMapMath.Stairs[index];
                Transform stairRoot = CreateGroup(parent, $"Stairs_{index}");
                int n = Mathf.Max(4, Mathf.RoundToInt((s.ToH - s.FromH) / 0.3f));

                Vector3 dirU = ThreeUVDirToUnity(s.Dir);
                Quaternion baseRot = Quaternion.LookRotation(dirU, Vector3.up);
                float run = s.Len / n;
                float rise = (s.ToH - s.FromH) / n;

                Vector3 AlongUnity(float t, float off = 0f)
                {
                    float u = s.A.x + s.Dir.x * s.Len * t + s.Dir.y * off;
                    float v = s.A.y + s.Dir.y * s.Len * t - s.Dir.x * off;
                    return IslandMapMath.UVToUnityPos(u, v, 0f);
                }

                for (int k = 0; k < n; k++)
                {
                    float t = (k + 0.5f) / n;
                    float top = s.FromH + rise * (k + 0.5f);
                    float deep = rise + 0.75f;
                    Vector3 p = AlongUnity(t);
                    p.y = top - deep * 0.5f;

                    float jitterYaw = (IslandMapMath.Rand(k, index) - 0.5f) * 1.8f;
                    GameObject tread = SpawnPrefab(
                        lib.PfStairTread,
                        stairRoot,
                        $"Tread_{k}",
                        p,
                        baseRot * Quaternion.Euler(0f, jitterYaw, 0f),
                        new Vector3(s.Width * 2f - 0.1f, deep, run * 1.08f));
                    tread.isStatic = true;

                    for (int side = -1; side <= 1; side += 2)
                    {
                        Vector3 cp = AlongUnity(t, (s.Width + 0.14f) * side);
                        float tall = deep + 0.32f + IslandMapMath.Rand(k, side + index) * 0.06f;
                        cp.y = top + 0.32f - tall * 0.5f;
                        GameObject cheek = SpawnPrefab(
                            lib.PfStairCheek,
                            stairRoot,
                            $"Cheek_{k}_{(side < 0 ? "L" : "R")}",
                            cp,
                            baseRot,
                            new Vector3(0.36f, tall, run * 1.02f));
                        cheek.isStatic = true;
                    }
                }

                if (s.Arch)
                {
                    float baseH = s.FromH;
                    bool broken = index == 2;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float off = s.Width + 0.45f;
                        float u = s.A.x + s.Dir.x * 0.5f + s.Dir.y * off * side;
                        float v = s.A.y + s.Dir.y * 0.5f - s.Dir.x * off * side;
                        Vector2 xzT = IslandMapMath.UVToThreeXZ(u, v);
                        blockThree(xzT.x, xzT.y, 0.55f);

                        int blocks = (broken && side > 0) ? 2 : 4;
                        for (int k = 0; k < blocks; k++)
                        {
                            Vector3 bp = IslandMapMath.ThreeToUnity(
                                xzT.x + (IslandMapMath.Rand(k, side) - 0.5f) * 0.1f,
                                baseH + 0.45f + k * 0.85f,
                                xzT.y);
                            Quaternion rot = baseRot * Quaternion.Euler(0f, (IslandMapMath.Rand(side, k) - 0.5f) * 11f, 0f);
                            GameObject blk = SpawnPrefab(
                                (k % 2 == 1) ? lib.PfStairTread : lib.PfStairCheek,
                                stairRoot,
                                $"ArchCol_{(side < 0 ? "L" : "R")}_{k}",
                                bp,
                                rot,
                                new Vector3(0.78f, 0.84f, 0.78f));
                            blk.isStatic = true;
                        }
                    }

                    if (!broken)
                    {
                        Vector3 lintelPos = IslandMapMath.UVToUnityPos(s.A.x + s.Dir.x * 0.5f, s.A.y + s.Dir.y * 0.5f, baseH + 3.65f);
                        SpawnPrefab(lib.PfStairTread, stairRoot, "ArchLintelTop", lintelPos, baseRot, new Vector3(s.Width * 2f + 1.9f, 0.55f, 0.95f)).isStatic = true;
                        lintelPos.y = baseH + 3.25f;
                        SpawnPrefab(lib.PfStairCheek, stairRoot, "ArchLintelSub", lintelPos, baseRot, new Vector3(s.Width * 2f + 1.5f, 0.25f, 0.80f)).isStatic = true;
                    }
                }
            }
        }

        private static void PlaceFlagstones(Transform parent, IslandAssetLibrary lib)
        {
            const int size = IslandMapMath.GridSize;
            const float min = IslandMapMath.GridMin;
            const float cell = IslandMapMath.GridCell;

            float HAt(int i, int j) => (i < 0 || j < 0 || i >= size || j >= size) ? -3f : lib.HeightGrid[j * size + i];
            float HBil(float xT, float zT)
            {
                float fx = (xT - min) / cell - 0.5f;
                float fz = (zT - min) / cell - 0.5f;
                int i = Mathf.FloorToInt(fx);
                int j = Mathf.FloorToInt(fz);
                float a = fx - i;
                float b = fz - j;
                return (HAt(i, j) * (1f - a) + HAt(i + 1, j) * a) * (1f - b)
                     + (HAt(i, j + 1) * (1f - a) + HAt(i + 1, j + 1) * a) * b;
            }

            Transform root = CreateGroup(parent, "Flagstones");
            List<Vector3> placed = new(); // (xT, zT, r)
            int count = 0;

            void TryAddStone(float u, float v, float yawDeg, float sx, float sz, int seed)
            {
                Vector2 xzT = IslandMapMath.UVToThreeXZ(u, v);
                float r = Mathf.Max(sx, sz) * 0.45f;
                for (int i = 0; i < placed.Count; i++)
                {
                    if (Vector2.Distance(new Vector2(placed[i].x, placed[i].y), xzT) < placed[i].z + r) return;
                }

                int ci = Mathf.FloorToInt((xzT.x - min) / cell);
                int cj = Mathf.FloorToInt((xzT.y - min) / cell);
                float h = HAt(ci, cj);
                if (h < 0.35f) return;
                if (ci >= 0 && cj >= 0 && ci < size && cj < size && lib.StairGrid[cj * size + ci]) return;
                float maxDiff = Mathf.Max(
                    Mathf.Max(Mathf.Abs(HAt(ci + 1, cj) - h), Mathf.Abs(HAt(ci - 1, cj) - h)),
                    Mathf.Max(Mathf.Abs(HAt(ci, cj + 1) - h), Mathf.Abs(HAt(ci, cj - 1) - h)));
                if (maxDiff > 0.35f) return;

                placed.Add(new Vector3(xzT.x, xzT.y, r));
                float y = HBil(xzT.x, xzT.y) + 0.035f - 0.07f;
                Vector3 posU = IslandMapMath.ThreeToUnity(xzT.x, y, xzT.y);
                SpawnPrefab(lib.PfFlagstone, root, $"Flagstone_{count++}", posU, Quaternion.Euler(0f, yawDeg, 0f), new Vector3(sx, 0.14f, sz)).isStatic = true;
            }

            for (int index = 0; index < IslandMapMath.Stairs.Length; index++)
            {
                IslandMapMath.StairDef s = IslandMapMath.Stairs[index];
                float baseYaw = Quaternion.LookRotation(ThreeUVDirToUnity(s.Dir), Vector3.up).eulerAngles.y;

                (Vector2 e, Vector2 d)[] ends =
                {
                    (s.A, -s.Dir),
                    (s.A + s.Dir * s.Len, s.Dir),
                };

                for (int ei = 0; ei < ends.Length; ei++)
                {
                    for (int k = 0; k < 12; k++)
                    {
                        int seed = index * 37 + ei * 17 + k;
                        float dist = 0.5f + (float)IslandMapMath.Rand(seed, 1.3) * 2.8f;
                        float lat = ((float)IslandMapMath.Rand(seed, 2.7) - 0.5f) * (s.Width * 2.1f + dist * 0.35f);
                        float u = ends[ei].e.x + ends[ei].d.x * dist + ends[ei].d.y * lat;
                        float v = ends[ei].e.y + ends[ei].d.y * dist - ends[ei].d.x * lat;
                        TryAddStone(u, v, baseYaw + ((float)IslandMapMath.Rand(seed, 3.9) - 0.5f) * 18.3f,
                            0.46f + (float)IslandMapMath.Rand(seed, 4.1) * 0.48f,
                            0.40f + (float)IslandMapMath.Rand(seed, 5.3) * 0.42f, seed);
                    }
                }
            }

            Vector2 shrineC = IslandMapMath.SpotShrineUV;
            for (int k = 0; k < 22; k++)
            {
                float a = (k / 22f) * Mathf.PI * 2f + (float)IslandMapMath.Rand(k, 8.1) * 0.25f;
                float rad = (3.1f + (float)IslandMapMath.Rand(k, 9.2) * 2.4f) * IslandMapMath.K;
                TryAddStone(shrineC.x + Mathf.Cos(a) * rad, shrineC.y + Mathf.Sin(a) * rad,
                    a * Mathf.Rad2Deg + ((float)IslandMapMath.Rand(k, 6.4) - 0.5f) * 22.9f,
                    0.50f + (float)IslandMapMath.Rand(k, 7.1) * 0.42f,
                    0.44f + (float)IslandMapMath.Rand(k, 7.8) * 0.38f, k + 200);
            }
        }

        private static void PlaceBridge(Transform parent, IslandAssetLibrary lib)
        {
            IslandMapMath.PlatformDef p = IslandMapMath.Bridge;
            Transform bridgeRoot = CreateGroup(parent, "WoodenBridge");
            Vector3 dirU = ThreeUVDirToUnity(p.Dir);
            Quaternion baseRot = Quaternion.LookRotation(dirU, Vector3.up);

            int boards = Mathf.RoundToInt(p.Len / 0.32f);
            for (int k = 0; k < boards; k++)
            {
                float t = (k + 0.5f) / boards;
                float u = p.A.x + p.Dir.x * p.Len * t;
                float v = p.A.y + p.Dir.y * p.Len * t;
                float wide = p.Width * 2f + (IslandMapMath.Rand(k, 7f) - 0.5f) * 0.12f;
                Vector3 posU = IslandMapMath.UVToUnityPos(u, v, p.Height - 0.06f + (IslandMapMath.Rand(k, p.Len) - 0.5f) * 0.04f);
                Quaternion rot = baseRot * Quaternion.Euler(0f, (IslandMapMath.Rand(p.Len, k) - 0.5f) * 4f, 0f);
                SpawnPrefab(lib.PfBridgePlank, bridgeRoot, $"Plank_{k}", posU, rot, new Vector3(wide, 0.11f, 0.28f)).isStatic = true;
            }

            int posts = Mathf.Max(2, Mathf.RoundToInt(p.Len / 1.5f) + 1);
            for (int k = 0; k < posts; k++)
            {
                float t = k / (float)(posts - 1);
                for (int side = -1; side <= 1; side += 2)
                {
                    float off = (p.Width - 0.06f) * side;
                    float u = p.A.x + p.Dir.x * p.Len * t + p.Dir.y * off;
                    float v = p.A.y + p.Dir.y * p.Len * t - p.Dir.x * off;
                    float bot = p.Height - 1.2f;
                    float top = p.Height + 0.75f;
                    Vector3 posU = IslandMapMath.UVToUnityPos(u, v, (top + bot) * 0.5f);
                    SpawnPrefab(lib.PfBridgePost, bridgeRoot, $"Post_{k}_{(side < 0 ? "L" : "R")}", posU, Quaternion.Euler(0f, k * 45f, 0f), new Vector3(0.28f, top - bot, 0.28f)).isStatic = true;
                }
            }

            for (int side = -1; side <= 1; side += 2)
            {
                float off = (p.Width - 0.05f) * side;
                float u = p.A.x + p.Dir.x * p.Len * 0.5f + p.Dir.y * off;
                float v = p.A.y + p.Dir.y * p.Len * 0.5f - p.Dir.x * off;
                Vector3 posU = IslandMapMath.UVToUnityPos(u, v, p.Height + 0.66f);
                SpawnPrefab(lib.PfBridgeRail, bridgeRoot, $"Rail_{(side < 0 ? "L" : "R")}", posU, baseRot, new Vector3(0.10f, 0.10f, p.Len)).isStatic = true;
            }
        }

        private static Renderer PlaceStarShrine(Transform parent, IslandAssetLibrary lib, Action<float, float, float> blockThree, out Transform rigelStarFlare)
        {
            Vector3 shrinePosU = IslandMapMath.UVToUnityPos(IslandMapMath.DaisCenterUV.x, IslandMapMath.DaisCenterUV.y, IslandMapMath.DaisHeight);
            GameObject shrineInst = SpawnPrefab(lib.PfStarShrine, parent, "StarShrine", shrinePosU, Quaternion.identity, Vector3.one);
            Transform beamT = shrineInst.transform.Find("BeaconBeam");
            Renderer beamRend = beamT != null ? beamT.GetComponent<Renderer>() : null;
            rigelStarFlare = shrineInst.transform.Find("RigelStarFlare");

            Transform ringRoot = CreateGroup(parent, "Shrine_StandingStones");
            int[] angles = { -168, -142, -116, -92, -66, -40, -14, 12, 196, 168 };
            for (int k = 0; k < angles.Length; k++)
            {
                float a = angles[k] * Mathf.Deg2Rad;
                float r = (5.3f + IslandMapMath.Rand(k, 2f) * 0.5f) * IslandMapMath.K;
                float u = IslandMapMath.DaisCenterUV.x + Mathf.Cos(a) * r * 1.2f;
                float v = IslandMapMath.DaisCenterUV.y + Mathf.Sin(a) * r * 0.82f;
                Vector2 xzT = IslandMapMath.UVToThreeXZ(u, v);
                float ground = IslandMapMath.HeightAtThree(xzT.x, xzT.y);
                if (Mathf.Abs(ground - IslandMapMath.LevelTop) > 0.35f) continue;

                bool back = Mathf.Sin(a) < -0.3f;
                float tall = back ? (2.8f + IslandMapMath.Rand(k, 5f) * 1.8f) : (1.4f + IslandMapMath.Rand(k, 5f) * 1.2f);
                Vector3 posU = IslandMapMath.ThreeToUnity(xzT.x, ground - 0.2f, xzT.y);
                Vector3 toShrine = shrinePosU - posU;
                toShrine.y = 0f;
                Quaternion rot = Quaternion.LookRotation(toShrine.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, (IslandMapMath.Rand(k, 8f) - 0.5f) * 7f);

                GameObject stone = SpawnPrefab(lib.PfStandingStone, ringRoot, $"StandingStone_{k}", posU, rot, new Vector3(1f, tall, 1f));
                stone.isStatic = true;
                if (back && k % 3 == 0)
                {
                    Transform rune = stone.transform.Find("StarRune");
                    if (rune != null) rune.gameObject.SetActive(true);
                }
                blockThree(xzT.x, xzT.y, 0.6f);
            }

            return beamRend;
        }

        private static void PlaceCampAndStall(
            Transform landmarksParent,
            Transform lampsParent,
            IslandAssetLibrary lib,
            Action<float, float, float> blockThree,
            List<IslandEnvironmentAnimator.LampEntry> lampAnims,
            List<Transform> flameAnims,
            List<Transform> fireHaloAnims)
        {
            // 1. Plateau Campfire at lay(-9.9, -7.1)
            Vector2 fireUV = IslandMapMath.Lay(-9.9f, -7.1f);
            Vector2 fireXZ = IslandMapMath.UVToThreeXZ(fireUV.x, fireUV.y);
            float fireH = IslandMapMath.HeightAtThree(fireXZ.x, fireXZ.y);
            GameObject fireInst = SpawnPrefab(lib.PfCampfire, landmarksParent, "Plateau_Campfire", IslandMapMath.ThreeToUnity(fireXZ.x, fireH, fireXZ.y), Quaternion.identity, Vector3.one);
            Transform flameT = fireInst.transform.Find("Flame");
            if (flameT != null) flameAnims.Add(flameT);
            Transform fireHaloT = fireInst.transform.Find("FireHalo");
            if (fireHaloT != null) fireHaloAnims.Add(fireHaloT);
            Light fireLight = fireInst.GetComponentInChildren<Light>();
            if (fireLight != null) lampAnims.Add(new IslandEnvironmentAnimator.LampEntry { PointLight = fireLight, BaseIntensity = fireLight.intensity, Phase = 0.5f, PoolRadius = 3.6f, PoolYOffset = -0.05f });
            blockThree(fireXZ.x, fireXZ.y, 1.0f);

            // 2. Plateau Fence along drop
            Vector2[] fencePts =
            {
                IslandMapMath.Lay(-17.2f, -5.4f),
                IslandMapMath.Lay(-16.2f, -2.6f),
                IslandMapMath.Lay(-13.8f, -1.4f),
                IslandMapMath.Lay(-11.2f, -1.2f),
            };
            Transform fenceRoot = CreateGroup(landmarksParent, "Plateau_Fence");
            int postIdx = 0;
            for (int k = 1; k < fencePts.Length; k++)
            {
                Vector2 a = fencePts[k - 1];
                Vector2 b = fencePts[k];
                int steps = Mathf.Max(1, Mathf.RoundToInt(Vector2.Distance(a, b) / 1.6f));
                for (int s = 0; s <= steps; s++)
                {
                    Vector2 uvP = Vector2.Lerp(a, b, s / (float)steps);
                    Vector2 xzP = IslandMapMath.UVToThreeXZ(uvP.x, uvP.y);
                    float hp = IslandMapMath.HeightAtThree(xzP.x, xzP.y);
                    if (Mathf.Abs(hp - IslandMapMath.LevelMid) > 0.35f) continue;

                    Vector3 pU = IslandMapMath.ThreeToUnity(xzP.x, hp + 0.65f, xzP.y);
                    SpawnPrefab(lib.PfFencePost, fenceRoot, $"Post_{postIdx++}", pU, Quaternion.Euler(0f, (IslandMapMath.Rand(s, k) - 0.5f) * 18f, (IslandMapMath.Rand(k, s) - 0.5f) * 6f), new Vector3(0.17f, 1.3f, 0.17f)).isStatic = true;
                    blockThree(xzP.x, xzP.y, 0.25f);

                    if (s == steps) continue;
                    Vector2 uvQ = Vector2.Lerp(a, b, (s + 1) / (float)steps);
                    Vector2 xzQ = IslandMapMath.UVToThreeXZ(uvQ.x, uvQ.y);
                    float hq = IslandMapMath.HeightAtThree(xzQ.x, xzQ.y);
                    if (Mathf.Abs(hq - IslandMapMath.LevelMid) > 0.35f) continue;

                    Vector3 qU = IslandMapMath.ThreeToUnity(xzQ.x, hq, xzQ.y);
                    Vector3 pBase = IslandMapMath.ThreeToUnity(xzP.x, hp, xzP.y);
                    Vector3 seg = qU - pBase;
                    float segLen = new Vector2(seg.x, seg.z).magnitude;
                    Quaternion segRot = Quaternion.LookRotation(new Vector3(seg.x, 0f, seg.z).normalized, Vector3.up);
                    Vector3 midU = (pBase + qU) * 0.5f;
                    SpawnPrefab(lib.PfFenceRail, fenceRoot, $"RailLow_{postIdx}", midU + Vector3.up * 0.50f, segRot, new Vector3(0.09f, 0.12f, segLen)).isStatic = true;
                    SpawnPrefab(lib.PfFenceRail, fenceRoot, $"RailHi_{postIdx}", midU + Vector3.up * 1.02f, segRot, new Vector3(0.09f, 0.12f, segLen)).isStatic = true;
                    // Exact world-island.js line 1922: rail segment blockers at f = 0.25, 0.50, 0.75
                    for (float f = 0.25f; f < 1f; f += 0.25f)
                    {
                        blockThree(Mathf.Lerp(xzP.x, xzQ.x, f), Mathf.Lerp(xzP.y, xzQ.y, f), 0.25f);
                    }
                }
            }

            // 3. Camp Crates & Barrels
            void PlaceCrate(float uRaw, float vRaw, float s, float yawRad, string name)
            {
                Vector2 uv = IslandMapMath.Lay(uRaw, vRaw);
                Vector2 xz = IslandMapMath.UVToThreeXZ(uv.x, uv.y);
                float h = IslandMapMath.HeightAtThree(xz.x, xz.y);
                SpawnPrefab(lib.PfCrate, landmarksParent, name, IslandMapMath.ThreeToUnity(xz.x, h, xz.y), Quaternion.Euler(0f, yawRad * Mathf.Rad2Deg, 0f), Vector3.one * (s * 1.4f)).isStatic = true;
                blockThree(xz.x, xz.y, 0.6f * s * 1.4f);
            }
            void PlaceBarrel(float uRaw, float vRaw, float s, string name)
            {
                Vector2 uv = IslandMapMath.Lay(uRaw, vRaw);
                Vector2 xz = IslandMapMath.UVToThreeXZ(uv.x, uv.y);
                float h = IslandMapMath.HeightAtThree(xz.x, xz.y);
                SpawnPrefab(lib.PfBarrel, landmarksParent, name, IslandMapMath.ThreeToUnity(xz.x, h, xz.y), Quaternion.identity, Vector3.one * (s * 1.5f)).isStatic = true;
                blockThree(xz.x, xz.y, 0.45f * s * 1.5f);
            }

            PlaceCrate(-15.6f, -8.4f, 1.0f, 0.3f, "Camp_Crate_0");
            PlaceCrate(-15.9f, -7.3f, 0.7f, 0.9f, "Camp_Crate_1");
            PlaceBarrel(-14.9f, -9.4f, 1.0f, "Camp_Barrel_0");
            PlaceBarrel(-14.2f, -9.8f, 0.85f, "Camp_Barrel_1");

            // 4. Meadow Market Stall at lay(-0.8, 7.8)
            Vector2 stallUV = IslandMapMath.Lay(-0.8f, 7.8f);
            Vector2 stallXZ = IslandMapMath.UVToThreeXZ(stallUV.x, stallUV.y);
            float stallH = GridHeightAt(lib.HeightGrid, stallXZ.x, stallXZ.y);
            Quaternion stallRot = TowardPathRotation(stallUV);
            SpawnPrefab(lib.PfMarketStall, landmarksParent, "Meadow_MarketStall", IslandMapMath.ThreeToUnity(stallXZ.x, stallH, stallXZ.y), stallRot, Vector3.one * 1.5f).isStatic = true;
            blockThree(stallXZ.x, stallXZ.y, 1.15f * 1.5f);

            // 5. Pathside Lantern Posts (exact world-island.js lines 1984-1992)
            (int pathIdx, float along, int side)[] pathLamps =
            {
                (3, 1.4f,  1),
                (4, 5.0f, -1),
                (5, 7.0f,  1),
                (4, 8.6f,  1),
                (6, 1.5f, -1),
                (9, 1.6f,  1),
                (10, 1.1f, -1),
            };

            for (int i = 0; i < pathLamps.Length; i++)
            {
                var (pIdx, along, side) = pathLamps[i];
                Vector2[] pts = IslandMapMath.PathsUV[pIdx];
                float left = along;
                for (int k = 1; k < pts.Length; k++)
                {
                    float len = Vector2.Distance(pts[k - 1], pts[k]);
                    if (left > len && k < pts.Length - 1) { left -= len; continue; }
                    float t = Mathf.Clamp01(left / Mathf.Max(len, 1e-4f));
                    Vector2 d = (pts[k] - pts[k - 1]) / Mathf.Max(len, 1e-4f);
                    Vector2 uv = Vector2.Lerp(pts[k - 1], pts[k], t) + new Vector2(d.y, -d.x) * (side * 1.55f);

                    IslandMapMath.TerrainSample ts = IslandMapMath.TerrainAtUV(uv.x, uv.y);
                    if (ts.Stair != null || IslandMapMath.HasPlatformAtUV(uv.x, uv.y, out _) || IslandMapMath.PathDist(uv.x, uv.y) < 1.3f) break;
                    Vector2 xz = IslandMapMath.UVToThreeXZ(uv.x, uv.y);
                    if (!FlatAtGrid(lib.HeightGrid, xz.x, xz.y, 0.5f, out float h)) break;

                    GameObject lamp = SpawnPrefab(lib.PfLampPost, lampsParent, $"PathLamp_{i}", IslandMapMath.ThreeToUnity(xz.x, h, xz.y), TowardPathRotation(uv), Vector3.one * 1.85f);
                    Light pt = lamp.GetComponentInChildren<Light>();
                    if (pt != null) lampAnims.Add(new IslandEnvironmentAnimator.LampEntry { PointLight = pt, BaseIntensity = pt.intensity, Phase = i * 1.3f, PoolRadius = 3.4f, PoolYOffset = -1.4f });
                    blockThree(xz.x, xz.y, 0.45f);
                    break;
                }
            }
        }

        private static void PlaceGroundPropsAndRuins(
            Transform ruinsParent,
            Transform lampsParent,
            Transform natureParent,
            IslandAssetLibrary lib,
            Action<float, float, float> blockThree,
            List<IslandEnvironmentAnimator.LampEntry> lampAnims)
        {
            // 1. Hand-placed lower-island props (world-ground.js)
            for (int k = 0; k < IslandMapMath.GroundPlaces.Length; k++)
            {
                IslandMapMath.GroundPlace item = IslandMapMath.GroundPlaces[k];
                Vector2 uv = IslandMapMath.Lay(item.U, item.V);
                Vector2 xz = IslandMapMath.UVToThreeXZ(uv.x, uv.y);
                float h = IslandMapMath.HeightAtThree(xz.x, xz.y);
                if (h < 0.2f) continue;

                Vector3 posU = IslandMapMath.ThreeToUnity(xz.x, h, xz.y);
                Quaternion rot = Quaternion.Euler(0f, -item.Ry * Mathf.Rad2Deg, 0f);

                if (item.Kind == "pillar")
                {
                    Transform pRoot = CreateGroup(ruinsParent, $"LowerPillar_{k}");
                    pRoot.position = posU;
                    SpawnPrefab(lib.PfRuinPillarBase, pRoot, "Base", posU + Vector3.up * 0.12f, rot, new Vector3(1.44f, 0.24f, 1.44f)).isStatic = true;
                    for (int b = 0; b < item.Blocks; b++)
                    {
                        bool broken = b == item.Blocks - 1 && item.Blocks > 2;
                        float rad = (0.48f - b * 0.04f) * 2f;
                        SpawnPrefab(lib.PfRuinPillarBlock, pRoot, $"Drum_{b}", posU + Vector3.up * (0.38f + b * 0.74f), rot * Quaternion.Euler(0f, b * 10f, 0f), new Vector3(rad, broken ? 0.46f : 0.70f, rad)).isStatic = true;
                    }
                    blockThree(xz.x, xz.y, 0.55f);
                }
                else if (item.Kind == "ruin")
                {
                    Transform rRoot = CreateGroup(ruinsParent, $"LowerRuin_{k}");
                    rRoot.SetPositionAndRotation(posU, rot);
                    for (int b = 0; b < item.Blocks; b++)
                    {
                        float tall = b == item.Blocks - 1 ? 0.72f : 1.2f;
                        Vector3 localP = new((b - (item.Blocks - 1) * 0.5f) * 0.72f, tall * 0.5f, 0f);
                        SpawnPrefab((b % 2 == 1) ? lib.PfStairTread : lib.PfStairCheek, rRoot, $"Wall_{b}", rRoot.TransformPoint(localP), rot, new Vector3(0.64f, tall, 0.40f)).isStatic = true;
                    }
                    Vector3 fallenLocal = new(item.Blocks * 0.32f, 0.18f, 0.55f);
                    SpawnPrefab(lib.PfStairCheek, rRoot, "FallenSlab", rRoot.TransformPoint(fallenLocal), rot * Quaternion.Euler(8.5f, 0f, 90f), new Vector3(0.78f, 0.16f, 0.42f)).isStatic = true;
                    blockThree(xz.x, xz.y, 0.80f);
                }
                else if (item.Kind == "stones")
                {
                    SpawnPrefab(lib.PfStoneCluster, natureParent, $"LowerStones_{k}", posU, rot, Vector3.one * item.Scale).isStatic = true;
                    blockThree(xz.x, xz.y, item.Scale * 0.7f);
                }
                else if (item.Kind == "lamp")
                {
                    Vector2 faceUV = IslandMapMath.Lay(item.FaceU, item.FaceV);
                    Vector3 targetU = IslandMapMath.UVToUnityPos(faceUV.x, faceUV.y, h);
                    Vector3 dir = targetU - posU; dir.y = 0f;
                    Quaternion lampRot = dir.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : Quaternion.identity;
                    GameObject lamp = SpawnPrefab(lib.PfLampPost, lampsParent, $"LowerLamp_{k}", posU, lampRot, Vector3.one * 1.55f);
                    Light pt = lamp.GetComponentInChildren<Light>();
                    if (pt != null) lampAnims.Add(new IslandEnvironmentAnimator.LampEntry { PointLight = pt, BaseIntensity = pt.intensity, Phase = k + 4.2f, PoolRadius = 3.4f, PoolYOffset = -1.4f });
                    // Exact world-island.js lines 2029-2031: groundPlaces "lamp" does not push to blockers.
                }
            }

            // 2. Upper Shrine Path Ruins + Fallen Columns (world-island.js lines 2059-2067)
            (float lu, float lv, int blocks)[] upperRuins =
            {
                (-4.4f, -7.6f, 3),
                (-5.6f, -9.4f, 2),
                (4.4f,  -9.8f, 3),
                (2.4f, -10.2f, 1),
                (-3.0f, -3.2f, 2),
                (6.4f, -12.4f, 2),
                (-6.6f, -13.2f, 3),
            };
            for (int k = 0; k < upperRuins.Length; k++)
            {
                var (lu, lv, blocks) = upperRuins[k];
                Vector2 uv = IslandMapMath.Lay(lu, lv);
                Vector2 xz = IslandMapMath.UVToThreeXZ(uv.x, uv.y);
                float h = IslandMapMath.HeightAtThree(xz.x, xz.y);
                if (h < 2.0f) continue;

                Vector3 posU = IslandMapMath.ThreeToUnity(xz.x, h, xz.y);
                Transform pRoot = CreateGroup(ruinsParent, $"UpperRuin_{k}");
                pRoot.position = posU;
                SpawnPrefab(lib.PfRuinPillarBase, pRoot, "Base", posU + Vector3.up * 0.10f, Quaternion.identity, new Vector3(1.2f, 0.24f, 1.2f)).isStatic = true;
                for (int b = 0; b < blocks; b++)
                {
                    SpawnPrefab(lib.PfRuinPillarBlock, pRoot, $"Drum_{b}", posU + Vector3.up * (0.40f + b * 0.78f), Quaternion.Euler(0f, b * 23f, 0f), new Vector3(0.84f, 0.74f, 0.84f)).isStatic = true;
                }
                blockThree(xz.x, xz.y, 0.65f);

                if (k % 3 == 0)
                {
                    Vector3 fallenU = IslandMapMath.ThreeToUnity(xz.x + 0.9f, h + 0.30f, xz.y + 0.5f);
                    SpawnPrefab(lib.PfFallenColumn, pRoot, "FallenColumn", fallenU, Quaternion.Euler(0f, k * 57f, 90f), new Vector3(0.72f, 1.50f, 0.72f)).isStatic = true;
                }
            }
        }

        private static void PlaceNatureScatter(Transform parent, IslandAssetLibrary lib, List<Vector3> blockersThree)
        {
            Transform treesRoot = CreateGroup(parent, "Trees");
            Transform bushesRoot = CreateGroup(parent, "Bushes");
            Transform rocksRoot = CreateGroup(parent, "Rocks");
            Transform flowersRoot = CreateGroup(parent, "Flowers");

            // Exact world-island.js lines 2070-2078 keepClear: all 12 MAP.spots (r=3.4), shrine (7*K),
            // games plaza (u, v + 1.2*K, 5*K), plus all 11 world-data.js stop clear circles from world.js.
            List<Vector3> keepClearUV = new(40);
            for (int s = 0; s < IslandMapMath.AllSpotsUV.Length; s++)
            {
                keepClearUV.Add(new Vector3(IslandMapMath.AllSpotsUV[s].x, IslandMapMath.AllSpotsUV[s].y, 3.4f));
            }
            keepClearUV.Add(new Vector3(IslandMapMath.SpotShrineUV.x, IslandMapMath.SpotShrineUV.y, 7f * IslandMapMath.K));
            keepClearUV.Add(new Vector3(IslandMapMath.SpotPlazaUV.x, IslandMapMath.SpotPlazaUV.y + 1.2f * IslandMapMath.K, 5f * IslandMapMath.K));

            Vector3[] stopClearsThree = IslandMapMath.BuildWorldStopClearZonesThree();
            for (int c = 0; c < stopClearsThree.Length; c++)
            {
                Vector2 cuv = IslandMapMath.ThreeXZToUV(stopClearsThree[c].x, stopClearsThree[c].y);
                keepClearUV.Add(new Vector3(cuv.x, cuv.y, stopClearsThree[c].z));
            }

            void Scatter(
                int count,
                double spacing,
                Func<IslandMapMath.TerrainSample, double, double, bool> accept,
                Action<float, float, float, int, double, double> place,
                bool avoidBlockers)
            {
                List<Vector2> taken = new();
                for (int k = 0; k < count; k++)
                {
                    // Exact IEEE-754 double arithmetic matching world-island.js lines 2086-2088 bit-for-bit
                    double xTd = IslandMapMath.GridMin + IslandMapMath.Rand(k * 1.37 + spacing, 2.1) * IslandMapMath.GridSpan;
                    double zTd = IslandMapMath.GridMin + IslandMapMath.Rand(k * 2.11, 5.3 + spacing) * IslandMapMath.GridSpan;
                    float xT = (float)xTd;
                    float zT = (float)zTd;
                    double u = (xTd - zTd) * 0.7071067811865475;
                    double v = (xTd + zTd) * 0.7071067811865475;
                    Vector2 uv = new((float)u, (float)v);

                    bool blocked = false;
                    for (int c = 0; c < keepClearUV.Count; c++)
                    {
                        float du = uv.x - keepClearUV[c].x;
                        float dv = uv.y - keepClearUV[c].y;
                        if (Mathf.Sqrt(du * du + dv * dv) < keepClearUV[c].z) { blocked = true; break; }
                    }
                    if (blocked) continue;

                    if (avoidBlockers)
                    {
                        for (int b = 0; b < blockersThree.Count; b++)
                        {
                            float dx = xT - blockersThree[b].x;
                            float dz = zT - blockersThree[b].y;
                            if (Mathf.Sqrt(dx * dx + dz * dz) < blockersThree[b].z + 0.7f) { blocked = true; break; }
                        }
                        if (blocked) continue;
                    }

                    if (IslandMapMath.HasPlatformAtUV(uv.x, uv.y, out _) || IslandMapMath.RiverDist(uv.x, uv.y) < IslandMapMath.RiverWidth + 1.2f) continue;
                    IslandMapMath.TerrainSample ts = IslandMapMath.TerrainAtUV(uv.x, uv.y);
                    if (ts.Stair != null || !accept(ts, u, v)) continue;

                    for (int t = 0; t < taken.Count; t++)
                    {
                        float dx = taken[t].x - xT;
                        float dz = taken[t].y - zT;
                        if (Mathf.Sqrt(dx * dx + dz * dz) < (float)spacing) { blocked = true; break; }
                    }
                    if (blocked) continue;

                    if (!FlatAtGrid(lib.HeightGrid, xT, zT, 0.9f, out float h)) continue;
                    taken.Add(new Vector2(xT, zT));
                    place(xT, h, zT, k, u, v);
                }
            }

            // 1. Trees (Round & Pine, exact world-island.js lines 2102-2121)
            int treeIdx = 0;
            Scatter(
                2200,
                2.9,
                (t, u, v) =>
                {
                    if (t.Region == null || t.Region.Height <= 2f) return false;
                    bool open = t.Region.Name == "meadow";
                    return IslandMapMath.PathDist((float)u, (float)v) > (open ? 3.0f : 2.1f) &&
                           IslandMapMath.Fbm(u * 0.16 + 3.0, v * 0.16) > (open ? 0.60 : 0.43);
                },
                (xT, h, zT, k, u, v) =>
                {
                    float s = 1.3f + (float)IslandMapMath.Rand(k, 9.0) * 0.6f;
                    bool isRound = IslandMapMath.Fbm(u * 0.3 - 7.0, v * 0.3 + 2.0) > 0.55 && v > -10.0;
                    GameObject pf = isRound ? lib.PfTreesRound[k % lib.PfTreesRound.Length] : lib.PfTreesPine[k % lib.PfTreesPine.Length];
                    Vector3 posU = IslandMapMath.ThreeToUnity(xT, h - 0.05f, zT);
                    float yawDeg = -(float)(IslandMapMath.Rand(k, 3.0) * 6.0) * Mathf.Rad2Deg;
                    SpawnPrefab(pf, treesRoot, $"Tree_{treeIdx++}", posU, Quaternion.Euler(0f, yawDeg, 0f), Vector3.one * s);
                    blockersThree.Add(new Vector3(xT, zT, 0.75f));
                },
                avoidBlockers: true);

            // 2. Bushes & Rocks (exact world-island.js lines 2122-2149)
            int rockIdx = 0, bushIdx = 0;
            Scatter(
                1200,
                1.6,
                (t, u, v) =>
                    t.Region != null &&
                    t.Region.Height > 0.3f &&
                    IslandMapMath.PathDist((float)u, (float)v) > 1.1f &&
                    t.Region.Name != "ground" &&
                    (t.Region.Name != "meadow" || IslandMapMath.Fbm(u * 0.16 + 3.0, v * 0.16) > 0.52),
                (xT, h, zT, k, u, v) =>
                {
                    if (k % 3 == 0)
                    {
                        float s = 0.35f + (float)IslandMapMath.Rand(k, 1.0) * 0.4f;
                        Vector3 posU = IslandMapMath.ThreeToUnity(xT, h + (s > 0.6f ? 0f : s * 0.2f), zT);
                        GameObject pf = s > 0.6f ? lib.PfStoneCluster : lib.PfRocks[k % lib.PfRocks.Length];
                        Vector3 scl = s > 0.6f ? Vector3.one * (s * 0.9f) : new Vector3(s * 1.3f, s * 0.75f, s);
                        SpawnPrefab(pf, rocksRoot, $"Rock_{rockIdx++}", posU, Quaternion.Euler(0f, -k * Mathf.Rad2Deg, 0f), scl).isStatic = true;
                        blockersThree.Add(new Vector3(xT, zT, s * 0.9f));
                    }
                    else if (h > 2f)
                    {
                        float s = 0.95f + (float)IslandMapMath.Rand(k, 4.0) * 0.4f;
                        SpawnPrefab(lib.PfBushes[k % lib.PfBushes.Length], bushesRoot, $"Bush_{bushIdx++}", IslandMapMath.ThreeToUnity(xT, h, zT), Quaternion.Euler(0f, -k * Mathf.Rad2Deg, 0f), Vector3.one * s);
                        blockersThree.Add(new Vector3(xT, zT, 0.65f));
                    }
                },
                avoidBlockers: true);

            // 3. Flower Patches (exact world-island.js lines 2150-2163)
            int flowerIdx = 0;
            Scatter(
                1600,
                0.9,
                (t, u, v) => t.Region != null && t.Region.Height > 2f && IslandMapMath.PathDist((float)u, (float)v) > 0.65f && IslandMapMath.Fbm(u * 0.4, v * 0.4 + 9.0) > 0.48,
                (xT, h, zT, k, u, v) =>
                {
                    SpawnPrefab(lib.PfFlowerPatch, flowersRoot, $"Flowers_{flowerIdx++}", IslandMapMath.ThreeToUnity(xT, h, zT), Quaternion.Euler(0f, -(k * 0.9f) * Mathf.Rad2Deg, 0f), Vector3.one).isStatic = true;
                },
                avoidBlockers: false);
        }

        private static void PlaceFloatingRocks(
            Transform parent,
            IslandAssetLibrary lib,
            List<IslandEnvironmentAnimator.FloaterEntry> floaterAnims)
        {
            (float u, float v, float y, float s)[] specs =
            {
                (-21f, -12f,  9f, 1.3f),
                ( 16f, -17f, 12f, 1.0f),
                ( 23f,   6f,  7f, 0.8f),
                (-29f,   1f,  9f, 0.9f),
                (  7f, -22f, 14f, 1.1f),
            };

            for (int k = 0; k < specs.Length; k++)
            {
                var (uRaw, vRaw, y, s) = specs[k];
                Vector2 uv = IslandMapMath.Lay(uRaw, vRaw);
                Vector3 posU = IslandMapMath.UVToUnityPos(uv.x, uv.y, y);
                GameObject pf = (k % 2 == 0) ? lib.PfFloatingRockWithPine : lib.PfFloatingRock;
                GameObject inst = SpawnPrefab(pf, parent, $"FloatingRock_{k}", posU, Quaternion.Euler(0f, k * 57f, 0f), Vector3.one * s);
                floaterAnims.Add(new IslandEnvironmentAnimator.FloaterEntry
                {
                    Target = inst.transform,
                    BaseY = y,
                    Phase = k * 1.3f,
                });
            }
        }

        // ------------------------------------------------------------------
        // Player & Camera Setup (matches MovementGymBuilder)
        // ------------------------------------------------------------------

        private static GameObject CreatePlayer(
            Vector3 spawnPos,
            float yawDeg,
            Material contactShadowMat,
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
            cc.enabled = false; // CharacterMoveCollider owns flat-bottom cylinder locomotion collision

            player.AddComponent<CharacterMoveCollider>();
            player.AddComponent<CharacterHitboxes>();
            StylizedSkinnedSmear nikoSmear = player.AddComponent<StylizedSkinnedSmear>();
            nikoSmear.Configure(8.0f, 15.6f, 2.4f, 1.45f, new Color(0.28f, 0.09f, 0.02f, 1f));
            player.AddComponent<CameraTargeting>();
            player.AddComponent<PlayerMotor>();
            player.AddComponent<FootDustVfx>();
            player.AddComponent<SprintWindTearVfx>();
            player.AddComponent<CharacterLocomotionController>();
            CharacterContactShadow contactShadow = player.AddComponent<CharacterContactShadow>();
            contactShadow.Configure(contactShadowMat);

            GameObject modelHolder = new("PlayerModel");
            modelHolder.transform.SetParent(player.transform, false);
            playerModel = modelHolder.transform;

            rig = null;
            nikoAnimator = null;
            GameObject nikoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NikoPrefabPath);
            if (nikoPrefab != null)
            {
                GameObject nikoInst = (GameObject)PrefabUtility.InstantiatePrefab(nikoPrefab, modelHolder.transform);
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

            return player;
        }

        private static CameraImpulseFeedback CreateCameraAndRig(GameObject player, Transform playerModel, CameraRigSettings camSettings, Material atmosphereGradeMat)
        {
            GameObject camGo = new("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.75f;
            cam.nearClipPlane = -45f;
            cam.farClipPlane = 180f;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.backgroundColor = IslandMeshFactory.Hex("#9fd3f5");
            cam.allowMSAA = true;
            cam.allowHDR = true;
            camGo.AddComponent<AudioListener>();

            if (atmosphereGradeMat != null)
            {
                GameObject gradeGo = new("AtmosphereScreenGrade");
                gradeGo.transform.SetParent(camGo.transform, false);
                IslandAtmosphereOverlay overlay = gradeGo.AddComponent<IslandAtmosphereOverlay>();
                overlay.Configure(cam, atmosphereGradeMat);
            }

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
            ctrlSo.FindProperty("settings").objectReferenceValue = camSettings;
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
            zoomSo.ApplyModifiedPropertiesWithoutUndo();

            return impulse;
        }

        // ------------------------------------------------------------------
        // Full RigelFrix GPU-Instanced Grass Baker (world-island.js lines 2282-2502)
        // ------------------------------------------------------------------

        private static void BuildAndAttachIslandGrass(
            Transform envRoot,
            IslandAssetLibrary lib,
            List<Vector3> blockersThree,
            Transform trampleTarget)
        {
            const int size = IslandMapMath.GridSize;
            const float min = IslandMapMath.GridMin;
            const float cell = IslandMapMath.GridCell;
            const float span = IslandMapMath.GridSpan;
            const float spacing = 0.22f;
            const float chunkSize = 12f;

            if (lib.HeightGrid == null || lib.StairGrid == null ||
                lib.GroundLinearGrid == null || lib.GrassMaskGrid == null || lib.GroundTexSize <= 0)
            {
                return;
            }

            float HAt(int i, int j)
            {
                if (i < 0 || j < 0 || i >= size || j >= size) return -3f;
                return lib.HeightGrid[j * size + i];
            }

            float HBil(float xT, float zT)
            {
                float fx = (xT - min) / cell - 0.5f;
                float fz = (zT - min) / cell - 0.5f;
                int i = Mathf.FloorToInt(fx);
                int j = Mathf.FloorToInt(fz);
                float a = fx - i;
                float b = fz - j;
                return (HAt(i, j) * (1f - a) + HAt(i + 1, j) * a) * (1f - b)
                     + (HAt(i, j + 1) * (1f - a) + HAt(i + 1, j + 1) * a) * b;
            }

            // 1. Rasterize prop blockers onto walk grid (exact world-island.js lines 2283-2293)
            bool[] blocked = new bool[size * size];
            for (int b = 0; b < blockersThree.Count; b++)
            {
                float bx = blockersThree[b].x;
                float bz = blockersThree[b].y;
                float br = blockersThree[b].z;
                int reach = Mathf.CeilToInt(br / cell);
                int ci = Mathf.FloorToInt((bx - min) / cell);
                int cj = Mathf.FloorToInt((bz - min) / cell);
                float cutoff = br * 0.85f;
                for (int j = cj - reach; j <= cj + reach; j++)
                {
                    if (j < 0 || j >= size) continue;
                    for (int i = ci - reach; i <= ci + reach; i++)
                    {
                        if (i < 0 || i >= size) continue;
                        float cx = min + (i + 0.5f) * cell;
                        float cz = min + (j + 0.5f) * cell;
                        float dx = cx - bx;
                        float dz = cz - bz;
                        if (dx * dx + dz * dz < cutoff * cutoff)
                        {
                            blocked[j * size + i] = true;
                        }
                    }
                }
            }

            // 2. Scatter camera-facing grass tufts into 12x12 m spatial chunks (world-island.js lines 2294-2314)
            int texSize = lib.GroundTexSize;
            float texel = span / texSize;
            Color accentLin = IslandMeshFactory.HexLinear("#b5cc2c");
            Vector3[] stopClears = IslandMapMath.BuildWorldStopClearZonesThree();

            Dictionary<Vector2Int, List<IslandGrassField.GrassInstanceGpu>> chunksDict = new();
            int totalCount = 0;

            for (float gz = min; gz < min + span; gz += spacing)
            {
                for (float gx = min; gx < min + span; gx += spacing)
                {
                    float xT = gx + ((float)IslandMapMath.Rand(gx * 7.1, gz * 3.3) - 0.5f) * spacing * 0.9f;
                    float zT = gz + ((float)IslandMapMath.Rand(gx * 2.3 + 5.0, gz * 8.9) - 0.5f) * spacing * 0.9f;

                    int i = Mathf.FloorToInt((xT - min) / cell);
                    int j = Mathf.FloorToInt((zT - min) / cell);
                    if (i < 1 || j < 1 || i >= size - 1 || j >= size - 1) continue;

                    int gIdx = j * size + i;
                    float h = lib.HeightGrid[gIdx];
                    if (h < 0.35f || lib.StairGrid[gIdx] || blocked[gIdx]) continue;

                    int ti = Mathf.Clamp(Mathf.FloorToInt((xT - min) / texel), 0, texSize - 1);
                    int tj = Mathf.Clamp(Mathf.FloorToInt((zT - min) / texel), 0, texSize - 1);
                    int tIdx = tj * texSize + ti;
                    if (lib.GrassMaskGrid[tIdx] < 0.5f) continue;

                    float maxStep = Mathf.Max(
                        Mathf.Max(Mathf.Abs(HAt(i + 1, j) - h), Mathf.Abs(HAt(i - 1, j) - h)),
                        Mathf.Max(Mathf.Abs(HAt(i, j + 1) - h), Mathf.Abs(HAt(i, j - 1) - h)));
                    if (maxStep > 0.25f) continue;

                    bool inStop = false;
                    for (int sc = 0; sc < stopClears.Length; sc++)
                    {
                        float dx = stopClears[sc].x - xT;
                        float dz = stopClears[sc].y - zT;
                        float sr = stopClears[sc].z * 0.7f;
                        if (dx * dx + dz * dz < sr * sr) { inStop = true; break; }
                    }
                    if (inStop) continue;

                    Vector2 uv = IslandMapMath.ThreeXZToUV(xT, zT);
                    if (IslandMapMath.HasPlatformAtUV(uv.x, uv.y, out _)) continue;

                    bool accent = IslandMapMath.Rand(xT * 3.7f, zT * 9.1f) < 0.012f;
                    float seed = Mathf.Clamp(IslandMapMath.Rand(xT * 1.3f, zT * 4.1f), 0f, 0.998f);
                    float tuftScale = (accent ? 0.58f : 0.50f) * (0.88f + IslandMapMath.Rand(xT * 9.7f, zT * 0.3f) * 0.24f);
                    float y = HBil(xT, zT) - 0.03f;
                    Vector3 posU = IslandMapMath.ThreeToUnity(xT, y, zT);
                    Color colLin = accent ? accentLin : lib.GroundLinearGrid[tIdx];

                    var inst = new IslandGrassField.GrassInstanceGpu
                    {
                        PosAndSize = new Vector4(posU.x, posU.y, posU.z, tuftScale),
                        ColorAndMeta = new Vector4(colLin.r, colLin.g, colLin.b, seed + (accent ? 2.0f : 0.0f))
                    };

                    Vector2Int key = new(Mathf.FloorToInt(posU.x / chunkSize), Mathf.FloorToInt(posU.z / chunkSize));
                    if (!chunksDict.TryGetValue(key, out List<IslandGrassField.GrassInstanceGpu> list))
                    {
                        list = new List<IslandGrassField.GrassInstanceGpu>(512);
                        chunksDict[key] = list;
                    }
                    list.Add(inst);
                    totalCount++;
                }
            }

            if (totalCount == 0) return;

            // 3. Flatten chunks into a single tightly packed binary asset (32 bytes / instance)
            IslandGrassField.GrassInstanceGpu[] packed = new IslandGrassField.GrassInstanceGpu[totalCount];
            List<IslandGrassData.ChunkDesc> chunkDescs = new(chunksDict.Count);
            int cursor = 0;

            foreach (var kvp in chunksDict)
            {
                List<IslandGrassField.GrassInstanceGpu> list = kvp.Value;
                if (list.Count == 0) continue;

                Vector3 bMin = new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
                Vector3 bMax = new(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);
                int start = cursor;

                for (int k = 0; k < list.Count; k++)
                {
                    var item = list[k];
                    packed[cursor++] = item;
                    Vector3 p = new(item.PosAndSize.x, item.PosAndSize.y, item.PosAndSize.z);
                    bMin = Vector3.Min(bMin, p);
                    bMax = Vector3.Max(bMax, p);
                }

                Bounds bounds = new Bounds((bMin + bMax) * 0.5f, (bMax - bMin) + new Vector3(1.4f, 2.0f, 1.4f));
                chunkDescs.Add(new IslandGrassData.ChunkDesc
                {
                    StartIndex = start,
                    Count = list.Count,
                    Bounds = bounds
                });
            }

            byte[] rawBytes = new byte[totalCount * 32];
            GCHandle handle = GCHandle.Alloc(packed, GCHandleType.Pinned);
            try
            {
                Marshal.Copy(handle.AddrOfPinnedObject(), rawBytes, 0, rawBytes.Length);
            }
            finally
            {
                handle.Free();
            }

            string binFullPath = Path.GetFullPath(GrassBinaryAssetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(binFullPath));
            File.WriteAllBytes(binFullPath, rawBytes);
            AssetDatabase.ImportAsset(GrassBinaryAssetPath, ImportAssetOptions.ForceSynchronousImport);
            TextAsset binAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(GrassBinaryAssetPath);

            IslandGrassData dataAsset = AssetDatabase.LoadAssetAtPath<IslandGrassData>(GrassDataAssetPath);
            if (dataAsset == null)
            {
                dataAsset = ScriptableObject.CreateInstance<IslandGrassData>();
                AssetDatabase.CreateAsset(dataAsset, GrassDataAssetPath);
            }

            dataAsset.BoundsMinXZ = new Vector2(min, min);
            dataAsset.Span = span;
            dataAsset.ChunkSize = chunkSize;
            dataAsset.TotalInstanceCount = totalCount;
            dataAsset.PackedInstances = binAsset;
            dataAsset.Chunks = chunkDescs.ToArray();
            EditorUtility.SetDirty(dataAsset);

            // 4. Attach GPU-instanced IslandGrassField into the scene
            GameObject grassGo = new("09_GrassField");
            grassGo.transform.SetParent(envRoot, false);
            IslandGrassField field = grassGo.AddComponent<IslandGrassField>();
            field.Configure(dataAsset, lib.MatGrass, trampleTarget);

            Debug.Log($"[IslandSceneBuilder] Baked {totalCount} GPU-instanced RigelFrix grass tufts across {chunkDescs.Count} frustum-culled chunks.");
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private static Transform CreateGroup(Transform parent, string name)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static GameObject SpawnPrefab(GameObject prefab, Transform parent, string name, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            inst.name = name;
            inst.transform.SetPositionAndRotation(pos, rot);
            inst.transform.localScale = scale;
            return inst;
        }

        private static Vector3 ThreeUVDirToUnity(Vector2 dirUV)
        {
            float dxT = (dirUV.x + dirUV.y) * IslandMapMath.S;
            float dzT = (dirUV.y - dirUV.x) * IslandMapMath.S;
            return new Vector3(dzT, 0f, dxT).normalized;
        }

        private static Quaternion TowardPathRotation(Vector2 uv)
        {
            const float e = 0.2f;
            float du = IslandMapMath.PathDist(uv.x + e, uv.y) - IslandMapMath.PathDist(uv.x - e, uv.y);
            float dv = IslandMapMath.PathDist(uv.x, uv.y + e) - IslandMapMath.PathDist(uv.x, uv.y - e);
            Vector2 dirUV = new(-du, -dv);
            if (dirUV.sqrMagnitude < 1e-6f) return Quaternion.identity;
            return Quaternion.LookRotation(ThreeUVDirToUnity(dirUV.normalized), Vector3.up);
        }

        private static float GridHeightAt(float[] hgrid, float xT, float zT)
        {
            int i = Mathf.FloorToInt((xT - IslandMapMath.GridMin) / IslandMapMath.GridCell);
            int j = Mathf.FloorToInt((zT - IslandMapMath.GridMin) / IslandMapMath.GridCell);
            if (i < 0 || j < 0 || i >= IslandMapMath.GridSize || j >= IslandMapMath.GridSize) return -3f;
            return hgrid[j * IslandMapMath.GridSize + i];
        }

        /// <summary>
        /// Exact 1:1 port of world-island.js flatAt(x, z, r) lines 1844-1850: checks every hgrid cell
        /// inside the square [-reach..+reach] with tolerance 0.30 m so trees/lamps never sit on cliff lips.
        /// </summary>
        private static bool FlatAtGrid(float[] hgrid, float xT, float zT, float radius, out float centerH)
        {
            const int size = IslandMapMath.GridSize;
            int ci = Mathf.FloorToInt((xT - IslandMapMath.GridMin) / IslandMapMath.GridCell);
            int cj = Mathf.FloorToInt((zT - IslandMapMath.GridMin) / IslandMapMath.GridCell);
            float HAt(int i, int j) => (i < 0 || j < 0 || i >= size || j >= size) ? -3f : hgrid[j * size + i];

            centerH = HAt(ci, cj);
            int reach = Mathf.CeilToInt(radius / IslandMapMath.GridCell);
            for (int y = -reach; y <= reach; y++)
            {
                for (int k = -reach; k <= reach; k++)
                {
                    if (Mathf.Abs(HAt(ci + k, cj + y) - centerH) > 0.30f) return false;
                }
            }
            return true;
        }
    }
}
