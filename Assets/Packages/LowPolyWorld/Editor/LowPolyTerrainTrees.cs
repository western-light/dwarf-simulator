using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    internal static class LowPolyTerrainTrees
    {
        private const string UndoLabel = "Mettre a jour le terrain low-poly";

        private sealed class TreeRecord
        {
            internal TreeKey key;
            internal GameObject instance;
        }
        private sealed class TreeState
        {
            internal GameObject root;
            internal TerrainData data;
            internal readonly List<TreeRecord> records = new List<TreeRecord>();
        }
        private struct TreeKey : IEquatable<TreeKey>
        {
            private Vector2 position, scale;
            private float rotation;
            private int prefab;
            internal TreeKey(TreeInstance tree, GameObject prototype)
            {
                position = new Vector2(tree.position.x, tree.position.z);
                scale = new Vector2(tree.widthScale, tree.heightScale);
                rotation = tree.rotation;
                prefab = prototype.GetHashCode();
            }
            public bool Equals(TreeKey other) => position.Equals(other.position) && scale.Equals(other.scale) &&
                rotation.Equals(other.rotation) && prefab == other.prefab;
            public override bool Equals(object obj) => obj is TreeKey other && Equals(other);
            public override int GetHashCode() => ((position.GetHashCode() * 397 ^ scale.GetHashCode()) * 397 ^ rotation.GetHashCode()) * 397 ^ prefab;
        }
        private static readonly Dictionary<LowPolyTerrainMesh, TreeState> States = new Dictionary<LowPolyTerrainMesh, TreeState>();

        internal static void Rebuild(LowPolyTerrainMesh target) => BuildTrees(target, true);

        private static void BuildTrees(LowPolyTerrainMesh target, bool recordUndo)
        {
            States.Remove(target);
            if (target.generatedTrees != null && target.generatedTrees.transform.parent == target.transform)
            {
                if (recordUndo) Undo.DestroyObjectImmediate(target.generatedTrees);
                else UnityEngine.Object.DestroyImmediate(target.generatedTrees);
            }
            target.generatedTrees = null;

            Terrain source = target.sourceTerrain;
            TerrainData data = source.terrainData;
            if (target.useNativeTreeRendering || !target.hideSourceRendering || !source.drawTreesAndFoliage || data.treeInstanceCount == 0)
                return;

            var surface = LowPolyTerrainSurface.GetCached(target.meshFilter);
            var root = new GameObject("LP Trees");
            if (recordUndo) Undo.RegisterCreatedObjectUndo(root, UndoLabel);
            root.transform.SetParent(target.transform, false);
            root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;
            target.generatedTrees = root;
            var state = new TreeState { root = root, data = data };
            States[target] = state;

            TreePrototype[] prototypes = data.treePrototypes;
            int offSurface = 0;
            foreach (TreeInstance tree in data.treeInstances)
            {
                if (tree.prototypeIndex < 0 || tree.prototypeIndex >= prototypes.Length)
                    continue;
                GameObject prefab = prototypes[tree.prototypeIndex].prefab;
                if (prefab == null)
                    continue;

                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
                if (instance == null)
                    continue;
                if (recordUndo) Undo.RegisterCreatedObjectUndo(instance, UndoLabel);
                state.records.Add(new TreeRecord { key = new TreeKey(tree, prefab), instance = instance });
                Vector3 point = source.transform.position + Vector3.Scale(tree.position, data.size);
                if (surface.Sample(point, out float height, out _, out _))
                    point.y = height;
                else
                {
                    point.y = source.SampleHeight(point) + source.transform.position.y;
                    offSurface++;
                }
                Quaternion rotation = Quaternion.Euler(0f, tree.rotation * Mathf.Rad2Deg, 0f);
                instance.transform.SetPositionAndRotation(point, rotation * prefab.transform.rotation);
                instance.transform.localScale = Vector3.Scale(prefab.transform.localScale,
                    new Vector3(tree.widthScale, tree.heightScale, tree.widthScale));
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);

                if (!source.preserveTreePrototypeLayers)
                    foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
                    {
                        if (child.gameObject.layer == source.gameObject.layer)
                            continue;
                        child.gameObject.layer = source.gameObject.layer;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(child.gameObject);
                    }
            }
            if (offSurface > 0)
                Debug.LogWarning($"Low Poly World : {offSurface} arbre(s) hors du mesh utilisent la hauteur du Terrain source.", target);
        }

        internal static void Forget(LowPolyTerrainMesh target) => States.Remove(target);

        internal static bool HasChanges(LowPolyTerrainMesh target)
        {
            TerrainData data = target.sourceTerrain.terrainData;
            if (!States.TryGetValue(target, out TreeState state))
                return !target.useNativeTreeRendering && target.hideSourceRendering && target.sourceTerrain.drawTreesAndFoliage && data.treeInstanceCount > 0;
            if (state.root != target.generatedTrees || state.data != data) return true;
            TreePrototype[] prototypes = data.treePrototypes;
            int index = 0;
            foreach (TreeInstance tree in data.treeInstances)
            {
                if (tree.prototypeIndex < 0 || tree.prototypeIndex >= prototypes.Length) continue;
                GameObject prefab = prototypes[tree.prototypeIndex].prefab;
                if (prefab == null) continue;
                if (index >= state.records.Count || state.records[index].instance == null ||
                    !state.records[index].key.Equals(new TreeKey(tree, prefab))) return true;
                index++;
            }
            return index != state.records.Count;
        }

        // A tree brush changes TerrainData without a height/texture callback. Reconcile only the
        // plantations, reusing unchanged prefabs so adding one tree does not regenerate the map.
        internal static void Sync(LowPolyTerrainMesh target)
        {
            Terrain source = target.sourceTerrain;
            TerrainData data = source.terrainData;
            if (!States.TryGetValue(target, out TreeState state) || state.root != target.generatedTrees || state.data != data ||
                (state.root != null && state.root.transform.childCount != state.records.Count))
                BuildTrees(target, false);
            else if (target.useNativeTreeRendering || !target.hideSourceRendering || !source.drawTreesAndFoliage || data.treeInstanceCount == 0)
            {
                if (target.generatedTrees != null) UnityEngine.Object.DestroyImmediate(target.generatedTrees);
                target.generatedTrees = null;
                States.Remove(target);
            }
            else
            {
                var reusable = new Dictionary<TreeKey, Queue<GameObject>>();
                foreach (TreeRecord record in state.records)
                {
                    if (record.instance == null) continue;
                    if (!reusable.TryGetValue(record.key, out Queue<GameObject> instances))
                        reusable[record.key] = instances = new Queue<GameObject>();
                    instances.Enqueue(record.instance);
                }
                state.records.Clear();
                TreePrototype[] prototypes = data.treePrototypes;
                var surface = LowPolyTerrainSurface.GetCached(target.meshFilter);
                foreach (TreeInstance tree in data.treeInstances)
                {
                    if (tree.prototypeIndex < 0 || tree.prototypeIndex >= prototypes.Length) continue;
                    GameObject prefab = prototypes[tree.prototypeIndex].prefab;
                    if (prefab == null) continue;
                    var key = new TreeKey(tree, prefab);
                    GameObject instance;
                    if (reusable.TryGetValue(key, out Queue<GameObject> instances) && instances.Count > 0)
                        instance = instances.Dequeue();
                    else
                    {
                        instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, state.root.transform);
                        if (instance == null) continue;
                        Vector3 point = source.transform.position + Vector3.Scale(tree.position, data.size);
                        point.y = surface.Sample(point, out float height, out _, out _) ? height : source.SampleHeight(point) + source.transform.position.y;
                        instance.transform.SetPositionAndRotation(point, Quaternion.Euler(0, tree.rotation * Mathf.Rad2Deg, 0) * prefab.transform.rotation);
                        instance.transform.localScale = Vector3.Scale(prefab.transform.localScale, new Vector3(tree.widthScale, tree.heightScale, tree.widthScale));
                        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                        if (!source.preserveTreePrototypeLayers)
                            foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
                            {
                                child.gameObject.layer = source.gameObject.layer;
                                PrefabUtility.RecordPrefabInstancePropertyModifications(child.gameObject);
                            }
                    }
                    state.records.Add(new TreeRecord { key = key, instance = instance });
                }
                foreach (Queue<GameObject> instances in reusable.Values)
                    while (instances.Count > 0) UnityEngine.Object.DestroyImmediate(instances.Dequeue());
            }
            ApplyPreview(target, !target.meshRenderer.enabled, !target.meshCollider.enabled, false);
            EditorUtility.SetDirty(target);
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
            if (target.gameObject.scene.IsValid()) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
            foreach (LowPolyTerrainMesh old in new List<LowPolyTerrainMesh>(States.Keys)) if (old == null) States.Remove(old);
        }

        internal static void Refit(LowPolyTerrainMesh target)
        {
            if (target.generatedTrees == null || target.meshFilter == null || target.meshFilter.sharedMesh == null)
                return;
            var surface = LowPolyTerrainSurface.GetCached(target.meshFilter);
            foreach (Transform tree in target.generatedTrees.transform)
            {
                Vector3 point = tree.position;
                if (!surface.Sample(point, out float height, out _, out _))
                    continue;
                point.y = height;
                tree.position = point;
                PrefabUtility.RecordPrefabInstancePropertyModifications(tree);
            }
        }

        internal static void SetPreview(LowPolyTerrainMesh target, bool showSource, bool editingSource = false) =>
            ApplyPreview(target, showSource, editingSource, true);

        private static void ApplyPreview(LowPolyTerrainMesh target, bool showSource, bool editingSource, bool recordUndo)
        {
            LowPolyTerrainPreview.Commit(target);
            Terrain source = target.sourceTerrain;
            if (source == null)
                return;

            target.CacheComponents();
            if (recordUndo) Undo.RecordObjects(new UnityEngine.Object[] { target, target.meshRenderer, target.meshCollider }, UndoLabel);
            RestoreSourceSettings(target, recordUndo);
            if (recordUndo) Undo.RecordObject(source, UndoLabel);
            bool useMeshCollider = !showSource && !editingSource && target.useGeneratedMeshCollider &&
                target.meshCollider.sharedMesh != null;
            bool showBakedTrees = !target.useNativeTreeRendering && !showSource && target.hideSourceRendering && target.generatedTrees != null &&
                target.generatedTrees.transform.childCount > 0;
            if (showBakedTrees || useMeshCollider)
            {
                target.previewSource = source;
                target.sourceTreeDistance = source.treeDistance;
                if (source.TryGetComponent(out TerrainCollider collider))
                {
                    target.sourceColliderEnabled = collider.enabled;
                    var settings = new SerializedObject(collider);
                    SerializedProperty trees = settings.FindProperty("m_EnableTreeColliders");
                    target.sourceTreeColliders = trees.boolValue;
                    if (recordUndo) Undo.RecordObject(collider, UndoLabel);
                    if (showBakedTrees)
                        trees.boolValue = false;
                    if (recordUndo) settings.ApplyModifiedProperties(); else settings.ApplyModifiedPropertiesWithoutUndo();
                    if (useMeshCollider)
                        collider.enabled = false;
                }
                if (showBakedTrees)
                    source.treeDistance = 0f;
            }

            if (editingSource && source.TryGetComponent(out TerrainCollider editingCollider)) editingCollider.enabled = true;
            source.drawHeightmap = showSource || !target.hideSourceRendering;
            target.meshRenderer.enabled = !showSource;
            target.meshCollider.enabled = useMeshCollider;
            if (target.generatedTrees != null)
            {
                if (recordUndo) Undo.RecordObject(target.generatedTrees, UndoLabel);
                target.generatedTrees.SetActive(showBakedTrees);
            }
            EditorUtility.SetDirty(source);
            EditorUtility.SetDirty(target);
        }

        private static void RestoreSourceSettings(LowPolyTerrainMesh target, bool recordUndo)
        {
            Terrain source = target.previewSource;
            if (source == null)
                return;

            if (recordUndo) Undo.RecordObject(source, UndoLabel);
            source.treeDistance = target.sourceTreeDistance;
            source.drawHeightmap = true;
            if (source.TryGetComponent(out TerrainCollider collider))
            {
                if (recordUndo) Undo.RecordObject(collider, UndoLabel);
                collider.enabled = target.sourceColliderEnabled;
                var settings = new SerializedObject(collider);
                settings.FindProperty("m_EnableTreeColliders").boolValue = target.sourceTreeColliders;
                if (recordUndo) settings.ApplyModifiedProperties(); else settings.ApplyModifiedPropertiesWithoutUndo();
            }
            target.previewSource = null;
        }
    }
}
