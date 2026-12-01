using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    [InitializeOnLoad]
    internal static class LowPolyFieldDrawing
    {
        private static LowPolyField active;
        private static bool newField;
        private static readonly List<Vector3> Points = new List<Vector3>();
        private static string message;
        private static Terrain previousTerrain;
        private static Tool previousTool;
        private static bool ownsTool;
        internal static bool IsActive => active != null;
        internal static bool IsDrawing(LowPolyField field) => active != null && active == field;

        static LowPolyFieldDrawing()
        {
            SceneView.duringSceneGui += OnSceneGUI;
            AssemblyReloadEvents.beforeAssemblyReload += Cancel;
        }

        internal static void Begin(LowPolyField field, bool created = false)
        {
            Cancel();
            active = field;
            newField = created;
            previousTerrain = field.terrainSource;
            previousTool = Tools.current;
            ownsTool = true;
            Tools.current = Tool.None;
            Points.Clear();
            message = null;
            Selection.activeGameObject = field.gameObject;
            SceneView.lastActiveSceneView?.Focus();
            SceneView.RepaintAll();
        }

        internal static void AddPoint(Vector3 world)
        {
            if (active == null || Points.Count >= 128) return;
            if (Points.Count > 0 && Vector2.Distance(LowPolyFieldGeometry.XZ(Points[Points.Count - 1]),
                LowPolyFieldGeometry.XZ(world)) < 0.1f) return;
            Points.Add(world);
            message = null;
            SceneView.RepaintAll();
        }

        private static void RemoveLast()
        {
            if (Points.Count > 0) Points.RemoveAt(Points.Count - 1);
            message = null;
            SceneView.RepaintAll();
        }

        internal static bool Finish()
        {
            if (active == null) return false;
            var polygon = Points.ConvertAll(LowPolyFieldGeometry.XZ);
            if (!LowPolyFieldGeometry.TryTriangulate(polygon, out _, out message))
            {
                SceneView.RepaintAll();
                return false;
            }
            LowPolyField field = active;
            List<Vector3> previous = field.boundary;
            Undo.RecordObject(field, "Dessiner le contour du champ");
            field.boundary = Points.ConvertAll(point => field.transform.InverseTransformPoint(point));
            try
            {
                if (!LowPolyFieldLiveSync.Build(field))
                {
                    field.boundary = previous;
                    message = LowPolyFieldLiveSync.Message(field);
                    return false;
                }
            }
            catch (Exception exception)
            {
                field.boundary = previous;
                message = exception.Message;
                Debug.LogException(exception, field);
                return false;
            }
            active = null;
            Points.Clear();
            newField = false;
            message = null;
            RestoreTool();
            EditorUtility.SetDirty(field);
            PrefabUtility.RecordPrefabInstancePropertyModifications(field);
            Selection.activeGameObject = field.gameObject;
            SceneView.RepaintAll();
            return true;
        }

        internal static void Cancel()
        {
            LowPolyField field = active;
            bool destroy = newField;
            active = null;
            newField = false;
            Points.Clear();
            message = null;
            RestoreTool();
            if (field != null && !destroy) field.terrainSource = previousTerrain;
            if (field != null && destroy) Undo.DestroyObjectImmediate(field.gameObject);
            SceneView.RepaintAll();
        }

        private static void RestoreTool()
        {
            if (ownsTool && Tools.current == Tool.None) Tools.current = previousTool;
            ownsTool = false;
        }

        internal static void DrawControls()
        {
            EditorGUILayout.LabelField($"Dessin du champ : {Points.Count} / 128 points", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Clic gauche : ajouter un point. Clique le premier point ou appuie sur Entree pour fermer. " +
                "Retour arriere : retirer le dernier point. Echap : annuler. Alt + souris : camera.", MessageType.Info);
            using (new EditorGUI.DisabledScope(Points.Count < 3))
                if (GUILayout.Button("Terminer et generer le champ")) Finish();
            if (GUILayout.Button("Retirer le dernier point")) RemoveLast();
            if (GUILayout.Button("Annuler le dessin")) Cancel();
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Warning);
        }

        private static void OnSceneGUI(SceneView view)
        {
            if (active == null) return;
            Event evt = Event.current;
            Rect controls = new Rect(12, 45, 350, 230);
            int control = GUIUtility.GetControlID("LowPolyFieldDrawing".GetHashCode(), FocusType.Passive);
            if (evt.type == EventType.Layout && !evt.alt) HandleUtility.AddDefaultControl(control);
            if (evt.type == EventType.KeyDown)
            {
                if (evt.keyCode == KeyCode.Escape) { Cancel(); evt.Use(); return; }
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) { Finish(); evt.Use(); return; }
                if (evt.keyCode == KeyCode.Backspace || evt.keyCode == KeyCode.Delete ||
                    ((evt.control || evt.command) && !evt.shift && evt.keyCode == KeyCode.Z))
                { RemoveLast(); evt.Use(); return; }
            }
            var outline = Points.ConvertAll(LowPolyFieldGeometry.XZ);
            var ground = new LowPolyFieldGround(active, outline);
            Handles.color = new Color(1f, 0.8f, 0.2f, 1f);
            for (int i = 0; i < Points.Count; i++)
            {
                Vector3 point = Project(ground, Points[i]);
                float size = HandleUtility.GetHandleSize(point) * 0.07f;
                if (evt.type == EventType.Repaint) Handles.DotHandleCap(0, point, Quaternion.identity, size, EventType.Repaint);
                Handles.Label(point + Vector3.up * size * 2, (i + 1).ToString());
                if (i > 0) DrawEdge(ground, Points[i - 1], point);
            }
            if (!evt.alt && !controls.Contains(evt.mousePosition) && TryHit(HandleUtility.GUIPointToWorldRay(evt.mousePosition), out Vector3 hover))
            {
                hover = Project(ground, hover);
                float size = HandleUtility.GetHandleSize(hover) * 0.07f;
                Handles.DrawWireDisc(hover, Vector3.up, size);
                if (Points.Count > 0) DrawEdge(ground, Points[Points.Count - 1], hover);
                if (Points.Count > 1) Handles.DrawDottedLine(hover, Project(ground, Points[0]), 5f);
                if (evt.type == EventType.MouseDown && evt.button == 0)
                {
                    bool close = Points.Count >= 3 && (evt.clickCount > 1 ||
                        Vector2.Distance(HandleUtility.WorldToGUIPoint(Project(ground, Points[0])), evt.mousePosition) < 12f);
                    if (close) Finish();
                    else AddPoint(hover);
                    evt.Use();
                }
            }
            if (evt.type == EventType.MouseMove) view.Repaint();
            Handles.BeginGUI();
            GUILayout.BeginArea(controls, EditorStyles.helpBox);
            DrawControls();
            GUILayout.EndArea();
            Handles.EndGUI();
        }

        private static bool TryHit(Ray ray, out Vector3 point)
        {
            point = default;
            if (active.terrainSource != null)
            {
                if (!LowPolyFieldEditor.TryGroundHit(active.terrainSource, ray, out RaycastHit hit)) return false;
                point = hit.point;
                return true;
            }
            Terrain best = null;
            float distance = float.PositiveInfinity;
            foreach (Terrain source in Terrain.activeTerrains)
            {
                if (!LowPolyFieldEditor.TryGroundHit(source, ray, out RaycastHit hit) || hit.distance >= distance) continue;
                best = source;
                distance = hit.distance;
                point = hit.point;
            }
            if (best == null) return false;
            active.terrainSource = best;
            return true;
        }

        private static Vector3 Project(LowPolyFieldGround ground, Vector3 point)
        {
            if (ground.Sample(point, out float height)) point.y = height + 0.06f;
            return point;
        }

        private static void DrawEdge(LowPolyFieldGround ground, Vector3 a, Vector3 b)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(a, b) * 0.5f), 1, 32);
            Vector3 previous = Project(ground, a);
            for (int i = 1; i <= steps; i++)
            {
                Vector3 next = Project(ground, Vector3.Lerp(a, b, i / (float)steps));
                Handles.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
