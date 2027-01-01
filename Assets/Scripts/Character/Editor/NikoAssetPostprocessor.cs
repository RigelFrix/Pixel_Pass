using UnityEditor;
using UnityEngine;

namespace EtherealStar.Character.Editor
{
    /// <summary>
    /// Automatically applies exact Unity import settings to Niko FBX models and textures
    /// under Assets/Characters/Niko/ (Humanoid rig on Niko_Body, Generic rig preserving
    /// Cape spring bones on clothes, mip-safe uncompressed Clamp settings on eye tiles).
    /// </summary>
    public sealed class NikoAssetPostprocessor : AssetPostprocessor
    {
        private const string NikoModelsRoot = "Assets/Characters/Niko/Models/";
        private const string NikoTexturesRoot = "Assets/Characters/Niko/Textures/";
        private const string NikoEyesRoot = "Assets/Characters/Niko/Textures/Eyes/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(NikoTexturesRoot))
            {
                return;
            }

            TextureImporter importer = (TextureImporter)assetImporter;
            importer.sRGBTexture = true;
            importer.anisoLevel = 8;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;

            if (assetPath.StartsWith(NikoEyesRoot))
            {
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
            }
            else
            {
                // Keep character cloth/skin textures crisp and block-artifact-free (matching Three.js PNG/WebGL)
                importer.textureCompression = TextureImporterCompression.Uncompressed;
            }
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(NikoModelsRoot))
            {
                return;
            }

            ModelImporter importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.isReadable = true;
            importer.weldVertices = false;

            if (assetPath.EndsWith("/Niko_Body.fbx"))
            {
                // Generic Avatar preserves all 65 Mixamo bone local quaternions, Hips position,
                // and scale tracks with 100% fidelity for authored RigelFrix .anim clips.
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }
            else if (assetPath.EndsWith("/Niko_Hair.fbx"))
            {
                importer.animationType = ModelImporterAnimationType.None;
            }
            else
            {
                // Clothes (Top, Bottom, Shoes, Cape): Generic keeps all 65 + 21 Cape spring bones intact.
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            }
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.StartsWith(NikoModelsRoot) || root == null)
            {
                return;
            }

            SmoothOutlineNormals.BakeHierarchy(root.transform);
        }
    }
}
