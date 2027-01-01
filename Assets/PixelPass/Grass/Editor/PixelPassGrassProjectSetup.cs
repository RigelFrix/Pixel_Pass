using System.IO;
using PixelPass.Grass;
using PixelPass.World.Editor;
using UnityEditor;
using UnityEngine;

namespace PixelPass.Grass.Editor
{
    public static class PixelPassGrassProjectSetup
    {
        private const string RootFolder = "Assets/PixelPass/Grass";
        private const string TextureFolder = RootFolder + "/Textures";
        private const string MaterialFolder = RootFolder + "/Materials";
        private const string PresetFolder = RootFolder + "/Presets";
        private const string MeshFolder = RootFolder + "/Meshes";
        private const string GrassShaderPath = RootFolder + "/Shaders/PixelPassGrass.shader";
        private const string FloorShaderPath = RootFolder + "/Shaders/PixelPassGrassFloor.shader";
        private const string GrassMaterialPath = MaterialFolder + "/PixelPass_Grass.mat";
        private const string FloorMaterialPath = MaterialFolder + "/PixelPass_GrassFloor.mat";
        private const string SettingsPath = PresetFolder + "/DefaultGrassSettings.asset";
        private const string BladeMeshPath = MeshFolder + "/GrassBlade.asset";
        private const string DylearnRoot = "Dylearn-3D-Pixel-Art-Grass-Demo-main";

