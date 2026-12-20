using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace EtherealStar.World.Island.Editor
{
    public sealed class IslandAssetLibrary
    {
        // Terrain & Water
        public Mesh TerrainMesh;
        public Mesh StreamMesh;
        public List<Vector3> WaterfallSplashes;
        public float[] HeightGrid;
        public bool[] StairGrid;
        public Color[] GroundLinearGrid;
        public float[] GrassMaskGrid;
        public int GroundTexSize;

        // Materials (every surface type has its own editable .mat)
        public Material MatTerrain;
        public Material MatGrass;
        public Material MatRock;
        public Material MatRockDeep;
        public Material MatRockLight;
        public Material MatRuin;
        public Material MatRuinDeep;
        public Material MatWood;
        public Material MatWoodDeep;
        public Material MatPlank;
        public Material MatBark;
        public Material MatFoliageLeaf;
        public Material MatFoliagePine;
        public Material MatFoliageBush;
        public Material MatFoliageCards;
        public Material MatIron;
        public Material MatLanternGlow;
        public Material MatFlameOuter;
        public Material MatFlameInner;
        public Material MatStarGold;
        public Material MatClothCream;
        public Material MatClothRed;
        public Material MatStreamWater;
        public Material MatWaterfallFoam;
        public Material MatShrineBeam;
        public Material MatFlowerMoss;
        public Material MatFlowerWhite;
        public Material MatFlowerGold;

        // Atmosphere, Sky, Halos, Pollen, Rigel Star & Contact Shadow
        public Material MatSkyGradient;
        public Material MatAtmosphereGrade;
        public Material MatPollenMotes;
        public Material MatHaloFire;
        public Material MatHaloLantern;
        public Material MatHaloShrine;
        public Material MatRigelStar;
        public Material MatContactShadow;

        // Individual Reusable Prefabs (each editable in Assets/Island/Prefabs/)
        public GameObject[] PfCliffColumns;
        public GameObject[] PfTreesRound;
        public GameObject[] PfTreesPine;
        public GameObject[] PfBushes;
        public GameObject[] PfRocks;
        public GameObject PfStoneCluster;
        public GameObject PfFlowerPatch;
        public GameObject PfFloatingRock;
        public GameObject PfFloatingRockWithPine;
        public GameObject PfWaterfallFoamPuff;

        public GameObject PfStairTread;
        public GameObject PfStairCheek;
        public GameObject PfFlagstone;
        public GameObject PfBridgePlank;
        public GameObject PfBridgePost;
        public GameObject PfBridgeRail;
        public GameObject PfRuinPillarBlock;
        public GameObject PfRuinPillarBase;
        public GameObject PfFallenColumn;
        public GameObject PfStandingStone;

        public GameObject PfStarShrine;
        public GameObject PfCampfire;
        public GameObject PfLampPost;
        public GameObject PfMarketStall;

        public GameObject PfCrate;
        public GameObject PfBarrel;
        public GameObject PfFencePost;
        public GameObject PfFenceRail;
    }

    /// <summary>
    /// Builds and saves every individual Material (.mat), Mesh (.asset), Texture (.png), and
    /// reusable Prefab (.prefab) for the migrated RigelFrix Island under Assets/Island/.
    /// </summary>
    public static class IslandAssetLibraryBuilder
    {
        public const string RootDir = "Assets/Island";
        public const string TexturesDir = RootDir + "/Textures";
        public const string MaterialsDir = RootDir + "/Materials";
        public const string MeshesDir = RootDir + "/Meshes";
        public const string PrefabsDir = RootDir + "/Prefabs";
        public const string NatureDir = PrefabsDir + "/Nature";
        public const string ArchDir = PrefabsDir + "/Architecture";
        public const string LandmarksDir = PrefabsDir + "/Landmarks";
        public const string PropsDir = PrefabsDir + "/Props";

        public static IslandAssetLibrary BuildAll()
        {
            EnsureFolder(RootDir);
            EnsureFolder(TexturesDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(MeshesDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder(NatureDir);
            EnsureFolder(ArchDir);
            EnsureFolder(LandmarksDir);
            EnsureFolder(PropsDir);

            IslandAssetLibrary lib = new();

            // 1. Terrain & Stream Meshes + GroundPaint / GrassMask textures
            IslandMeshFactory.BuildTerrainMeshAndTextures(
                MeshesDir + "/Island_Terrain.asset",
                TexturesDir + "/Island_GroundPaint.png",
                TexturesDir + "/Island_GrassMask.png",
                out lib.TerrainMesh,
                out Texture2D groundTex,
                out lib.HeightGrid,
                out lib.StairGrid,
                out lib.GroundLinearGrid,
                out lib.GrassMaskGrid,
                out lib.GroundTexSize);

            lib.StreamMesh = IslandMeshFactory.BuildStreamMesh(
                MeshesDir + "/Island_Stream.asset",
                out lib.WaterfallSplashes);

            Texture2D foliageAtlas = IslandMeshFactory.BuildFoliageAtlasTexture(
                TexturesDir + "/Island_FoliageAtlas.png");

            IslandMeshFactory.BuildGrassBladeTextures(
                TexturesDir + "/Island_GrassLeaf.png",
                TexturesDir + "/Island_GrassAccent.png",
                out Texture2D grassLeafTex,
                out Texture2D grassAccentTex);

            // 2. Materials (Stylized/World Toon Lit + Stylized/Foliage Toon Lit + Stylized/Island Grass + Water + Shrine Beam)
            // Weathered stone/ruin/wood materials enable _UseVertexColor so baked mossy tops,
            // sunlit/slate directional faces, vertical streaks, and gradeY AO shine through.
            lib.MatTerrain = CreateWorldToonMat("Mat_Island_Terrain.mat", Color.white, groundTex, useVertCol: false, rim: 0.03f, seeThrough: false);
            lib.MatGrass = CreateGrassMat("Mat_Island_Grass.mat", grassLeafTex, grassAccentTex, groundTex);
            lib.MatRock = CreateWorldToonMat("Mat_Island_Rock.mat", IslandMeshFactory.ColRock, null, useVertCol: true, rim: 0.06f, seeThrough: true);
            lib.MatRockDeep = CreateWorldToonMat("Mat_Island_RockDeep.mat", IslandMeshFactory.ColRockDeep, null, useVertCol: true, rim: 0.05f, seeThrough: true);
            lib.MatRockLight = CreateWorldToonMat("Mat_Island_RockLight.mat", IslandMeshFactory.ColRockLight, null, useVertCol: true, rim: 0.07f, seeThrough: true);
            lib.MatRuin = CreateWorldToonMat("Mat_Island_Ruin.mat", IslandMeshFactory.ColRuin, null, useVertCol: true, rim: 0.06f, seeThrough: true);
            lib.MatRuinDeep = CreateWorldToonMat("Mat_Island_RuinDeep.mat", IslandMeshFactory.ColRuinDeep, null, useVertCol: true, rim: 0.05f, seeThrough: true);
            lib.MatWood = CreateWorldToonMat("Mat_Island_Wood.mat", IslandMeshFactory.ColWood, null, useVertCol: true, rim: 0.06f, seeThrough: true);
            lib.MatWoodDeep = CreateWorldToonMat("Mat_Island_WoodDeep.mat", IslandMeshFactory.ColWoodDeep, null, useVertCol: true, rim: 0.05f, seeThrough: true);
            lib.MatPlank = CreateWorldToonMat("Mat_Island_Plank.mat", IslandMeshFactory.ColPlank, null, useVertCol: true, rim: 0.06f, seeThrough: true);
            lib.MatBark = CreateWorldToonMat("Mat_Island_Bark.mat", Color.white, null, useVertCol: true, rim: 0.05f, seeThrough: true);
            lib.MatFoliageLeaf = CreateWorldToonMat("Mat_Island_FoliageLeaf.mat", IslandMeshFactory.ColGrass, null, useVertCol: false, rim: 0.08f, seeThrough: true);
            lib.MatFoliagePine = CreateWorldToonMat("Mat_Island_FoliagePine.mat", Color.white, null, useVertCol: true, rim: 0.08f, seeThrough: true);
            lib.MatFoliageBush = CreateWorldToonMat("Mat_Island_FoliageBush.mat", Color.white, null, useVertCol: true, rim: 0.08f, seeThrough: true);
            lib.MatFoliageCards = CreateFoliageCardMat("Mat_Island_FoliageCards.mat", foliageAtlas);
            lib.MatIron = CreateWorldToonMat("Mat_Island_Iron.mat", IslandMeshFactory.ColIron, null, useVertCol: false, rim: 0.08f, seeThrough: true);
            lib.MatClothCream = CreateWorldToonMat("Mat_Island_ClothCream.mat", IslandMeshFactory.ColCloth, null, useVertCol: false, rim: 0.05f, seeThrough: true);
            lib.MatClothRed = CreateWorldToonMat("Mat_Island_ClothRed.mat", IslandMeshFactory.ColClothRed, null, useVertCol: false, rim: 0.06f, seeThrough: true);
            lib.MatFlowerMoss = CreateWorldToonMat("Mat_Island_FlowerMoss.mat", IslandMeshFactory.ColMoss, null, useVertCol: false, rim: 0.04f, seeThrough: false);
            lib.MatFlowerWhite = CreateWorldToonMat("Mat_Island_FlowerWhite.mat", IslandMeshFactory.Hex("#fff8e6"), null, useVertCol: false, rim: 0.08f, seeThrough: false);
            lib.MatFlowerGold = CreateWorldToonMat("Mat_Island_FlowerGold.mat", IslandMeshFactory.Hex("#ffe066"), null, useVertCol: false, rim: 0.08f, seeThrough: false);

            // Emissive / Translucent Materials
            lib.MatLanternGlow = CreateEmissiveMat("Mat_Island_LanternGlow.mat", IslandMeshFactory.Hex("#ffd98a"), 1.48f);
            lib.MatFlameOuter = CreateEmissiveMat("Mat_Island_FlameOuter.mat", IslandMeshFactory.Hex("#ff8a3c"), 2.2f);
            lib.MatFlameInner = CreateEmissiveMat("Mat_Island_FlameInner.mat", IslandMeshFactory.Hex("#ffd36a"), 2.4f);
            lib.MatStarGold = CreateEmissiveMat("Mat_Island_StarGold.mat", IslandMeshFactory.ColStar, 1.85f);
            lib.MatStreamWater = CreateShaderMat("Mat_Island_StreamWater.mat", "Stylized/Island Water");
            lib.MatWaterfallFoam = CreateEmissiveMat("Mat_Island_WaterfallFoam.mat", new Color(0.95f, 0.98f, 1.0f, 0.90f), 1.15f);
            lib.MatShrineBeam = CreateShaderMat("Mat_Island_ShrineBeam.mat", "Stylized/Shrine Beam");

            // Atmosphere, Sky, Pollen, Halos, Rigel Star & Contact Shadow Materials
            lib.MatSkyGradient = CreateShaderMat("Mat_Island_SkyGradient.mat", "Stylized/Sky Gradient");
            lib.MatAtmosphereGrade = CreateShaderMat("Mat_Island_AtmosphereGrade.mat", "Stylized/Atmosphere Screen Grade");
            lib.MatPollenMotes = CreateSoftHaloMat("Mat_Island_PollenMotes.mat", new Color(1.0f, 0.965f, 0.847f, 0.85f), billboard: true, softness: 1.7f, coreBoost: 0.95f, instanced: true);
            lib.MatHaloFire = CreateSoftHaloMat("Mat_Island_HaloFire.mat", new Color(1.0f, 0.541f, 0.188f, 0.68f), billboard: true, softness: 2.0f, coreBoost: 0.70f, instanced: false);
            lib.MatHaloLantern = CreateSoftHaloMat("Mat_Island_HaloLantern.mat", new Color(1.0f, 0.706f, 0.361f, 0.58f), billboard: true, softness: 2.1f, coreBoost: 0.60f, instanced: false);
            lib.MatHaloShrine = CreateSoftHaloMat("Mat_Island_HaloShrine.mat", new Color(1.0f, 0.847f, 0.451f, 0.42f), billboard: false, softness: 1.9f, coreBoost: 0.55f, instanced: false);
            lib.MatRigelStar = CreateShaderMat("Mat_Island_RigelStar.mat", "Stylized/Rigel Star Flare");
            lib.MatContactShadow = CreateShaderMat("Mat_Island_ContactShadow.mat", "Stylized/Contact Shadow");

            // 3. Shared Modular Prop Meshes (.asset) — RoundedBox + smooth 14/9-sided cylinders (exact world-island.js G)
            Mesh mUnitQuad = SaveUnitQuadMesh(MeshesDir + "/Prop_UnitQuad.asset");
            Mesh mCube = IslandMeshFactory.BuildStoneSlab("Prop_Box", MeshesDir + "/Prop_Box.asset", 0, bevel: 0.07f, weatherKind: IslandMeshFactory.WeatherKind.Wood);
            Mesh mSlab = IslandMeshFactory.BuildStoneSlab("Prop_StoneSlab", MeshesDir + "/Prop_StoneSlab.asset", 2, bevel: 0.09f, weatherKind: IslandMeshFactory.WeatherKind.Ruin);
            Mesh mOct = IslandMeshFactory.BuildFacetedCylinder("Prop_OctPillar", MeshesDir + "/Prop_OctPillar.asset", 14, 0.5f, 0.5f, 1f, openEnded: false, smoothSides: true, weatherKind: IslandMeshFactory.WeatherKind.Ruin, seed: 3);
            Mesh mHex = IslandMeshFactory.BuildFacetedCylinder("Prop_HexPost", MeshesDir + "/Prop_HexPost.asset", 9, 0.5f, 0.5f, 1f, openEnded: false, smoothSides: true, weatherKind: IslandMeshFactory.WeatherKind.Wood, seed: 4);
            Mesh mTaper = IslandMeshFactory.BuildFacetedCylinder("Prop_TaperPost", MeshesDir + "/Prop_TaperPost.asset", 4, 0.36f, 0.50f, 1f, openEnded: false, smoothSides: false, weatherKind: IslandMeshFactory.WeatherKind.Wood, seed: 5);
            Mesh mPeak = IslandMeshFactory.BuildFacetedCylinder("Prop_PeakCap", MeshesDir + "/Prop_PeakCap.asset", 4, 0.025f, 0.54f, 1f, openEnded: false, smoothSides: false, weatherKind: IslandMeshFactory.WeatherKind.Wood, seed: 6);
            Mesh mFlare = IslandMeshFactory.BuildFacetedCylinder("Prop_LanternCore", MeshesDir + "/Prop_LanternCore.asset", 6, 0.54f, 0.38f, 1f, openEnded: false, smoothSides: false);
            Mesh mCone = IslandMeshFactory.BuildFacetedCylinder("Prop_Cone", MeshesDir + "/Prop_Cone.asset", 7, 0.01f, 0.5f, 1f, openEnded: false, smoothSides: false, weatherKind: IslandMeshFactory.WeatherKind.Stone, seed: 7);
            Mesh mBeamCyl = IslandMeshFactory.BuildFacetedCylinder("Shrine_BeaconBeam", MeshesDir + "/Shrine_BeaconBeam.asset", 16, 0.75f, 1.10f, 26f, openEnded: true, smoothSides: true);
            Mesh mShrineRing = IslandMeshFactory.BuildShrineRingMesh(MeshesDir + "/Shrine_GoldRing.asset");
            Mesh mShrineStar = IslandMeshFactory.BuildShrineStarMesh(MeshesDir + "/Shrine_StarInlay.asset");
            Mesh mFoamIco = IslandMeshFactory.BuildFacetedRock("Prop_FoamPuff", MeshesDir + "/Prop_FoamPuff.asset", 99, squashY: 0.92f, jitter: 0.08f, weatherKind: IslandMeshFactory.WeatherKind.None, detail: 1);

            // 4. Nature Prefabs
            Material[] cliffMats = { lib.MatRock, lib.MatRockDeep, lib.MatRockLight, lib.MatRock };
            lib.PfCliffColumns = new GameObject[4];
            for (int k = 0; k < 4; k++)
            {
                Mesh colMesh = IslandMeshFactory.BuildCliffColumn($"CliffColumn_{k}", MeshesDir + $"/CliffColumn_{k}.asset", k + 1);
                // BoxCollider avoids cooking 268 non-uniformly scaled non-convex MeshCollider BVHs on scene load (~11.5s saved).
                lib.PfCliffColumns[k] = SaveSimplePrefab(NatureDir + $"/PF_CliffColumn_{k}.prefab", $"CliffColumn_{k}", colMesh, cliffMats[k], addBoxCollider: true, addMeshCollider: false);
            }

            lib.PfTreesRound = new GameObject[3];
            for (int k = 0; k < 3; k++)
            {
                IslandMeshFactory.BuildRoundTreeMeshes(
                    MeshesDir + $"/Tree_Round_{k}_Core.asset",
                    MeshesDir + $"/Tree_Round_{k}_Leaves.asset",
                    k,
                    out Mesh core,
                    out Mesh leaves);
                lib.PfTreesRound[k] = SaveTreePrefab(NatureDir + $"/PF_Tree_Round_{k}.prefab", $"Tree_Round_{k}", core, leaves, lib.MatBark, lib.MatFoliageCards, 0.34f, 3.0f);
            }

            lib.PfTreesPine = new GameObject[2];
            for (int k = 0; k < 2; k++)
            {
                IslandMeshFactory.BuildPineTreeMeshes(
                    MeshesDir + $"/Tree_Pine_{k}_Core.asset",
                    MeshesDir + $"/Tree_Pine_{k}_Leaves.asset",
                    k,
                    out Mesh core,
                    out Mesh leaves);
                lib.PfTreesPine[k] = SaveTreePrefab(NatureDir + $"/PF_Tree_Pine_{k}.prefab", $"Tree_Pine_{k}", core, leaves, lib.MatBark, lib.MatFoliageCards, 0.30f, 3.3f);
            }

            lib.PfBushes = new GameObject[3];
            for (int k = 0; k < 3; k++)
            {
                IslandMeshFactory.BuildBushMeshes(
                    MeshesDir + $"/Island_Bush_{k}_Core.asset",
                    MeshesDir + $"/Island_Bush_{k}_Leaves.asset",
                    k,
                    out Mesh core,
                    out Mesh leaves);
                lib.PfBushes[k] = SaveBushPrefab(NatureDir + $"/PF_Bush_{k}.prefab", $"Bush_{k}", core, leaves, lib.MatBark, lib.MatFoliageCards, 0.48f);
            }

            lib.PfRocks = new GameObject[3];
            for (int k = 0; k < 3; k++)
            {
                Mesh rMesh = IslandMeshFactory.BuildFacetedRock($"Rock_{k}", MeshesDir + $"/Rock_{k}.asset", k * 3 + 1, squashY: 0.88f, jitter: 0.05f, weatherKind: IslandMeshFactory.WeatherKind.Stone, detail: 3);
                lib.PfRocks[k] = SaveSimplePrefab(NatureDir + $"/PF_Rock_{k}.prefab", $"Rock_{k}", rMesh, k % 2 == 0 ? lib.MatRock : lib.MatRockLight, addBoxCollider: false, addMeshCollider: false, sphereColRadius: 0.72f);
            }

            lib.PfStoneCluster = BuildStoneClusterPrefab(NatureDir + "/PF_StoneCluster.prefab", lib.PfRocks[0].GetComponent<MeshFilter>().sharedMesh, lib.PfRocks[1].GetComponent<MeshFilter>().sharedMesh, lib.MatRock, lib.MatRockLight);
            lib.PfFlowerPatch = BuildFlowerPatchPrefab(NatureDir + "/PF_FlowerPatch.prefab", mOct, mFoamIco, lib.MatFlowerMoss, lib.MatFlowerWhite, lib.MatFlowerGold);
            lib.PfFloatingRock = BuildFloatingRockPrefab(NatureDir + "/PF_FloatingRock.prefab", lib.PfRocks[0].GetComponent<MeshFilter>().sharedMesh, mCone, mOct, lib.MatRock, lib.MatRockDeep, lib.MatFoliageLeaf, null, null, null, null);
            lib.PfFloatingRockWithPine = BuildFloatingRockPrefab(
                NatureDir + "/PF_FloatingRock_Pine.prefab",
                lib.PfRocks[1].GetComponent<MeshFilter>().sharedMesh,
                mCone, mOct,
                lib.MatRock, lib.MatRockDeep, lib.MatFoliageLeaf,
                lib.PfTreesPine[0].transform.Find("Core").GetComponent<MeshFilter>().sharedMesh,
                lib.PfTreesPine[0].transform.Find("Leaves").GetComponent<MeshFilter>().sharedMesh,
                lib.MatBark, lib.MatFoliageCards);
            lib.PfWaterfallFoamPuff = SaveSimplePrefab(NatureDir + "/PF_WaterfallFoamPuff.prefab", "WaterfallFoamPuff", mFoamIco, lib.MatWaterfallFoam, false, false, castShadows: false);

            // 5. Architecture Prefabs
            lib.PfStairTread = SaveSimplePrefab(ArchDir + "/PF_StairTread.prefab", "StairTread", mSlab, lib.MatRuin, addBoxCollider: true, addMeshCollider: false);
            lib.PfStairCheek = SaveSimplePrefab(ArchDir + "/PF_StairCheek.prefab", "StairCheek", mSlab, lib.MatRuinDeep, addBoxCollider: true, addMeshCollider: false);
            lib.PfFlagstone = SaveSimplePrefab(ArchDir + "/PF_Flagstone.prefab", "Flagstone", mSlab, lib.MatRuin, addBoxCollider: false, addMeshCollider: false);
            lib.PfBridgePlank = SaveSimplePrefab(ArchDir + "/PF_BridgePlank.prefab", "BridgePlank", mCube, lib.MatPlank, addBoxCollider: true, addMeshCollider: false);
            lib.PfBridgePost = SaveSimplePrefab(ArchDir + "/PF_BridgePost.prefab", "BridgePost", mHex, lib.MatWoodDeep, addBoxCollider: false, addMeshCollider: false);
            lib.PfBridgeRail = SaveSimplePrefab(ArchDir + "/PF_BridgeRail.prefab", "BridgeRail", mCube, lib.MatWood, addBoxCollider: true, addMeshCollider: false);
            lib.PfRuinPillarBlock = SaveSimplePrefab(ArchDir + "/PF_RuinPillarBlock.prefab", "RuinPillarBlock", mOct, lib.MatRuin, addBoxCollider: false, addMeshCollider: false, sphereColRadius: 0.50f);
            lib.PfRuinPillarBase = SaveSimplePrefab(ArchDir + "/PF_RuinPillarBase.prefab", "RuinPillarBase", mOct, lib.MatRuinDeep, addBoxCollider: false, addMeshCollider: false);
            lib.PfFallenColumn = SaveSimplePrefab(ArchDir + "/PF_FallenColumn.prefab", "FallenColumn", mOct, lib.MatRuin, addBoxCollider: true, addMeshCollider: false);
            lib.PfStandingStone = BuildStandingStonePrefab(LandmarksDir + "/PF_StandingStone.prefab", mSlab, mCube, lib.MatRock, lib.MatStarGold);

            // 6. Landmark Prefabs
            lib.PfStarShrine = BuildStarShrinePrefab(LandmarksDir + "/PF_StarShrine.prefab", mOct, mShrineRing, mShrineStar, mBeamCyl, mUnitQuad, lib.MatRuin, lib.MatRuinDeep, lib.MatStarGold, lib.MatShrineBeam, lib.MatHaloShrine, lib.MatRigelStar);
            lib.PfCampfire = BuildCampfirePrefab(LandmarksDir + "/PF_Campfire.prefab", lib.PfRocks[0].GetComponent<MeshFilter>().sharedMesh, mHex, mCone, mUnitQuad, lib.MatRockDeep, lib.MatWoodDeep, lib.MatFlameOuter, lib.MatFlameInner, lib.MatHaloFire);
            lib.PfLampPost = BuildLampPostPrefab(LandmarksDir + "/PF_LampPost.prefab", mTaper, mPeak, mCube, mFlare, mUnitQuad, lib.MatRockDeep, lib.MatWood, lib.MatWoodDeep, lib.MatIron, lib.MatLanternGlow, lib.MatHaloLantern);
            lib.PfMarketStall = BuildMarketStallPrefab(LandmarksDir + "/PF_MarketStall.prefab", mCube, lib.MatWoodDeep, lib.MatWood, lib.MatPlank, lib.MatClothCream, lib.MatClothRed);

            // 7. Prop Prefabs
            lib.PfCrate = BuildCratePrefab(PropsDir + "/PF_Crate.prefab", mCube, lib.MatWood, lib.MatWoodDeep);
            lib.PfBarrel = BuildBarrelPrefab(PropsDir + "/PF_Barrel.prefab", mOct, lib.MatWood, lib.MatWoodDeep);
            lib.PfFencePost = SaveSimplePrefab(PropsDir + "/PF_FencePost.prefab", "FencePost", mCube, lib.MatWoodDeep, addBoxCollider: true, addMeshCollider: false);
            lib.PfFenceRail = SaveSimplePrefab(PropsDir + "/PF_FenceRail.prefab", "FenceRail", mCube, lib.MatWood, addBoxCollider: true, addMeshCollider: false);

            AssetDatabase.SaveAssets();
            return lib;
        }

        // ------------------------------------------------------------------
        // Material Helpers
        // ------------------------------------------------------------------

        private static Material CreateWorldToonMat(string fileName, Color color, Texture2D map, bool useVertCol, float rim, bool seeThrough)
        {
            string path = MaterialsDir + "/" + fileName;
            Shader sh = Shader.Find("Stylized/World Toon Lit") ?? Shader.Find("Universal Render Pipeline/Lit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            mat.SetColor("_BaseColor", color);
            if (map != null) mat.SetTexture("_BaseMap", map);
            if (mat.HasProperty("_UseVertexColor")) mat.SetFloat("_UseVertexColor", useVertCol ? 1f : 0f);
            if (mat.HasProperty("_RimStrength")) mat.SetFloat("_RimStrength", rim);
            if (mat.HasProperty("_EnableSeeThroughDither")) mat.SetFloat("_EnableSeeThroughDither", seeThrough ? 1f : 0f);
            if (mat.HasProperty("_BandLevel0")) mat.SetFloat("_BandLevel0", 0.298f);
            if (mat.HasProperty("_BandLevel1")) mat.SetFloat("_BandLevel1", 0.620f);
            if (mat.HasProperty("_BandLevel2")) mat.SetFloat("_BandLevel2", 0.988f);
            if (mat.HasProperty("_AmbientStrength")) mat.SetFloat("_AmbientStrength", 1.0f);
            if (mat.HasProperty("_ShadowTint")) mat.SetColor("_ShadowTint", new Color(0.92f, 0.95f, 1.0f, 1f));
            if (mat.HasProperty("_CloudShadeStrength")) mat.SetFloat("_CloudShadeStrength", 0.45f);
            if (mat.HasProperty("_EnableLowElevationTint")) mat.SetFloat("_EnableLowElevationTint", 1f);
            if (mat.HasProperty("_LowTintMinY")) mat.SetFloat("_LowTintMinY", -1.2f);
            if (mat.HasProperty("_LowTintMaxY")) mat.SetFloat("_LowTintMaxY", 2.2f);
            if (mat.HasProperty("_LowTintStrength")) mat.SetFloat("_LowTintStrength", 0.45f);
            if (mat.HasProperty("_LowTintColor")) mat.SetColor("_LowTintColor", new Color(0.72f, 0.84f, 0.98f, 1f));
            if (mat.HasProperty("_EnableAerialHaze")) mat.SetFloat("_EnableAerialHaze", 1f);
            if (mat.HasProperty("_AerialStartDist")) mat.SetFloat("_AerialStartDist", 85f);
            if (mat.HasProperty("_AerialEndDist")) mat.SetFloat("_AerialEndDist", 127f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateFoliageCardMat(string fileName, Texture2D atlas)
        {
            string path = MaterialsDir + "/" + fileName;
            Shader sh = Shader.Find("Stylized/Foliage Toon Lit") ?? Shader.Find("Stylized/World Toon Lit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            mat.SetColor("_BaseColor", Color.white);
            if (atlas != null) mat.SetTexture("_BaseMap", atlas);
            if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.5f);
            if (mat.HasProperty("_BandLevel0")) mat.SetFloat("_BandLevel0", 0.298f);
            if (mat.HasProperty("_BandLevel1")) mat.SetFloat("_BandLevel1", 0.620f);
            if (mat.HasProperty("_BandLevel2")) mat.SetFloat("_BandLevel2", 0.988f);
            if (mat.HasProperty("_AmbientStrength")) mat.SetFloat("_AmbientStrength", 0.92f);
            if (mat.HasProperty("_ShadowTint")) mat.SetColor("_ShadowTint", new Color(0.90f, 0.94f, 1.0f, 1f));
            if (mat.HasProperty("_CloudShadeStrength")) mat.SetFloat("_CloudShadeStrength", 0.45f);
            if (mat.HasProperty("_EnableLowElevationTint")) mat.SetFloat("_EnableLowElevationTint", 1f);
            if (mat.HasProperty("_LowTintMinY")) mat.SetFloat("_LowTintMinY", -1.2f);
            if (mat.HasProperty("_LowTintMaxY")) mat.SetFloat("_LowTintMaxY", 2.2f);
            if (mat.HasProperty("_LowTintStrength")) mat.SetFloat("_LowTintStrength", 0.45f);
            if (mat.HasProperty("_LowTintColor")) mat.SetColor("_LowTintColor", new Color(0.72f, 0.84f, 0.98f, 1f));
            if (mat.HasProperty("_EnableAerialHaze")) mat.SetFloat("_EnableAerialHaze", 1f);
            if (mat.HasProperty("_AerialStartDist")) mat.SetFloat("_AerialStartDist", 85f);
            if (mat.HasProperty("_AerialEndDist")) mat.SetFloat("_AerialEndDist", 127f);
            if (mat.HasProperty("_EnableSeeThroughDither")) mat.SetFloat("_EnableSeeThroughDither", 1f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateGrassMat(string fileName, Texture2D leafTex, Texture2D accentTex, Texture2D groundPaintTex)
        {
            string path = MaterialsDir + "/" + fileName;
            Shader sh = Shader.Find("Stylized/Island Grass") ?? Shader.Find("Stylized/World Toon Lit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            if (leafTex != null && mat.HasProperty("_LeafTex")) mat.SetTexture("_LeafTex", leafTex);
            if (accentTex != null && mat.HasProperty("_AccentTex")) mat.SetTexture("_AccentTex", accentTex);
            if (groundPaintTex != null && mat.HasProperty("_GroundPaintMap")) mat.SetTexture("_GroundPaintMap", groundPaintTex);
            if (mat.HasProperty("_GrassGridBounds"))
            {
                mat.SetVector("_GrassGridBounds", new Vector4(
                    IslandMapMath.GridMin,
                    IslandMapMath.GridMin,
                    1f / IslandMapMath.GridSpan,
                    groundPaintTex != null ? 1f : 0f));
            }
            if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.5f);
            if (mat.HasProperty("_BandLevel0")) mat.SetFloat("_BandLevel0", 0.298f);
            if (mat.HasProperty("_BandLevel1")) mat.SetFloat("_BandLevel1", 0.620f);
            if (mat.HasProperty("_BandLevel2")) mat.SetFloat("_BandLevel2", 0.988f);
            if (mat.HasProperty("_AmbientStrength")) mat.SetFloat("_AmbientStrength", 1.0f);
            if (mat.HasProperty("_ShadowTint")) mat.SetColor("_ShadowTint", new Color(0.92f, 0.95f, 1.0f, 1f));
            if (mat.HasProperty("_CloudShadeStrength")) mat.SetFloat("_CloudShadeStrength", 0.45f);
            if (mat.HasProperty("_EnableLowElevationTint")) mat.SetFloat("_EnableLowElevationTint", 1f);
            if (mat.HasProperty("_LowTintMinY")) mat.SetFloat("_LowTintMinY", -1.2f);
            if (mat.HasProperty("_LowTintMaxY")) mat.SetFloat("_LowTintMaxY", 2.2f);
            if (mat.HasProperty("_LowTintStrength")) mat.SetFloat("_LowTintStrength", 0.45f);
            if (mat.HasProperty("_LowTintColor")) mat.SetColor("_LowTintColor", new Color(0.72f, 0.84f, 0.98f, 1f));
            if (mat.HasProperty("_EnableAerialHaze")) mat.SetFloat("_EnableAerialHaze", 1f);
            if (mat.HasProperty("_AerialStartDist")) mat.SetFloat("_AerialStartDist", 85f);
            if (mat.HasProperty("_AerialEndDist")) mat.SetFloat("_AerialEndDist", 127f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateSoftHaloMat(string fileName, Color color, bool billboard, float softness, float coreBoost, bool instanced)
        {
            string path = MaterialsDir + "/" + fileName;
            Shader sh = Shader.Find("Stylized/Soft Additive Halo") ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Billboard")) mat.SetFloat("_Billboard", billboard ? 1f : 0f);
            if (mat.HasProperty("_Softness")) mat.SetFloat("_Softness", softness);
            if (mat.HasProperty("_CoreBoost")) mat.SetFloat("_CoreBoost", coreBoost);
            mat.enableInstancing = instanced;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Mesh SaveUnitQuadMesh(string assetPath)
        {
            Mesh m = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (m == null)
            {
                m = new Mesh { name = "Prop_UnitQuad" };
                AssetDatabase.CreateAsset(m, assetPath);
            }
            else
            {
                m.Clear();
            }

            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f),
            };
            m.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f),
            };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material CreateEmissiveMat(string fileName, Color color, float hdrBoost)
        {
            string path = MaterialsDir + "/" + fileName;
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            Color boosted = new Color(color.r * hdrBoost, color.g * hdrBoost, color.b * hdrBoost, color.a);
            mat.SetColor("_BaseColor", boosted);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateShaderMat(string fileName, string shaderName)
        {
            string path = MaterialsDir + "/" + fileName;
            Shader sh = Shader.Find(shaderName) ?? Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------
        // Prefab Constructors
        // ------------------------------------------------------------------

        private static GameObject SaveSimplePrefab(
            string path,
            string name,
            Mesh mesh,
            Material mat,
            bool addBoxCollider,
            bool addMeshCollider,
            float sphereColRadius = 0f,
            bool castShadows = true)
        {
            GameObject go = new(name);
            try
            {
                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                mr.receiveShadows = castShadows;

                if (addBoxCollider) go.AddComponent<BoxCollider>();
                else if (addMeshCollider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
                else if (sphereColRadius > 0f)
                {
                    SphereCollider sc = go.AddComponent<SphereCollider>();
                    sc.radius = sphereColRadius;
                    sc.center = new Vector3(0f, sphereColRadius * 0.6f, 0f);
                }

                return PrefabUtility.SaveAsPrefabAsset(go, path);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static GameObject SaveTreePrefab(string path, string name, Mesh core, Mesh leaves, Material coreMat, Material leavesMat, float colRadius, float colHeight)
        {
            GameObject root = new(name);
            try
            {
                AddPart(root.transform, "Core", core, coreMat, Vector3.zero, Quaternion.identity, Vector3.one);
                AddPart(root.transform, "Leaves", leaves, leavesMat, Vector3.zero, Quaternion.identity, Vector3.one);

                CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
                cc.radius = colRadius;
                cc.height = colHeight;
                cc.center = new Vector3(0f, colHeight * 0.5f, 0f);

                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject SaveBushPrefab(string path, string name, Mesh core, Mesh leaves, Material coreMat, Material leavesMat, float sphereRadius)
        {
            GameObject root = new(name);
            try
            {
                AddPart(root.transform, "Core", core, coreMat, Vector3.zero, Quaternion.identity, Vector3.one);
                AddPart(root.transform, "Leaves", leaves, leavesMat, Vector3.zero, Quaternion.identity, Vector3.one);

                SphereCollider sc = root.AddComponent<SphereCollider>();
                sc.radius = sphereRadius;
                sc.center = new Vector3(0f, sphereRadius * 0.6f, 0f);

                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildStoneClusterPrefab(string path, Mesh bigMesh, Mesh smallMesh, Material matA, Material matB)
        {
            // Exact world-island.js stoneCluster (lines 504-508): tall chiseled block leaning on a smaller one
            GameObject root = new("StoneCluster");
            try
            {
                AddPart(root.transform, "Main", bigMesh, matA, new Vector3(0f, 0.48f, 0f), Quaternion.identity, new Vector3(0.80f, 1.00f, 0.70f));
                AddPart(root.transform, "Side", smallMesh, matB, new Vector3(0.68f, 0.18f, 0.18f), Quaternion.Euler(0f, 55f, 0f), Vector3.one * 0.52f);
                SphereCollider sc = root.AddComponent<SphereCollider>();
                sc.radius = 0.75f;
                sc.center = new Vector3(0f, 0.38f, 0f);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject BuildFlowerPatchPrefab(string path, Mesh padMesh, Mesh gemMesh, Material mossMat, Material whiteMat, Material goldMat)
        {
            GameObject root = new("FlowerPatch");
            try
            {
                AddPart(root.transform, "MossPad", padMesh, mossMat, new Vector3(0f, 0.025f, 0f), Quaternion.identity, new Vector3(0.44f, 0.06f, 0.44f), castShadows: false);
                for (int f = 0; f < 4; f++)
                {
                    float a = f * 1.9f;
                    AddPart(root.transform, $"Blossom_{f}", gemMesh, (f % 2 == 0) ? whiteMat : goldMat,
                        new Vector3(Mathf.Cos(a) * 0.26f, 0.13f, Mathf.Sin(a) * 0.26f), Quaternion.identity, Vector3.one * 0.08f, castShadows: false);
                }
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject BuildFloatingRockPrefab(
            string path, Mesh rockMesh, Mesh coneMesh, Mesh octMesh,
            Material rockMat, Material rockDeepMat, Material grassMat,
            Mesh pineTrunk, Mesh pineCrown, Material barkMat, Material pineMat)
        {
            GameObject root = new("FloatingRock");
            try
            {
                AddPart(root.transform, "Body", rockMesh, rockMat, new Vector3(0f, -0.55f, 0f), Quaternion.identity, new Vector3(1.2f, 1.35f, 1.1f), castShadows: false);
                AddPart(root.transform, "Spire", coneMesh, rockDeepMat, new Vector3(0f, -1.65f, 0f), Quaternion.Euler(180f, 0f, 0f), new Vector3(1.7f, 1.6f, 1.6f), castShadows: false);
                AddPart(root.transform, "GrassCap", octMesh, grassMat, new Vector3(0f, 0.05f, 0f), Quaternion.identity, new Vector3(2.0f, 0.30f, 1.85f), castShadows: false);
                if (pineTrunk != null && pineCrown != null)
                {
                    AddPart(root.transform, "MiniPineTrunk", pineTrunk, barkMat, new Vector3(0.1f, 0.15f, 0f), Quaternion.identity, Vector3.one * 0.52f, castShadows: false);
                    AddPart(root.transform, "MiniPineCrown", pineCrown, pineMat, new Vector3(0.1f, 0.15f, 0f), Quaternion.identity, Vector3.one * 0.52f, castShadows: false);
                }
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject BuildStandingStonePrefab(string path, Mesh slabMesh, Mesh boxMesh, Material rockMat, Material starMat)
        {
            GameObject root = new("StandingStone");
            try
            {
                AddPart(root.transform, "Monolith", slabMesh, rockMat, new Vector3(0f, 0.5f, 0f), Quaternion.identity, new Vector3(0.95f, 1.0f, 0.62f));
                GameObject rune = AddPart(root.transform, "StarRune", boxMesh, starMat, new Vector3(0f, 0.62f, 0f), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.32f, 0.32f, 0.66f), castShadows: false);
                rune.SetActive(false);
                BoxCollider bc = root.AddComponent<BoxCollider>();
                bc.size = new Vector3(0.95f, 1.0f, 0.62f);
                bc.center = new Vector3(0f, 0.5f, 0f);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject BuildStarShrinePrefab(string path, Mesh octMesh, Mesh ringMesh, Mesh starMesh, Mesh beamMesh, Mesh quadMesh, Material ruinMat, Material ruinDeepMat, Material starMat, Material beamMat, Material shrineHaloMat, Material rigelStarMat)
        {
            GameObject root = new("StarShrine");
            try
            {
                float r = IslandMapMath.DaisRadius;
                AddPart(root.transform, "DaisPlinth", octMesh, ruinDeepMat, new Vector3(0f, -0.55f, 0f), Quaternion.Euler(0f, 11.5f, 0f), new Vector3((r + 0.25f) * 2f, 1.10f, (r + 0.25f) * 2f));
                GameObject deck = AddPart(root.transform, "DaisTop", octMesh, ruinMat, new Vector3(0f, -0.06f, 0f), Quaternion.Euler(0f, 11.5f, 0f), new Vector3(r * 2f, 0.14f, r * 2f));
                MeshCollider deckMc = deck.AddComponent<MeshCollider>();
                deckMc.sharedMesh = octMesh;
                deckMc.convex = true;
                AddPart(root.transform, "DaisCenter", octMesh, ruinDeepMat, new Vector3(0f, 0.01f, 0f), Quaternion.Euler(0f, 11.5f, 0f), new Vector3(3.4f, 0.04f, 3.4f));
                AddPart(root.transform, "GoldRing", ringMesh, starMat, new Vector3(0f, 0.025f, 0f), Quaternion.Euler(0f, 11.5f, 0f), Vector3.one, castShadows: false);
                AddPart(root.transform, "GoldStar", starMesh, starMat, new Vector3(0f, 0.04f, 0f), Quaternion.Euler(0f, 45f, 0f), Vector3.one, castShadows: false);
                AddPart(root.transform, "ShrineInlayHalo", quadMesh, shrineHaloMat, new Vector3(0f, 0.06f, 0f), Quaternion.Euler(90f, 0f, 0f), new Vector3(6.4f, 6.4f, 1f), castShadows: false);
                AddPart(root.transform, "BeaconBeam", beamMesh, beamMat, new Vector3(0f, 13.0f, 0f), Quaternion.identity, Vector3.one, castShadows: false);
                AddPart(root.transform, "RigelStarFlare", quadMesh, rigelStarMat, new Vector3(0f, 4.6f, 0f), Quaternion.identity, new Vector3(2.4f, 2.4f, 1f), castShadows: false);

                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject BuildCampfirePrefab(string path, Mesh rockMesh, Mesh logMesh, Mesh coneMesh, Mesh quadMesh, Material rockMat, Material woodMat, Material outerFlame, Material innerFlame, Material fireHaloMat)
        {
            GameObject root = new("Campfire");
            try
            {
                for (int k = 0; k < 7; k++)
                {
                    float a = (k / 7f) * Mathf.PI * 2f;
                    AddPart(root.transform, $"Stone_{k}", rockMesh, rockMat, new Vector3(Mathf.Cos(a) * 0.82f, 0.10f, Mathf.Sin(a) * 0.82f), Quaternion.Euler(0f, k * 52f, 0f), Vector3.one * 0.27f);
                }
                float[] logAngles = { 0f, 63f, 126f };
                for (int k = 0; k < logAngles.Length; k++)
                {
                    AddPart(root.transform, $"Log_{k}", logMesh, woodMat, new Vector3(0f, 0.17f, 0f), Quaternion.Euler(0f, logAngles[k], 90f), new Vector3(0.22f, 1.2f, 0.22f));
                }

                GameObject flameRoot = new("Flame");
                flameRoot.transform.SetParent(root.transform, false);
                flameRoot.transform.localPosition = new Vector3(0f, 0.24f, 0f);
                AddPart(flameRoot.transform, "Outer", coneMesh, outerFlame, new Vector3(0f, 0.525f, 0f), Quaternion.identity, new Vector3(0.84f, 1.05f, 0.84f), castShadows: false);
                AddPart(flameRoot.transform, "Inner", coneMesh, innerFlame, new Vector3(0f, 0.36f, 0f), Quaternion.identity, new Vector3(0.52f, 0.72f, 0.52f), castShadows: false);
                AddPart(root.transform, "FireHalo", quadMesh, fireHaloMat, new Vector3(0f, 0.55f, 0f), Quaternion.identity, new Vector3(3.1f, 3.1f, 1f), castShadows: false);

                GameObject lightGo = new("FireLight");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 0.95f, 0f);
                Light pt = lightGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = IslandMeshFactory.Hex("#ffaa4c");
                pt.intensity = 6.5f;
                pt.range = 11f;
                pt.shadows = LightShadows.None;

                SphereCollider sc = root.AddComponent<SphereCollider>();
                sc.radius = 0.95f;
                sc.center = new Vector3(0f, 0.35f, 0f);

                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject BuildLampPostPrefab(string path, Mesh taperMesh, Mesh peakMesh, Mesh boxMesh, Mesh flareMesh, Mesh quadMesh, Material rockDeep, Material wood, Material woodDeep, Material iron, Material glowMat, Material lanternHaloMat)
        {
            // Exact world-island.js lampPost geometry (lines 1704-1716)
            GameObject root = new("LampPost");
            try
            {
                AddPart(root.transform, "Plinth", taperMesh, rockDeep, new Vector3(0f, 0.20f, 0f), Quaternion.identity, new Vector3(0.48f, 0.42f, 0.48f));
                AddPart(root.transform, "Post", taperMesh, wood, new Vector3(0f, 1.27f, 0f), Quaternion.identity, new Vector3(0.18f, 1.70f, 0.18f));
                AddPart(root.transform, "PostCap", peakMesh, woodDeep, new Vector3(0f, 2.16f, 0f), Quaternion.identity, new Vector3(0.14f, 0.08f, 0.14f));
                AddPart(root.transform, "IronBand", boxMesh, iron, new Vector3(0f, 1.92f, 0f), Quaternion.identity, new Vector3(0.12f, 0.06f, 0.12f));
                AddPart(root.transform, "Arm", boxMesh, wood, new Vector3(0f, 1.855f, 0.29f), Quaternion.Euler(-15f, 0f, 0f), new Vector3(0.08f, 0.08f, 1.05f));
                AddPart(root.transform, "Brace", boxMesh, wood, new Vector3(0f, 1.60f, 0.23f), Quaternion.Euler(-56f, 0f, 0f), new Vector3(0.055f, 0.055f, 0.68f));
                AddPart(root.transform, "Chain", boxMesh, iron, new Vector3(0f, 1.86f, 0.70f), Quaternion.identity, new Vector3(0.022f, 0.14f, 0.022f));
                AddPart(root.transform, "LanternRoof", peakMesh, iron, new Vector3(0f, 1.75f, 0.70f), Quaternion.identity, new Vector3(0.26f, 0.12f, 0.26f));
                AddPart(root.transform, "LanternRim", boxMesh, iron, new Vector3(0f, 1.685f, 0.70f), Quaternion.identity, new Vector3(0.15f, 0.025f, 0.15f));
                AddPart(root.transform, "LanternGlow", flareMesh, glowMat, new Vector3(0f, 1.57f, 0.70f), Quaternion.identity, new Vector3(0.17f, 0.20f, 0.17f), castShadows: false);
                GameObject haloGo = AddPart(root.transform, "LanternHalo", quadMesh, lanternHaloMat, new Vector3(0f, 1.57f, 0.70f), Quaternion.identity, new Vector3(0.90f, 0.90f, 1f), castShadows: false);
                // Match world.js:613 (island.halos.visible = !bloom): keep fallback halo inactive while URP Bloom is on.
                haloGo.SetActive(false);
                AddPart(root.transform, "LanternBase", boxMesh, iron, new Vector3(0f, 1.46f, 0.70f), Quaternion.identity, new Vector3(0.075f, 0.03f, 0.075f));
                AddPart(root.transform, "LanternTip", peakMesh, iron, new Vector3(0f, 1.42f, 0.70f), Quaternion.Euler(180f, 0f, 0f), new Vector3(0.06f, 0.06f, 0.06f));

                GameObject lightGo = new("LanternLight");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 1.55f, 0.70f);
                Light pt = lightGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = IslandMeshFactory.Hex("#ffcf7a");
                pt.intensity = 1.1f;
                pt.range = 5.5f;
                pt.shadows = LightShadows.None;

                CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
                cc.radius = 0.22f;
                cc.height = 2.2f;
                cc.center = new Vector3(0f, 1.1f, 0f);

                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject BuildMarketStallPrefab(string path, Mesh boxMesh, Material woodDeep, Material wood, Material plank, Material clothCream, Material clothRed)
        {
            // Exact world-island.js stall (lines 2046-2053)
            GameObject root = new("MarketStall");
            try
            {
                Vector2[] postXZ = { new(-0.9f, -0.6f), new(0.9f, -0.6f), new(-0.9f, 0.6f), new(0.9f, 0.6f) };
                for (int i = 0; i < postXZ.Length; i++)
                {
                    float tall = 1.8f + (postXZ[i].y < 0f ? 0.3f : 0f);
                    AddPart(root.transform, $"Post_{i}", boxMesh, woodDeep, new Vector3(postXZ[i].x, tall * 0.5f, postXZ[i].y), Quaternion.identity, new Vector3(0.10f, tall, 0.10f));
                }
                for (int k = 0; k < 5; k++)
                {
                    AddPart(root.transform, $"Awning_{k}", boxMesh, (k % 2 == 1) ? clothCream : clothRed,
                        new Vector3(-0.8f + k * 0.4f, 1.95f, 0f), Quaternion.Euler(-14.3f, 0f, 0f), new Vector3(0.40f, 0.06f, 1.50f));
                }
                AddPart(root.transform, "CounterTop", boxMesh, plank, new Vector3(0f, 0.75f, 0f), Quaternion.identity, new Vector3(1.90f, 0.12f, 0.80f));
                AddPart(root.transform, "CounterBody", boxMesh, wood, new Vector3(0f, 0.40f, 0f), Quaternion.identity, new Vector3(1.80f, 0.70f, 0.70f));

                BoxCollider bc = root.AddComponent<BoxCollider>();
                bc.size = new Vector3(1.95f, 0.90f, 0.90f);
                bc.center = new Vector3(0f, 0.45f, 0f);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject BuildCratePrefab(string path, Mesh boxMesh, Material wood, Material woodDeep)
        {
            GameObject root = new("Crate");
            try
            {
                AddPart(root.transform, "Body", boxMesh, wood, new Vector3(0f, 0.40f, 0f), Quaternion.identity, Vector3.one * 0.80f);
                AddPart(root.transform, "BandBot", boxMesh, woodDeep, new Vector3(0f, 0.10f, 0f), Quaternion.identity, new Vector3(0.84f, 0.09f, 0.84f));
                AddPart(root.transform, "BandTop", boxMesh, woodDeep, new Vector3(0f, 0.70f, 0f), Quaternion.identity, new Vector3(0.84f, 0.09f, 0.84f));
                BoxCollider bc = root.AddComponent<BoxCollider>();
                bc.size = Vector3.one * 0.82f;
                bc.center = new Vector3(0f, 0.41f, 0f);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject BuildBarrelPrefab(string path, Mesh octMesh, Material wood, Material woodDeep)
        {
            GameObject root = new("Barrel");
            try
            {
                AddPart(root.transform, "Body", octMesh, wood, new Vector3(0f, 0.45f, 0f), Quaternion.identity, new Vector3(0.72f, 0.90f, 0.72f));
                AddPart(root.transform, "HoopBot", octMesh, woodDeep, new Vector3(0f, 0.18f, 0f), Quaternion.identity, new Vector3(0.77f, 0.08f, 0.77f));
                AddPart(root.transform, "HoopTop", octMesh, woodDeep, new Vector3(0f, 0.72f, 0f), Quaternion.identity, new Vector3(0.77f, 0.08f, 0.77f));
                CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
                cc.radius = 0.38f;
                cc.height = 0.92f;
                cc.center = new Vector3(0f, 0.46f, 0f);
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static GameObject AddPart(
            Transform parent, string name, Mesh mesh, Material mat,
            Vector3 localPos, Quaternion localRot, Vector3 localScale, bool castShadows = true)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(localPos, localRot);
            go.transform.localScale = localScale;
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveShadows = castShadows;
            return go;
        }

        public static void EnsureFolder(string path)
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
