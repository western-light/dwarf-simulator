using UnityEditor;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    [CustomEditor(typeof(LowPolyField))]
    internal sealed class LowPolyFieldEditor : UnityEditor.Editor
    {
        private bool editBoundary = true;
        private int selectedPoint;

        public override void OnInspectorGUI()
        {
            var field = (LowPolyField)target;
            if (DrawDefaultInspector())
                LowPolyFieldLiveSync.Queue(field);
            EditorGUILayout.Space(8);
            if (LowPolyFieldDrawing.IsDrawing(field))
            {
                LowPolyFieldDrawing.DrawControls();
                return;
            }
            if (GUILayout.Button("Dessiner un nouveau contour par clics", GUILayout.Height(30)))
                LowPolyFieldDrawing.Begin(field);
            EditorGUILayout.LabelField("Contour libre", EditorStyles.boldLabel);
            editBoundary = GUILayout.Toggle(editBoundary, "Modifier le contour dans la Scene", "Button");
            EditorGUILayout.HelpBox(
                "Clique un point puis deplace sa poignee. Maj + clic sur le terrain ajoute un point au bord le plus proche. " +
                "Le contour peut former des creux ; ses bords doivent rester sans croisement.", MessageType.Info);
            int count = field.boundary != null ? field.boundary.Count : 0;
            if (count > 0)
            {
                selectedPoint = EditorGUILayout.IntSlider("Point selectionne", selectedPoint, 0, count - 1);
                using (new EditorGUI.DisabledScope(count <= 3))
                    if (GUILayout.Button("Supprimer ce point"))
                    {
                        Undo.RecordObject(field, "Supprimer un point du champ");
                        field.boundary.RemoveAt(selectedPoint);
                        selectedPoint = Mathf.Clamp(selectedPoint, 0, field.boundary.Count - 1);
                        Changed(field);
                    }
            }
            if (GUILayout.Button("Regenerer le champ", GUILayout.Height(30)))
            {
                LowPolyFieldLiveSync.Build(field);
                SceneView.RepaintAll();
            }
            EditorGUILayout.LabelField("Plants generes", field.generatedPlantCount.ToString());
            string message = LowPolyFieldLiveSync.Message(field);
            if (!string.IsNullOrEmpty(message))
                EditorGUILayout.HelpBox(message, MessageType.Info);
        }

        private void OnSceneGUI()
        {
            var field = (LowPolyField)target;
            if (LowPolyFieldDrawing.IsActive || !editBoundary || field.boundary == null || field.boundary.Count == 0)
                return;
            var boundary = LowPolyFieldBuilder.WorldBoundary(field);
            var ground = new LowPolyFieldGround(field, boundary);
            Handles.color = new Color(1f, 0.8f, 0.2f, 1f);
            for (int i = 0; i < field.boundary.Count; i++)
            {
                Vector3 point = Project(ground, field.transform.TransformPoint(field.boundary[i]));
                Vector3 next = Project(ground, field.transform.TransformPoint(field.boundary[(i + 1) % field.boundary.Count]));
                // Follow the ground along the border, including across coarse terrain facets.
                Vector3 previous = point;
                int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(point, next)), 1, 128);
                for (int step = 1; step <= steps; step++)
                {
                    Vector3 sample = Project(ground, Vector3.Lerp(point, next, step / (float)steps));
                    Handles.DrawLine(previous, sample);
                    previous = sample;
                }
                float size = HandleUtility.GetHandleSize(point) * 0.075f;
                if (Handles.Button(point, Quaternion.identity, size, size, Handles.DotHandleCap))
                {
                    selectedPoint = i;
                    Repaint();
                }
                Handles.Label(point + Vector3.up * size * 2, i.ToString());
            }
            selectedPoint = Mathf.Clamp(selectedPoint, 0, field.boundary.Count - 1);
            Vector3 current = Project(ground, field.transform.TransformPoint(field.boundary[selectedPoint]));
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.PositionHandle(current, Quaternion.identity);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(field, "Deplacer le contour du champ");
                field.boundary[selectedPoint] = field.transform.InverseTransformPoint(Project(ground, moved));
                Changed(field);
            }
            Event evt = Event.current;
            if (!evt.shift || evt.alt || evt.button != 0)
                return;
            int control = GUIUtility.GetControlID(FocusType.Passive);
            if (evt.type == EventType.Layout)
                HandleUtility.AddDefaultControl(control);
            if (evt.type != EventType.MouseDown || field.boundary.Count >= 128 || ground.Source == null)
                return;
            Ray ray = HandleUtility.GUIPointToWorldRay(evt.mousePosition);
            if (!TryGroundHit(ground.Source, ray, out RaycastHit hit))
                return;
            Vector2 pointXZ = LowPolyFieldGeometry.XZ(hit.point);
            int edge = 0;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < boundary.Count; i++)
            {
                float candidate = LowPolyFieldGeometry.DistanceToSegment(pointXZ, boundary[i], boundary[(i + 1) % boundary.Count]);
                if (candidate >= distance)
                    continue;
                distance = candidate;
                edge = i;
            }
            Undo.RecordObject(field, "Ajouter un point au champ");
            selectedPoint = edge + 1;
            field.boundary.Insert(selectedPoint, field.transform.InverseTransformPoint(Project(ground, hit.point)));
            Changed(field);
            evt.Use();
        }

        internal static bool TryGroundHit(Terrain source, Ray ray, out RaycastHit hit)
        {
            TerrainCollider collider = source.GetComponent<TerrainCollider>();
            if (collider != null && collider.enabled && collider.Raycast(ray, out hit, 100000f))
                return true;
            foreach (LowPolyTerrainMesh terrain in Resources.FindObjectsOfTypeAll<LowPolyTerrainMesh>())
            {
                if (terrain.sourceTerrain != source || !terrain.isActiveAndEnabled)
                    continue;
                terrain.CacheComponents();
                if (terrain.meshCollider.enabled && terrain.meshCollider.Raycast(ray, out hit, 100000f))
                    return true;
            }
            hit = default;
            return false;
        }

        private static Vector3 Project(LowPolyFieldGround ground, Vector3 point)
        {
            if (ground.Sample(point, out float height))
                point.y = height + 0.05f;
            return point;
        }

        private static void Changed(LowPolyField field)
        {
            EditorUtility.SetDirty(field);
            PrefabUtility.RecordPrefabInstancePropertyModifications(field);
            LowPolyFieldLiveSync.Queue(field);
            SceneView.RepaintAll();
        }
    }
}
