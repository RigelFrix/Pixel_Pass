using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using EtherealStar.CameraRig;

namespace EtherealStar.DevGym.Editor
{
    /// <summary>
    /// Native Unity Editor prefab & scene setup tool for the colossal Dev Gym Test Robot Drone
    /// (<see cref="TestMissileDrone"/> + <see cref="TestCubeMissile"/>).
    /// Automatically builds editable URP materials & prefabs under Assets/Prefabs/DevGym/
    /// (a towering ~5m siege robot drone with twin grapple claws + a 9-cube Yutapon monolith boulder)
    /// and places/upgrades it on the SE Open Flat Motion Pad inside Assets/Scenes/MovementGym.unity.
    /// </summary>
    [InitializeOnLoad]
    public static class TestMissileDroneSetupTool
    {
        public const string PrefabsDir = "Assets/Prefabs/DevGym";
        public const string MaterialsDir = "Assets/DevGym/Materials";
        public const string DronePrefabPath = PrefabsDir + "/TestMissileDrone.prefab";
        public const string MissilePrefabPath = PrefabsDir + "/TestCubeMissile.prefab";

        private const string MovementGymPath = "Assets/Scenes/MovementGym.unity";
        private const string DroneSceneObjectName = "TestMissileDrone_DodgePad";
        private const string PrefabVersionMarkerPath = PrefabsDir + "/.drone-version";
        private const string CurrentDroneVersion = "3";
        private const string SessionVerifiedKey = "TestMissileDroneSetupTool.VerifiedV3";

        // Colossal Titan-scale siege drone positioned near the NW corner of the 26m x 26m SE Open Flat Motion Pad
        // (Unity X[35..61], Z[27..53]), hovering at Y=4.6m with an 18.4m flat throw lane to the "Dodge Drone" warp!
        public static readonly Vector3 GymDronePosition = new(40.5f, 4.6f, 32.5f);
        public static readonly Vector3 GymPlayerWarpPosition = new(53.5f, 0.0f, 45.5f);

        private static bool pendingBootstrap;
        private static bool isEnsuringGymScene;

        static TestMissileDroneSetupTool()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            if (!SessionState.GetBool(SessionVerifiedKey, false) || !ArePrefabsUpToDate())
            {
                ScheduleAutoBootstrap();
            }
        }

        public static void ScheduleAutoBootstrap()
        {
            if (pendingBootstrap || isEnsuringGymScene) return;
            pendingBootstrap = true;
            EditorApplication.update -= PollAutoBootstrap;
            EditorApplication.update += PollAutoBootstrap;
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (isEnsuringGymScene || mode != OpenSceneMode.Single)
            {
                return;
            }

            if (string.Equals(scene.path, MovementGymPath, StringComparison.OrdinalIgnoreCase))
            {
                ScheduleAutoBootstrap();
            }
        }

        private static void PollAutoBootstrap()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            pendingBootstrap = false;
            EditorApplication.update -= PollAutoBootstrap;

