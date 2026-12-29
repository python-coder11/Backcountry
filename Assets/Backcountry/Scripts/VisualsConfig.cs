using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Backcountry
{
    [System.Serializable]
    public struct LodMeshSet
    {
        public Mesh lod0;
        public Mesh lod1;
        public Mesh lod2;
    }

    [System.Serializable]
    public struct SnowResponse
    {
        [Range(0, .06f)] public float depth;
        [Range(0, 2)] public float spray;
        [Range(0, 1)] public float roughness, brightness;

        public SnowResponse(float depth, float spray, float roughness, float brightness)
        {
            this.depth = depth;
            this.spray = spray;
            this.roughness = roughness;
            this.brightness = brightness;
        }
    }

    /// <summary>
    /// Serialized visual asset catalog wiring CC0 Poly Haven textures & cliff scans,
    /// 8.2 km x 8.2 km Juniper–Cascade open-world terrain data, Grand Teton 16-bit DEM panorama,
    /// 3-layer snow-pillowed winter conifers, consistent alpine timber-and-stone resort architecture,
    /// rigged skinned humanoid skier, and modular freeride ski equipment.
    /// </summary>
    [CreateAssetMenu(menuName = "Backcountry/Visuals config")]
    public sealed class VisualsConfig : ScriptableObject
    {
        [Header("URP Runtime Renderer Features")]
        public ScriptableRendererFeature ssaoFeature;

        [Header("Snow contact and wind")]
        public SnowResponse groomed = new(.005f, .72f, .26f, .3f);
        public SnowResponse powder = new(.036f, 1.35f, .09f, .08f);
        public SnowResponse ice = new(.001f, .23f, .78f, .78f);
        public Vector3 ridgeWind = new(5.4f, 0, 2.2f);

        public SnowResponse Response(Surface surface) => surface switch {
            Surface.Powder => powder, Surface.Ice => ice, _ => groomed
        };

        [Header("Materials")]
        public Material snowTerrain;
        public Material coniferBark;
        public Material coniferFoliage;
        public Material coniferSnow;
        public Material alpineRock;
        public Material alpineWood;
        public Material alpineBuilding;
        public Material equipmentPbr;
        public Material skiTopsheet;
        public Material skiTracks;
        public Material snowSpray;

        [Header("8.2 x 8.2 km Open-World Terrain & Topographic Map")]
        public TextAsset worldHeightmap;
        public TextAsset worldMaskmap;
        public TextAsset worldTrailmap;
        public TextAsset worldMasterPlan;
        public Texture2D worldTopoMap;

        [Header("Real-World Alpine Elevation Data (USGS / Mapzen Terrarium)")]
        public TextAsset tetonDem;

        [Header("Winter Conifer Archetypes (3 LODs: Bark + 3D Feathered Needles + Organic Snow Tufts)")]
        public LodMeshSet spruceTall;
        public LodMeshSet spruceBroad;
        public LodMeshSet pineWindblown;
        public LodMeshSet firSapling;
        [Tooltip("Candidate A comparison hero (pure shader-integrated needle snow, zero submesh-2 tufts)")]
        public Mesh spruceTallCandA;

        [Header("Watertight 360-Degree Alpine Rocks & Formations (2 LODs each, verified 0 boundary edges)")]
        public LodMeshSet boulderA;
        public LodMeshSet boulderB;
        public LodMeshSet boulderC;
        public LodMeshSet crag;
        public LodMeshSet outcrop;

        [Header("Trail Infrastructure & Winter Understory")]
        public Mesh alpineSign;
        public Mesh alpineShrub;
        public Mesh fallenLog;

        [Header("Alpine Timber-and-Stone Resort Architecture & Lift Infrastructure")]
        public Mesh alpineLodge;
        public Mesh alpineChalet;
        public Mesh backcountryCabin;
        public Mesh liftTerminal;
        public Mesh liftTower;
        public Mesh trailMapKiosk;
        public Mesh maintenanceBarn;

        [Header("Continuous Skinned Humanoid Skier & Freeride Equipment")]
        public GameObject skierRigPrefab;
        public Mesh freerideSki;
        public Mesh freeridePole;

        public bool HasForestAssets =>
            coniferBark && coniferFoliage && coniferSnow && spruceTall.lod0 && spruceBroad.lod0 && pineWindblown.lod0 && firSapling.lod0;

        public bool HasRockAssets =>
            alpineRock && boulderA.lod0 && boulderB.lod0 && outcrop.lod0;

        public bool HasArchitectureAssets =>
            alpineBuilding && coniferSnow && alpineLodge && alpineChalet && backcountryCabin && liftTerminal && liftTower;
    }
}
