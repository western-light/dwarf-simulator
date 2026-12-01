using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    [InitializeOnLoad]
    internal static class LowPolyTerrainLiveSync
    {
        [Flags]
        private enum Sync { None = 0, Height = 1, Paint = 2, Geometry = 4, Color = 8 }
        private struct Change { internal Sync flags; internal RectInt region; internal bool whole; }
        private struct Snapshot
        {
            internal Matrix4x4 meshTransform;
            internal Vector3 origin, size;
            internal TerrainData data;
            internal int dataRevision;
            internal uint textureRevision;
            internal string settings;
            internal int treeCount, treePrototypes;
            internal bool showTrees;
        }
        private static readonly Dictionary<LowPolyTerrainMesh, Change> Pending = new Dictionary<LowPolyTerrainMesh, Change>();
        private static readonly Dictionary<LowPolyTerrainMesh, double> Trees = new Dictionary<LowPolyTerrainMesh, double>();
        private static readonly HashSet<LowPolyTerrainMesh> TreeChanges = new HashSet<LowPolyTerrainMesh>();
        private static readonly Dictionary<LowPolyTerrainMesh, Snapshot> Known = new Dictionary<LowPolyTerrainMesh, Snapshot>();
        private static readonly Dictionary<LowPolyTerrainMesh, (string Text, bool Error)> Messages =
            new Dictionary<LowPolyTerrainMesh, (string, bool)>();
        private static bool updating;
        private static double nextUpdate, nextScan, lastInput;
        private static Terrain gesture;
        private static bool mouseHeld;

        static LowPolyTerrainLiveSync()
        {
            TerrainCallbacks.heightmapChanged += OnHeightChanged;
            TerrainCallbacks.textureChanged += OnTextureChanged;
            Undo.undoRedoPerformed += QueueAll;
            EditorApplication.update += Update;
            SceneView.duringSceneGui += OnSceneGUI;
            UnityEditor.Editor.finishedDefaultHeaderGUI += DrawTerrainHeader;
            EditorSceneManager.sceneOpened += (_, __) => QueueAll();
            EditorApplication.delayCall += QueueAll;
            EditorApplication.focusChanged += focused => { if (!focused) EndGesture(); };
        }

        private static bool CanSync(LowPolyTerrainMesh target) => target != null && target.liveSync &&
            target.isActiveAndEnabled && !EditorUtility.IsPersistent(target) &&
            target.gameObject.scene.IsValid() && target.gameObject.scene.isLoaded &&
            target.sourceTerrain != null && target.sourceTerrain.terrainData != null;

        internal static void Queue(LowPolyTerrainMesh target)
        {
            if (CanSync(target)) Add(target, Sync.Height | Sync.Paint | Sync.Geometry | Sync.Color, null);
        }

        internal static void Report(LowPolyTerrainMesh target, string message, bool error) => Messages[target] = (message, error);
        internal static void QueueTreeRefit(LowPolyTerrainMesh target) => Trees[target] = EditorApplication.timeSinceStartup + 0.25;
        internal static void DrawStatus(LowPolyTerrainMesh target)
        {
            if (Messages.TryGetValue(target, out var status))
                EditorGUILayout.HelpBox(status.Text, status.Error ? MessageType.Error : MessageType.Info);
        }
        internal static bool Regenerate(LowPolyTerrainMesh target)
        {
            if (target == null || target.sourceTerrain == null || target.sourceTerrain.terrainData == null)
            {
                if (target != null) Report(target, "Assigne un Terrain source avant de regenerer.", true);
                return false;
            }
            try { LowPolyWorldMeshBuilder.BuildTerrain(target); return true; }
            catch (Exception exception) { Report(target, exception.Message, true); Debug.LogException(exception, target); return false; }
        }

        internal static void BeginGesture(Terrain source)
        {
            gesture = source; mouseHeld = true; lastInput = EditorApplication.timeSinceStartup;
        }
        internal static void EndGesture() { mouseHeld = false; lastInput = EditorApplication.timeSinceStartup; }
        internal static bool ShouldDeferDependents(Terrain source)
        {
            if (source == null) return false;
            if (gesture != null && gesture.terrainData == source.terrainData &&
                (mouseHeld || EditorApplication.timeSinceStartup - lastInput < 0.2)) return true;
            if (LowPolyTerrainPreview.HasPending(source)) return true;
            foreach (var target in Pending.Keys)
                if (target != null && target.sourceTerrain != null && target.sourceTerrain.terrainData == source.terrainData) return true;
            return false;
        }

        private static void OnSceneGUI(SceneView view)
        {
            Event evt = Event.current;
            if (evt == null || evt.button != 0) return;
            if (evt.rawType == EventType.MouseUp || evt.rawType == EventType.Ignore) { EndGesture(); return; }
            if (evt.alt || (evt.rawType != EventType.MouseDown && evt.rawType != EventType.MouseDrag)) return;
            Terrain source = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<Terrain>() : null;
            if (source != null) BeginGesture(source);
        }

        private static void Add(LowPolyTerrainMesh target, Sync flags, RectInt? region)
        {
            if (!Pending.TryGetValue(target, out Change change))
                change = new Change { region = region ?? default, whole = !region.HasValue };
            else if (region.HasValue && !change.whole)
                change.region = LowPolyTerrainPreview.SampleRect(Mathf.Min(change.region.xMin, region.Value.xMin), Mathf.Min(change.region.yMin, region.Value.yMin),
                    Mathf.Max(change.region.xMax, region.Value.xMax), Mathf.Max(change.region.yMax, region.Value.yMax));
            change.whole |= !region.HasValue;
            change.flags |= flags;
            Pending[target] = change;
        }
        private static void QueueAll()
        {
            if (updating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (LowPolyTerrainMesh target in Resources.FindObjectsOfTypeAll<LowPolyTerrainMesh>())
            {
                Queue(target);
                if (CanSync(target)) TreeChanges.Add(target);
            }
        }
        private static void OnHeightChanged(Terrain terrain, RectInt region, bool synced) =>
            QueueTerrain(terrain, (synced ? Sync.None : Sync.Height) | Sync.Geometry, region);
        private static void OnTextureChanged(Terrain terrain, string texture, RectInt region, bool synced)
        {
            if (texture != TerrainData.AlphamapTextureName) return;
            float scale = (terrain.terrainData.heightmapResolution - 1f) / Mathf.Max(1, terrain.terrainData.alphamapResolution - 1);
            var heights = LowPolyTerrainPreview.SampleRect(Mathf.FloorToInt(region.xMin * scale), Mathf.FloorToInt(region.yMin * scale),
                Mathf.CeilToInt(region.xMax * scale), Mathf.CeilToInt(region.yMax * scale));
            QueueTerrain(terrain, (synced ? Sync.None : Sync.Paint) | Sync.Color, heights);
        }
        private static void QueueTerrain(Terrain terrain, Sync flags, RectInt region)
        {
            if (updating || terrain == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
            Event evt = Event.current;
            if (evt != null && evt.button == 0 && !evt.alt &&
                (evt.rawType == EventType.MouseDown || evt.rawType == EventType.MouseDrag)) BeginGesture(terrain);
            foreach (LowPolyTerrainMesh target in Resources.FindObjectsOfTypeAll<LowPolyTerrainMesh>())
                if (CanSync(target) && target.sourceTerrain.terrainData == terrain.terrainData) Add(target, flags, region);
        }

        private static void Update()
        {
            if (updating || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
            double now = EditorApplication.timeSinceStartup;
            if (now >= nextScan) { nextScan = now + 0.5; ScanTransforms(); }
            if (now < nextUpdate) return;
            nextUpdate = now + 0.08;
            var work = new List<KeyValuePair<LowPolyTerrainMesh, Change>>(Pending);
            Pending.Clear();
            updating = true;
            try
            {
                foreach (var item in work)
                {
                    LowPolyTerrainMesh target = item.Key;
                    if (!CanSync(target)) continue;
                    try
                    {
                        TerrainData data = target.sourceTerrain.terrainData;
                        if ((item.Value.flags & Sync.Height) != 0) data.SyncHeightmap();
                        if ((item.Value.flags & Sync.Paint) != 0 && data.alphamapLayers > 0) data.SyncTexture(TerrainData.AlphamapTextureName);
                        bool local = !item.Value.whole && LowPolyTerrainPreview.UpdateRegion(target, item.Value.region,
                            (item.Value.flags & Sync.Color) != 0);
                        if (!local)
                        {
                            LowPolyWorldMeshBuilder.BuildTerrain(target, liveUpdate: true);
                            QueueTreeRefit(target);
                        }
                        else if (!mouseHeld) LowPolyTerrainPreview.Commit(target);
                        AcceptSnapshot(target);
                    }
                    catch (Exception exception) { Report(target, exception.Message, true); Debug.LogException(exception, target); }
                }
                if (!mouseHeld && now - lastInput >= 0.2)
                    foreach (LowPolyTerrainMesh target in new List<LowPolyTerrainMesh>(Known.Keys))
                        if (CanSync(target) && LowPolyTerrainPreview.Commit(target)) AcceptSnapshot(target);
                foreach (var item in new List<KeyValuePair<LowPolyTerrainMesh, double>>(Trees))
                {
                    if (item.Value > now || (item.Key != null && ShouldDeferDependents(item.Key.sourceTerrain))) continue;
                    Trees.Remove(item.Key);
                    if (CanSync(item.Key)) LowPolyTerrainTrees.Refit(item.Key);
                }
                foreach (LowPolyTerrainMesh target in new List<LowPolyTerrainMesh>(TreeChanges))
                {
                    if (target != null && ShouldDeferDependents(target.sourceTerrain)) continue;
                    TreeChanges.Remove(target);
                    if (!CanSync(target)) continue;
                    LowPolyTerrainTrees.Sync(target);
                    AcceptSnapshot(target);
                    SceneView.RepaintAll();
                }
            }
            finally { updating = false; }
            if (work.Count > 0) SceneView.RepaintAll();
        }

        private static Snapshot Capture(LowPolyTerrainMesh target) => new Snapshot
        {
            meshTransform = target.transform.localToWorldMatrix, origin = target.sourceTerrain.transform.position,
            size = target.sourceTerrain.terrainData.size, data = target.sourceTerrain.terrainData,
            dataRevision = EditorUtility.GetDirtyCount(target.sourceTerrain.terrainData),
            textureRevision = target.sourceTerrain.terrainData.heightmapTexture.updateCount,
            settings = EditorJsonUtility.ToJson(target),
            treeCount = target.sourceTerrain.terrainData.treeInstanceCount,
            treePrototypes = TreePrototypeHash(target.sourceTerrain.terrainData),
            showTrees = target.sourceTerrain.drawTreesAndFoliage
        };
        private static int TreePrototypeHash(TerrainData data)
        {
            int hash = 17;
            foreach (TreePrototype prototype in data.treePrototypes)
                hash = unchecked(hash * 31 + (prototype.prefab != null ? prototype.prefab.GetHashCode() : 0));
            return hash;
        }
        internal static void AcceptSnapshot(LowPolyTerrainMesh target)
        {
            if (target != null && target.sourceTerrain != null && target.sourceTerrain.terrainData != null)
                Known[target] = Capture(target);
            Pending.Remove(target);
        }

        // Saving, reloading scripts or entering Play Mode must include even the last
        // brush notification, which may still be waiting for the next editor tick.
        internal static HashSet<TerrainData> FlushPending()
        {
            var changed = new HashSet<TerrainData>();
            var targets = new HashSet<LowPolyTerrainMesh>(Known.Keys);
            targets.UnionWith(Pending.Keys);
            mouseHeld = false;
            lastInput = 0;
            bool previous = updating;
            updating = true;
            try
            {
                foreach (LowPolyTerrainMesh target in targets)
                {
                    if (target == null || target.sourceTerrain == null || target.sourceTerrain.terrainData == null) continue;
                    if (!Pending.ContainsKey(target) && !LowPolyTerrainPreview.HasPending(target.sourceTerrain)) continue;
                    if (!CanSync(target)) { LowPolyTerrainPreview.Commit(target); continue; }
                    TerrainData data = target.sourceTerrain.terrainData;
                    data.SyncHeightmap();
                    if (target.useSourcePainting && data.alphamapLayers > 0) data.SyncTexture(TerrainData.AlphamapTextureName);
                    LowPolyWorldMeshBuilder.BuildTerrain(target, liveUpdate: true);
                    LowPolyTerrainTrees.Refit(target);
                    changed.Add(data);
                }
                foreach (LowPolyTerrainMesh target in new List<LowPolyTerrainMesh>(TreeChanges))
                {
                    if (!CanSync(target)) continue;
                    LowPolyTerrainTrees.Sync(target);
                    AcceptSnapshot(target);
                }
                TreeChanges.Clear();
            }
            finally { updating = previous; }
            return changed;
        }
        private static void ScanTransforms()
        {
            var alive = new HashSet<LowPolyTerrainMesh>();
            foreach (LowPolyTerrainMesh target in Resources.FindObjectsOfTypeAll<LowPolyTerrainMesh>())
            {
                if (target == null || EditorUtility.IsPersistent(target) || target.sourceTerrain == null ||
                    target.sourceTerrain.terrainData == null || !target.gameObject.scene.isLoaded) continue;
                alive.Add(target);
                if (!target.liveSync)
                {
                    LowPolyTerrainPreview.Commit(target);
                    Pending.Remove(target);
                }
                Snapshot state = Capture(target);
                if (!Known.TryGetValue(target, out Snapshot previous) || state.meshTransform != previous.meshTransform ||
                    state.origin != previous.origin || state.size != previous.size || state.data != previous.data || state.settings != previous.settings)
                    Queue(target);
                else if (state.treeCount != previous.treeCount || state.treePrototypes != previous.treePrototypes || state.showTrees != previous.showTrees)
                {
                    if (CanSync(target)) TreeChanges.Add(target);
                }
                else if (state.dataRevision != previous.dataRevision || state.textureRevision != previous.textureRevision)
                {
                    // A callback already supplied its brush rectangle. Do not turn that local
                    // edit into a full rebuild just because the Terrain was marked dirty too.
                    if (!Pending.ContainsKey(target) && !LowPolyTerrainPreview.HasPending(target.sourceTerrain))
                    {
                        if (state.textureRevision == previous.textureRevision && LowPolyTerrainTrees.HasChanges(target))
                        {
                            if (CanSync(target)) TreeChanges.Add(target);
                        }
                        else Queue(target);
                    }
                }
                Known[target] = state;
            }
            foreach (LowPolyTerrainMesh target in new List<LowPolyTerrainMesh>(Known.Keys))
                if (!alive.Contains(target))
                {
                    Known.Remove(target); Pending.Remove(target); Trees.Remove(target); TreeChanges.Remove(target); Messages.Remove(target);
                    LowPolyTerrainPreview.Release(target);
                    LowPolyTerrainTrees.Forget(target);
                }
        }

        private static void DrawTerrainHeader(UnityEditor.Editor editor)
        {
            if (editor.targets.Length != 1 || !(editor.target is Terrain source))
                return;
            foreach (LowPolyTerrainMesh target in source.GetComponentsInChildren<LowPolyTerrainMesh>(true))
            {
                if (target.sourceTerrain != source)
                    continue;
                EditorGUILayout.LabelField("Low Poly World", EditorStyles.boldLabel);
                if (GUILayout.Button("Sculpter / peindre avec l'apercu low-poly"))
                    LowPolyTerrainTrees.SetPreview(target, false, editingSource: true);
                if (GUILayout.Button("Afficher le rendu Terrain Unity"))
                    LowPolyTerrainTrees.SetPreview(target, true);
                if (GUILayout.Button("Regenerer le terrain low-poly maintenant"))
                    Regenerate(target);
                DrawStatus(target);
                break;
            }
        }
    }
}
