using System.IO;
using EtherealStar.Vfx;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.Boss.Editor
{
    /// <summary>
    /// Ensures AshenRegent.fbx and AshenRegent.png import cleanly with Generic skeleton,
    /// uncompressed meshes, and sRGB albedo.
    /// </summary>
    public sealed class ColossusBossAssetPostprocessor : AssetPostprocessor
    {
        private const string BossModelPath = "Assets/Characters/Boss/Models/AshenRegent.fbx";
        private const string BossTextureDir = "Assets/Characters/Boss/Textures/";

        private void OnPreprocessModel()
        {
            if (assetPath != BossModelPath) return;

            ModelImporter importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.importBlendShapes = false;
            importer.isReadable = true;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(BossTextureDir)) return;

            TextureImporter importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.anisoLevel = 8;
        }
        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            if (File.Exists(ColossusBossSetupTool.BossPrefabPath))
            {
                return;
            }

            for (int i = 0; i < importedAssets.Length; i++)
            {
                if (importedAssets[i] == BossModelPath)
                {
                    ColossusBossSetupTool.ScheduleAutoBootstrap();
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Native Unity Editor asset & prefab builder for the Colossus Boss (migrated from RigelFrix.github.io).
    /// Automatically builds DefaultColossusBossConfig.asset, Boss_Colossus.mat, BossTargetRing.asset,
    /// and ColossusBoss.prefab on Unity focus, and guarantees ColossusBoss is placed in MovementGym's
    /// painted Boss Spar Ring (Three (0,0,-28) -> Unity (-28,0,0)).
    /// </summary>
    [InitializeOnLoad]
    public static class ColossusBossSetupTool
    {
        public const string BossRoot = "Assets/Characters/Boss";
        public const string BossModelPath = BossRoot + "/Models/AshenRegent.fbx";
        public const string BossTexturePath = BossRoot + "/Textures/AshenRegent.png";
        public const string BossMaterialsDir = BossRoot + "/Materials";
        public const string BossMeshesDir = BossRoot + "/Meshes";
        public const string BossPrefabsDir = BossRoot + "/Prefabs";
        public const string BossConfigPath = BossRoot + "/DefaultColossusBossConfig.asset";
        public const string BossMaterialPath = BossMaterialsDir + "/Boss_Colossus.mat";
        public const string BossRingMaterialPath = BossMaterialsDir + "/Boss_TargetRing.mat";
        public const string BossRingMeshPath = BossMeshesDir + "/BossTargetRing.asset";
        public const string BossPrefabPath = BossPrefabsDir + "/ColossusBoss.prefab";
        public const string VfxSettingsDir = "Assets/Settings/VFX";
        public const string SeismicWavePresetPath = VfxSettingsDir + "/SeismicWave_BossStomp.asset";
        public const string EarthAscendPresetPath = VfxSettingsDir + "/GeoEarthAscend_AshenStomp.asset";

        private const string MovementGymPath = "Assets/Scenes/MovementGym.unity";

        // Exact RigelFrix world-dev-map.js Boss Spar Ring: Three (0, 0, -28) -> Unity (-28, 0, 0)
        public static readonly Vector3 MovementGymBossPosition = new(-28f, 0f, 0f);
        public static readonly Vector3 MovementGymSpawnPosition = new(5f, 0f, 0f);

        private const string SessionVerifiedKey = "ColossusBossSetupTool.VerifiedV3";

        private static bool pendingBootstrap;
        private static bool isEnsuringGymScene;

        static ColossusBossSetupTool()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            if (!SessionState.GetBool(SessionVerifiedKey, false) ||
                !File.Exists(BossPrefabPath) ||
                !File.Exists(SeismicWavePresetPath) ||
                !File.Exists(EarthAscendPresetPath))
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
            // Ignore additive background loads and re-entrant opens to prevent infinite refresh loops.
            if (isEnsuringGymScene || mode != OpenSceneMode.Single)
            {
                return;
            }

            if (string.Equals(scene.path, MovementGymPath, System.StringComparison.OrdinalIgnoreCase))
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

            if (!File.Exists(BossModelPath))
            {
                return;
            }

            pendingBootstrap = false;
            EditorApplication.update -= PollAutoBootstrap;

            // Fast-path when already verified in this Editor session and prefab + seismic wave preset exist on disk
            if (SessionState.GetBool(SessionVerifiedKey, false) &&
                File.Exists(BossPrefabPath) &&
                File.Exists(SeismicWavePresetPath) &&
                File.Exists(EarthAscendPresetPath))
            {
                Scene activeFast = SceneManager.GetActiveScene();
                if (activeFast.IsValid() &&
                    string.Equals(activeFast.path, MovementGymPath, System.StringComparison.OrdinalIgnoreCase))
                {
                    EnsureBossInMovementGymScene();
                }
                return;
            }

            // Ensure AshenRegent.fbx has isReadable=true so StylizedSkinnedSmear can annotate UV1/2/3 at runtime
            ModelImporter fbxImp = AssetImporter.GetAtPath(BossModelPath) as ModelImporter;
            if (fbxImp != null && !fbxImp.isReadable)
            {
                fbxImp.isReadable = true;
                fbxImp.SaveAndReimport();
            }

            EnsureBossConfig();

            GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefabPath);
            if (existingPrefab == null || existingPrefab.GetComponent<StylizedSkinnedSmear>() == null)
            {
                BuildBossAssetsAndPrefab();
            }
            AssetDatabase.SaveAssets();

            EnsureBossInMovementGymScene();
            SessionState.SetBool(SessionVerifiedKey, true);
        }

        private static void EnsureBossInMovementGymScene()
        {
            if (isEnsuringGymScene || !File.Exists(MovementGymPath) || !File.Exists(BossPrefabPath))
            {
                return;
            }

            Scene active = SceneManager.GetActiveScene();
            bool gymIsActive = active.IsValid() &&
                               string.Equals(active.path, MovementGymPath, System.StringComparison.OrdinalIgnoreCase);

            if (gymIsActive)
            {
                if (Object.FindFirstObjectByType<ColossusBossController>() == null)
                {
                    WireBossIntoScene(active, MovementGymBossPosition, MovementGymSpawnPosition);
                    EditorSceneManager.MarkSceneDirty(active);
                    EditorSceneManager.SaveScene(active);
                    Debug.Log("[ColossusBossSetupTool] Placed ColossusBoss into MovementGym Boss Spar Ring at (-28, 0, 0).");
                }
                return;
            }

            // Fast disk check: if MovementGym.unity already references ColossusBoss, never open it additively.
            try
            {
                string gymText = File.ReadAllText(MovementGymPath);
                if (gymText.IndexOf("ColossusBoss", System.StringComparison.Ordinal) >= 0)
                {
                    return;
                }
            }
            catch
            {
                // Fall through to guarded additive open if read fails
            }

            // Open MovementGym additively once in the background so it gets the boss without switching scenes
            isEnsuringGymScene = true;
            Scene gymScene = default;
            try
            {
                gymScene = EditorSceneManager.OpenScene(MovementGymPath, OpenSceneMode.Additive);
                if (!SceneHasBoss(gymScene))
                {
                    WireBossIntoScene(gymScene, MovementGymBossPosition, MovementGymSpawnPosition);
                    EditorSceneManager.MarkSceneDirty(gymScene);
                    EditorSceneManager.SaveScene(gymScene);
                    Debug.Log("[ColossusBossSetupTool] Placed ColossusBoss into MovementGym.unity Boss Spar Ring at (-28, 0, 0).");
                }
            }
            finally
            {
                if (gymScene.IsValid() && gymScene.isLoaded)
                {
                    EditorSceneManager.CloseScene(gymScene, true);
                }
                isEnsuringGymScene = false;
            }
        }

        private static bool SceneHasBoss(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded) return false;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].GetComponentInChildren<ColossusBossController>(true) != null)
                {
                    return true;
                }
            }
            return false;
        }

        [MenuItem("Tools/Ethereal Star/Build Colossus Boss Prefab & Wire Active Scene")]
        public static void BuildAndWireBossMenu()
        {
            BuildBossAssetsAndPrefab();
            Scene active = SceneManager.GetActiveScene();
            Vector3 spawnAt = (active.IsValid() && active.path == MovementGymPath)
                ? MovementGymBossPosition
                : new Vector3(0f, 0f, 10f);
            Vector3 lookAt = (active.IsValid() && active.path == MovementGymPath)
                ? MovementGymSpawnPosition
                : Vector3.zero;

            WireBossIntoActiveScene(spawnAt, lookAt);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ColossusBossSetupTool] Built ColossusBoss.prefab and wired boss into active scene.");
        }

        public static GameObject BuildBossAssetsAndPrefab()
        {
            EnsureFolder(BossRoot);
            EnsureFolder(BossMaterialsDir);
            EnsureFolder(BossMeshesDir);
            EnsureFolder(BossPrefabsDir);

            ColossusBossConfig config = EnsureBossConfig();
            Material bossMat = EnsureBossMaterial();
            Material ringMat = EnsureTargetRingMaterial();
            Mesh ringMesh = EnsureTargetRingMesh();

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BossModelPath);
            if (modelAsset == null)
            {
                Debug.LogWarning($"[ColossusBossSetupTool] Missing boss FBX at {BossModelPath}.");
                return null;
            }

            GameObject root = new("ColossusBoss");
            try
            {
                // Solid body collider matching world-boss.js bossCollider.r = 0.85
                CapsuleCollider bodyCol = root.AddComponent<CapsuleCollider>();
                bodyCol.radius = config.colliderRadius;
                bodyCol.height = config.colliderHeight;
                bodyCol.center = new Vector3(0f, config.colliderHeight * 0.5f, 0f);
                bodyCol.direction = 1;

                // Lock-on focus point at Y = 1.65m (world-boss.js getFocus)
                GameObject focusGo = new("LockOnFocusPoint");
                focusGo.transform.SetParent(root.transform, false);
                focusGo.transform.localPosition = new Vector3(0f, config.lockOnFocusHeight, 0f);

                CameraTargetable targetable = root.AddComponent<CameraTargetable>();
                SerializedObject targetSo = new(targetable);
                targetSo.FindProperty("focusPoint").objectReferenceValue = focusGo.transform;
                targetSo.ApplyModifiedPropertiesWithoutUndo();

                // Target lock-on ring at Y = 0.06m (world-boss.js #ff4d4d RingGeometry(0.92, 1.05, 32))
                GameObject ringGo = new("TargetRing");
                ringGo.transform.SetParent(root.transform, false);
                ringGo.transform.localPosition = new Vector3(0f, 0.06f, 0f);
                MeshFilter ringMf = ringGo.AddComponent<MeshFilter>();
                ringMf.sharedMesh = ringMesh;
                MeshRenderer ringMr = ringGo.AddComponent<MeshRenderer>();
                ringMr.sharedMaterial = ringMat;
                ringMr.shadowCastingMode = ShadowCastingMode.Off;
                ringMr.receiveShadows = false;
                ringGo.SetActive(false);

                // Boss rigged model child
                GameObject modelInst = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset);
                modelInst.name = "Model";
                modelInst.transform.SetParent(root.transform, false);
                modelInst.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                modelInst.transform.localScale = Vector3.one;

                // Remove default Animator on child so ColossusBossAnimator owns procedural bone transforms cleanly
                Animator childAnim = modelInst.GetComponent<Animator>();
                if (childAnim != null)
                {
                    Object.DestroyImmediate(childAnim);
                }

                SkinnedMeshRenderer[] smrs = modelInst.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < smrs.Length; i++)
                {
                    smrs[i].sharedMaterial = bossMat;
                    smrs[i].shadowCastingMode = ShadowCastingMode.On;
                    smrs[i].receiveShadows = true;
                    smrs[i].updateWhenOffscreen = true;
                }

                StylizedSkinnedSmear smear = root.AddComponent<StylizedSkinnedSmear>();
                smear.Configure(
                    config.smearLagWeight,
                    config.smearNoiseScale,
                    config.smearNoisePower,
                    config.smearStretch,
                    config.smearSheenColor);

                ColossusBossController ctrl = root.AddComponent<ColossusBossController>();
                ctrl.Configure(config, ringGo, focusGo.transform);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, BossPrefabPath);
                DevLog.Action("BossSetup", "BuildPrefab", BossPrefabPath);
                return saved;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        public static GameObject WireBossIntoActiveScene(Vector3 position, Vector3 lookAtPosition)
        {
            return WireBossIntoScene(SceneManager.GetActiveScene(), position, lookAtPosition);
        }

        public static GameObject WireBossIntoScene(Scene targetScene, Vector3 position, Vector3 lookAtPosition)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BossPrefabPath);
            if (prefab == null)
            {
                prefab = BuildBossAssetsAndPrefab();
            }
            if (prefab == null) return null;

            if (SceneHasBoss(targetScene))
            {
                return null;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, targetScene);
            inst.name = "ColossusBoss";

            Vector3 dir = lookAtPosition - position;
            dir.y = 0f;
            Quaternion rot = dir.sqrMagnitude > 1e-4f
                ? Quaternion.LookRotation(dir.normalized, Vector3.up)
                : Quaternion.identity;
            inst.transform.SetPositionAndRotation(position, rot);

            GameObject[] roots = targetScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == "GymActors")
                {
                    inst.transform.SetParent(roots[i].transform, true);
                    break;
                }
            }

            return inst;
        }

        public static SeismicWavePreset EnsureSeismicWavePreset()
        {
            EnsureFolder(VfxSettingsDir);
            SeismicWavePreset preset = AssetDatabase.LoadAssetAtPath<SeismicWavePreset>(SeismicWavePresetPath);
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<SeismicWavePreset>();
                AssetDatabase.CreateAsset(preset, SeismicWavePresetPath);
                EditorUtility.SetDirty(preset);
            }
            return preset;
        }

        public static GeoEarthAscendPreset EnsureEarthAscendPreset()
        {
            EnsureFolder(VfxSettingsDir);
            GeoEarthAscendPreset preset = AssetDatabase.LoadAssetAtPath<GeoEarthAscendPreset>(EarthAscendPresetPath);
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<GeoEarthAscendPreset>();
                AssetDatabase.CreateAsset(preset, EarthAscendPresetPath);
                EditorUtility.SetDirty(preset);
            }
            return preset;
        }

        private static ColossusBossConfig EnsureBossConfig()
        {
            ColossusBossConfig cfg = AssetDatabase.LoadAssetAtPath<ColossusBossConfig>(BossConfigPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<ColossusBossConfig>();
                cfg.spikeStone = AssetDatabase.LoadAssetAtPath<Material>("Assets/Island/Materials/Mat_Island_RockDeep.mat");
                cfg.fissureGlow = EnsureTargetRingMaterial();
                AssetDatabase.CreateAsset(cfg, BossConfigPath);
            }

            SeismicWavePreset seismicPreset = EnsureSeismicWavePreset();
            if (cfg.seismicWavePreset == null && seismicPreset != null)
            {
                cfg.seismicWavePreset = seismicPreset;
                cfg.enableSeismicWaveVfx = true;
            }

            GeoEarthAscendPreset earthPreset = EnsureEarthAscendPreset();
            if (cfg.earthAscendPreset == null && earthPreset != null)
            {
                cfg.earthAscendPreset = earthPreset;
            }

            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        private static Material EnsureBossMaterial()
        {
            Shader sh = Shader.Find("Stylized/Character Lit") ?? Shader.Find("Universal Render Pipeline/Lit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(BossMaterialPath);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, BossMaterialPath);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(BossTexturePath);
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
            }
            mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_OutlineEnabled")) mat.SetFloat("_OutlineEnabled", 1f);
            if (mat.HasProperty("_OutlineWidthPx")) mat.SetFloat("_OutlineWidthPx", 1.25f);
            if (mat.HasProperty("_RimStrength")) mat.SetFloat("_RimStrength", 0.22f);
            if (mat.HasProperty("_SssColor")) mat.SetColor("_SssColor", new Color(0.28f, 0.09f, 0.02f, 1f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material EnsureTargetRingMaterial()
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(BossRingMaterialPath);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, BossRingMaterialPath);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            // #ff4d4d opacity 0.85 (world-boss.js line 53)
            mat.SetColor("_BaseColor", new Color(1f, 77f / 255f, 77f / 255f, 0.85f));
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent + 1;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Mesh EnsureTargetRingMesh()
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(BossRingMeshPath);
            if (existing != null) return existing;

            const int segs = 32;
            const float innerR = 0.92f;
            const float outerR = 1.05f;

            Vector3[] verts = new Vector3[(segs + 1) * 2];
            int[] tris = new int[segs * 6];
            for (int i = 0; i <= segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);
                verts[i * 2 + 0] = new Vector3(c * innerR, 0f, s * innerR);
                verts[i * 2 + 1] = new Vector3(c * outerR, 0f, s * outerR);
            }
            for (int i = 0; i < segs; i++)
            {
                int v = i * 2;
                int t = i * 6;
                tris[t + 0] = v + 0;
                tris[t + 1] = v + 1;
                tris[t + 2] = v + 2;
                tris[t + 3] = v + 2;
                tris[t + 4] = v + 1;
                tris[t + 5] = v + 3;
            }

            Mesh mesh = new() { name = "BossTargetRing" };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, BossRingMeshPath);
            return mesh;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
            string name = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
