using UnityEngine;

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
    public struct SkierMeshSet
    {
        public Mesh pelvis;
        public Mesh torso;
        public Mesh head;
        public Mesh thigh;
        public Mesh shin;
        public Mesh upperArm;
        public Mesh forearm;
        public Mesh glove;
        public Mesh boot;
        public Mesh ski;
        public Mesh pole;

        public bool Ready => pelvis && torso && head && thigh && shin && upperArm && forearm && glove && boot && ski && pole;
    }

    /// <summary>
    /// Serialized visual asset catalog wiring Blender-authored multi-LOD environment meshes,
    /// articulated skier/equipment meshes, and PBR URP materials cleanly into builds.
    /// </summary>
    [CreateAssetMenu(menuName = "Backcountry/Visuals config")]
    public sealed class VisualsConfig : ScriptableObject
    {
        [Header("Materials")]
        public Material snowTerrain;
        public Material coniferBark;
        public Material coniferFoliage;
        public Material alpineRock;
        public Material alpineWood;
        public Material equipmentPbr;
        public Material skiTracks;
        public Material snowSpray;

        [Header("Conifer Archetypes (3 LODs each)")]
        public LodMeshSet spruceTall;
        public LodMeshSet spruceBroad;
        public LodMeshSet pineWindblown;
        public LodMeshSet firSapling;

        [Header("Alpine Rock Archetypes (2 LODs each)")]
        public LodMeshSet boulderA;
        public LodMeshSet boulderB;
        public LodMeshSet outcrop;

        [Header("Trail Infrastructure")]
        public Mesh alpineSign;

        [Header("Articulated Skier & Modular Equipment")]
        public SkierMeshSet skier;

        public bool HasForestAssets =>
            coniferBark && coniferFoliage && spruceTall.lod0 && spruceBroad.lod0 && pineWindblown.lod0 && firSapling.lod0;

        public bool HasRockAssets =>
            alpineRock && boulderA.lod0 && boulderB.lod0 && outcrop.lod0;
    }
}
