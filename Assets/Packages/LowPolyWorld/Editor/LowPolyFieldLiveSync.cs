using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    [InitializeOnLoad]
    internal static class LowPolyFieldLiveSync
    {
        private static readonly Dictionary<LowPolyField, bool> Pending = new Dictionary<LowPolyField, bool>();
        private static readonly Dictionary<LowPolyField, Snapshot> Known = new Dictionary<LowPolyField, Snapshot>();
        private static readonly Dictionary<LowPolyField, string> Messages = new Dictionary<LowPolyField, string>();
        private static bool updating;
        private static double nextUpdate;
        private static double nextScan;

        private struct Snapshot
        {
            internal string settings;
            internal Matrix4x4 transform;
            internal Vector3 origin;
            internal Vector3 size;
            internal bool showSource;
        }

        static LowPolyFieldLiveSync()
        {
            TerrainCallbacks.heightmapChanged += (terrain, region, synced) =>
                QueueForTerrain(terrain, !synced, LowPolyTerrainPreview.ChangedBounds(terrain, region, 2f));
            Undo.undoRedoPerformed += QueueAll;
            EditorApplication.update += Update;
            EditorApplication.delayCall += QueueAll;
            EditorSceneManager.sceneOpened += (_, __) => QueueAll();
        }

        private static bool CanSync(LowPolyField field) => field != null && !LowPolyFieldDrawing.IsDrawing(field) && field.liveSync && field.isActiveAndEnabled &&
            !EditorUtility.IsPersistent(field) && field.gameObject.scene.IsValid() && field.gameObject.scene.isLoaded;

        internal static void Queue(LowPolyField field, bool syncHeight = false)
        {
            if (updating || EditorApplication.isPlayingOrWillChangePlaymode || !CanSync(field))
                return;
            Pending.TryGetValue(field, out bool previous);
            Pending[field] = previous || syncHeight;
        }

        internal static void QueueForTerrain(Terrain terrain, bool syncHeight = false, Bounds? area = null)
        {
            if (updating || terrain == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            foreach (LowPolyField field in Resources.FindObjectsOfTypeAll<LowPolyField>())
                if (field.terrainSource == null || (field.terrainSource != null &&
                    field.terrainSource.terrainData == terrain.terrainData))
                    if (!area.HasValue || LowPolyTerrainPreview.Overlaps(field.GetComponent<MeshRenderer>().bounds, area.Value))
                    Queue(field, syncHeight);
        }

        private static void QueueAll()
        {
            foreach (LowPolyField field in Resources.FindObjectsOfTypeAll<LowPolyField>())
                Queue(field, true);
        }

        internal static string Message(LowPolyField field) => Messages.TryGetValue(field, out string message) ? message : null;

        internal static bool Build(LowPolyField field, bool live = false)
        {
            bool success = LowPolyFieldBuilder.TryBuild(field, out string message, live);
            Messages[field] = message;
            return success;
        }

        private static void Update()
        {
            if (updating || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            double now = EditorApplication.timeSinceStartup;
            if (now >= nextScan)
            {
                nextScan = now + 0.5;
                Scan();
            }
            if (Pending.Count == 0 || now < nextUpdate)
                return;
            nextUpdate = now + 0.2;
            var work = new List<KeyValuePair<LowPolyField, bool>>(Pending);
            updating = true;
            try
            {
                foreach (var item in work)
                {
                    if (!CanSync(item.Key))
                    {
                        Pending.Remove(item.Key);
                        continue;
                    }
                    if (LowPolyTerrainLiveSync.ShouldDeferDependents(item.Key.terrainSource))
                        continue;
                    Pending.Remove(item.Key);
                    try
                    {
                        if (item.Value && item.Key.terrainSource != null)
                            item.Key.terrainSource.terrainData?.SyncHeightmap();
                        Build(item.Key, true);
                        break; // Spread large parcels over editor frames instead of blocking on every field.
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception, item.Key);
                    }
                }
            }
            finally
            {
                updating = false;
            }
            SceneView.RepaintAll();
        }

        private static Snapshot Capture(LowPolyField field)
        {
            Terrain source = field.terrainSource;
            return new Snapshot
            {
                settings = EditorJsonUtility.ToJson(field),
                transform = field.transform.localToWorldMatrix,
                origin = source != null ? source.transform.position : Vector3.zero,
                size = source != null && source.terrainData != null ? source.terrainData.size : Vector3.zero,
                showSource = source != null && source.drawHeightmap
            };
        }

        internal static void AcceptSnapshot(LowPolyField field)
        {
            Known[field] = Capture(field);
            Pending.Remove(field);
        }

        private static void Scan()
        {
            var alive = new HashSet<LowPolyField>();
            foreach (LowPolyField field in Resources.FindObjectsOfTypeAll<LowPolyField>())
            {
                if (field == null || EditorUtility.IsPersistent(field) || !field.gameObject.scene.isLoaded)
                    continue;
                alive.Add(field);
                Snapshot state = Capture(field);
                if (!Known.TryGetValue(field, out Snapshot previous) || state.settings != previous.settings ||
                    state.transform != previous.transform || state.origin != previous.origin ||
                    state.size != previous.size || state.showSource != previous.showSource)
                    Queue(field);
                Known[field] = state;
            }
            foreach (LowPolyField field in new List<LowPolyField>(Known.Keys))
                if (!alive.Contains(field))
                {
                    Known.Remove(field);
                    Pending.Remove(field);
                    Messages.Remove(field);
                }
        }
    }
}
