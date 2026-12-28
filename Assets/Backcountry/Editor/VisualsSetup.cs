using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry.Editor
{
    /// <summary>
    /// Deterministic Unity Editor pipeline wiring all v0.3 PBR textures, Blender FBX meshes,
    /// materials, VisualsConfig asset, URP HDR/tonemapping settings, and JuniperRidge scene.
    /// Run headlessly via:
    ///   unity -batchmode -quit -projectPath . -executeMethod Backcountry.Editor.VisualsSetup.Run
    /// </summary>
    public static class VisualsSetup
    {
        const string TexDir = "Assets/Backcountry/Art/Textures";
        const string ModDir = "Assets/Backcountry/Art/Models";
        const string MatDir = "Assets/Backcountry/Art/Materials";
        const string VisualsPath = "Assets/Backcountry/Settings/BackcountryVisuals.asset";
        const string ScenePath = "Assets/Backcountry/Scenes/JuniperRidge.unity";

        [MenuItem("Backcountry/Setup v0.3 Visuals & Scene")]
        public static void Run()
        {
            ConfigureTextures();
            ConfigureModels();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var config = BuildMaterialsAndConfig();
            ConfigureUrpAndPostProcess();
            ConfigureScene(config);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Backcountry v0.3 VisualsSetup completed successfully.");
        }

        static void ConfigureTextures()
        {
            string[] linearTex = {
                "SnowMicroNormal.png", "SnowMacroNormal.png", "CorduroyNormal.png",
                "IceNormal.png", "SnowSparkleNoise.png", "AlpineRockNormal.png",
                "ConiferBarkNormal.png", "ConiferBranchNormal.png",
                "ConiferBranchSnowMask.png", "WoodSignNormal.png"
            };
            foreach (var name in linearTex)
            {
                var imp = AssetImporter.GetAtPath($"{TexDir}/{name}") as TextureImporter;
                if (imp == null) continue;
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = false;
                imp.mipmapEnabled = true;
                imp.anisoLevel = 8;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }

            string[] srgbTex = { "AlpineRockAlbedo.png", "ConiferBarkAlbedo.png", "WoodSignAlbedo.png" };
            foreach (var name in srgbTex)
            {
                var imp = AssetImporter.GetAtPath($"{TexDir}/{name}") as TextureImporter;
                if (imp == null) continue;
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = true;
                imp.mipmapEnabled = true;
                imp.anisoLevel = 8;
                imp.SaveAndReimport();
            }

            // ConiferBranchAlbedo: preserve alpha coverage across mipmaps so distant conifers stay lush!
            var branchImp = AssetImporter.GetAtPath($"{TexDir}/ConiferBranchAlbedo.png") as TextureImporter;
            if (branchImp != null)
            {
                branchImp.textureType = TextureImporterType.Default;
                branchImp.sRGBTexture = true;
                branchImp.alphaIsTransparency = true;
                branchImp.mipmapEnabled = true;
                branchImp.mipMapsPreserveCoverage = true;
                branchImp.alphaTestReferenceValue = 0.40f;
                branchImp.anisoLevel = 8;
                branchImp.SaveAndReimport();
            }
        }

        static void ConfigureModels()
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModDir });
            foreach (var guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;
                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                imp.importNormals = ModelImporterNormals.Import;
                imp.importTangents = ModelImporterTangents.CalculateMikk;
                imp.importCameras = false;
                imp.importLights = false;
                imp.importAnimation = false;
                imp.isReadable = false;
                imp.SaveAndReimport();
            }
        }

        static Texture2D LoadTex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexDir}/{name}");

        static Mesh LoadMesh(string relativePath)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath($"{ModDir}/{relativePath}");
            foreach (var a in assets)
                if (a is Mesh m) return m;
            Debug.LogError($"Missing mesh at {ModDir}/{relativePath}");
            return null;
        }

        static Material CreateOrUpdateMat(string name, string shaderName, bool instancing = false)
        {
            string path = $"{MatDir}/{name}.mat";
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new System.Exception($"Shader not found: {shaderName}");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            mat.enableInstancing = instancing;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static VisualsConfig BuildMaterialsAndConfig()
        {
            var snowMat = CreateOrUpdateMat("SnowTerrain", "Backcountry/SnowTerrain");
            snowMat.SetTexture("_SnowMicroNormal", LoadTex("SnowMicroNormal.png"));
            snowMat.SetTexture("_SnowMacroNormal", LoadTex("SnowMacroNormal.png"));
            snowMat.SetTexture("_CorduroyNormal", LoadTex("CorduroyNormal.png"));
            snowMat.SetTexture("_IceNormal", LoadTex("IceNormal.png"));
            snowMat.SetTexture("_SparkleNoise", LoadTex("SnowSparkleNoise.png"));
            snowMat.SetTexture("_RockAlbedo", LoadTex("AlpineRockAlbedo.png"));
            snowMat.SetTexture("_RockNormal", LoadTex("AlpineRockNormal.png"));
            snowMat.SetFloat("_SparkleStrength", 0.88f);
            snowMat.SetFloat("_ShadowFadeStart", 185f);
            snowMat.SetFloat("_ShadowFadeRange", 40f);

            var folMat = CreateOrUpdateMat("ConiferFoliage", "Backcountry/ConiferFoliage", instancing: true);
            folMat.SetTexture("_BaseMap", LoadTex("ConiferBranchAlbedo.png"));
            folMat.SetTexture("_NormalMap", LoadTex("ConiferBranchNormal.png"));
            folMat.SetTexture("_SnowMask", LoadTex("ConiferBranchSnowMask.png"));
            folMat.SetFloat("_Cutoff", 0.38f);
            folMat.SetFloat("_SnowAmount", 0.88f);
            folMat.SetFloat("_WindStrength", 0.08f);

            var barkMat = CreateOrUpdateMat("ConiferBark", "Backcountry/ConiferBark", instancing: true);
            barkMat.SetTexture("_BaseMap", LoadTex("ConiferBarkAlbedo.png"));
            barkMat.SetTexture("_NormalMap", LoadTex("ConiferBarkNormal.png"));

            var rockMat = CreateOrUpdateMat("AlpineRock", "Backcountry/AlpineRock", instancing: true);
            rockMat.SetTexture("_BaseMap", LoadTex("AlpineRockAlbedo.png"));
            rockMat.SetTexture("_NormalMap", LoadTex("AlpineRockNormal.png"));
            rockMat.SetFloat("_SnowCap", 0.72f);

            var woodMat = CreateOrUpdateMat("AlpineWood", "Backcountry/AlpineRock", instancing: true);
            woodMat.SetTexture("_BaseMap", LoadTex("WoodSignAlbedo.png"));
            woodMat.SetTexture("_NormalMap", LoadTex("WoodSignNormal.png"));
            woodMat.SetFloat("_SnowCap", 0.32f);

            var equipMat = CreateOrUpdateMat("EquipmentPBR", "Backcountry/EquipmentPBR");
            equipMat.SetTexture("_FabricNoise", LoadTex("SnowMicroNormal.png"));

            var trackMat = CreateOrUpdateMat("SkiTracks", "Backcountry/SkiTracks");
            var sprayMat = CreateOrUpdateMat("SnowSpray", "Backcountry/SnowSpray");

            var cfg = AssetDatabase.LoadAssetAtPath<VisualsConfig>(VisualsPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<VisualsConfig>();
                AssetDatabase.CreateAsset(cfg, VisualsPath);
            }

            cfg.snowTerrain = snowMat;
            cfg.coniferBark = barkMat;
            cfg.coniferFoliage = folMat;
            cfg.alpineRock = rockMat;
            cfg.alpineWood = woodMat;
            cfg.equipmentPbr = equipMat;
            cfg.skiTracks = trackMat;
            cfg.snowSpray = sprayMat;

            cfg.spruceTall = new LodMeshSet {
                lod0 = LoadMesh("SpruceTall_LOD0.fbx"),
                lod1 = LoadMesh("SpruceTall_LOD1.fbx"),
                lod2 = LoadMesh("SpruceTall_LOD2.fbx")
            };
            cfg.spruceBroad = new LodMeshSet {
                lod0 = LoadMesh("SpruceBroad_LOD0.fbx"),
                lod1 = LoadMesh("SpruceBroad_LOD1.fbx"),
                lod2 = LoadMesh("SpruceBroad_LOD2.fbx")
            };
            cfg.pineWindblown = new LodMeshSet {
                lod0 = LoadMesh("PineWindblown_LOD0.fbx"),
                lod1 = LoadMesh("PineWindblown_LOD1.fbx"),
                lod2 = LoadMesh("PineWindblown_LOD2.fbx")
            };
            cfg.firSapling = new LodMeshSet {
                lod0 = LoadMesh("FirSapling_LOD0.fbx"),
                lod1 = LoadMesh("FirSapling_LOD1.fbx"),
                lod2 = LoadMesh("FirSapling_LOD2.fbx")
            };
            cfg.boulderA = new LodMeshSet {
                lod0 = LoadMesh("AlpineBoulderA_LOD0.fbx"),
                lod1 = LoadMesh("AlpineBoulderA_LOD1.fbx")
            };
            cfg.boulderB = new LodMeshSet {
                lod0 = LoadMesh("AlpineBoulderB_LOD0.fbx"),
                lod1 = LoadMesh("AlpineBoulderB_LOD1.fbx")
            };
            cfg.outcrop = new LodMeshSet {
                lod0 = LoadMesh("AlpineOutcrop_LOD0.fbx"),
                lod1 = LoadMesh("AlpineOutcrop_LOD1.fbx")
            };
            cfg.alpineSign = LoadMesh("AlpineSign.fbx");

            cfg.skier = new SkierMeshSet {
                pelvis = LoadMesh("Skier/Skier_Pelvis.fbx"),
                torso = LoadMesh("Skier/Skier_Torso.fbx"),
                head = LoadMesh("Skier/Skier_Head.fbx"),
                thigh = LoadMesh("Skier/Skier_Thigh.fbx"),
                shin = LoadMesh("Skier/Skier_Shin.fbx"),
                upperArm = LoadMesh("Skier/Skier_UpperArm.fbx"),
                forearm = LoadMesh("Skier/Skier_Forearm.fbx"),
                glove = LoadMesh("Skier/Skier_Glove.fbx"),
                boot = LoadMesh("Skier/Skier_Boot.fbx"),
                ski = LoadMesh("Skier/Ski_AllMountain.fbx"),
                pole = LoadMesh("Skier/Pole_Alpine.fbx")
            };

            EditorUtility.SetDirty(cfg);
            return cfg;
        }

        static void ConfigureUrpAndPostProcess()
        {
            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            if (rp != null)
            {
                rp.supportsHDR = true;
                rp.msaaSampleCount = 4;
                rp.shadowDistance = 225f;
                rp.shadowCascadeCount = 3;
                rp.cascade3Split = new Vector2(0.14f, 0.42f);
                EditorUtility.SetDirty(rp);
            }

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/DefaultVolumeProfile.asset");
            if (profile != null)
            {
                if (profile.TryGet<Tonemapping>(out var tone))
                {
                    tone.active = true;
                    tone.mode.overrideState = true;
                    tone.mode.value = TonemappingMode.Neutral;
                }
                if (profile.TryGet<Bloom>(out var bloom))
                {
                    bloom.active = true;
                    bloom.threshold.overrideState = true;
                    bloom.threshold.value = 1.25f;
                    bloom.intensity.overrideState = true;
                    bloom.intensity.value = 0.11f;
                    bloom.scatter.overrideState = true;
                    bloom.scatter.value = 0.55f;
                }
                if (profile.TryGet<ColorAdjustments>(out var colorAdj))
                {
                    colorAdj.active = true;
                    colorAdj.postExposure.overrideState = true;
                    colorAdj.postExposure.value = 0.04f;
                    colorAdj.contrast.overrideState = true;
                    colorAdj.contrast.value = 7f;
                    colorAdj.saturation.overrideState = true;
                    colorAdj.saturation.value = 4f;
                }
                EditorUtility.SetDirty(profile);
            }
        }

        static void ConfigureScene(VisualsConfig cfg)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var run = Object.FindAnyObjectByType<SkiRun>();
            if (run != null)
            {
                run.visuals = cfg;
                EditorUtility.SetDirty(run);
            }

            var cam = Object.FindAnyObjectByType<Camera>();
            if (cam != null)
            {
                cam.allowHDR = true;
                cam.allowMSAA = true;
                cam.farClipPlane = 9500f;
                var urpCam = cam.GetUniversalAdditionalCameraData();
                if (urpCam != null)
                {
                    urpCam.renderPostProcessing = true;
                    urpCam.antialiasing = AntialiasingMode.None; // 4x MSAA already active
                }
                EditorUtility.SetDirty(cam);
            }

            // Sculptural crisp morning alpine cross-lighting (~28 deg elevation, angled across the valley)
            var sun = Object.FindAnyObjectByType<Light>();
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(28f, 126f, 0f);
                sun.color = new Color(1.0f, 0.96f, 0.90f);
                sun.intensity = 1.25f;
                sun.shadowBias = 0.06f;
                sun.shadowNormalBias = 0.28f;
                EditorUtility.SetDirty(sun);
            }

            // Ensure a global Post-Processing Volume exists in the scene so HDR Neutral tonemapping is active
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/DefaultVolumeProfile.asset");
            var existingVol = Object.FindAnyObjectByType<Volume>();
            if (existingVol == null && profile != null)
            {
                var volGo = new GameObject("Alpine Atmosphere Volume");
                var vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
                vol.priority = 1f;
            }
            else if (existingVol != null && profile != null)
            {
                existingVol.sharedProfile = profile;
                existingVol.isGlobal = true;
                EditorUtility.SetDirty(existingVol);
            }

            EditorSceneManager.SaveScene(scene);
        }
    }
}