        [MenuItem("Tools/Pixel Pass/Grass/Apply Setup")]
        public static void ApplySetup()
        {
            EnsureFolders();

            Shader grassShader = LoadShader(GrassShaderPath, "PixelPass/Grass");
            Shader floorShader = LoadShader(FloorShaderPath, "PixelPass/Grass Floor");
            Material grassMaterial = EnsureMaterial(GrassMaterialPath, grassShader);
            Material floorMaterial = EnsureMaterial(FloorMaterialPath, floorShader);

            // Dylearn Albedo2Noise.tres / Albedo3Noise.tres / WindNoise.tres (seamless FastNoiseLite).
            Texture2D patch2 = RebuildSeamlessNoise(TextureFolder + "/PatchNoise2.asset", 512, 2.3552f, 0);
            Texture2D patch3 = RebuildSeamlessNoise(TextureFolder + "/PatchNoise3.asset", 512, 2.6624f, 1);
            Texture2D wind = RebuildSeamlessNoise(TextureFolder + "/WindNoise.asset", 512, 5.12f, 0);

            ConfigurePointFilter($"{TextureFolder}/grassleaf.png");
            ConfigurePointFilter($"{TextureFolder}/accentleaf.png");

            PixelPassGrassSettings settings = EnsureSettings(patch2, patch3, wind);
            settings.grassLeaf = LoadTexture("grassleaf.png");
            settings.accentLeaf1 = settings.grassLeaf;
            settings.accentLeaf2 = LoadTexture("accentleaf.png");
            settings.ApplyTo(grassMaterial, floorMaterial);

            PixelPassGrassField[] fields = Object.FindObjectsByType<PixelPassGrassField>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i] != null)
                    fields[i].RefreshMaterials();
            }

            Mesh bladeMesh = EnsureBladeMesh(settings.bladeSize);
            EditorUtility.SetDirty(settings);
            EditorUtility.SetDirty(grassMaterial);
            EditorUtility.SetDirty(floorMaterial);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log(
                "PixelPass Grass: materials, settings, noise, and blade mesh are ready. " +
                "Use Tools/Pixel Pass/Grass/Create Grass Field In Scene.");
        }

        [MenuItem("Tools/Pixel Pass/Grass/Create Grass Field In Scene")]
        public static void CreateGrassFieldInScene()
        {
            ApplySetup();

            Material grassMaterial = AssetDatabase.LoadAssetAtPath<Material>(GrassMaterialPath);
            Material floorMaterial = AssetDatabase.LoadAssetAtPath<Material>(FloorMaterialPath);
            PixelPassGrassSettings settings = AssetDatabase.LoadAssetAtPath<PixelPassGrassSettings>(SettingsPath);
            Mesh bladeMesh = AssetDatabase.LoadAssetAtPath<Mesh>(BladeMeshPath);
            if (grassMaterial == null || floorMaterial == null || settings == null || bladeMesh == null)
                throw new FileNotFoundException("Grass setup assets are missing. Run Apply Setup first.");

            var root = new GameObject("PixelPass Grass Field");
            Undo.RegisterCreatedObjectUndo(root, "Create PixelPass Grass Field");

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Grass Floor";
            floor.transform.SetParent(root.transform, false);
            floor.transform.localScale = new Vector3(2.5f, 1f, 2.5f);
            Object.DestroyImmediate(floor.GetComponent<MeshCollider>());
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMaterial;

            var fieldObject = new GameObject("Grass Instances");
            fieldObject.transform.SetParent(root.transform, false);
            var field = fieldObject.AddComponent<PixelPassGrassField>();
            int grassLayer = LayerMask.NameToLayer(PixelPassGrassField.GrassLayerName);
            if (grassLayer >= 0)
                fieldObject.layer = grassLayer;
            SerializedObject fieldSo = new(field);
            fieldSo.FindProperty("settings").objectReferenceValue = settings;
            fieldSo.FindProperty("grassMaterial").objectReferenceValue = grassMaterial;
            fieldSo.FindProperty("floorMaterial").objectReferenceValue = floorMaterial;
            fieldSo.FindProperty("bladeMesh").objectReferenceValue = bladeMesh;
            fieldSo.FindProperty("fieldSize").vector2Value = new Vector2(25f, 25f);
            fieldSo.FindProperty("instanceCount").intValue = 30000;
            fieldSo.ApplyModifiedPropertiesWithoutUndo();
            field.RegenerateInstances();

            var driverObject = new GameObject("Grass Character Driver");
            driverObject.transform.SetParent(root.transform, false);
            driverObject.AddComponent<PixelPassGrassCharacterDriver>();

            Selection.activeGameObject = root;
            Debug.Log("PixelPass Grass: field created. Add Pixel Pass/Grass Displacement to characters.");
        }

        private static PixelPassGrassSettings EnsureSettings(Texture2D patch2, Texture2D patch3, Texture2D wind)
        {
            PixelPassGrassSettings settings = AssetDatabase.LoadAssetAtPath<PixelPassGrassSettings>(SettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PixelPassGrassSettings>();
                settings.name = "DefaultGrassSettings";
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }

            settings.albedo2Noise = patch2;
            settings.albedo3Noise = patch3;
            settings.windNoise = wind;
            settings.usePatchColors = true;
            settings.visibleInstanceCap = 30000;
            settings.thresholdGradientSize = 0.255f;
            settings.worldSpaceSway = true;
            settings.viewSpaceSway = false;
            settings.quantisedFramerate = false;
            settings.grassLeaf ??= LoadTexture("grassleaf.png");
            settings.accentLeaf1 ??= settings.grassLeaf;
            settings.accentLeaf2 ??= LoadTexture("accentleaf.png");
            return settings;
        }

        private static Mesh EnsureBladeMesh(Vector2 size)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(BladeMeshPath);
            if (mesh == null)
            {
                mesh = PixelPassGrassField.CreateBladeMesh(size);
                AssetDatabase.CreateAsset(mesh, BladeMeshPath);
                return mesh;
            }

            Vector3[] verts = mesh.vertices;
            if (verts.Length >= 4)
            {
                float halfWidth = size.x * 0.5f;
                Vector3[] expected =
                {
                    new(-halfWidth, 0f, 0f),
                    new(halfWidth, 0f, 0f),
                    new(-halfWidth, size.y, 0f),
                    new(halfWidth, size.y, 0f)
                };

                bool matches = true;
                for (int i = 0; i < 4; i++)
                {
                    if (Vector3.SqrMagnitude(verts[i] - expected[i]) > 0.000001f)
                    {
                        matches = false;
                        break;
                    }
                }

                if (!matches)
                {
                    Object.DestroyImmediate(mesh, true);
                    mesh = PixelPassGrassField.CreateBladeMesh(size);
                    AssetDatabase.CreateAsset(mesh, BladeMeshPath);
                }
            }

            return mesh;
        }

        private static Texture2D RebuildSeamlessNoise(string assetPath, int size, float cycles, int seed)
        {
            Texture2D texture = PixelPassWorldProjectSetup.RebuildSeamlessNoiseTexture(assetPath, size, cycles, seed);
            ConfigurePointFilter(assetPath);
            return texture;
        }

        private static Texture2D RebuildNoise(string assetPath, int size, float cycles, int seed)
        {
            return PixelPassWorldProjectSetup.RebuildNoiseTexture(assetPath, size, cycles, seed);
        }

        private static Texture2D LoadTexture(string fileName)
        {
            string path = $"{TextureFolder}/{fileName}";
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture != null)
                return texture;

            string dylearn = Path.Combine(DylearnRoot, "Textures and Materials", fileName);
            if (File.Exists(dylearn))
            {
                File.Copy(dylearn, Path.GetFullPath(path), true);
                AssetDatabase.ImportAsset(path);
                ConfigurePointFilter(path);
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }

            return null;
        }

        private static void ConfigurePointFilter(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                return;

            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        private static Shader LoadShader(string path, string fallbackName)
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader != null)
                return shader;

            shader = Shader.Find(fallbackName);
            if (shader == null)
                throw new FileNotFoundException($"Could not find grass shader at {path}.");
            return shader;
        }

        private static Material EnsureMaterial(string path, Shader shader)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }

            return material;
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/PixelPass");
            EnsureFolder(RootFolder);
            EnsureFolder(RootFolder + "/Runtime");
            EnsureFolder(RootFolder + "/ShaderLibrary");
            EnsureFolder(RootFolder + "/Shaders");
            EnsureFolder(RootFolder + "/Editor");
            EnsureFolder(TextureFolder);
            EnsureFolder(MaterialFolder);
            EnsureFolder(PresetFolder);
            EnsureFolder(MeshFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
