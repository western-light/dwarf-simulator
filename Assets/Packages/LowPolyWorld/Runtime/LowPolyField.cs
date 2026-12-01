using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld
{
    [ExecuteAlways]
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
        [Min(0.3f)] public float rowSpacing = 0.7f;
        [Range(0.05f, 0.5f)] public float furrowWidth = 0.16f;
        [Range(0f, 0.2f)] public float soilVariation = 0.05f;

        [Header("Plantations de mais")]
        public bool plantCorn;
        [Min(0.25f)] public float plantSpacing = 0.3f;
        [Tooltip("Bande sans plants le long du contour, en metres.")]
        [Min(0f)] public float edgeMargin = 0.65f;
        [Min(0.2f)] public float cornHeight = 2.5f;
        [Range(0f, 0.4f)] public float plantVariation = 0.16f;
        [Range(0f, 0.25f)] public float plantJitter = 0.12f;
        public Color stalkColor = new Color(0.30f, 0.43f, 0.10f, 1f);
        public Color leafColor = new Color(0.42f, 0.58f, 0.14f, 1f);
        public Color cornColor = new Color(0.92f, 0.68f, 0.16f, 1f);
        public int seed = 1337;
        [Tooltip("Limite de generation par parcelle. Les details affiches sont geres separement par distance et par zones visibles.")]
        [Range(1, 250000)] public int maximumPlants = 150000;
        [Tooltip("Distance en mètres à laquelle les plants conservent leur maillage détaillé.")]
        [Min(5f)] public float cornDetailDistance = 48f;
        [Tooltip("Distance maximale d’affichage des plants, en mètres.")]
        [Min(10f)] public float cornViewDistance = 380f;

        [HideInInspector] public string generatedSoilGuid;
        [HideInInspector] public string generatedCornGuid;
        [HideInInspector] public GameObject generatedCorn;
        [HideInInspector] public int generatedPlantCount;
        [HideInInspector] public string generatedCornFarGuid;
        [HideInInspector] public float generatedRowSpacing;
        private MaterialPropertyBlock surfaceProperties;

        private void OnEnable() => ApplySurfaceSettings();
        private void OnValidate() => ApplySurfaceSettings();

        public void ApplySurfaceSettings()
        {
            if (!TryGetComponent(out MeshRenderer renderer)) return;
            if (surfaceProperties == null) surfaceProperties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(surfaceProperties);
            surfaceProperties.SetFloat("_FieldRowSpacing", generatedRowSpacing > 0 ? generatedRowSpacing : rowSpacing);
            surfaceProperties.SetFloat("_FieldFurrowWidth", furrowWidth);
            surfaceProperties.SetFloat("_FieldShowFurrows", showFurrows ? 1f : 0f);
            surfaceProperties.SetColor("_FieldFurrowColor", furrowColor);
            surfaceProperties.SetFloat("_FieldCropCover", plantCorn ? 1f : 0f);
            surfaceProperties.SetColor("_FieldCropColor", leafColor);
            renderer.SetPropertyBlock(surfaceProperties);
        }
    }
}
