using System.Collections;
using System.Collections.Generic;
using DwarfSimulator.Car;
using DwarfSimulator.Player;
using DwarfSimulator.UI;
using PurrNet;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Lobby
{
    [DefaultExecutionOrder(-1100)]
    [RequireComponent(typeof(JourneyTeams), typeof(NetworkManager), typeof(JourneyChallengeBoard))]
    public sealed partial class ProceduralJourney : MonoBehaviour
    {
        [SerializeField] private int previewSeed = 12345;
        [SerializeField] private Material baseMaterial;
        [SerializeField] private Material terrainMaterial;
        [SerializeField] private Material waterMaterial;
        [SerializeField] private GameObject fence;
        [SerializeField] private GameObject crate;
        [SerializeField] private GameObject timber;
        [SerializeField] private GameObject cityLamp;
        [SerializeField] private GameObject shelter;
        [SerializeField] private GameObject stall;
        [SerializeField] private GameObject stallCover;
        [SerializeField] private GameObject cliff;
        [SerializeField] private GameObject bench;
        [SerializeField] private CarPlace[] cars;
        [SerializeField] private GameObject[] cityBuildings;
        [SerializeField] private GameObject[] woodland;
        [SerializeField] private GameObject[] farmland;
        [SerializeField] private GameObject[] mountain;
        [SerializeField] private GameObject[] coastal;
        [SerializeField] private GameObject[] beach;
        [SerializeField] private GameObject palm;
        [SerializeField] private GameObject campfire;
        [SerializeField] private GameObject tent;
        [SerializeField] private GameObject rock;
        [SerializeField] private GameObject sheep;

        [Header("Living world")]
        [SerializeField] private GameObject[] forestTrees;
        [SerializeField] private GameObject[] snowTrees;
        [SerializeField] private GameObject[] deadTrees;
        [SerializeField] private GameObject[] undergrowth;
        [SerializeField] private GameObject[] flowers;
        [SerializeField] private GameObject[] forestFloor;
        [SerializeField] private GameObject[] bigRocks;
        [SerializeField] private GameObject[] clouds;
        [SerializeField] private GameObject[] reeds;
        [SerializeField] private GameObject[] lilypads;
        [SerializeField] private GameObject[] hamlet;
        [SerializeField] private GameObject[] clutter;
        [SerializeField] private GameObject[] banners;
        [SerializeField] private GameObject chest;
        [SerializeField] private GameObject giantMushroom;
        [SerializeField] private GameObject rowboat;
        [SerializeField] private GameObject statue;
        [SerializeField] private GameObject brazier;
        [SerializeField] private GameObject gravestone;
        [SerializeField] private GameObject well;
        [SerializeField] private GameObject lampPost;

        [Header("Town")]
        [Tooltip("Faces the town square from behind the starting grid.")]
        [SerializeField] private GameObject cityHall;
        [SerializeField] private GameObject[] cityShops;
        [SerializeField] private GameObject[] cityApartments;
        [Tooltip("Tall blocks used for the skyline behind the first row of buildings.")]
        [SerializeField] private GameObject[] cityOffices;
        [SerializeField] private GameObject[] cityTrees;
        [SerializeField] private GameObject[] streetFurniture;
        [SerializeField] private GameObject[] streetLamps;
        [Tooltip("Decorative cars parked in the town car park and along the main street.")]
        [SerializeField] private GameObject[] parkedCars;
        [SerializeField] private GameObject[] marketStalls;
        [SerializeField] private GameObject[] stallCovers;
        [SerializeField] private GameObject[] roadWorks;
        [SerializeField] private GameObject busStop;
        [SerializeField] private GameObject hotdogStand;

        [Header("Countryside")]
        [Tooltip("Windmills, watch towers, barns... one or two per section to give the eye something to aim for.")]
        [SerializeField] private GameObject[] landmarks;
        [SerializeField] private GameObject[] campProps;
        [SerializeField] private GameObject[] beachProps;
        [Tooltip("Huge silhouettes for the horizon.")]
        [SerializeField] private GameObject[] backdropMountains;
        [SerializeField] private GameObject[] farmFences;

        private readonly List<UnityEngine.Object> _generatedAssets = new();
        private readonly Dictionary<Color32, Material> _materials = new();
        private readonly Dictionary<Material, Material> _propMaterials = new();
        private readonly Dictionary<Color32, Material> _glows = new();
        // Course-space circles (offset, station, radius) kept free of trees in the section being built.
        private readonly List<Vector3> _clearings = new();
        private readonly List<Pose> _sheepSpawns = new();
        private readonly List<Renderer> _rendererBuffer = new();
        private Transform _world;
        private JourneyRoute _route;
        private JourneyChallengeBoard _challenges;
        private Material _cloudMaterial;
        private bool _generated;

        public int Seed { get; private set; }

        private void Start()
        {
            if (GetComponent<NetworkManager>().shouldAutoStartServer)
                Generate(previewSeed);
        }

        public void Generate(int seed)
        {
            if (_generated)
                return;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(.72f, .82f, .86f);
            RenderSettings.fogStartDistance = 155f;
            RenderSettings.fogEndDistance = 445f;

            BuildWorld(seed, "Generated Journey");
            PlaceCrews(_route.Sections[0]);
            gameObject.AddComponent<JourneyCulling>().Build(_world);
            Physics.SyncTransforms();
            _generated = true;
            StartCoroutine(SpawnHerds());
        }

        public int PreviewSeed
        {
            get => previewSeed;
            set => previewSeed = value;
        }

        // Landmarks of the last preview (label, world position) so the editor can jump between them.
        public IReadOnlyList<(string label, Vector3 position)> PreviewMarks => _previewMarks;
        private readonly List<(string label, Vector3 position)> _previewMarks = new();
        public const string PreviewRootName = "Generated Journey (Editor Preview)";

        // Edit-mode preview: builds the static world without touching cars, fog or networking, and nothing is saved.
        public void GeneratePreview(int seed)
        {
            ClearPreview();
            BuildWorld(seed, PreviewRootName);
            _previewMarks.Clear();
            var town = _route.Sections[0];
            _previewMarks.Add(("00 Town square", Point(town, SquareCenterX, SquareCenterZ)));
            _previewMarks.Add(("00   car park", Point(town, ParkingCenterX, ParkingFrontZ - 8f)));
            foreach (var section in _route.Sections)
            {
                if (section.Index == 0) continue;
                string title = section.Event == RoadEvent.None ? section.Biome.ToString() : JourneyChallengeBoard.Title(section.Event);
                _previewMarks.Add(($"{section.Index:00} {title}", Point(section, 0f, section.Event == RoadEvent.None
                    ? section.Start + section.Length * .3f : section.EventZ)));
                if (section.Event != RoadEvent.None)
                    _previewMarks.Add(($"{section.Index:00}   camp", Point(section, -section.EventSide * 14f, CampZ(section))));
                if (section.HasFork)
                    _previewMarks.Add(($"{section.Index:00}   fork: {section.Fork}",
                        Point(section, section.ForkOffset(section.ForkMiddle), section.ForkMiddle)));
                foreach (var spur in Spurs(section))
                    _previewMarks.Add(($"{section.Index:00}   trail: {spur.Kind}", Point(section, spur.Feature.x, spur.Feature.y)));
                if (section.HasLake)
                    _previewMarks.Add(($"{section.Index:00}   lake", LakePoint(section, 0f, 0f, _lakeLevels[section.Index])));
            }
            const HideFlags flags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
            foreach (var child in _world.GetComponentsInChildren<Transform>(true))
                child.gameObject.hideFlags = flags;
            foreach (var asset in _generatedAssets)
                if (asset) asset.hideFlags = flags;
        }

        public void ClearPreview()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
                if (transform.GetChild(i).name == PreviewRootName)
                    DestroyImmediate(transform.GetChild(i).gameObject);
            foreach (var asset in _generatedAssets)
                if (asset) DestroyImmediate(asset);
            _generatedAssets.Clear();
            _materials.Clear();
            _propMaterials.Clear();
            _glows.Clear();
            _sheepSpawns.Clear();
            _previewMarks.Clear();
            _cloudMaterial = null;
            _world = null;
        }

        private void BuildWorld(int seed, string rootName)
        {
            Seed = seed;
            _route = new JourneyRoute(seed);
            _challenges = GetComponent<JourneyChallengeBoard>();
            _challenges.Configure(_route, cars);
            _world = NewObject(rootName, transform);

            PlanTerrainFeatures();
            for (int i = 0; i < _route.Sections.Count; i++)
            {
                var section = _route.Sections[i];
                _clearings.Clear();
                string label = section.Event == RoadEvent.None ? section.Biome.ToString() :
                    $"{section.Index:00} - {JourneyChallengeBoard.Title(section.Event)}";
                var parent = NewObject(label, _world);
                BuildGround(section, parent);
                var random = new JourneyRandom(section.DecorationSeed);
                switch (section.Biome)
                {
                    case JourneyBiome.City:
                        BuildTown(section, parent, ref random);
                        break;
                    case JourneyBiome.Beach:
                        BuildBeach(section, parent, i, ref random);
                        break;
                    default:
                        BuildCountryside(section, parent, ref random);
                        break;
                }
                BuildSeaChunk(section, parent);
            }

            BuildFallCatcher();
        }

        // Edit-mode previews cannot use deferred destruction.
        private static void Discard(Object target)
        {
            if (!target) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        private void OnDestroy()
        {
            foreach (var asset in _generatedAssets)
                if (asset) Destroy(asset);
        }

        private IEnumerator SpawnHerds()
        {
            var network = GetComponent<NetworkManager>();
            // The lobby calls Generate before starting the host. A remote peer only builds the static world.
            yield return null;
            while (network.serverState == PurrNet.Transports.ConnectionState.Connecting)
                yield return null;
            if (!network.isServer)
                yield break;

            foreach (var spawn in _sheepSpawns)
                UnityProxy.Instantiate(sheep, spawn.position, spawn.rotation, gameObject.scene);
        }

        private void Sign(string label, Transform parent, Vector3 position, float yaw, float width)
        {
            Quaternion rotation = Quaternion.Euler(0, yaw, 0);
            var posts = Paint(new Color32(122, 91, 65, 255));
            foreach (int side in new[] { -1, 1 })
                Cube("Sign support", parent, position + rotation * new Vector3(side * (width * .5f + .5f), 2.65f, 0),
                    new Vector3(.33f, 5.3f, .33f), posts, rotation);
            Cube("Sign board", parent, position + Vector3.up * 5.1f, new Vector3(width + 1.2f, 1.3f, .25f),
                Paint(new Color32(61, 110, 104, 255)), rotation, false);
            RoadText(label, parent, position + rotation * new Vector3(0, 5.12f, -.24f), yaw, width, .95f,
                new Color32(255, 238, 199, 255));
        }

        private static TMP_FontAsset _atlasFont;

        private static TMP_Text RoadText(string text, Transform parent, Vector3 position, float yaw, float width, float height, Color color)
        {
            var root = new GameObject(text, typeof(RectTransform)).transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            var label = root.gameObject.AddComponent<TextMeshPro>();
            var theme = Resources.Load<MenuTheme>("DwarfMenuTheme");
            // The dynamic atlas must hold every glyph before the first sign is built: if it grows later, labels
            // built earlier keep stale glyph coordinates and lose letters ("SUNSET BI ACL").
            if (_atlasFont != theme.font)
            {
                _atlasFont = theme.font;
                theme.font.TryAddCharacters("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 !?<>/:.,'-+()&^#");
            }
            label.font = theme.font;
            label.text = text;
            label.alignment = TextAlignmentOptions.Center;
            label.color = color;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = .25f;
            label.fontSizeMax = 15f;
            label.rectTransform.sizeDelta = new Vector2(width, height);
            label.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            return label;
        }

        // Flat text lying on the ground, readable from above (parking bay numbers, road paint).
        private static void GroundText(string text, Transform parent, Vector3 position, float yaw, float width, Color color)
        {
            RoadText(text, parent, position + Vector3.up * .06f, yaw, width, width * .45f, color);
            var label = parent.GetChild(parent.childCount - 1);
            label.rotation = Quaternion.Euler(90f, yaw, 0f);
        }

        private Material Paint(Color color)
        {
            Color32 key = color;
            if (_materials.TryGetValue(key, out var material)) return material;
            material = new Material(baseMaterial) { color = key, enableInstancing = true };
            _materials.Add(key, material);
            _generatedAssets.Add(material);
            return material;
        }

        private static Transform NewObject(string name, Transform parent)
        {
            var result = new GameObject(name).transform;
            result.SetParent(parent, false);
            return result;
        }

        private static GameObject Cube(string name, Transform parent, Vector3 position, Vector3 scale,
            Material material, Quaternion rotation, bool solid = true)
        {
            var result = GameObject.CreatePrimitive(PrimitiveType.Cube);
            result.name = name;
            result.transform.SetParent(parent, false);
            result.transform.SetPositionAndRotation(position, rotation);
            result.transform.localScale = scale;
            var renderer = result.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            // Thin details do not need to draw into the shadow map.
            if (Mathf.Min(scale.x, Mathf.Min(scale.y, scale.z)) < .12f || !solid)
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (!solid) Discard(result.GetComponent<BoxCollider>());
            return result;
        }

        private GameObject Prop(GameObject prefab, Transform parent, Vector3 position, float yaw, float scale,
            bool solid = true, bool shadows = true)
        {
            if (!prefab) return null;
            // Imported models often carry a corrective rotation on their root: keep it under the requested heading.
            var rotation = Quaternion.Euler(0, yaw, 0) * prefab.transform.localRotation;
            var instance = (GameObject)UnityProxy.InstantiateDirectly(prefab);
            instance.transform.SetParent(parent, false);
            instance.transform.SetPositionAndRotation(position, rotation);
            instance.transform.localScale = prefab.transform.localScale * scale;
            if (!solid)
                foreach (var collider in instance.GetComponentsInChildren<Collider>())
                    Discard(collider);
            foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>())
            {
                if (!shadows) renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var adapted = AdaptPropMaterial(materials[i]);
                    if (adapted == materials[i]) continue;
                    materials[i] = adapted;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
            return instance;
        }

        // Lays a run of fence pieces end to end along a course line, each one following the ground and the curve.
        // The prefab's long side is measured, so pieces modelled along X or along Z both line up.
        private void FenceLine(JourneyRoute.Section section, Transform parent, GameObject prefab, System.Func<float, float> offsetAt,
            float from, float to, float scale = 1f)
        {
            if (!prefab || !TryLocalBounds(prefab, out var bounds)) return;
            bool alongX = bounds.size.x >= bounds.size.z;
            float length = (alongX ? bounds.size.x : bounds.size.z) * scale;
            if (length < .4f) return;
            int count = Mathf.Max(1, Mathf.FloorToInt((to - from) / (length * .97f)));
            float step = (to - from) / count;
            Vector3 middle = new Vector3(bounds.center.x, 0f, bounds.center.z) * scale;
            for (int i = 0; i < count; i++)
            {
                float z0 = from + i * step, z1 = z0 + step;
                var a = Point(section, offsetAt(z0), z0);
                var b = Point(section, offsetAt(z1), z1);
                float yaw = Quaternion.LookRotation(Flat(b - a)).eulerAngles.y + (alongX ? 90f : 0f);
                var piece = Prop(prefab, parent, (a + b) * .5f - Quaternion.Euler(0f, yaw, 0f) * middle, yaw, scale);
                if (piece) Settle(section, piece, .06f);
            }
        }

        // Keeps a primitive's collider but hides it: the props placed around it are the visible part.
        private static void Conceal(GameObject primitive)
        {
            if (!primitive) return;
            Discard(primitive.GetComponent<MeshRenderer>());
            Discard(primitive.GetComponent<MeshFilter>());
        }

        // A horizontal log: cylinder visual, optionally with mossy rings.
        private GameObject Log(string name, Transform parent, Vector3 center, Quaternion heading, float length, float radius,
            Material bark, bool solid)
        {
            var log = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            log.name = name;
            log.transform.SetParent(parent, false);
            log.transform.SetPositionAndRotation(center, heading * Quaternion.Euler(0f, 0f, 90f));
            log.transform.localScale = new Vector3(radius * 2f, length * .5f, radius * 2f);
            log.GetComponent<Renderer>().sharedMaterial = bark;
            Discard(log.GetComponent<Collider>());
            if (solid)
            {
                var hull = log.AddComponent<MeshCollider>();
                hull.sharedMesh = log.GetComponent<MeshFilter>().sharedMesh;
                hull.convex = true;
            }
            return log;
        }

        // Places a prop on the terrain and lowers it until no corner of its footprint hangs in the air.
        private GameObject Grounded(JourneyRoute.Section section, GameObject prefab, Transform parent, float offset, float z,
            float yaw, float scale, bool solid = true, bool shadows = true, float bury = .08f)
        {
            var at = Point(section, offset, z);
            var instance = Prop(prefab, parent, at, yaw, scale, solid, shadows);
            if (!instance) return null;
            Settle(section, instance, bury);
            return instance;
        }

        private void Settle(JourneyRoute.Section section, GameObject instance, float bury)
        {
            if (!TryGetBounds(instance, out var bounds)) return;
            Vector3 extents = bounds.extents * .85f;
            float lowest = float.MaxValue;
            for (int corner = 0; corner < 5; corner++)
            {
                Vector3 sample = bounds.center + corner switch
                {
                    0 => new Vector3(-extents.x, 0f, -extents.z),
                    1 => new Vector3(extents.x, 0f, -extents.z),
                    2 => new Vector3(-extents.x, 0f, extents.z),
                    3 => new Vector3(extents.x, 0f, extents.z),
                    _ => Vector3.zero
                };
                lowest = Mathf.Min(lowest, GroundHeight(section, sample));
            }
            instance.transform.position += Vector3.up * (lowest - bounds.min.y - bury);
        }

        // Terrain height under a world position, read from the analytic height field rather than physics.
        private float GroundHeight(JourneyRoute.Section section, Vector3 world)
        {
            Vector2 course = _route.CoursePosition(world);
            return Elevation(section, course.x - section.Center(course.y), course.y, out _);
        }

        // How far the ground falls away within a radius: props sink by this much so slopes never show a gap.
        private float SlopeDrop(JourneyRoute.Section section, float offset, float z, float radius, float height)
        {
            float lowest = height;
            lowest = Mathf.Min(lowest, Elevation(section, offset + radius, z, out _));
            lowest = Mathf.Min(lowest, Elevation(section, offset - radius, z, out _));
            lowest = Mathf.Min(lowest, Elevation(section, offset, z + radius, out _));
            lowest = Mathf.Min(lowest, Elevation(section, offset, z - radius, out _));
            return height - lowest;
        }

        private bool TryGetBounds(GameObject instance, out Bounds bounds)
        {
            bounds = default;
            instance.GetComponentsInChildren(_rendererBuffer);
            bool found = false;
            foreach (var renderer in _rendererBuffer)
            {
                if (renderer is not MeshRenderer and not SkinnedMeshRenderer) continue;
                if (!found) bounds = renderer.bounds;
                else bounds.Encapsulate(renderer.bounds);
                found = true;
            }
            return found;
        }

        // Trees ship with detailed mesh colliders for their crowns; a trunk capsule is all a car needs.
        private static void TrunkCollider(GameObject tree, bool solid)
        {
            if (!tree) return;
            foreach (var collider in tree.GetComponentsInChildren<Collider>())
                Discard(collider);
            if (!solid) return;
            var trunk = tree.AddComponent<CapsuleCollider>();
            trunk.radius = .34f;
            trunk.height = 5f;
            trunk.center = new Vector3(0f, 2.5f, 0f);
        }

        // Static props without colliders (or with expensive concave ones) get a simple box from their bounds.
        private UnityEngine.BoxCollider BoxCollider(GameObject instance, float shrink = .9f)
        {
            if (!instance) return null;
            foreach (var collider in instance.GetComponentsInChildren<Collider>())
                Discard(collider);
            var rotation = instance.transform.rotation;
            instance.transform.rotation = Quaternion.identity;
            bool found = TryGetBounds(instance, out var bounds);
            instance.transform.rotation = rotation;
            if (!found) return null;
            var box = instance.AddComponent<UnityEngine.BoxCollider>();
            var scale = instance.transform.lossyScale;
            Vector3 center = bounds.center - instance.transform.position;
            box.center = new Vector3(center.x / scale.x, center.y / scale.y, center.z / scale.z);
            box.size = new Vector3(bounds.size.x / scale.x * shrink, bounds.size.y / scale.y, bounds.size.z / scale.z * shrink);
            return box;
        }

        private Material AdaptPropMaterial(Material source)
        {
            if (!source) return null;
            if (_propMaterials.TryGetValue(source, out var adapted)) return adapted;

            string shader = source.shader.name;
            bool vegetation = shader.StartsWith("Polytope Studio/PT_Vegetation_", System.StringComparison.Ordinal);
            if (!vegetation && shader != "Standard")
            {
                _propMaterials.Add(source, source);
                return source;
            }

            // The procedural scene uses these legacy models alongside URP-native props.
            adapted = new Material(baseMaterial) { name = source.name + " (Journey)", enableInstancing = true };
            if (vegetation)
                adapted.mainTexture = source.GetTexture("_BaseTexture");
            else
            {
                adapted.color = source.color;
                adapted.mainTexture = source.mainTexture;
                adapted.mainTextureScale = source.mainTextureScale;
                adapted.mainTextureOffset = source.mainTextureOffset;
            }
            if (shader == "Polytope Studio/PT_Vegetation_Foliage_Shader")
            {
                adapted.SetFloat("_Cull", 0f);
                adapted.SetFloat("_AlphaClip", 1f);
                adapted.SetFloat("_Cutoff", source.GetFloat("_MaskClipValue"));
                adapted.EnableKeyword("_ALPHATEST_ON");
            }
            _generatedAssets.Add(adapted);
            _propMaterials.Add(source, adapted);
            return adapted;
        }

        private static GameObject Pick(GameObject[] choices, ref JourneyRandom random) =>
            choices == null || choices.Length == 0 ? null : choices[random.Range(0, choices.Length)];

        private static GameObject PickOr(GameObject[] choices, GameObject fallback, ref JourneyRandom random) =>
            Pick(choices, ref random) ?? fallback;

        // Emissive material for lanterns, runes, fireflies and glowing mushrooms.
        private Material Glow(Color color, float intensity = 2.4f)
        {
            Color32 key = color;
            key.a = (byte)Mathf.Clamp(Mathf.RoundToInt(intensity * 20f), 0, 255);
            if (_glows.TryGetValue(key, out var material)) return material;
            material = new Material(baseMaterial) { name = "Journey glow", color = color, enableInstancing = true };
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", color * intensity);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            if (material.HasProperty("_Cull")) material.SetFloat("_Cull", 0f);
            _glows.Add(key, material);
            _generatedAssets.Add(material);
            return material;
        }

        private static void AddQuad(List<int> triangles, int nearLeft, int farLeft, int nearRight, int farRight)
        {
            triangles.Add(nearLeft);
            triangles.Add(farLeft);
            triangles.Add(nearRight);
            triangles.Add(nearRight);
            triangles.Add(farLeft);
            triangles.Add(farRight);
        }
    }
}
