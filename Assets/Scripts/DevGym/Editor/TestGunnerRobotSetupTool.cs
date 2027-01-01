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
    /// Native Unity Editor prefab &amp; scene setup tool for the Heavy Gunner Robot
    /// (<see cref="TestGunnerRobot"/> + medium <see cref="TestCubeMissile"/> bullets).
    /// Builds editable URP materials &amp; prefabs under Assets/Prefabs/DevGym/ (a ~3.3m armored bipedal
    /// robot wielding an oversized ~4.6m cannon firing fast medium cube bullets) and auto-places it
    /// on the open SW flat range inside Assets/Scenes/MovementGym.unity.
    /// </summary>
    [InitializeOnLoad]
    public static class TestGunnerRobotSetupTool
    {
        public const string PrefabsDir = "Assets/Prefabs/DevGym";
        public const string MaterialsDir = "Assets/DevGym/Materials";
        public const string GunnerPrefabPath = PrefabsDir + "/TestGunnerRobot.prefab";
        public const string BulletPrefabPath = PrefabsDir + "/TestCubeBullet.prefab";

        private const string MovementGymPath = "Assets/Scenes/MovementGym.unity";
        private const string GunnerSceneObjectName = "TestGunnerRobot_DodgeRange";
        private const string VersionMarkerPath = PrefabsDir + "/.gunner-version";
        private const string CurrentGunnerVersion = "2";
        private const string SessionVerifiedKey = "TestGunnerRobotSetupTool.VerifiedV2";

        // Open flat SW floor in MovementGym (X[44..72], Z[-44..-16]): clean 19.8m shooting lane
        public static readonly Vector3 GymGunnerPosition = new(48.0f, 0.0f, -34.0f);
        public static readonly Vector3 GymPlayerWarpPosition = new(62.0f, 0.0f, -20.0f);

        private static bool pendingBootstrap;
        private static bool isEnsuringGymScene;

        static TestGunnerRobotSetupTool()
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
            if (isEnsuringGymScene || mode != OpenSceneMode.Single) return;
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

            EnsurePrefabs(forceRebuild: !ArePrefabsUpToDate());
            EnsureGunnerInMovementGymScene();
            SessionState.SetBool(SessionVerifiedKey, true);
        }

        private static bool ArePrefabsUpToDate()
        {
            return File.Exists(GunnerPrefabPath) &&
                   File.Exists(BulletPrefabPath) &&
                   File.Exists(VersionMarkerPath) &&
                   File.ReadAllText(VersionMarkerPath).Trim() == CurrentGunnerVersion;
        }

        [MenuItem("Tools/Ethereal Star/Rebuild Test Gunner Robot Prefabs")]
        public static void RebuildPrefabsMenu()
        {
            EnsurePrefabs(forceRebuild: true);
            EnsureGunnerInMovementGymScene();
            SessionState.SetBool(SessionVerifiedKey, true);
            Debug.Log($"[TestGunnerRobotSetupTool] Rebuilt Heavy Gunner Robot v{CurrentGunnerVersion} prefabs at {PrefabsDir}.");
        }

        [MenuItem("Tools/Ethereal Star/Spawn Test Gunner Robot in Active Scene")]
        public static void SpawnInActiveSceneMenu()
        {
            EnsurePrefabs(forceRebuild: !ArePrefabsUpToDate());
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GunnerPrefabPath);
            if (prefab == null)
            {
                Debug.LogError("[TestGunnerRobotSetupTool] Could not load TestGunnerRobot prefab.");
                return;
            }

            Vector3 spawnPos = new(0f, 0f, 16f);
            GameObject player = GameObject.FindWithTag("Player");
            if (player != null)
            {
                spawnPos = player.transform.position + player.transform.forward * 16f;
                spawnPos.y = player.transform.position.y;
            }

            GameObject inst = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            if (inst != null)
            {
                inst.name = "TestGunnerRobot";
                inst.transform.position = spawnPos;
                if (player != null)
                {
                    Vector3 toPlayer = player.transform.position - spawnPos;
                    toPlayer.y = 0f;
                    if (toPlayer.sqrMagnitude > 1e-4f)
                    {
                        inst.transform.rotation = Quaternion.LookRotation(toPlayer.normalized, Vector3.up);
                    }
                }
                Undo.RegisterCreatedObjectUndo(inst, "Spawn Heavy Gunner Robot");
                Selection.activeGameObject = inst;
            }
        }

        public static GameObject WireGunnerIntoActiveScene(Transform parent = null)
        {
            EnsurePrefabs(forceRebuild: !ArePrefabsUpToDate());
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GunnerPrefabPath);
            if (prefab == null) return null;

            GameObject existing = GameObject.Find(GunnerSceneObjectName);
            Vector3 toTarget = GymPlayerWarpPosition - GymGunnerPosition;
            toTarget.y = 0f;
            Quaternion targetRot = toTarget.sqrMagnitude > 1e-4f
                ? Quaternion.LookRotation(toTarget.normalized, Vector3.up)
                : Quaternion.identity;

            if (existing != null)
            {
                existing.transform.SetPositionAndRotation(GymGunnerPosition, targetRot);
                return existing;
            }

            GameObject inst = PrefabUtility.InstantiatePrefab(prefab) as GameObject;
            if (inst == null) return null;

            inst.name = GunnerSceneObjectName;
            if (parent != null)
            {
                inst.transform.SetParent(parent, false);
            }
            inst.transform.SetPositionAndRotation(GymGunnerPosition, targetRot);
            return inst;
        }

        private static void EnsureGunnerInMovementGymScene()
        {
            if (!File.Exists(MovementGymPath) || isEnsuringGymScene) return;

            isEnsuringGymScene = true;
            try
            {
                Scene active = SceneManager.GetActiveScene();
                bool gymIsActive = active.IsValid() &&
                                   string.Equals(active.path, MovementGymPath, StringComparison.OrdinalIgnoreCase);

                if (gymIsActive)
                {
                    TestGunnerRobot existing = FindGunnerInScene(active);
                    if (existing != null && Vector3.Distance(existing.transform.position, GymGunnerPosition) <= 0.5f)
                    {
                        return;
                    }

                    bool wasDirty = active.isDirty;
                    Transform actorsRoot = FindRootByName(active, "GymActors");
                    GameObject wired = WireGunnerIntoActiveScene(actorsRoot);
                    if (wired != null)
                    {
                        EditorSceneManager.MarkSceneDirty(active);
                        if (!wasDirty) EditorSceneManager.SaveScene(active);
                        Debug.Log($"[TestGunnerRobotSetupTool] Placed {GunnerSceneObjectName} in {MovementGymPath}.");
                    }
                    return;
                }

                Scene gymScene = EditorSceneManager.OpenScene(MovementGymPath, OpenSceneMode.Additive);
                try
                {
                    TestGunnerRobot existing = FindGunnerInScene(gymScene);
                    if (existing == null || Vector3.Distance(existing.transform.position, GymGunnerPosition) > 0.5f)
                    {
                        Scene prevActive = SceneManager.GetActiveScene();
                        SceneManager.SetActiveScene(gymScene);
                        try
                        {
                            Transform actorsRoot = FindRootByName(gymScene, "GymActors");
                            GameObject wired = WireGunnerIntoActiveScene(actorsRoot);
                            if (wired != null)
                            {
                                EditorSceneManager.SaveScene(gymScene);
                                Debug.Log($"[TestGunnerRobotSetupTool] Placed {GunnerSceneObjectName} in {MovementGymPath}.");
                            }
                        }
                        finally
                        {
                            if (prevActive.IsValid()) SceneManager.SetActiveScene(prevActive);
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

        private static void EnsurePrefabs(bool forceRebuild)
        {
            if (!forceRebuild && ArePrefabsUpToDate()) return;

            EnsureFolder("Assets/DevGym");
            EnsureFolder(MaterialsDir);
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(PrefabsDir);

            Material armorDarkMat = CreateOrUpdateLitMaterial($"{MaterialsDir}/Gunner_ArmorDark.mat", Hex("#222631"), 0.45f, 0.48f);
            Material armorPlateMat = CreateOrUpdateLitMaterial($"{MaterialsDir}/Gunner_ArmorPlate.mat", Hex("#4c5566"), 0.35f, 0.42f);
            Material gunMetalMat = CreateOrUpdateLitMaterial($"{MaterialsDir}/Gunner_GunMetal.mat", Hex("#191d26"), 0.65f, 0.58f);
            Material accentYellowMat = CreateOrUpdateLitMaterial($"{MaterialsDir}/Gunner_AccentAmber.mat", Hex("#e8a224"), 0.25f, 0.45f);
            Material glowVisorMat = CreateOrUpdateLitMaterial($"{MaterialsDir}/Gunner_GlowCore.mat", Hex("#ff3b24"), 0.12f, 0.78f, Hex("#ff3b24") * 2.0f);
            Material bulletMat = CreateOrUpdateLitMaterial($"{MaterialsDir}/Gunner_CubeBullet.mat", Hex("#ff6a22"), 0.18f, 0.62f, Hex("#ff5818") * 1.45f);
            Material muzzleFlashMat = CreateOrUpdateUnlitMaterial($"{MaterialsDir}/Gunner_MuzzleFlash.mat", new Color(1f, 0.82f, 0.34f, 0.92f));
            Material laserMat = CreateOrUpdateUnlitMaterial($"{MaterialsDir}/Gunner_AimLaser.mat", new Color(1f, 0.24f, 0.16f, 0.85f));

            TestCubeMissile bulletPrefabComp = BuildCubeBulletPrefab(bulletMat);
            BuildGunnerRobotPrefab(armorDarkMat, armorPlateMat, gunMetalMat, accentYellowMat, glowVisorMat, muzzleFlashMat, laserMat, bulletPrefabComp, bulletMat);

            File.WriteAllText(VersionMarkerPath, CurrentGunnerVersion);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static TestCubeMissile BuildCubeBulletPrefab(Material bulletMat)
        {
            GameObject root = new("TestCubeBullet");
            try
            {
                GameObject cube = CreatePart(PrimitiveType.Cube, "BulletCube", root.transform, Vector3.zero, Vector3.one, bulletMat);
                TestCubeMissile missile = root.AddComponent<TestCubeMissile>();
                SerializedObject so = new(missile);
                so.FindProperty("speed").floatValue = 42f;
                so.FindProperty("gravity").floatValue = 0f;
                so.FindProperty("homingTurnRateDeg").floatValue = 0f;
                so.FindProperty("maxLifetime").floatValue = 3.5f;
                so.FindProperty("hitRadius").floatValue = 0.42f;
                so.FindProperty("nearMissRadius").floatValue = 1.65f;
                so.FindProperty("playerHitShake").floatValue = 0.11f;
                so.FindProperty("playerHitVerticalDip").floatValue = 0.045f;
                so.FindProperty("visualCube").objectReferenceValue = cube.transform;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, BulletPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }

            GameObject saved = AssetDatabase.LoadAssetAtPath<GameObject>(BulletPrefabPath);
            return saved != null ? saved.GetComponent<TestCubeMissile>() : null;
        }

        private static void BuildGunnerRobotPrefab(
            Material armorDarkMat,
            Material armorPlateMat,
            Material gunMetalMat,
            Material accentYellowMat,
            Material glowVisorMat,
            Material muzzleFlashMat,
            Material laserMat,
            TestCubeMissile bulletPrefab,
            Material bulletFallbackMat)
        {
            GameObject root = new("TestGunnerRobot");
            try
            {
                // Solid capsule collider so Niko collides cleanly with the grounded robot
                CapsuleCollider cap = root.AddComponent<CapsuleCollider>();
                cap.radius = 0.95f;
                cap.height = 3.3f;
                cap.center = new Vector3(0f, 1.65f, 0f);

                // Lock-on targetable so Tab/Middle-Click locks onto the Gunner Robot and opens Perfect Dodge bullet windows
                CameraTargetable targetable = root.AddComponent<CameraTargetable>();
                SerializedObject targetSo = new(targetable);
                targetSo.FindProperty("focusOffset").vector3Value = new Vector3(0f, 2.05f, 0f);
                targetSo.ApplyModifiedPropertiesWithoutUndo();

                // Heavy bipedal legs & waist (planted base, Y = 0..1.45m)
                CreatePart(PrimitiveType.Cube, "Foot_L", root.transform, new Vector3(-0.56f, 0.16f, 0.12f), new Vector3(0.56f, 0.32f, 0.96f), armorDarkMat);
                CreatePart(PrimitiveType.Cube, "Foot_R", root.transform, new Vector3(0.56f, 0.16f, -0.08f), new Vector3(0.56f, 0.32f, 0.96f), armorDarkMat);
                CreatePart(PrimitiveType.Cube, "Shin_L", root.transform, new Vector3(-0.56f, 0.66f, 0.06f), new Vector3(0.42f, 0.78f, 0.48f), armorPlateMat);
                CreatePart(PrimitiveType.Cube, "Shin_R", root.transform, new Vector3(0.56f, 0.66f, -0.06f), new Vector3(0.42f, 0.78f, 0.48f), armorPlateMat);
                CreatePart(PrimitiveType.Cube, "Thigh_L", root.transform, new Vector3(-0.52f, 1.18f, 0.02f), new Vector3(0.46f, 0.52f, 0.52f), armorDarkMat);
                CreatePart(PrimitiveType.Cube, "Thigh_R", root.transform, new Vector3(0.52f, 1.18f, -0.02f), new Vector3(0.46f, 0.52f, 0.52f), armorDarkMat);
                CreatePart(PrimitiveType.Cube, "Pelvis", root.transform, new Vector3(0f, 1.46f, 0f), new Vector3(1.36f, 0.36f, 0.86f), armorDarkMat);

                // Upper body pivot (tilts back slightly with heavy cannon recoil)
                GameObject upperBody = new("UpperBodyPivot");
                upperBody.transform.SetParent(root.transform, false);
                upperBody.transform.localPosition = new Vector3(0f, 1.62f, 0f);

                // Broad armored mecha torso + hazard shoulder trim + backpack reactor
                CreatePart(PrimitiveType.Cube, "TorsoCore", upperBody.transform, new Vector3(0f, 0.60f, 0f), new Vector3(1.68f, 1.12f, 1.08f), armorPlateMat);
                CreatePart(PrimitiveType.Cube, "ChestArmor", upperBody.transform, new Vector3(0f, 0.66f, 0.54f), new Vector3(1.42f, 0.76f, 0.24f), armorDarkMat);
                CreatePart(PrimitiveType.Cube, "BackpackPowerUnit", upperBody.transform, new Vector3(0f, 0.72f, -0.68f), new Vector3(1.26f, 0.96f, 0.52f), armorDarkMat);
                CreatePart(PrimitiveType.Cube, "ShoulderPauldron_L", upperBody.transform, new Vector3(-1.12f, 0.92f, 0f), new Vector3(0.68f, 0.64f, 0.92f), accentYellowMat);
                CreatePart(PrimitiveType.Cube, "ShoulderPauldron_R", upperBody.transform, new Vector3(1.16f, 0.98f, 0.06f), new Vector3(0.78f, 0.74f, 1.06f), accentYellowMat);

                // Head + glowing visor
                CreatePart(PrimitiveType.Cube, "Head", upperBody.transform, new Vector3(0f, 1.38f, 0.08f), new Vector3(0.74f, 0.56f, 0.72f), armorDarkMat);
                GameObject visor = CreatePart(PrimitiveType.Cube, "Visor", upperBody.transform, new Vector3(0f, 1.38f, 0.45f), new Vector3(0.58f, 0.18f, 0.08f), glowVisorMat);

                // Left bracing arm + forearm shield
                CreatePart(PrimitiveType.Cube, "UpperArm_L", upperBody.transform, new Vector3(-1.12f, 0.36f, 0.10f), new Vector3(0.42f, 0.74f, 0.44f), armorDarkMat);
                CreatePart(PrimitiveType.Cube, "ForeArm_L", upperBody.transform, new Vector3(-1.02f, -0.02f, 0.56f), new Vector3(0.40f, 0.42f, 0.86f), armorPlateMat);
                CreatePart(PrimitiveType.Cube, "ShieldPlate_L", upperBody.transform, new Vector3(-1.26f, 0.14f, 0.68f), new Vector3(0.14f, 0.88f, 0.88f), accentYellowMat);

                // HUGE OVERSIZED CANNON mounted on right side (~4.6m long!)
                GameObject gunPivot = new("HugeGunPivot");
                gunPivot.transform.SetParent(upperBody.transform, false);
                gunPivot.transform.localPosition = new Vector3(1.18f, 0.38f, 0.25f);

                // Heavy gun receiver housing + ammo box + top scope rail
                CreatePart(PrimitiveType.Cube, "GunMountArm", gunPivot.transform, new Vector3(-0.22f, 0.12f, -0.10f), new Vector3(0.42f, 0.56f, 0.56f), armorDarkMat);
                CreatePart(PrimitiveType.Cube, "GunReceiver", gunPivot.transform, new Vector3(0f, 0f, 0.35f), new Vector3(0.84f, 0.92f, 2.25f), gunMetalMat);
                CreatePart(PrimitiveType.Cube, "GunSidePlate_R", gunPivot.transform, new Vector3(0.46f, 0.06f, 0.40f), new Vector3(0.14f, 0.58f, 1.75f), accentYellowMat);
                CreatePart(PrimitiveType.Cube, "GunAmmoDrum", gunPivot.transform, new Vector3(0.26f, -0.62f, 0.15f), new Vector3(0.64f, 0.66f, 0.92f), armorPlateMat);
                CreatePart(PrimitiveType.Cube, "GunTopRail", gunPivot.transform, new Vector3(0f, 0.56f, 0.65f), new Vector3(0.38f, 0.24f, 2.40f), armorDarkMat);
                CreatePart(PrimitiveType.Cube, "GunRearCounterweight", gunPivot.transform, new Vector3(0f, 0.04f, -0.95f), new Vector3(0.76f, 0.78f, 0.74f), armorPlateMat);

                // Sliding recoiling massive barrel assembly
                GameObject barrelSlide = new("GunBarrelSlide");
                barrelSlide.transform.SetParent(gunPivot.transform, false);
                barrelSlide.transform.localPosition = new Vector3(0f, 0.04f, 1.75f);

                CreatePart(PrimitiveType.Cube, "BarrelShroudTop", barrelSlide.transform, new Vector3(0f, 0.34f, 0.55f), new Vector3(0.62f, 0.22f, 2.20f), gunMetalMat);
                CreatePart(PrimitiveType.Cube, "BarrelShroudBot", barrelSlide.transform, new Vector3(0f, -0.34f, 0.55f), new Vector3(0.62f, 0.22f, 2.20f), gunMetalMat);
                CreatePart(PrimitiveType.Cube, "BarrelMainTube", barrelSlide.transform, new Vector3(0f, 0f, 0.65f), new Vector3(0.46f, 0.46f, 2.45f), armorPlateMat);
                GameObject barrelCore = CreatePart(PrimitiveType.Cube, "BarrelGlowStrip", barrelSlide.transform, new Vector3(0f, 0f, 0.55f), new Vector3(0.54f, 0.16f, 1.95f), glowVisorMat);
                CreatePart(PrimitiveType.Cube, "MuzzleBrake", barrelSlide.transform, new Vector3(0f, 0f, 1.95f), new Vector3(0.82f, 0.86f, 0.52f), gunMetalMat);

                GameObject muzzlePoint = new("MuzzlePoint");
                muzzlePoint.transform.SetParent(barrelSlide.transform, false);
                muzzlePoint.transform.localPosition = new Vector3(0f, 0f, 2.30f);

                GameObject muzzleFlash = CreatePart(PrimitiveType.Cube, "MuzzleFlash", muzzlePoint.transform, Vector3.zero, Vector3.one * 0.90f, muzzleFlashMat);
                muzzleFlash.SetActive(false);

                // Subtle aim telegraph laser
                GameObject laserGo = new("TelegraphLaser");
                laserGo.transform.SetParent(root.transform, false);
                LineRenderer lr = laserGo.AddComponent<LineRenderer>();
                lr.sharedMaterial = laserMat;
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.04f;
                lr.endWidth = 0.025f;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.enabled = false;

                TestGunnerRobot gunner = root.AddComponent<TestGunnerRobot>();
                SerializedObject so = new(gunner);
                so.FindProperty("firingEnabled").boolValue = true;
                so.FindProperty("continuousFire").boolValue = true;
                so.FindProperty("engageRange").floatValue = 36f;
                so.FindProperty("fireInterval").floatValue = 0f;
                so.FindProperty("chargeDuration").floatValue = 0.45f;
                so.FindProperty("burstCount").intValue = 3;
                so.FindProperty("burstSpacing").floatValue = 0.48f;
                so.FindProperty("aimLeadFactor").floatValue = 0.12f;
                so.FindProperty("bulletPrefab").objectReferenceValue = bulletPrefab;
                so.FindProperty("fallbackBulletMaterial").objectReferenceValue = bulletFallbackMat;
                so.FindProperty("bulletSpeed").floatValue = 42f;
                so.FindProperty("bulletCubeSize").floatValue = 0.65f;
                so.FindProperty("bulletHitRadius").floatValue = 0.42f;
                so.FindProperty("bulletNearMissRadius").floatValue = 1.65f;
                so.FindProperty("perfectDodgeLeadSec").floatValue = 0.26f;
                so.FindProperty("perfectDodgeCorridorRadius").floatValue = 2.25f;
                so.FindProperty("upperBodyPivot").objectReferenceValue = upperBody.transform;
                so.FindProperty("gunPivot").objectReferenceValue = gunPivot.transform;
                so.FindProperty("gunBarrelSlide").objectReferenceValue = barrelSlide.transform;
                so.FindProperty("muzzlePoint").objectReferenceValue = muzzlePoint.transform;
                so.FindProperty("muzzleFlashVisual").objectReferenceValue = muzzleFlash.transform;
                so.FindProperty("visorRenderer").objectReferenceValue = visor.GetComponent<MeshRenderer>();
                so.FindProperty("barrelCoreRenderer").objectReferenceValue = barrelCore.GetComponent<MeshRenderer>();
                so.FindProperty("telegraphLaser").objectReferenceValue = lr;
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, GunnerPrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject CreatePart(PrimitiveType kind, string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(kind);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mat != null) mr.sharedMaterial = mat;
            return go;
        }

        private static Material CreateOrUpdateLitMaterial(string path, Color baseColor, float metallic, float smoothness, Color? emission = null)
        {
            Shader shader = Shader.Find("PixelPass/ToonLit") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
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

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateUnlitMaterial(string path, Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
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

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static TestGunnerRobot FindGunnerInScene(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                TestGunnerRobot found = roots[i].GetComponentInChildren<TestGunnerRobot>(true);
                if (found != null) return found;
            }
            return null;
        }

        private static Transform FindRootByName(Scene scene, string name)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == name) return roots[i].transform;
            }
            return null;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
            string name = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            if (!string.IsNullOrEmpty(parent)) AssetDatabase.CreateFolder(parent, name);
        }

        private static Color Hex(string hex)
        {
            return ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;
        }
    }
}
