using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Backcountry.Editor
{
    /// <summary>
    /// Deterministic Unity Editor pipeline wiring CC0 Poly Haven 2K PBR textures & cliff scans,
    /// Grand Teton 16-bit DEM elevation data, 3-layer snow-pillowed conifers, continuous rigged
    /// skinned skier + freeride equipment, ACES Filmic HDR lighting, and blazing sun-in-frame scene.
    /// </summary>
    public static class VisualsSetup
    {
        const string TexDir = "Assets/Backcountry/Art/Textures";
        const string Cc0Dir = "Assets/Backcountry/Art/Textures/CC0";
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

        static void ConfigureLinearTex(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = false;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = false;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 8;
            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.SaveAndReimport();
        }

        static void ConfigureSrgbTex(string path, bool alphaCutout = false)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 8;
            imp.maxTextureSize = 2048;
            if (alphaCutout)
            {
                imp.alphaIsTransparency = true;
                imp.mipMapsPreserveCoverage = true;
                imp.alphaTestReferenceValue = 0.40f;
            }
            imp.SaveAndReimport();
        }

        static void ConfigureTextures()
        {
            // Linear normal & data maps (both CC0 Poly Haven 2K scans and procedural micro/corduroy/sparkle)
            string[] linearPaths = {
                $"{TexDir}/SnowMicroNormal.png", $"{TexDir}/SnowMacroNormal.png",
                $"{TexDir}/CorduroyNormal.png", $"{TexDir}/IceNormal.png",
                $"{TexDir}/SnowSparkleNoise.png", $"{TexDir}/ConiferBranchNormal.png",
                $"{TexDir}/ConiferBranchSnowMask.png",
                $"{TexDir}/AlpineGraniteNormal.png", $"{TexDir}/AlpineGraniteDetailNormal.png",
                $"{TexDir}/WoodSignNormal.png", $"{TexDir}/ShellDetail.png",
                $"{Cc0Dir}/snow_02_Normal.jpg", $"{Cc0Dir}/snow_03_Normal.jpg",
                $"{Cc0Dir}/cliff_side_Normal.jpg", $"{Cc0Dir}/rock_face_03_Normal.jpg",
                $"{Cc0Dir}/pine_bark_Normal.jpg", $"{Cc0Dir}/fabric_pattern_05_Normal.jpg",
                $"{Cc0Dir}/rock_face_01_Normal.jpg", $"{Cc0Dir}/boulder_01_Normal.jpg"
            };
            foreach (var p in linearPaths) ConfigureLinearTex(p);

            string[] srgbPaths = {
                $"{TexDir}/SkiTopsheetAlbedo.png", $"{TexDir}/WoodSignAlbedo.png",
                $"{TexDir}/AlpineGraniteAlbedo.png",
                $"{Cc0Dir}/snow_02_Albedo.jpg", $"{Cc0Dir}/snow_03_Albedo.jpg",
                $"{Cc0Dir}/cliff_side_Albedo.jpg", $"{Cc0Dir}/rock_face_03_Albedo.jpg",
                $"{Cc0Dir}/pine_bark_Albedo.jpg",
                $"{Cc0Dir}/rock_face_01_Albedo.jpg", $"{Cc0Dir}/boulder_01_Albedo.jpg"
            };
            foreach (var p in srgbPaths) ConfigureSrgbTex(p, false);

            ConfigureSrgbTex($"{TexDir}/ConiferBranchAlbedo.png", alphaCutout: true);

            // Authored 4x4 snow spray sprite sheet (soft dry-snow powder mist + crisp kicked snow grains)
            var sprayImp = AssetImporter.GetAtPath($"{TexDir}/SnowSprayAtlas.png") as TextureImporter;
            if (sprayImp != null)
            {
                sprayImp.textureType = TextureImporterType.Default;
                sprayImp.sRGBTexture = true;
                sprayImp.alphaSource = TextureImporterAlphaSource.FromInput;
                sprayImp.alphaIsTransparency = true;
                sprayImp.mipmapEnabled = true;
                sprayImp.wrapMode = TextureWrapMode.Clamp;
                sprayImp.maxTextureSize = 1024;
                sprayImp.textureCompression = TextureImporterCompression.Uncompressed;
                sprayImp.SaveAndReimport();
            }

            // Crisp UI Topographic Ski Trail Map (1024x1024, no mipmap blur)
            var topoImp = AssetImporter.GetAtPath("Assets/Backcountry/Art/Terrain/WorldTopoMap.png") as TextureImporter;
            if (topoImp != null)
            {
                topoImp.textureType = TextureImporterType.Default;
                topoImp.sRGBTexture = true;
                topoImp.mipmapEnabled = false;
                topoImp.wrapMode = TextureWrapMode.Clamp;
                topoImp.maxTextureSize = 1024;
                topoImp.SaveAndReimport();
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
                bool isRigged = path.EndsWith("Skier_Rigged.fbx");
                imp.materialImportMode = ModelImporterMaterialImportMode.None;
                imp.importNormals = ModelImporterNormals.Import;
                imp.importTangents = ModelImporterTangents.CalculateMikk;
                imp.importCameras = false;
                imp.importLights = false;
                imp.importAnimation = false;
                imp.animationType = isRigged ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
                // Runtime MeshCollider cooking needs the seven close rock meshes.
                imp.isReadable = path.Contains("/Alpine") && path.EndsWith("_LOD0.fbx");
                imp.SaveAndReimport();
            }
        }

        static Texture2D LoadTex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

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
            else mat.shader = shader;
            mat.enableInstancing = instancing;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static VisualsConfig BuildMaterialsAndConfig()
        {
            // Pristine 1024px Alpine Snow PBR Maps + Stratified Alpine Granite Terrain Material (Q5)
            var snowMat = CreateOrUpdateMat("SnowTerrain", "Backcountry/SnowTerrain");
            snowMat.SetTexture("_SnowAlbedo", LoadTex($"{TexDir}/SnowMicroNormal.png"));
            snowMat.SetTexture("_SnowMicroNormal", LoadTex($"{TexDir}/SnowMicroNormal.png"));
            snowMat.SetTexture("_SnowMacroNormal", LoadTex($"{TexDir}/SnowMacroNormal.png"));
            snowMat.SetTexture("_CorduroyNormal", LoadTex($"{TexDir}/CorduroyNormal.png"));
            snowMat.SetTexture("_IceNormal", LoadTex($"{TexDir}/IceNormal.png"));
            snowMat.SetTexture("_SparkleNoise", LoadTex($"{TexDir}/SnowSparkleNoise.png"));
            snowMat.SetTexture("_RockAlbedo", LoadTex($"{TexDir}/AlpineGraniteAlbedo.png"));
            snowMat.SetTexture("_Granite", LoadTex($"{TexDir}/AlpineGraniteDetailNormal.png"));
            snowMat.SetTexture("_RockNormal", LoadTex($"{TexDir}/AlpineGraniteNormal.png"));
            snowMat.SetFloat("_SparkleStrength", 1.45f);
            snowMat.SetFloat("_ShadowFadeStart", 205f);
            snowMat.SetFloat("_ShadowFadeRange", 45f);

            var folMat = CreateOrUpdateMat("ConiferFoliage", "Backcountry/ConiferFoliage", instancing: true);
            folMat.SetTexture("_BaseMap", LoadTex($"{TexDir}/ConiferBranchAlbedo.png"));
            folMat.SetTexture("_NormalMap", LoadTex($"{TexDir}/ConiferBranchNormal.png"));
            folMat.SetTexture("_SnowMask", LoadTex($"{TexDir}/ConiferBranchSnowMask.png"));
            folMat.SetTexture("_SnowNormal", LoadTex($"{TexDir}/SnowMicroNormal.png"));
            folMat.SetFloat("_Cutoff", 0.40f);
            folMat.SetFloat("_WindStrength", 0.055f);
            folMat.SetFloat("_SnowStrength", 1.08f);

            var coniferSnowMat = CreateOrUpdateMat("ConiferSnow", "Backcountry/ConiferSnow", instancing: true);
            coniferSnowMat.SetTexture("_SnowNormal", LoadTex($"{TexDir}/SnowMicroNormal.png"));
            coniferSnowMat.SetTexture("_SparkleNoise", LoadTex($"{TexDir}/SnowSparkleNoise.png"));
            coniferSnowMat.SetFloat("_WindStrength", 0.055f);

            var barkMat = CreateOrUpdateMat("ConiferBark", "Backcountry/ConiferBark", instancing: true);
            barkMat.SetTexture("_BaseMap", LoadTex($"{Cc0Dir}/pine_bark_Albedo.jpg"));
            barkMat.SetTexture("_NormalMap", LoadTex($"{Cc0Dir}/pine_bark_Normal.jpg"));

            var rockMat = CreateOrUpdateMat("AlpineRock", "Backcountry/AlpineRock", instancing: true);
            rockMat.SetTexture("_BaseMap", LoadTex($"{TexDir}/AlpineGraniteAlbedo.png"));
            rockMat.SetTexture("_NormalMap", LoadTex($"{TexDir}/AlpineGraniteNormal.png"));
            rockMat.SetTexture("_DetailNormal", LoadTex($"{TexDir}/AlpineGraniteDetailNormal.png"));
            rockMat.SetTexture("_SnowNormal", LoadTex($"{TexDir}/SnowMicroNormal.png"));
            rockMat.SetTexture("_SparkleNoise", LoadTex($"{TexDir}/SnowSparkleNoise.png"));
            rockMat.SetFloat("_SnowCap", 0.84f);
            rockMat.SetFloat("_BaseDrift", 0.78f);
            rockMat.SetFloat("_TriScale", 0.16f);

            var woodMat = CreateOrUpdateMat("AlpineWood", "Backcountry/AlpineRock", instancing: true);
            woodMat.SetTexture("_BaseMap", LoadTex($"{TexDir}/WoodSignAlbedo.png"));
            woodMat.SetTexture("_NormalMap", LoadTex($"{TexDir}/WoodSignNormal.png"));
            woodMat.SetTexture("_DetailNormal", LoadTex($"{TexDir}/WoodSignNormal.png"));
            woodMat.SetTexture("_SnowNormal", LoadTex($"{TexDir}/SnowMicroNormal.png"));
            woodMat.SetTexture("_SparkleNoise", LoadTex($"{TexDir}/SnowSparkleNoise.png"));
            woodMat.SetFloat("_SnowCap", 0.36f);
            woodMat.SetFloat("_BaseDrift", 0.0f);
            woodMat.SetFloat("_TriScale", 0.55f);

            var buildMat = CreateOrUpdateMat("AlpineBuilding", "Backcountry/AlpineBuilding", instancing: true);
            buildMat.SetTexture("_WoodAlbedo", LoadTex($"{TexDir}/WoodSignAlbedo.png"));
            buildMat.SetTexture("_WoodNormal", LoadTex($"{TexDir}/WoodSignNormal.png"));
            buildMat.SetTexture("_StoneAlbedo", LoadTex($"{Cc0Dir}/rock_face_03_Albedo.jpg"));
            buildMat.SetTexture("_StoneNormal", LoadTex($"{Cc0Dir}/rock_face_03_Normal.jpg"));
            buildMat.SetFloat("_WindowGlow", 2.15f);

            var equipMat = CreateOrUpdateMat("EquipmentPBR", "Backcountry/EquipmentPBR");
            equipMat.SetTexture("_ShellDetail", LoadTex($"{TexDir}/ShellDetail.png"));
            equipMat.SetTexture("_FabricNoise", LoadTex($"{Cc0Dir}/fabric_pattern_05_Normal.jpg"));

            var skiTopMat = CreateOrUpdateMat("SkiTopsheet", "Backcountry/SkiTopsheet");
            skiTopMat.SetTexture("_BaseMap", LoadTex($"{TexDir}/SkiTopsheetAlbedo.png"));

            var trackMat = CreateOrUpdateMat("SkiTracks", "Backcountry/SkiTracks");
            var sprayMat = CreateOrUpdateMat("SnowSpray", "Backcountry/SnowSpray");
            sprayMat.SetTexture("_MainTex", LoadTex($"{TexDir}/SnowSprayAtlas.png"));

            var cfg = AssetDatabase.LoadAssetAtPath<VisualsConfig>(VisualsPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<VisualsConfig>();
                AssetDatabase.CreateAsset(cfg, VisualsPath);
            }

            cfg.snowTerrain = snowMat;
            cfg.coniferBark = barkMat;
            cfg.coniferFoliage = folMat;
            cfg.coniferSnow = coniferSnowMat;
            cfg.alpineRock = rockMat;
            cfg.alpineWood = woodMat;
            cfg.alpineBuilding = buildMat;
            cfg.equipmentPbr = equipMat;
            cfg.skiTopsheet = skiTopMat;
            cfg.skiTracks = trackMat;
            cfg.snowSpray = sprayMat;
            cfg.worldHeightmap = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Backcountry/Art/Terrain/WorldHeightmap.bytes");
            cfg.worldMaskmap = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Backcountry/Art/Terrain/WorldMaskmap.bytes");
            cfg.worldTrailmap = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Backcountry/Art/Terrain/WorldTrailmap.bytes");
            cfg.worldMasterPlan = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Backcountry/Art/Terrain/WorldMasterPlan.json");
            cfg.worldTopoMap = LoadTex("Assets/Backcountry/Art/Terrain/WorldTopoMap.png");
            cfg.tetonDem = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Backcountry/Art/Terrain/GrandTetonDEM_512.bytes");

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
            cfg.spruceTallCandA = LoadMesh("SpruceTall_CandA_LOD0.fbx");
            cfg.boulderA = new LodMeshSet {
                lod0 = LoadMesh("AlpineBoulderA_LOD0.fbx"),
                lod1 = LoadMesh("AlpineBoulderA_LOD1.fbx")
            };
            cfg.boulderB = new LodMeshSet {
                lod0 = LoadMesh("AlpineBoulderB_LOD0.fbx"),
                lod1 = LoadMesh("AlpineBoulderB_LOD1.fbx")
            };
            cfg.boulderC = new LodMeshSet {
                lod0 = LoadMesh("AlpineBoulderC_LOD0.fbx"),
                lod1 = LoadMesh("AlpineBoulderC_LOD1.fbx")
            };
            cfg.crag = new LodMeshSet {
                lod0 = LoadMesh("AlpineCrag_LOD0.fbx"),
                lod1 = LoadMesh("AlpineCrag_LOD1.fbx")
            };
            cfg.outcrop = new LodMeshSet {
                lod0 = LoadMesh("AlpineOutcrop_LOD0.fbx"),
                lod1 = LoadMesh("AlpineOutcrop_LOD1.fbx")
            };
            cfg.cliffButtress = new LodMeshSet {
                lod0 = LoadMesh("AlpineCliffButtress_LOD0.fbx"),
                lod1 = LoadMesh("AlpineCliffButtress_LOD1.fbx")
            };
            cfg.ridgeSpire = new LodMeshSet {
                lod0 = LoadMesh("AlpineRidgeSpire_LOD0.fbx"),
                lod1 = LoadMesh("AlpineRidgeSpire_LOD1.fbx")
            };
            cfg.alpineSign = LoadMesh("AlpineSign.fbx");
            cfg.alpineShrub = LoadMesh("AlpineShrub.fbx");
            cfg.fallenLog = LoadMesh("FallenLog.fbx");

            cfg.alpineLodge = LoadMesh("Architecture/AlpineLodge.fbx");
            cfg.alpineChalet = LoadMesh("Architecture/AlpineChalet.fbx");
            cfg.backcountryCabin = LoadMesh("Architecture/BackcountryCabin.fbx");
            cfg.liftTerminal = LoadMesh("Architecture/LiftTerminal.fbx");
            cfg.liftTower = LoadMesh("Architecture/LiftTower.fbx");
            cfg.trailMapKiosk = LoadMesh("Architecture/TrailMapKiosk.fbx");
            cfg.maintenanceBarn = LoadMesh("Architecture/MaintenanceBarn.fbx");

            cfg.skierRigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModDir}/Skier/Skier_Rigged.fbx");
            cfg.freerideSki = LoadMesh("Skier/Ski_Freeride.fbx");
            cfg.freeridePole = LoadMesh("Skier/Pole_Freeride.fbx");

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
                rp.shadowDistance = 235f;
                rp.shadowCascadeCount = 3;
                rp.cascade2Split = 0.16f;
                rp.cascade3Split = new Vector2(0.10f, 0.34f);
                rp.cascadeBorder = 0.20f;
                rp.shadowDepthBias = 0.14f;
                rp.shadowNormalBias = 0.48f;
                EditorUtility.SetDirty(rp);
            }

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/DefaultVolumeProfile.asset");
            if (profile != null)
            {
                // Alpine Cinema default AgX Filmic HDR tonemapping & cinematic alpine color grade
                if (profile.TryGet<Tonemapping>(out var tone))
                {
                    tone.active = true;
                    tone.mode.Override(TonemappingMode.AgX);
                    tone.agxContrast.Override(1.33f);
                    tone.agxMidGrey.Override(0.160f);
                }
                if (profile.TryGet<Bloom>(out var bloom))
                {
                    bloom.active = true;
                    bloom.threshold.Override(1.28f);
                    bloom.intensity.Override(0.20f);
                    bloom.scatter.Override(0.68f);
                }
                if (profile.TryGet<ColorAdjustments>(out var colorAdj))
                {
                    colorAdj.active = true;
                    colorAdj.postExposure.Override(-0.20f);
                    colorAdj.contrast.Override(13f);
                    colorAdj.saturation.Override(14f);
                }
                if (profile.TryGet<WhiteBalance>(out var wb))
                {
                    wb.active = true;
                    wb.temperature.Override(3f);
                    wb.tint.Override(1f);
                }
                if (profile.TryGet<SplitToning>(out var split))
                {
                    split.active = true;
                    split.shadows.Override(new Color(0.418f, 0.488f, 0.605f, 1f));
                    split.highlights.Override(new Color(0.582f, 0.530f, 0.444f, 1f));
                    split.balance.Override(8f);
                }
                if (profile.TryGet<LiftGammaGain>(out var lgg))
                {
                    lgg.active = true;
                    lgg.lift.Override(new Vector4(0.984f, 0.992f, 1.014f, -0.012f));
                    lgg.gamma.Override(new Vector4(1.002f, 1.000f, 0.998f, 0f));
                    lgg.gain.Override(new Vector4(1.018f, 1.006f, 0.990f, 0.008f));
                }
                if (profile.TryGet<FilmGrain>(out var grain))
                {
                    grain.active = false;
                    grain.intensity.Override(0f);
                }
                // CameraAndObjects motion blur: crisp first-person skis/gloves via MotionVectors while world rushes smoothly!
                if (!profile.TryGet<MotionBlur>(out var mb)) mb = profile.Add<MotionBlur>(true);
                mb.active = true;
                mb.mode.Override(MotionBlurMode.CameraAndObjects);
                mb.quality.Override(MotionBlurQuality.Low);
                mb.intensity.Override(0.065f);
                mb.clamp.Override(0.014f);

                // Cinematic vignette (dynamically modulated by speed & powder plumes in ChaseCamera)
                if (!profile.TryGet<Vignette>(out var vig)) vig = profile.Add<Vignette>(true);
                vig.active = true;
                vig.intensity.Override(0.11f);
                vig.smoothness.Override(0.54f);

                EditorUtility.SetDirty(profile);
            }

            ConfigureSsaoFeature();
        }

        static void ConfigureSsaoFeature()
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
            if (renderer == null) return;

            var ssaoType = typeof(ScriptableRendererFeature).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
            if (ssaoType == null) return;

            ScriptableRendererFeature ssao = null;
            foreach (var f in renderer.rendererFeatures)
                if (f != null && f.GetType() == ssaoType) { ssao = f; break; }

            if (ssao == null)
            {
                ssao = ScriptableObject.CreateInstance(ssaoType) as ScriptableRendererFeature;
                if (ssao == null) return;
                ssao.name = "AlpineSSAO";
                AssetDatabase.AddObjectToAsset(ssao, renderer);
                var soRenderer = new SerializedObject(renderer);
                var listProp = soRenderer.FindProperty("m_RendererFeatures");
                int idx = listProp.arraySize;
                listProp.InsertArrayElementAtIndex(idx);
                listProp.GetArrayElementAtIndex(idx).objectReferenceValue = ssao;
                soRenderer.ApplyModifiedPropertiesWithoutUndo();
            }

            // Tuned AfterOpaque SSAO for crisp contact grounding at boots, trunks, boulders & troughs without dark halos
            var so = new SerializedObject(ssao);
            var settingsProp = so.FindProperty("m_Settings");
            if (settingsProp != null)
            {
                var p = settingsProp.FindPropertyRelative("AfterOpaque"); if (p != null) p.boolValue = true;
                p = settingsProp.FindPropertyRelative("Downsample"); if (p != null) p.boolValue = true;
                p = settingsProp.FindPropertyRelative("Source"); if (p != null) p.enumValueIndex = 0; // Depth
                p = settingsProp.FindPropertyRelative("AOMethod"); if (p != null) p.enumValueIndex = 1; // InterleavedGradient
                p = settingsProp.FindPropertyRelative("Intensity"); if (p != null) p.floatValue = 0.46f;
                p = settingsProp.FindPropertyRelative("DirectLightingStrength"); if (p != null) p.floatValue = 0.16f;
                p = settingsProp.FindPropertyRelative("Radius"); if (p != null) p.floatValue = 0.36f;
                p = settingsProp.FindPropertyRelative("Falloff"); if (p != null) p.floatValue = 85f;
                p = settingsProp.FindPropertyRelative("Samples"); if (p != null) p.enumValueIndex = 1; // Medium
                p = settingsProp.FindPropertyRelative("BlurQuality"); if (p != null) p.enumValueIndex = 1; // Medium
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(ssao);
            EditorUtility.SetDirty(renderer);

            var cfg = AssetDatabase.LoadAssetAtPath<VisualsConfig>(VisualsPath);
            if (cfg != null)
            {
                cfg.ssaoFeature = ssao;
                EditorUtility.SetDirty(cfg);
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
                cam.farClipPlane = 26000f;
                var urpCam = cam.GetUniversalAdditionalCameraData();
                if (urpCam != null)
                {
                    urpCam.renderPostProcessing = true;
                    urpCam.antialiasing = AntialiasingMode.None;
                }
                EditorUtility.SetDirty(cam);
            }

            // Crisp clear alpine morning sun (27 deg elevation, 56 deg bearing — exact parity with baked terrain self-shadows!)
            var sun = Object.FindAnyObjectByType<Light>();
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(27f, -124f, 0f);
                sun.color = new Color(1.0f, 0.96f, 0.90f);
                sun.intensity = 1.35f;
                sun.shadowBias = 0.04f;
                sun.shadowNormalBias = 0.22f;
                EditorUtility.SetDirty(sun);
            }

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

            // Ensure a global alpine sky ReflectionProbe exists for crisp PBR reflections on skis, goggles & ice!
            var probe = Object.FindAnyObjectByType<ReflectionProbe>();
            if (probe == null)
            {
                var probeGo = new GameObject("Alpine Sky Reflection Probe");
                probeGo.transform.position = new Vector3(0f, 40f, 200f);
                probe = probeGo.AddComponent<ReflectionProbe>();
                probe.mode = ReflectionProbeMode.Realtime;
                probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
                probe.resolution = 256;
                probe.size = new Vector3(12000f, 4000f, 12000f);
                probe.cullingMask = 0; // Skybox-only crisp HDR alpine sky reflections (zero geometry cost!)
                probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            }

            EditorSceneManager.SaveScene(scene);
        }
    }
}
