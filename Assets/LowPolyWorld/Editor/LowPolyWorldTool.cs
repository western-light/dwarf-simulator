using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    public sealed class LowPolyWorldTool : EditorWindow
    {
        private Vector2 scroll;

        [MenuItem("Tools/Dwarf Simulator/Low Poly World Builder")]
        public static void Open()
        {
            var window = GetWindow<LowPolyWorldTool>("Low Poly World");
            window.minSize = new Vector2(390f, 470f);
        }

        [MenuItem("Tools/Dwarf Simulator/Low Poly/Convertir le Terrain selectionne")]
        private static void ConvertSelectedMenu()
        {
            CreateTerrainMeshFromSelection();
        }

        [MenuItem("GameObject/Dwarf Simulator/Low Poly Road/City", false, 10)]
        private static void CreateCityRoadMenu()
        {
            CreateRoad(LowPolyRoadStyle.City);
        }

        [MenuItem("GameObject/Dwarf Simulator/Low Poly Road/Dirt", false, 11)]
        private static void CreateDirtRoadMenu()
        {
            CreateRoad(LowPolyRoadStyle.Dirt);
        }

        [MenuItem("GameObject/Dwarf Simulator/Low Poly Road/Mountain", false, 12)]
        private static void CreateMountainRoadMenu()
        {
            CreateRoad(LowPolyRoadStyle.Mountain);
        }

        [MenuItem("GameObject/Dwarf Simulator/Low Poly Road/Fissuree", false, 13)]
        private static void CreateCrackedRoadMenu() => CreateRoad(LowPolyRoadStyle.Cracked);

        [MenuItem("GameObject/Dwarf Simulator/Low Poly Road/Neige", false, 14)]
        private static void CreateSnowRoadMenu() => CreateRoad(LowPolyRoadStyle.Snow);

        [MenuItem("GameObject/Dwarf Simulator/Low Poly Field/Champ laboure", false, 20)]
        private static void CreateBareFieldMenu() => CreateField(false);

        [MenuItem("GameObject/Dwarf Simulator/Low Poly Field/Champ de mais", false, 21)]
        private static void CreateCornFieldMenu() => CreateField(true);

        private void OnGUI()
        {
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.Space(10f);
            GUILayout.Label("Low Poly World Builder", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Sculpte et peins ton Terrain Unity : le mesh low-poly suit les modifications en direct. " +
                "Les couches peintes deviennent des couleurs par facette.", MessageType.Info);

            EditorGUILayout.Space(8f);
            GUILayout.Label("1. Terrain", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Selectionne un objet Terrain dans la Hierarchy puis genere le rendu low-poly.", EditorStyles.wordWrappedLabel);
            if (GUILayout.Button("Convertir le Terrain selectionne", GUILayout.Height(34f)))
            {
                CreateTerrainMeshFromSelection();
            }

            EditorGUILayout.Space(12f);
            GUILayout.Label("2. Routes", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Chaque route utilise les Splines de Unity et se cale sur le terrain à la génération.",
                EditorStyles.wordWrappedLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Ville", GUILayout.Height(32f)))
            {
                CreateRoad(LowPolyRoadStyle.City);
            }
            if (GUILayout.Button("Terre", GUILayout.Height(32f)))
            {
                CreateRoad(LowPolyRoadStyle.Dirt);
            }
            if (GUILayout.Button("Montagne", GUILayout.Height(32f)))
            {
                CreateRoad(LowPolyRoadStyle.Mountain);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Fissurée", GUILayout.Height(32f)))
                CreateRoad(LowPolyRoadStyle.Cracked);
            if (GUILayout.Button("Neige", GUILayout.Height(32f)))
                CreateRoad(LowPolyRoadStyle.Snow);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(12f);
            GUILayout.Label("3. Champs au contour libre", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Dessine une parcelle qui suit le relief, puis choisis un sol laboure seul ou des rangees de mais.",
                EditorStyles.wordWrappedLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Champ laboure", GUILayout.Height(32f)))
                CreateField(false);
            if (GUILayout.Button("Champ de mais", GUILayout.Height(32f)))
                CreateField(true);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(12f);
            GUILayout.Label("4. Peinture manuelle", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Selectionne LP Terrain Mesh puis active Peindre dans la Scene pour tracer chemins, terre, herbe, roche ou neige sans modifier le relief.",
                EditorStyles.wordWrappedLabel);

            EditorGUILayout.Space(12f);
            GUILayout.Label("Reglages conseilles", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Terrain : Resolution 65 pour une grande carte, 129 pour des facettes plus fines.\n" +
                "Rock slope : 35-45 degres. Snow height : 0.68-0.78.\n" +
                "Route de falaise : augmente Maximum Fill Depth et garde Generate Embankment actif.\n" +
                "Modifie le tracé avec l’outil Splines de Unity, puis clique sur Régénérer la route.",
                MessageType.None);

            EditorGUILayout.Space(12f);
            if (GUILayout.Button("Creer / reparer le materiau partage"))
            {
                Material material = LowPolyWorldMeshBuilder.EnsureMaterial();
                Selection.activeObject = material;
            }

            EditorGUILayout.EndScrollView();
        }

        internal static LowPolyTerrainMesh CreateTerrainMeshFromSelection()
        {
            Terrain terrain = FindSelectedTerrain();
            if (terrain == null)
            {
                EditorUtility.DisplayDialog("Low Poly World", "Selectionne d'abord un Terrain Unity dans la Hierarchy.", "OK");
                return null;
            }

            LowPolyTerrainMesh target = null;
            LowPolyTerrainMesh[] candidates = terrain.GetComponentsInChildren<LowPolyTerrainMesh>(true);
            foreach (LowPolyTerrainMesh candidate in candidates)
            {
                if (candidate.sourceTerrain == terrain)
                {
                    target = candidate;
                    break;
                }
            }

            if (target == null)
            {
                var generated = new GameObject("LP Terrain Mesh");
                Undo.RegisterCreatedObjectUndo(generated, "Creer le terrain low poly");
                generated.transform.SetParent(terrain.transform, false);
                target = Undo.AddComponent<LowPolyTerrainMesh>(generated);
                target.sourceTerrain = terrain;
            }

            LowPolyTerrainLiveSync.Regenerate(target);
            Selection.activeGameObject = target.gameObject;
            SceneView.FrameLastActiveSceneView();
            return target;
        }

        internal static LowPolyRoad CreateRoad(LowPolyRoadStyle style)
        {
            Terrain terrain = FindSelectedTerrain();
            Vector3 origin;
            if (terrain != null && terrain.terrainData != null)
            {
                Vector3 size = terrain.terrainData.size;
                origin = terrain.transform.position + new Vector3(size.x * 0.5f, 0f, size.z * 0.5f);
                origin.y = terrain.SampleHeight(origin) + terrain.transform.position.y;
            }
            else if (Selection.activeTransform != null)
            {
                origin = Selection.activeTransform.position;
            }
            else
            {
                origin = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            }

            var root = new GameObject("LP Road " + style);
            if (terrain != null)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, terrain.gameObject.scene);
            Undo.RegisterCreatedObjectUndo(root, "Creer une route low poly");
            root.transform.position = origin;
            LowPolyRoad road = Undo.AddComponent<LowPolyRoad>(root);
            if (terrain != null) Undo.SetTransformParent(root.transform, terrain.transform, "Lier la route au terrain");
            road.style = style;
            road.terrainSource = terrain;
            road.ApplyStylePreset();

            float length = terrain != null && terrain.terrainData != null
                ? Mathf.Min(12f, terrain.terrainData.size.z * 0.25f) : 12f;
            var container = root.GetComponent<SplineContainer>();
            var spline = new Spline();
            spline.Add(new BezierKnot(Vector3.back * length), TangentMode.AutoSmooth);
            spline.Add(new BezierKnot(Vector3.zero), TangentMode.AutoSmooth);
            spline.Add(new BezierKnot(Vector3.forward * length), TangentMode.AutoSmooth);
            container.Splines = new[] { spline };
            if (!LowPolyWorldMeshBuilder.TryBuildRoad(road, out string message))
                Debug.LogWarning(message, road);
            Selection.activeGameObject = root;
            SceneView.FrameLastActiveSceneView();
            return road;
        }



        internal static LowPolyField CreateField(bool corn, bool draw = true)
        {
            Terrain terrain = FindSelectedTerrain();
            Vector3 origin = Selection.activeTransform != null ? Selection.activeTransform.position :
                SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            if (terrain != null && terrain.terrainData != null)
            {
                Vector3 size = terrain.terrainData.size;
                origin = terrain.transform.position + new Vector3(size.x * 0.5f, 0, size.z * 0.5f);
                origin.y = terrain.SampleHeight(origin) + terrain.transform.position.y;
            }
            var root = new GameObject(corn ? "LP Champ de mais" : "LP Champ laboure");
            if (terrain != null)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, terrain.gameObject.scene);
            root.transform.position = origin;
            Undo.RegisterCreatedObjectUndo(root, "Creer un champ low-poly");
            if (terrain != null)
                Undo.SetTransformParent(root.transform, terrain.transform, "Creer un champ low-poly");
            LowPolyField field = Undo.AddComponent<LowPolyField>(root);
            field.terrainSource = terrain;
            field.plantCorn = corn;
            if (draw)
            {
                field.boundary.Clear();
                LowPolyFieldDrawing.Begin(field, true);
                return field;
            }
            if (terrain != null && terrain.terrainData != null)
            {
                float scale = Mathf.Min(1f, Mathf.Min(terrain.terrainData.size.x, terrain.terrainData.size.z) / 40f);
                for (int i = 0; i < field.boundary.Count; i++)
                    field.boundary[i] *= scale;
            }
            LowPolyFieldLiveSync.Build(field);
            Selection.activeGameObject = root;
            SceneView.FrameLastActiveSceneView();
            return field;
        }

        private static Terrain FindSelectedTerrain()
        {
            if (Selection.activeGameObject == null)
            {
                return null;
            }

            Terrain terrain = Selection.activeGameObject.GetComponent<Terrain>();
            if (terrain != null)
            {
                return terrain;
            }

            LowPolyTerrainMesh lowPoly = Selection.activeGameObject.GetComponentInParent<LowPolyTerrainMesh>();
            if (lowPoly != null)
            {
                return lowPoly.sourceTerrain;
            }

            LowPolyRoad road = Selection.activeGameObject.GetComponentInParent<LowPolyRoad>();
            if (road != null)
                return road.terrainSource;
            LowPolyField field = Selection.activeGameObject.GetComponentInParent<LowPolyField>();
            return field != null ? field.terrainSource : null;
        }
    }

    [CustomEditor(typeof(LowPolyTerrainMesh))]
    internal sealed class LowPolyTerrainMeshEditor : UnityEditor.Editor
    {
        private bool paintMode;
        private bool painting;
        private Vector3 requestedTerrainSize;
        private Vector3 lastPaintWorld = new Vector3(float.PositiveInfinity, 0f, 0f);

        private void OnEnable()
        {
            var terrainMesh = (LowPolyTerrainMesh)target;
            if (terrainMesh.paintStrokes == null)
            {
                terrainMesh.paintStrokes = new System.Collections.Generic.List<LowPolyPaintStroke>();
            }
            if (terrainMesh.sourceTerrain != null && terrainMesh.sourceTerrain.terrainData != null)
            {
                requestedTerrainSize = terrainMesh.sourceTerrain.terrainData.size;
            }
        }

        public override void OnInspectorGUI()
        {
            bool changed = DrawDefaultInspector();
            var terrainMesh = (LowPolyTerrainMesh)target;
            if (changed)
                LowPolyTerrainLiveSync.Queue(terrainMesh);

            if (terrainMesh.sourceTerrain != null && terrainMesh.sourceTerrain.terrainData != null)
            {
                EditorGUILayout.Space(8f);
                GUILayout.Label("Taille physique de la carte", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(
                    "La conversion garde la taille et la position du Terrain source. Resolution regle la finesse du relief. " +
                    "Une petite bosse peut disparaitre si les facettes sont trop grandes.",
                    MessageType.Info);
                TerrainData sourceData = terrainMesh.sourceTerrain.terrainData;
                float cells = Mathf.Max(1, terrainMesh.resolution - 1);
                EditorGUILayout.LabelField("Cellule de base (avant details locaux)",
                    $"{sourceData.size.x / cells:0.##} x {sourceData.size.z / cells:0.##} m");
                if (GUILayout.Button("Mieux suivre le relief du Terrain source"))
                {
                    Undo.RecordObject(terrainMesh, "Affiner le terrain low-poly");
                    terrainMesh.adaptiveDetail = true;
                    terrainMesh.detailResolution = Mathf.Min(sourceData.heightmapResolution, 1025);
                    terrainMesh.heightError = 0.05f;
                    terrainMesh.vertexJitter = 0f;
                    LowPolyTerrainLiveSync.Regenerate(terrainMesh);
                }
                requestedTerrainSize = EditorGUILayout.Vector3Field("Largeur / Hauteur / Longueur", requestedTerrainSize);
                if (GUILayout.Button("Appliquer cette taille et regenerer"))
                {
                    TerrainData data = terrainMesh.sourceTerrain.terrainData;
                    Undo.RecordObject(data, "Changer la taille du Terrain");
                    data.size = new Vector3(
                        Mathf.Max(1f, requestedTerrainSize.x),
                        Mathf.Max(1f, requestedTerrainSize.y),
                        Mathf.Max(1f, requestedTerrainSize.z));
                    EditorUtility.SetDirty(data);
                    LowPolyTerrainLiveSync.Regenerate(terrainMesh);
                }
            }

            LowPolyTerrainLiveSync.DrawStatus(terrainMesh);
            EditorGUILayout.Space(8f);
            GUILayout.Label("Peinture manuelle", EditorStyles.boldLabel);
            paintMode = GUILayout.Toggle(paintMode, paintMode ? "Quitter le mode peinture" : "Peindre dans la Scene",
                "Button", GUILayout.Height(30f));
            if (paintMode)
            {
                EditorGUILayout.HelpBox(
                    "Clic gauche et glisse sur le terrain. Alt + souris continue de controler la camera. La peinture ne modifie pas les hauteurs.",
                    MessageType.Info);
                SceneView.RepaintAll();
            }

            if (terrainMesh.paintStrokes.Count > 0 && GUILayout.Button("Effacer toute la peinture manuelle"))
            {
                Undo.RecordObject(terrainMesh, "Effacer la peinture low poly");
                terrainMesh.paintStrokes.Clear();
                LowPolyTerrainLiveSync.Regenerate(terrainMesh);
            }

            EditorGUILayout.Space(8f);
            if (GUILayout.Button("Regenerer le terrain low-poly", GUILayout.Height(32f)))
            {
                LowPolyTerrainLiveSync.Regenerate(terrainMesh);
            }
            EditorGUILayout.HelpBox(
                "Live Sync met a jour le relief et la peinture pendant les coups de pinceau Unity. " +
                "Use Source Painting reprend les couleurs des textures peintes, avec un rendu uni par facette. " +
                "La peinture manuelle low-poly reste prioritaire.", MessageType.Info);
            if (GUILayout.Button("Sculpter / peindre le Terrain avec l'apercu low-poly"))
            {
                if (terrainMesh.sourceTerrain != null)
                {
                    LowPolyTerrainTrees.SetPreview(terrainMesh, false, editingSource: true);
                    Selection.activeGameObject = terrainMesh.sourceTerrain.gameObject;
                    SceneView.RepaintAll();
                }
            }
            if (GUILayout.Button("Selectionner le Terrain pour planter des arbres"))
            {
                if (terrainMesh.sourceTerrain != null)
                {
                    LowPolyTerrainTrees.SetPreview(terrainMesh, false, editingSource: true);
                    Selection.activeGameObject = terrainMesh.sourceTerrain.gameObject;
                    SceneView.RepaintAll();
                }
            }
            EditorGUILayout.HelpBox("Utilise l'onglet Arbres du Terrain Unity. Les ajouts et suppressions sont repris automatiquement sur le low-poly.", MessageType.Info);
            if (GUILayout.Button("Afficher et selectionner le Terrain source"))
            {
                if (terrainMesh.sourceTerrain != null)
                {
                    LowPolyTerrainTrees.SetPreview(terrainMesh, true);
                    Selection.activeGameObject = terrainMesh.sourceTerrain.gameObject;
                    SceneView.RepaintAll();
                }
            }
        }

        private void OnSceneGUI()
        {
            if (!paintMode)
            {
                return;
            }

            var terrainMesh = (LowPolyTerrainMesh)target;
            Event current = Event.current;
            if (current.rawType == EventType.MouseUp)
            {
                painting = false;
            }
            Ray ray = HandleUtility.GUIPointToWorldRay(current.mousePosition);
            if (!TryPaintRaycast(terrainMesh, ray, out RaycastHit hit))
            {
                return;
            }

            Handles.color = new Color(1f, 0.65f, 0.12f, 0.9f);
            Handles.DrawWireDisc(hit.point, hit.normal, terrainMesh.brushRadius);
            Handles.color = new Color(1f, 0.65f, 0.12f, 0.18f);
            Handles.DrawSolidDisc(hit.point, hit.normal, terrainMesh.brushRadius * terrainMesh.brushHardness);

            if (current.type == EventType.Layout)
            {
                HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            }

            if (current.alt || current.button != 0)
            {
                return;
            }

            if (current.type == EventType.MouseDown)
            {
                painting = true;
                lastPaintWorld = new Vector3(float.PositiveInfinity, 0f, 0f);
                Undo.RecordObject(terrainMesh, "Peindre le terrain low poly");
                if (terrainMesh.meshFilter != null && terrainMesh.meshFilter.sharedMesh != null)
                {
                    Undo.RecordObject(terrainMesh.meshFilter.sharedMesh, "Peindre le terrain low poly");
                }
                PaintAt(terrainMesh, hit.point);
                current.Use();
            }
            else if (current.type == EventType.MouseDrag && painting)
            {
                float spacing = Mathf.Max(0.25f, terrainMesh.brushRadius * 0.2f);
                if (Vector3.Distance(lastPaintWorld, hit.point) >= spacing)
                {
                    PaintAt(terrainMesh, hit.point);
                }
                current.Use();
            }
            else if (current.rawType == EventType.MouseUp && painting)
            {
                painting = false;
                EditorUtility.SetDirty(terrainMesh);
                current.Use();
            }
        }

        private static bool TryPaintRaycast(LowPolyTerrainMesh terrainMesh, Ray ray, out RaycastHit hit)
        {
            if (terrainMesh.sourceTerrain != null)
            {
                TerrainCollider terrainCollider = terrainMesh.sourceTerrain.GetComponent<TerrainCollider>();
                if (terrainCollider != null && terrainCollider.enabled && terrainCollider.Raycast(ray, out hit, 100000f))
                {
                    return true;
                }
            }

            if (terrainMesh.meshCollider != null && terrainMesh.meshCollider.enabled &&
                terrainMesh.meshCollider.Raycast(ray, out hit, 100000f))
            {
                return true;
            }

            hit = default;
            return false;
        }

        private void PaintAt(LowPolyTerrainMesh terrainMesh, Vector3 worldPoint)
        {
            Vector3 local = terrainMesh.transform.InverseTransformPoint(worldPoint);
            var stroke = new LowPolyPaintStroke
            {
                localPosition = new Vector2(local.x, local.z),
                radius = terrainMesh.brushRadius,
                opacity = terrainMesh.brushOpacity,
                hardness = terrainMesh.brushHardness,
                layer = terrainMesh.paintLayer
            };
            terrainMesh.paintStrokes.Add(stroke);
            LowPolyWorldMeshBuilder.PaintTerrain(terrainMesh, stroke);
            lastPaintWorld = worldPoint;
            SceneView.RepaintAll();
        }
    }

    [CustomEditor(typeof(LowPolyRoad))]
    internal sealed class LowPolyRoadEditor : UnityEditor.Editor
    {
        private string buildMessage;
        private MessageType buildMessageType;

        public override void OnInspectorGUI()
        {
            var road = (LowPolyRoad)target;
            var previousStyle = road.style;
            if (DrawDefaultInspector())
            {
                if (road.style != previousStyle)
                {
                    Undo.RecordObject(road, "Appliquer le style de route");
                    road.ApplyStylePreset();
                    EditorUtility.SetDirty(road);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(road);
                }
                buildMessage = null;
                LowPolyRoadLiveSync.Queue(road);
            }

            var container = road.GetComponent<SplineContainer>();
            EditorGUILayout.Space();
            int paths = 0;
            if (container != null)
                foreach (Spline spline in container.Splines)
                    if (spline != null && spline.Count >= 2)
                        paths++;
            if (paths > 1)
                EditorGUILayout.LabelField("Tracés à générer", paths.ToString());
            if (paths == 0 && road.HasLegacySpline)
                EditorGUILayout.HelpBox("La prochaine génération convertira l’ancien tracé en spline Unity si le conteneur est vide.", MessageType.Info);
            else if (paths == 0)
                EditorGUILayout.HelpBox("Dessine au moins deux nœuds avec l’outil Splines de Unity sur cet objet.", MessageType.Info);

            if (GUILayout.Button("Réappliquer les dimensions du style"))
            {
                Undo.RecordObject(road, "Réappliquer les dimensions du style");
                road.ApplyStylePreset();
                EditorUtility.SetDirty(road);
                PrefabUtility.RecordPrefabInstancePropertyModifications(road);
                buildMessage = null;
            }

            if (GUILayout.Button("Régénérer la route", GUILayout.Height(32f)))
            {
                bool success = LowPolyWorldMeshBuilder.TryBuildRoad(road, out buildMessage);
                buildMessageType = success ? MessageType.Info : MessageType.Error;
                SceneView.RepaintAll();
            }

            if (!string.IsNullOrEmpty(buildMessage))
                EditorGUILayout.HelpBox(buildMessage, buildMessageType);
            else if (!string.IsNullOrEmpty(LowPolyRoadLiveSync.Message(road)))
                EditorGUILayout.HelpBox(LowPolyRoadLiveSync.Message(road), MessageType.Info);
            EditorGUILayout.HelpBox("Live Sync recale la route apres la sculpture du terrain. Snap Spline To Terrain place ses noeuds sur le sol. " +
                "Desactive Follow Terrain pour conserver un pont ou des hauteurs libres.", MessageType.Info);
        }
    }
}
