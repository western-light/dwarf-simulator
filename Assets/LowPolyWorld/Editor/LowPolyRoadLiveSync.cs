using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    [InitializeOnLoad]
    internal static class LowPolyRoadLiveSync
    {
        private struct State
        {
            internal string settings, spline;
            internal Matrix4x4 transform;
            internal Vector3 origin, size;
        }
        private static readonly HashSet<LowPolyRoad> Pending = new HashSet<LowPolyRoad>();
        private static readonly Dictionary<LowPolyRoad, State> Known = new Dictionary<LowPolyRoad, State>();
        private static readonly Dictionary<LowPolyRoad, string> Messages = new Dictionary<LowPolyRoad, string>();
        private static bool updating, snapping;
        private static double nextScan, nextUpdate;

        static LowPolyRoadLiveSync()
        {
            Spline.Changed += OnSplineChanged;
            TerrainCallbacks.heightmapChanged += (source, region, synced) =>
                QueueForTerrain(source, LowPolyTerrainPreview.ChangedBounds(source, region, 2));
            Undo.undoRedoPerformed += QueueAll;
            EditorSceneManager.sceneOpened += (_, __) => QueueAll();
            EditorApplication.delayCall += QueueAll;
            EditorApplication.update += Update;
        }

        private static bool CanSync(LowPolyRoad road) => road != null && road.liveSync && road.isActiveAndEnabled &&
            !EditorUtility.IsPersistent(road) && road.gameObject.scene.IsValid() && road.gameObject.scene.isLoaded;

        internal static void Queue(LowPolyRoad road)
        {
            if (!updating && !snapping && !EditorApplication.isPlayingOrWillChangePlaymode && CanSync(road)) Pending.Add(road);
        }

        private static void QueueAll()
        {
            foreach (LowPolyRoad road in Resources.FindObjectsOfTypeAll<LowPolyRoad>()) Queue(road);
        }

        internal static void QueueForTerrain(Terrain source, Bounds? area = null)
        {
            if (source == null) return;
            foreach (LowPolyRoad road in Resources.FindObjectsOfTypeAll<LowPolyRoad>())
            {
                if (!CanSync(road) || !road.followTerrain || (road.terrainSource != null && road.terrainSource.terrainData != source.terrainData)) continue;
                Bounds bounds = road.GetComponent<MeshRenderer>().bounds;
                bounds.Expand((road.width + road.maximumEmbankmentWidth) * 2f);
                if (!area.HasValue || LowPolyTerrainPreview.Overlaps(bounds, area.Value)) Queue(road);
            }
        }

        private static void OnSplineChanged(Spline changed, int knot, SplineModification modification)
        {
            if (snapping || updating) return;
            foreach (LowPolyRoad road in Resources.FindObjectsOfTypeAll<LowPolyRoad>())
            {
                if (!CanSync(road)) continue;
                SplineContainer container = road.GetComponent<SplineContainer>();
                if (container == null) continue;
                foreach (Spline spline in container.Splines)
                    if (ReferenceEquals(spline, changed)) { Queue(road); break; }
            }
        }

        internal static int SnapKnots(LowPolyRoad road, IReadOnlyList<Spline> splines, bool recordUndo)
        {
            if (!road.followTerrain || !road.snapSplineToTerrain) return 0;
            var points = new List<Vector3>();
            foreach (Spline spline in splines)
                foreach (BezierKnot knot in spline) points.Add(road.transform.TransformPoint((Vector3)knot.Position));
            if (points.Count == 0) return 0;
            var ground = new LowPolyRoadGround(road, points);
            int moved = 0;
            var container = road.GetComponent<SplineContainer>();
            snapping = true;
            try
            {
                foreach (Spline spline in splines)
                {
                    int last = -1;
                    for (int i = 0; i < spline.Count; i++)
                    {
                        BezierKnot knot = spline[i];
                        Vector3 point = road.transform.TransformPoint((Vector3)knot.Position);
                        if (!ground.Sample(point, out float height) || Mathf.Abs(point.y - height) < 0.001f) continue;
                        if (moved == 0 && recordUndo) Undo.RecordObject(container, "Recaler la spline sur le terrain");
                        point.y = height;
                        knot.Position = road.transform.InverseTransformPoint(point);
                        spline.SetKnotNoNotify(i, knot);
                        last = i;
                        moved++;
                    }
                    // Refresh spline length/tangent caches and notify its editor just once.
                    if (last >= 0) spline.SetKnot(last, spline[last]);
                }
                if (ground.Source != null) road.terrainSource = ground.Source;
                if (moved > 0)
                {
                    EditorUtility.SetDirty(container);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(container);
                }
            }
            finally { snapping = false; }
            return moved;
        }

        internal static string Message(LowPolyRoad road) => Messages.TryGetValue(road, out string message) ? message : null;

        private static State Capture(LowPolyRoad road)
        {
            var source = road.terrainSource;
            var container = road.GetComponent<SplineContainer>();
            return new State
            {
                settings = EditorJsonUtility.ToJson(road), spline = container != null ? EditorJsonUtility.ToJson(container) : "",
                transform = road.transform.localToWorldMatrix,
                origin = road.followTerrain && source != null ? source.transform.position : Vector3.zero,
                size = road.followTerrain && source != null && source.terrainData != null ? source.terrainData.size : Vector3.zero
            };
        }

        internal static void AcceptSnapshot(LowPolyRoad road)
        {
            Known[road] = Capture(road);
            Pending.Remove(road);
        }

        private static void Update()
        {
            if (updating || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            double now = EditorApplication.timeSinceStartup;
            if (now >= nextScan) { nextScan = now + 0.5; Scan(); }
            if (Pending.Count == 0 || now < nextUpdate) return;
            nextUpdate = now + 0.2;
            updating = true;
            try
            {
                foreach (LowPolyRoad road in new List<LowPolyRoad>(Pending))
                {
                    if (!CanSync(road)) { Pending.Remove(road); continue; }
                    if (LowPolyTerrainLiveSync.ShouldDeferDependents(road.terrainSource)) continue;
                    Pending.Remove(road);
                    try
                    {
                        if (road.terrainSource != null && road.terrainSource.terrainData != null) road.terrainSource.terrainData.SyncHeightmap();
                        LowPolyWorldMeshBuilder.TryBuildRoad(road, out string message, true);
                        Messages[road] = message;
                    }
                    catch (Exception exception) { Messages[road] = exception.Message; Debug.LogException(exception, road); }
                }
            }
            finally { updating = false; }
            SceneView.RepaintAll();
        }

        private static void Scan()
        {
            var alive = new HashSet<LowPolyRoad>();
            foreach (LowPolyRoad road in Resources.FindObjectsOfTypeAll<LowPolyRoad>())
            {
                if (road == null || EditorUtility.IsPersistent(road) || !road.gameObject.scene.isLoaded) continue;
                alive.Add(road);
                State state = Capture(road);
                if (!Known.TryGetValue(road, out State old) || state.settings != old.settings || state.spline != old.spline ||
                    state.transform != old.transform || state.origin != old.origin || state.size != old.size) Queue(road);
                Known[road] = state;
            }
            foreach (LowPolyRoad road in new List<LowPolyRoad>(Known.Keys))
                if (!alive.Contains(road)) { Known.Remove(road); Pending.Remove(road); Messages.Remove(road); }
        }
    }
}