            EnsureDroneAndMissilePrefabs(forceRebuild: !ArePrefabsUpToDate());
            EnsureDroneInMovementGymScene();
            SessionState.SetBool(SessionVerifiedKey, true);
        }

        private static bool ArePrefabsUpToDate()
        {
            return File.Exists(DronePrefabPath) &&
                   File.Exists(MissilePrefabPath) &&
                   File.Exists(PrefabVersionMarkerPath) &&
                   File.ReadAllText(PrefabVersionMarkerPath).Trim() == CurrentDroneVersion;
        }

        [MenuItem("Tools/Ethereal Star/Rebuild Test Missile Drone Prefabs")]
        public static void RebuildPrefabsMenu()
        {
            EnsureDroneAndMissilePrefabs(forceRebuild: true);
            EnsureDroneInMovementGymScene();
            SessionState.SetBool(SessionVerifiedKey, true);
            Debug.Log($"[TestMissileDroneSetupTool] Rebuilt colossal Titan Drone v{CurrentDroneVersion} prefabs at {PrefabsDir}.");
        }

        [MenuItem("Tools/Ethereal Star/Spawn Test Missile Drone in Active Scene")]
        public static void SpawnInActiveSceneMenu()
        {
            EnsureDroneAndMissilePrefabs(forceRebuild: !ArePrefabsUpToDate());
            GameObject dronePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DronePrefabPath);
            if (dronePrefab == null)
            {
                Debug.LogError("[TestMissileDroneSetupTool] Could not load TestMissileDrone prefab.");
                return;
            }

            Vector3 spawnPos = new(0f, 4.6f, 18f);
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null)
            {
                spawnPos = player.transform.position + player.transform.forward * 18f + Vector3.up * 4.6f;
            }

            GameObject inst = PrefabUtility.InstantiatePrefab(dronePrefab) as GameObject;
            if (inst != null)
            {
                inst.name = "TestMissileDrone";
                inst.transform.position = spawnPos;
                if (player != null)
                {
                    Vector3 toPlayer = (player.transform.position + Vector3.up * 1.08f) - spawnPos;
                    if (toPlayer.sqrMagnitude > 1e-4f)
                    {
                        inst.transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
                    }
                }
                Undo.RegisterCreatedObjectUndo(inst, "Spawn Colossal Test Missile Drone");
                Selection.activeGameObject = inst;
            }
        }

        /// <summary>
        /// Instantiates or repositions the colossal TestMissileDrone inside the currently active scene.
        /// </summary>
        public static GameObject WireDroneIntoActiveScene(Transform parent = null)
        {
            EnsureDroneAndMissilePrefabs(forceRebuild: !ArePrefabsUpToDate());
            GameObject dronePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DronePrefabPath);
            if (dronePrefab == null)
            {
                return null;
            }

            GameObject existing = GameObject.Find(DroneSceneObjectName);
            Vector3 lookTarget = GymPlayerWarpPosition + new Vector3(0f, 1.08f, 0f);
            Vector3 toTarget = lookTarget - GymDronePosition;
            Quaternion targetRot = toTarget.sqrMagnitude > 1e-4f
                ? Quaternion.LookRotation(toTarget.normalized, Vector3.up)
                : Quaternion.identity;

            if (existing != null)
            {
                existing.transform.SetPositionAndRotation(GymDronePosition, targetRot);
                return existing;
            }

            GameObject inst = PrefabUtility.InstantiatePrefab(dronePrefab) as GameObject;
            if (inst == null)
            {
                return null;
            }

            inst.name = DroneSceneObjectName;
            if (parent != null)
            {
                inst.transform.SetParent(parent, false);
            }

            inst.transform.SetPositionAndRotation(GymDronePosition, targetRot);
            return inst;
        }

        private static void EnsureDroneInMovementGymScene()
        {
            if (!File.Exists(MovementGymPath) || isEnsuringGymScene)
            {
                return;
            }

            isEnsuringGymScene = true;
            try
            {
                Scene active = SceneManager.GetActiveScene();
                bool gymIsActive = active.IsValid() &&
                                   string.Equals(active.path, MovementGymPath, StringComparison.OrdinalIgnoreCase);

                if (gymIsActive)
                {
                    TestMissileDrone existing = FindDroneInScene(active);
                    bool needsPositionUpgrade = existing != null && Vector3.Distance(existing.transform.position, GymDronePosition) > 0.5f;
                    if (existing != null && !needsPositionUpgrade)
                    {
                        return;
                    }

                    bool wasDirty = active.isDirty;
                    Transform actorsRoot = FindRootByName(active, "GymActors");
                    GameObject wired = WireDroneIntoActiveScene(actorsRoot);
                    if (wired != null)
                    {
                        EditorSceneManager.MarkSceneDirty(active);
                        if (!wasDirty)
                        {
                            EditorSceneManager.SaveScene(active);
                        }
                        Debug.Log($"[TestMissileDroneSetupTool] Updated {DroneSceneObjectName} in open {MovementGymPath}.");
                    }
                    return;
                }

                // Background additive patch into MovementGym.unity when another scene is open
                Scene gymScene = EditorSceneManager.OpenScene(MovementGymPath, OpenSceneMode.Additive);
                try
                {
                    TestMissileDrone existing = FindDroneInScene(gymScene);
                    bool needsPositionUpgrade = existing != null && Vector3.Distance(existing.transform.position, GymDronePosition) > 0.5f;
                    if (existing == null || needsPositionUpgrade)
                    {
                        Scene prevActive = SceneManager.GetActiveScene();
                        SceneManager.SetActiveScene(gymScene);
                        try
                        {
                            Transform actorsRoot = FindRootByName(gymScene, "GymActors");
                            GameObject wired = WireDroneIntoActiveScene(actorsRoot);
                            if (wired != null)
                            {
                                EditorSceneManager.SaveScene(gymScene);
                                Debug.Log($"[TestMissileDroneSetupTool] Updated {DroneSceneObjectName} in {MovementGymPath}.");
                            }
                        }
                        finally
                        {
                            if (prevActive.IsValid())
                            {
                                SceneManager.SetActiveScene(prevActive);
                            }
                        }
                    }
                }
                finally
                {
                    EditorSceneManager.CloseScene(gymScene, true);
                }
            }
            finally
            {
                isEnsuringGymScene = false;
            }
        }

        private static void EnsureDroneAndMissilePrefabs(bool forceRebuild)
        {
            if (!forceRebuild && ArePrefabsUpToDate())
            {
                return;
            }

            EnsureFolder("Assets/DevGym");
            EnsureFolder(MaterialsDir);
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(PrefabsDir);

            Material chassisDarkMat = CreateOrUpdateLitMaterial(
                $"{MaterialsDir}/Drone_ChassisDark.mat",
                Hex("#232833"),
                metallic: 0.45f,
                smoothness: 0.52f);

            Material chassisTrimMat = CreateOrUpdateLitMaterial(
                $"{MaterialsDir}/Drone_ChassisTrim.mat",
                Hex("#d8dde8"),
                metallic: 0.25f,
                smoothness: 0.48f);

            Material thrusterMat = CreateOrUpdateLitMaterial(
                $"{MaterialsDir}/Drone_ThrusterCyan.mat",
                Hex("#22b8ff"),
                metallic: 0.15f,
                smoothness: 0.65f,
                emission: Hex("#22b8ff") * 1.55f);

            Material eyeCoreMat = CreateOrUpdateLitMaterial(
                $"{MaterialsDir}/Drone_EyeCore.mat",
                Hex("#ff2e24"),
                metallic: 0.10f,
                smoothness: 0.78f,
                emission: Hex("#ff2e24") * 2.2f);

            // Yutapon anime cube monolith palette (dark heavy concrete + light stone concrete + glowing energy core cubes)
            Material cubeDarkConcreteMat = CreateOrUpdateLitMaterial(
                $"{MaterialsDir}/Drone_CubeConcreteDark.mat",
                Hex("#3c414d"),
                metallic: 0.12f,
                smoothness: 0.24f);

            Material cubeLightConcreteMat = CreateOrUpdateLitMaterial(
                $"{MaterialsDir}/Drone_CubeConcreteLight.mat",
                Hex("#787f8f"),
                metallic: 0.08f,
                smoothness: 0.22f);

            Material cubeEnergyMat = CreateOrUpdateLitMaterial(
                $"{MaterialsDir}/Drone_CubeMissile.mat",
                Hex("#ff3a28"),
                metallic: 0.14f,
                smoothness: 0.66f,
                emission: Hex("#ff4020") * 1.65f);

            Material missileTrailMat = CreateOrUpdateUnlitParticleMaterial(
                $"{MaterialsDir}/Drone_MissileTrail.mat",
                new Color(1f, 0.34f, 0.18f, 0.88f));

            Material laserMat = CreateOrUpdateUnlitParticleMaterial(
                $"{MaterialsDir}/Drone_TelegraphLaser.mat",
                new Color(1f, 0.20f, 0.16f, 0.90f));

            Material groundShadowMat = CreateOrUpdateUnlitParticleMaterial(
                $"{MaterialsDir}/Drone_GroundShadow.mat",
                new Color(0.05f, 0.06f, 0.10f, 0.46f));

            Material impactRingMat = CreateOrUpdateUnlitParticleMaterial(
                $"{MaterialsDir}/Drone_ImpactZoneRing.mat",
                new Color(1.0f, 0.18f, 0.14f, 0.36f));

            TestCubeMissile missilePrefabComp = BuildCubeClusterMissilePrefab(
                cubeDarkConcreteMat,
                cubeLightConcreteMat,
                cubeEnergyMat,
                missileTrailMat,
                groundShadowMat);

            BuildColossalDronePrefab(
                chassisDarkMat,
                chassisTrimMat,
                thrusterMat,
                eyeCoreMat,
                cubeDarkConcreteMat,
                cubeLightConcreteMat,
                cubeEnergyMat,
                laserMat,
                impactRingMat,
                missilePrefabComp);

            File.WriteAllText(PrefabVersionMarkerPath, CurrentDroneVersion);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static TestCubeMissile BuildCubeClusterMissilePrefab(
            Material darkConcreteMat,
            Material lightConcreteMat,
            Material energyMat,
            Material trailMat,
            Material shadowMat)
        {
            GameObject root = new("TestCubeMissile");
            try
            {
                // Single plain huge cube — zero sub-cubes, zero trail, zero animation
                GameObject cube = CreateMeshPrimitive(
                    PrimitiveType.Cube,
                    "VisualCube",
                    root.transform,
                    Vector3.zero,
                    Vector3.one,
                    darkConcreteMat);

                TestCubeMissile missile = root.AddComponent<TestCubeMissile>();
                SerializedObject so = new(missile);
                so.FindProperty("visualCube").objectReferenceValue = cube.transform;
                so.ApplyModifiedPropertiesWithoutUndo();

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, MissilePrefabPath);
                return saved != null ? saved.GetComponent<TestCubeMissile>() : null;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void BuildColossalDronePrefab(
            Material chassisDarkMat,
            Material chassisTrimMat,
            Material thrusterMat,
            Material eyeCoreMat,
            Material darkConcreteMat,
            Material lightConcreteMat,
            Material energyMat,
            Material laserMat,
            Material impactRingMat,
            TestCubeMissile missilePrefab)
        {
            GameObject root = new("TestMissileDrone");
            try
            {
                Transform chassisPivot = new GameObject("ChassisPivot").transform;
                chassisPivot.SetParent(root.transform, false);

                // 1. Colossal Armored Siege Core (~3.4m hull + ~5.2m wingspan!)
                CreateMeshPrimitive(PrimitiveType.Sphere, "CoreHull", chassisPivot, Vector3.zero, new Vector3(3.1f, 2.6f, 3.2f), chassisDarkMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "TopArmorShell", chassisPivot, new Vector3(0f, 1.24f, -0.10f), new Vector3(2.8f, 0.56f, 2.7f), chassisTrimMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "BottomArmorShell", chassisPivot, new Vector3(0f, -1.16f, -0.05f), new Vector3(2.1f, 0.42f, 2.2f), chassisTrimMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "BackReactorPack", chassisPivot, new Vector3(0f, 0.20f, -1.65f), new Vector3(2.2f, 1.6f, 0.95f), chassisDarkMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "BackReactorFinL", chassisPivot, new Vector3(-1.35f, 0.85f, -1.60f), new Vector3(0.32f, 1.55f, 1.10f), chassisTrimMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "BackReactorFinR", chassisPivot, new Vector3(1.35f, 0.85f, -1.60f), new Vector3(0.32f, 1.55f, 1.10f), chassisTrimMat);

                // 2. Massive Shoulder Pauldrons & Twin Forward Telekinetic Grapple Claws
                CreateMeshPrimitive(PrimitiveType.Cube, "LeftShoulderPod", chassisPivot, new Vector3(-2.15f, 0.25f, 0.15f), new Vector3(1.10f, 1.35f, 2.15f), chassisTrimMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "RightShoulderPod", chassisPivot, new Vector3(2.15f, 0.25f, 0.15f), new Vector3(1.10f, 1.35f, 2.15f), chassisTrimMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "LeftShoulderStrut", chassisPivot, new Vector3(-1.45f, 0.20f, 0.05f), new Vector3(0.75f, 0.52f, 0.85f), chassisDarkMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "RightShoulderStrut", chassisPivot, new Vector3(1.45f, 0.20f, 0.05f), new Vector3(0.75f, 0.52f, 0.85f), chassisDarkMat);

                // Forward grapple prongs framing the giant cube-boulder launch bay
                GameObject clawL = CreateMeshPrimitive(PrimitiveType.Cube, "LeftGrappleProng", chassisPivot, new Vector3(-1.85f, -0.25f, 1.85f), new Vector3(0.46f, 0.62f, 2.25f), chassisDarkMat);
                clawL.transform.localRotation = Quaternion.Euler(8f, 14f, 0f);
                GameObject clawR = CreateMeshPrimitive(PrimitiveType.Cube, "RightGrappleProng", chassisPivot, new Vector3(1.85f, -0.25f, 1.85f), new Vector3(0.46f, 0.62f, 2.25f), chassisDarkMat);
                clawR.transform.localRotation = Quaternion.Euler(8f, -14f, 0f);

                CreateMeshPrimitive(PrimitiveType.Cube, "LeftClawGlowTip", chassisPivot, new Vector3(-1.55f, -0.38f, 2.95f), new Vector3(0.32f, 0.36f, 0.42f), thrusterMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "RightClawGlowTip", chassisPivot, new Vector3(1.55f, -0.38f, 2.95f), new Vector3(0.32f, 0.36f, 0.42f), thrusterMat);

                // 3. Giant Glowing Crimson Cyclops Visor Eye
                CreateMeshPrimitive(PrimitiveType.Cube, "VisorFrame", chassisPivot, new Vector3(0f, 0.28f, 1.46f), new Vector3(1.78f, 0.82f, 0.32f), chassisDarkMat);
                GameObject eyeGo = CreateMeshPrimitive(PrimitiveType.Cube, "EyeCore", chassisPivot, new Vector3(0f, 0.28f, 1.60f), new Vector3(1.48f, 0.54f, 0.16f), eyeCoreMat);
                MeshRenderer eyeMr = eyeGo.GetComponent<MeshRenderer>();

                // 4. Launch Bay Muzzle Point (centered cleanly between the colossal forward claws)
                Transform muzzle = new GameObject("MuzzlePoint").transform;
                muzzle.SetParent(chassisPivot, false);
                muzzle.localPosition = new Vector3(0f, -0.25f, 2.75f);

                // 5. Giant Spinning Anti-Grav Thruster Ring Underneath
                Transform thrusterRing = new GameObject("ThrusterRing").transform;
                thrusterRing.SetParent(chassisPivot, false);
                thrusterRing.localPosition = new Vector3(0f, -1.72f, 0f);
                CreateMeshPrimitive(PrimitiveType.Cylinder, "ThrusterGlowCore", thrusterRing, Vector3.zero, new Vector3(2.25f, 0.16f, 2.25f), thrusterMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "ThrusterBladeA", thrusterRing, Vector3.zero, new Vector3(3.45f, 0.14f, 0.36f), chassisDarkMat);
                CreateMeshPrimitive(PrimitiveType.Cube, "ThrusterBladeB", thrusterRing, Vector3.zero, new Vector3(0.36f, 0.14f, 3.45f), chassisDarkMat);

                // 6. Plain Huge Cube Preview held in front of claws during windup (no animation)
                GameObject chargeCube = CreateMeshPrimitive(
                    PrimitiveType.Cube,
                    "ChargeClusterVisual",
                    root.transform,
                    Vector3.zero,
                    Vector3.one,
                    darkConcreteMat);
                Transform chargeCluster = chargeCube.transform;
                chargeCluster.gameObject.SetActive(false);

                // 7. Ground Impact Danger Ring Marker (lights up on the floor at Niko's spot during windup!)
                GameObject impactRing = CreateMeshPrimitive(
                    PrimitiveType.Cylinder,
                    "ImpactRingMarker",
                    root.transform,
                    new Vector3(0f, -4.5f, 6f),
                    new Vector3(2.4f, 0.025f, 2.4f),
                    impactRingMat,
                    castShadows: false,
                    receiveShadows: false);
                impactRing.SetActive(false);

                // Solid hull collider
                SphereCollider bodyCol = root.AddComponent<SphereCollider>();
                bodyCol.radius = 1.85f;
                bodyCol.center = Vector3.zero;

                // Lock-On targetable (`T` / `MMB`)
                Transform focusPoint = new GameObject("FocusPoint").transform;
                focusPoint.SetParent(chassisPivot, false);
                focusPoint.localPosition = new Vector3(0f, 0.15f, 0f);
                CameraTargetable targetable = root.AddComponent<CameraTargetable>();
                SerializedObject tgtSo = new(targetable);
                tgtSo.FindProperty("focusPoint").objectReferenceValue = focusPoint;
                tgtSo.ApplyModifiedPropertiesWithoutUndo();

                // Telegraph laser LineRenderer
                LineRenderer laser = root.AddComponent<LineRenderer>();
                laser.useWorldSpace = true;
                laser.positionCount = 2;
                laser.startWidth = 0.12f;
                laser.endWidth = 0.08f;
                laser.shadowCastingMode = ShadowCastingMode.Off;
                laser.receiveShadows = false;
                laser.sharedMaterial = laserMat;
                laser.enabled = false;

                TestMissileDrone drone = root.AddComponent<TestMissileDrone>();
                SerializedObject droneSo = new(drone);
                droneSo.FindProperty("missilePrefab").objectReferenceValue = missilePrefab;
                droneSo.FindProperty("fallbackMissileMaterial").objectReferenceValue = energyMat;
                droneSo.FindProperty("chassisPivot").objectReferenceValue = chassisPivot;
                droneSo.FindProperty("muzzlePoint").objectReferenceValue = muzzle;
                droneSo.FindProperty("thrusterRing").objectReferenceValue = thrusterRing;
                droneSo.FindProperty("chargeClusterVisual").objectReferenceValue = chargeCluster;
                droneSo.FindProperty("impactRingMarker").objectReferenceValue = impactRing.transform;
                droneSo.FindProperty("eyeCoreRenderer").objectReferenceValue = eyeMr;
                droneSo.FindProperty("telegraphLaser").objectReferenceValue = laser;
                droneSo.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, DronePrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject CreateMeshPrimitive(
            PrimitiveType type,
            string name,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Material mat,
            bool castShadows = true,
            bool receiveShadows = true)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;

            Collider col = go.GetComponent<Collider>();
            if (col != null)
            {
                UnityEngine.Object.DestroyImmediate(col);
            }

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                mr.receiveShadows = receiveShadows;
            }

            return go;
        }

        private static Material CreateOrUpdateLitMaterial(
            string path,
            Color baseColor,
            float metallic,
            float smoothness,
            Color? emission = null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader && shader != null)
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateUnlitParticleMaterial(string path, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                            ?? Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Sprites/Default");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader && shader != null)
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", color);
            mat.SetColor("_Color", color);
            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static TestMissileDrone FindDroneInScene(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                TestMissileDrone found = roots[i].GetComponentInChildren<TestMissileDrone>(true);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        private static Transform FindRootByName(Scene scene, string rootName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == rootName)
                {
                    return roots[i].transform;
                }
            }
            return null;
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
            string parent = Path.GetDirectoryName(assetFolderPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(assetFolderPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }
    }
}
