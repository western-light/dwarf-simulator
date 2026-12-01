using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class LowPolyField : MonoBehaviour
    {
        [Header("Parcelle")]
        public Terrain terrainSource;
        [Tooltip("Recale le champ et les plantations dans l'editeur quand le relief ou le contour change.")]
        public bool liveSync = true;
        [Tooltip("Utilise les facettes visibles du terrain low-poly lorsqu'il existe.")]
        public bool followLowPolySurface = true;
        [Min(0.005f)] public float surfaceOffset = 0.035f;
        [Tooltip("Largeur en metres du fondu entre la terre et le terrain. 0 conserve un bord net.")]
        [Min(0f)] public float borderBlendWidth = 2f;
        [Tooltip("Irregularite du fondu pour obtenir une lisiere naturelle.")]
        [Range(0f, 0.75f)] public float borderIrregularity = 0.3f;
        [Tooltip("Espace progressivement les plants dans la bande de transition.")]
        public bool thinPlantsAtBorder = true;
        [HideInInspector] public List<Vector3> boundary = new List<Vector3>
        {
            new Vector3(-10, 0, -12), new Vector3(7, 0, -14),
            new Vector3(13, 0, -3), new Vector3(9, 0, 12),
            new Vector3(-5, 0, 15), new Vector3(-13, 0, 4)
        };

        [Header("Terre et sillons")]
        public Color soilColor = new Color(0.36f, 0.23f, 0.12f, 1f);
        public Color furrowColor = new Color(0.23f, 0.14f, 0.075f, 1f);
        public bool showFurrows = true;
        [Tooltip("Orientation des rangs par rapport au champ, en degres.")]
        [Range(0f, 180f)] public float rowAngle;
        [Min(0.3f)] public float rowSpacing = 1.1f;
        [Range(0.05f, 0.5f)] public float furrowWidth = 0.16f;
        [Range(0f, 0.2f)] public float soilVariation = 0.05f;

        [Header("Plantations de mais")]
        public bool plantCorn;
        [Min(0.25f)] public float plantSpacing = 0.75f;
        [Tooltip("Bande sans plants le long du contour, en metres.")]
        [Min(0f)] public float edgeMargin = 0.65f;
        [Min(0.2f)] public float cornHeight = 2.2f;
        [Range(0f, 0.4f)] public float plantVariation = 0.16f;
        [Range(0f, 0.25f)] public float plantJitter = 0.12f;
        public Color stalkColor = new Color(0.30f, 0.43f, 0.10f, 1f);
        public Color leafColor = new Color(0.42f, 0.58f, 0.14f, 1f);
        public Color cornColor = new Color(0.92f, 0.68f, 0.16f, 1f);
        public int seed = 1337;
        [Tooltip("Une generation qui depasse cette limite est refusee. Augmente les espacements pour alleger le champ.")]
        [Range(1, 20000)] public int maximumPlants = 5000;

        [HideInInspector] public string generatedSoilGuid;
        [HideInInspector] public string generatedCornGuid;
        [HideInInspector] public GameObject generatedCorn;
        [HideInInspector] public int generatedPlantCount;
    }
}
