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

    /// <summary>
    /// Serialized visual asset catalog wiring CC0 Poly Haven textures & cliff scans,
    /// Grand Teton 16-bit DEM elevation data, 3-layer snow-pillowed winter conifers,
    /// rigged skinned humanoid skier, and modular freeride ski equipment.
    /// </summary>
    [CreateAssetMenu(menuName = "Backcountry/Visuals config")]
    public sealed class VisualsConfig : ScriptableObject
    {
        [Header("URP Runtime Renderer Features")]
        public ScriptableRendererFeature ssaoFeature;

        [Header("Materials")]
        public Material snowTerrain;
        public Material coniferBark;
        public Material coniferFoliage;
        public Material coniferSnow;
        public Material alpineRock;
        public Material alpineWood;
        public Material equipmentPbr;
        public Material skiTopsheet;
        public Material skiTracks;
        public Material snowSpray;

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

        [Header("Continuous Skinned Humanoid Skier & Freeride Equipment")]
        public GameObject skierRigPrefab;
        public Mesh freerideSki;
        public Mesh freeridePole;

        public bool HasForestAssets =>
            coniferBark && coniferFoliage && coniferSnow && spruceTall.lod0 && spruceBroad.lod0 && pineWindblown.lod0 && firSapling.lod0;

        public bool HasRockAssets =>
            alpineRock && boulderA.lod0 && boulderB.lod0 && outcrop.lod0;
    }
}
