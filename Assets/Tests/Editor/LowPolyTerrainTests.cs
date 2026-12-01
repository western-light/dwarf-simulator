using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Splines;
using Object = UnityEngine.Object;

namespace DwarfSimulator.Tests
{
    public class LowPolyTerrainTests
    {
        // The tool lives in Unity's predefined assemblies. Test asmdefs cannot reference
        // those assemblies directly; resolve the production types after the domain loads.
        private static Type FindType(string name)
        {
            const string prefix = "DwarfSimulator.LowPolyWorld.";
            Assembly assembly = name.StartsWith("Editor.", StringComparison.Ordinal)
                ? TypeCache.GetTypesDerivedFrom<EditorWindow>().First(type => type.FullName == prefix + "Editor.LowPolyWorldTool").Assembly
                : TypeCache.GetTypesDerivedFrom<MonoBehaviour>().First(type => type.FullName == prefix + "LowPolyTerrainMesh").Assembly;
            return assembly.GetType(prefix + name, throwOnError: true);
        }

        private TerrainData data;
        private Terrain source;
        private Component target;
        private Material material;
        private readonly List<Object> owned = new List<Object>();
        private readonly HashSet<string> meshes = new HashSet<string>();

        [SetUp]
        public void SetUp()
        {
            data = new TerrainData { heightmapResolution = 33, alphamapResolution = 16, size = new Vector3(80, 40, 120) };
            owned.Add(data);
            source = Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();
            owned.Add(source.gameObject);
            source.transform.position = new Vector3(-37, 12, 83);
            source.drawTreesAndFoliage = false;
            var output = new GameObject("LowPolyTerrainTest_" + Guid.NewGuid().ToString("N"));
            output.transform.SetParent(source.transform, false);
            target = output.AddComponent(FindType("LowPolyTerrainMesh"));
            Set("sourceTerrain", source);
            Set("resolution", 9);
            Set("vertexJitter", 0f);
            Set("colorVariation", 0f);
            material = new Material(Shader.Find("Dwarf Simulator/Low Poly Vertex Color"));
            owned.Add(material);
            target.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        [TearDown]
        public void TearDown()
        {
            if (source != null)
            {
                foreach (Component component in source.GetComponentsInChildren(FindType("LowPolyTerrainMesh")))
                {
                    string guid = (string)component.GetType().GetField("generatedMeshGuid").GetValue(component);
                    if (!string.IsNullOrEmpty(guid))
                        meshes.Add(AssetDatabase.GUIDToAssetPath(guid));
                }
                foreach (Component road in source.GetComponentsInChildren(FindType("LowPolyRoad")))
                {
                    string guid = (string)road.GetType().GetField("generatedMeshGuid").GetValue(road);
                    if (!string.IsNullOrEmpty(guid)) meshes.Add(AssetDatabase.GUIDToAssetPath(guid));
                }
            }
            Undo.ClearAll();
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null)
                    Object.DestroyImmediate(owned[i]);
            owned.Clear();
            foreach (string path in meshes)
                AssetDatabase.DeleteAsset(path);
            meshes.Clear();
        }

        [Test]
        public void MeshFitsAnOffsetTerrainEvenWhenOutputHasItsOwnTransform()
        {
            SetHeight(0.35f);
            target.transform.localPosition = new Vector3(19, -6, 8);
            target.transform.localRotation = Quaternion.Euler(12, 31, 4);
            target.transform.localScale = new Vector3(1.3f, 0.8f, 2f);
            Build();
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            foreach (Vector3 vertex in Mesh.vertices)
            {
                Vector3 world = target.transform.TransformPoint(vertex);
                Assert.That(world.y, Is.EqualTo(source.transform.position.y + 14f).Within(0.01f));
                min = Vector3.Min(min, world);
                max = Vector3.Max(max, world);
            }
            Assert.That(min.x, Is.EqualTo(source.transform.position.x).Within(0.001f));
            Assert.That(min.z, Is.EqualTo(source.transform.position.z).Within(0.001f));
            Assert.That(max.x, Is.EqualTo(source.transform.position.x + data.size.x).Within(0.001f));
            Assert.That(max.z, Is.EqualTo(source.transform.position.z + data.size.z).Within(0.001f));
            foreach (Vector3 normal in Mesh.normals)
                Assert.That(Vector3.Dot(target.transform.localToWorldMatrix.inverse.transpose.MultiplyVector(normal).normalized,
                    Vector3.up), Is.GreaterThan(0.999f));
        }

        [Test]
        public void PaintedLayersBeyondTheFirstSplatmapAndTheirBlendsAreTransferred()
        {
            AddLayers();
            Paint(0.25f);
            Build();
            AssertColor(new Color(0.75f, 0, 0.25f));
            // Height/slope palette rules must not replace the source paint.
            SetHeight(0.95f);
            Build();
            AssertColor(new Color(0.75f, 0, 0.25f));
        }

        [Test]
        public void SourcePaintKeepsItsLocationOnAnOffsetRectangularTerrain()
        {
            AddLayers();
            var weights = new float[16, 16, 5];
            for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                    weights[z, x, x < 8 ? 0 : 4] = 1f;
            data.SetAlphamaps(0, 0, weights);
            target.transform.localPosition = new Vector3(23, 0, -9);
            Build();
            Vector3[] vertices = Mesh.vertices;
            Color[] colors = Mesh.colors;
            for (int i = 0; i < vertices.Length; i++)
            {
                float x = target.transform.TransformPoint(vertices[i]).x - source.transform.position.x;
                if (x < 20)
                    Assert.That(colors[i].r, Is.GreaterThan(0.99f));
                if (x > 60)
                    Assert.That(colors[i].b, Is.GreaterThan(0.99f));
            }
        }

        [Test]
        public void NonReadableDiffuseTexturesAlsoSupplyLayerColors()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Texture readback requires a graphics device.");
            AddLayers();
            foreach (TerrainLayer layer in data.terrainLayers)
                layer.diffuseTexture.Apply(false, true);
            Paint(1f);
            Build();
            AssertColor(Color.blue);
            foreach (TerrainLayer layer in data.terrainLayers)
                Assert.IsFalse(layer.diffuseTexture.isReadable);
        }

        [Test]
        public void ManualLowPolyPaintSurvivesRebuildingFromTheSource()
        {
            AddLayers();
            Paint(0f);
            Type strokeType = FindType("LowPolyPaintStroke");
            object stroke = Activator.CreateInstance(strokeType);
            strokeType.GetField("localPosition").SetValue(stroke, new Vector2(40, 60));
            strokeType.GetField("radius").SetValue(stroke, 1000f);
            strokeType.GetField("opacity").SetValue(stroke, 1f);
            strokeType.GetField("hardness").SetValue(stroke, 1f);
            strokeType.GetField("layer").SetValue(stroke, Enum.Parse(FindType("LowPolyPaintLayer"), "Snow"));
            ((IList)Get("paintStrokes")).Add(stroke);
            Build();
            Color before = Mesh.colors[0];
            Paint(1f);
            Build();
            AssertColor(before);
            Assert.That(before.b, Is.GreaterThan(0.4f));
        }

        [Test]
        public void RebuildingADuplicateDoesNotOverwriteTheOriginalMesh()
        {
            Build();
            Mesh original = Mesh;
            Component duplicate = Object.Instantiate(target, source.transform);
            Component first = target;
            target = duplicate;
            Build();
            Assert.AreNotSame(original, Mesh);
            Assert.AreNotEqual(first.GetType().GetField("generatedMeshGuid").GetValue(first), Get("generatedMeshGuid"));
        }

        [UnityTest]
        public IEnumerator RaiseLowerAndPaintUpdateWhileTheSourceStaysSelected()
        {
            AddLayers();
            Paint(0f);
            Build();
            Selection.activeGameObject = source.gameObject;
            // A live update must preserve whichever preview the user chose.
            source.drawHeightmap = false;
            target.GetComponent<MeshRenderer>().enabled = true;
            SetHeight(0.6f);
            yield return WaitFor(() => Mathf.Abs(Mesh.bounds.center.y - 24f) < 0.01f);
            Assert.IsFalse(source.drawHeightmap);
            Assert.IsTrue(target.GetComponent<MeshRenderer>().enabled);
            SetHeight(0.1f);
            yield return WaitFor(() => Mathf.Abs(Mesh.bounds.center.y - 4f) < 0.01f);
            Paint(1f);
            yield return WaitFor(() => Mesh.colors[0].b > 0.99f);
            AssertColor(Color.blue);
        }

        [UnityTest]
        public IEnumerator GpuHeightChangesAreReadBackBeforeUpdatingTheMesh()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("GPU terrain painting requires a graphics device.");
            Build();
            Assert.IsTrue(WriteGpuHeightmap(), "The test must exercise an unsynchronized GPU edit.");
            yield return WaitFor(() => Mesh.bounds.center.y > 1f);
            Assert.That(Mesh.bounds.center.y, Is.EqualTo(data.GetInterpolatedHeight(0.5f, 0.5f)).Within(0.01f));
        }

        [Test]
        public void SmallSculptBetweenBaseVerticesSurvivesManualRegeneration()
        {
            Build();
            data.SetHeights(1, 1, new float[,] { { 0.2f } });
            Build();
            Assert.That(Mesh.bounds.max.y, Is.GreaterThan(7.99f), "A brush stroke between base-grid vertices must remain visible.");
        }

        [UnityTest]
        public IEnumerator SmallSculptBetweenBaseVerticesAppearsDuringLiveSync()
        {
            Build();
            data.SetHeights(1, 1, new float[,] { { 0.2f } });
            yield return WaitFor(() => Mesh.bounds.max.y > 7.99f);
        }

        [Test]
        public void SmallPaintPatchBetweenBaseVerticesIsTransferred()
        {
            data.alphamapResolution = 64;
            AddLayers();
            var weights = new float[64, 64, 5];
            for (int z = 0; z < 64; z++)
                for (int x = 0; x < 64; x++)
                    weights[z, x, 0] = 1;
            weights[7, 3, 0] = 0;
            weights[7, 3, 4] = 1;
            data.SetAlphamaps(0, 0, weights);
            Build();
            Assert.That(Mesh.colors.Max(color => color.b), Is.GreaterThan(0.15f));
        }

        [Test]
        public void ManualRegenerationReadsPendingGpuHeightChangesImmediately()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("GPU terrain painting requires a graphics device.");
            Set("liveSync", false);
            Build();
            Assert.IsTrue(WriteGpuHeightmap());
            Build();
            Assert.That(Mesh.bounds.center.y, Is.GreaterThan(1f));
            Assert.That(Mesh.bounds.center.y, Is.EqualTo(data.GetInterpolatedHeight(0.5f, 0.5f)).Within(0.01f));
        }

        [Test]
        public void DownsampledDetailKeepsHeightsInMeters()
        {
            data.heightmapResolution = 65;
            var heights = new float[65, 65];
            for (int z = 0; z < 65; z++)
                for (int x = 0; x < 65; x++)
                    heights[z, x] = 0.25f;
            data.SetHeights(0, 0, heights);
            Set("detailResolution", 33);
            Build();
            Assert.That(Mesh.bounds.center.y, Is.EqualTo(10f).Within(0.01f));
        }

        [Test]
        public void AdaptiveDetailStitchesInteriorEdgesWithoutCracks()
        {
            data.SetHeights(1, 1, new float[,] { { 0.2f } });
            Build();
            AssertNoCracks(Mesh);
        }

        private static void AssertNoCracks(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            int[] indices = mesh.triangles;
            var edges = new Dictionary<string, (int Count, Vector3 A, Vector3 B)>();
            string Key(Vector3 p) => $"{Mathf.RoundToInt(p.x * 1000)}:{Mathf.RoundToInt(p.y * 1000)}:{Mathf.RoundToInt(p.z * 1000)}";
            for (int i = 0; i < indices.Length; i += 3)
                for (int e = 0; e < 3; e++)
                {
                    Vector3 a = vertices[indices[i + e]];
                    Vector3 b = vertices[indices[i + (e + 1) % 3]];
                    string ka = Key(a);
                    string kb = Key(b);
                    string key = string.CompareOrdinal(ka, kb) < 0 ? ka + "|" + kb : kb + "|" + ka;
                    edges.TryGetValue(key, out var value);
                    edges[key] = (value.Count + 1, a, b);
                }
            foreach (var edge in edges.Values)
            {
                if (edge.Count == 2)
                    continue;
                Assert.AreEqual(1, edge.Count);
                bool border = (Mathf.Abs(edge.A.x) < 0.001f && Mathf.Abs(edge.B.x) < 0.001f) ||
                    (Mathf.Abs(edge.A.z) < 0.001f && Mathf.Abs(edge.B.z) < 0.001f) ||
                    (Mathf.Abs(edge.A.x - 80) < 0.001f && Mathf.Abs(edge.B.x - 80) < 0.001f) ||
                    (Mathf.Abs(edge.A.z - 120) < 0.001f && Mathf.Abs(edge.B.z - 120) < 0.001f);
                Assert.IsTrue(border, $"Open edge inside the terrain: {edge.A} -> {edge.B}");
            }
        }

        [Test]
        public void RebuildingTheSameAssetChangesTheRenderedTerrain()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Rendering requires a graphics device.");
            Set("liveSync", false);
            target.gameObject.layer = 30;
            var cameraObject = new GameObject("LowPoly test camera");
            owned.Add(cameraObject);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 80;
            camera.cullingMask = 1 << 30;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.transform.position = source.transform.position + new Vector3(40, 40, -80);
            camera.transform.LookAt(source.transform.position + new Vector3(40, 0, 60));
            var lightObject = new GameObject("LowPoly test light");
            owned.Add(lightObject);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.cullingMask = 1 << 30;
            light.transform.rotation = Quaternion.Euler(60, 0, 0);
            var output = new RenderTexture(128, 128, 24);
            owned.Add(output);
            output.Create();
            var image = new Texture2D(128, 128, TextureFormat.RGB24, false);
            owned.Add(image);
            camera.targetTexture = output;
            float RenderCenter()
            {
                if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null)
                    camera.Render();
                else
                {
                    var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = output };
                    if (!UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(camera, request))
                        Assert.Ignore("The active render pipeline does not support preview requests.");
                    UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, request);
                }
                RenderTexture previousTarget = RenderTexture.active;
                try
                {
                    RenderTexture.active = output;
                    image.ReadPixels(new Rect(0, 0, 128, 128), 0, 0);
                    image.Apply();
                }
                finally { RenderTexture.active = previousTarget; }
                Color32[] pixels = image.GetPixels32();
                double sum = 0;
                int count = 0;
                for (int i = 0; i < pixels.Length; i++)
                    if (pixels[i].r + pixels[i].g + pixels[i].b > 12)
                    {
                        sum += i / 128;
                        count++;
                    }
                Assert.Greater(count, 100, "The test camera must actually render the terrain.");
                return (float)(sum / count);
            }
            SetHeight(0.2f);
            Build();
            Mesh previous = Mesh;
            float before = RenderCenter();
            SetHeight(0.6f);
            Build();
            Assert.AreSame(previous, Mesh);
            Assert.That(RenderCenter() - before, Is.GreaterThan(5f));
        }

        [Test]
        public void RoadSplineKnotsArePlacedOnTheVisibleTerrain()
        {
            SetHeight(0.2f);
            Build();
            Component road = CreateRoad();
            road.transform.localRotation = Quaternion.Euler(0, 27, 0);
            road.transform.localScale = new Vector3(1.2f, 0.8f, 1.1f);
            Spline spline = road.GetComponent<SplineContainer>().Spline;
            Vector3[] before = spline.Select(k => road.transform.TransformPoint((Vector3)k.Position)).ToArray();
            BuildRoad(road);
            for (int k = 0; k < spline.Count; k++)
            {
                Vector3 point = road.transform.TransformPoint((Vector3)spline[k].Position);
                Assert.That(point.x, Is.EqualTo(before[k].x).Within(0.001f));
                Assert.That(point.z, Is.EqualTo(before[k].z).Within(0.001f));
                Assert.That(point.y, Is.EqualTo(source.transform.position.y + 8f).Within(0.01f));
            }
        }

        [UnityTest]
        public IEnumerator RoadsAndTheirSplinesFollowSculptingAutomatically()
        {
            SetHeight(0.2f);
            Build();
            Component road = CreateRoad();
            BuildRoad(road);
            Mesh mesh = road.GetComponent<MeshFilter>().sharedMesh;
            float before = mesh.bounds.center.y;
            SetHeight(0.6f);
            yield return WaitFor(() => road.GetComponent<MeshFilter>().sharedMesh.bounds.center.y > before + 15f);
            Assert.AreSame(mesh, road.GetComponent<MeshFilter>().sharedMesh);
            foreach (BezierKnot knot in road.GetComponent<SplineContainer>().Spline)
                Assert.That(road.transform.TransformPoint((Vector3)knot.Position).y,
                    Is.EqualTo(source.transform.position.y + 24f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator EditingANativeSplineRebuildsTheRoadAndSnapsTheMovedKnot()
        {
            SetHeight(0.2f);
            Build();
            Component road = CreateRoad();
            BuildRoad(road);
            Spline spline = road.GetComponent<SplineContainer>().Spline;
            BezierKnot knot = spline[0];
            knot.Position += new Unity.Mathematics.float3(2f, 80f, 0f);
            spline[0] = knot;
            yield return WaitFor(() => Mathf.Abs(road.transform.TransformPoint((Vector3)spline[0].Position).y -
                source.transform.position.y - 8f) < 0.01f);
            Assert.That((float)spline[0].Position.x, Is.EqualTo(-10f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator BridgesKeepTheirHeightsWhenTheTerrainChanges()
        {
            SetHeight(0.2f);
            Build();
            Component road = CreateRoad();
            road.GetType().GetField("followTerrain").SetValue(road, false);
            BuildRoad(road);
            Vector3[] before = road.GetComponent<MeshFilter>().sharedMesh.vertices;
            BezierKnot first = road.GetComponent<SplineContainer>().Spline[0];
            SetHeight(0.6f);
            yield return WaitFor(() => Mathf.Abs(Mesh.bounds.center.y - 24f) < 0.01f);
            double deadline = EditorApplication.timeSinceStartup + 0.35;
            while (EditorApplication.timeSinceStartup < deadline) yield return null;
            CollectionAssert.AreEqual(before, road.GetComponent<MeshFilter>().sharedMesh.vertices);
            Assert.AreEqual(first, road.GetComponent<SplineContainer>().Spline[0]);
        }

        [Test]
        public void SplineHeightSnappingCanBeDisabled()
        {
            SetHeight(0.2f);
            Build();
            Component road = CreateRoad();
            road.GetType().GetField("snapSplineToTerrain").SetValue(road, false);
            BezierKnot before = road.GetComponent<SplineContainer>().Spline[0];
            BuildRoad(road);
            Assert.AreEqual(before, road.GetComponent<SplineContainer>().Spline[0]);
        }

        [UnityTest]
        public IEnumerator ABrushRebuildsOnlyItsPreviewChunkAndCommitsOnRelease()
        {
            data.heightmapResolution = 129;
            Set("resolution", 33);
            Build();
            Type preview = FindType("Editor.LowPolyTerrainPreview");
            Type sync = FindType("Editor.LowPolyTerrainLiveSync");
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            sync.GetMethod("BeginGesture", flags).Invoke(null, new object[] { source });
            Mesh persistent = Mesh;
            try
            {
                data.SetHeights(5, 7, new float[,] { { 0.2f } });
                yield return WaitFor(() => !target.GetComponent<MeshRenderer>().enabled);
                int touched = (int)preview.GetProperty("LastRebuiltChunks", flags).GetValue(null);
                int total = (int)preview.GetMethod("FullChunkCount", flags).Invoke(null, new object[] { target });
                Assert.That(touched, Is.GreaterThan(0).And.LessThan(total));
                Assert.That(persistent.bounds.max.y, Is.LessThan(0.01f), "The saved mesh must not be rewritten during the gesture.");
                Assert.IsTrue(target.GetComponentsInChildren<MeshFilter>(true).Any(filter =>
                    filter != target.GetComponent<MeshFilter>() && filter.sharedMesh != null && filter.sharedMesh.bounds.max.y > 7.99f));
            }
            finally { sync.GetMethod("EndGesture", flags).Invoke(null, null); }
            yield return WaitFor(() => target.GetComponent<MeshRenderer>().enabled && Mesh.bounds.max.y > 7.99f);
            Assert.AreSame(persistent, Mesh);
        }

        [TestCase(33, 32)]
        [TestCase(30, 35)]
        public void PartialUpdatesAcrossChunkBordersKeepCoverageAndClosedEdges(int baseResolution, int boundary)
        {
            Vector3 size = data.size;
            data.heightmapResolution = 129;
            data.size = size;
            Set("resolution", baseResolution);
            Build();
            data.SetHeights(boundary, 17, new float[,] { { 0.2f } });
            Type preview = FindType("Editor.LowPolyTerrainPreview");
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            Assert.IsTrue((bool)preview.GetMethod("UpdateRegion", flags).Invoke(null,
                new object[] { target, new RectInt(boundary, 17, 1, 1), false }));
            Assert.IsTrue((bool)preview.GetMethod("Commit", flags).Invoke(null, new object[] { target }));
            Assert.That(Mesh.bounds.max.y, Is.GreaterThan(7.99f));
            double area = 0;
            Vector3[] vertices = Mesh.vertices;
            int[] indices = Mesh.triangles;
            for (int i = 0; i < indices.Length; i += 3)
                area += Mathf.Abs(Vector3.Cross(vertices[indices[i + 1]] - vertices[indices[i]],
                    vertices[indices[i + 2]] - vertices[indices[i]]).y) * 0.5;
            Assert.That(area, Is.EqualTo(80f * 120f).Within(0.1f));
            AssertNoCracks(Mesh);
        }

        [UnityTest]
        public IEnumerator RoadRecalculationWaitsUntilTheTerrainGestureEnds()
        {
            SetHeight(0.2f);
            Build();
            Component road = CreateRoad();
            BuildRoad(road);
            BezierKnot before = road.GetComponent<SplineContainer>().Spline[1];
            Type sync = FindType("Editor.LowPolyTerrainLiveSync");
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            sync.GetMethod("BeginGesture", flags).Invoke(null, new object[] { source });
            try
            {
                SetHeight(0.6f);
                yield return WaitFor(() => !target.GetComponent<MeshRenderer>().enabled);
                double deadline = EditorApplication.timeSinceStartup + 0.3;
                while (EditorApplication.timeSinceStartup < deadline) yield return null;
                Assert.AreEqual(before, road.GetComponent<SplineContainer>().Spline[1]);
            }
            finally { sync.GetMethod("EndGesture", flags).Invoke(null, null); }
            yield return WaitFor(() => Mathf.Abs(road.transform.TransformPoint((Vector3)road.GetComponent<SplineContainer>().Spline[1].Position).y -
                source.transform.position.y - 24f) < 0.01f);
        }

        [Test]
        public void LifecycleFlushIncludesTheLastPendingStrokeAndItsRoad()
        {
            SetHeight(0.2f);
            Build();
            Component road = CreateRoad();
            BuildRoad(road);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            Type sync = FindType("Editor.LowPolyTerrainLiveSync");
            sync.GetMethod("BeginGesture", flags).Invoke(null, new object[] { source });
            try
            {
                SetHeight(0.6f);
                FindType("Editor.LowPolyTerrainPreview").GetMethod("FlushAndRelease", flags).Invoke(null, null);
                Assert.IsTrue(target.GetComponent<MeshRenderer>().enabled);
                Assert.That(Mesh.bounds.center.y, Is.EqualTo(24f).Within(0.01f));
                Assert.That(road.transform.TransformPoint((Vector3)road.GetComponent<SplineContainer>().Spline[1].Position).y,
                    Is.EqualTo(source.transform.position.y + 24f).Within(0.01f));
            }
            finally { sync.GetMethod("EndGesture", flags).Invoke(null, null); }
        }

        [UnityTest]
        public IEnumerator TreeBrushAddsAndRemovesPrefabsWithoutRebuildingTheTerrain()
        {
            GameObject prototype = GameObject.CreatePrimitive(PrimitiveType.Cube);
            string path = "Assets/TreeBrushTest_" + Guid.NewGuid().ToString("N") + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(prototype, path);
            Object.DestroyImmediate(prototype);
            meshes.Add(path);
            data.treePrototypes = new[] { new TreePrototype { prefab = prefab } };
            source.drawTreesAndFoliage = true;
            Set("useGeneratedMeshCollider", true);
            Build();
            FindType("Editor.LowPolyTerrainTrees").GetMethod("SetPreview", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { target, false, true });
            Assert.IsTrue(source.GetComponent<TerrainCollider>().enabled);
            Assert.IsFalse(target.GetComponent<MeshCollider>().enabled);
            int revision = EditorUtility.GetDirtyCount(Mesh);
            TreeInstance Tree(float x) => new TreeInstance { position = new Vector3(x, 0, 0.5f),
                prototypeIndex = 0, widthScale = 1, heightScale = 1, color = Color.white, lightmapColor = Color.white };
            GameObject Root() => (GameObject)target.GetType().GetField("generatedTrees").GetValue(target);
            data.SetTreeInstances(new[] { Tree(0.25f), Tree(0.5f) }, false);
            EditorUtility.SetDirty(data);
            yield return WaitFor(() => Root() != null && Root().transform.childCount == 2);
            GameObject root = Root();
            GameObject first = root.transform.GetChild(0).gameObject;
            GameObject second = root.transform.GetChild(1).gameObject;
            data.SetTreeInstances(new[] { Tree(0.25f), Tree(0.5f), Tree(0.75f) }, false);
            EditorUtility.SetDirty(data);
            yield return WaitFor(() => Root().transform.childCount == 3);
            Assert.AreSame(root, Root());
            Assert.AreSame(first, root.transform.GetChild(0).gameObject);
            Assert.AreSame(second, root.transform.GetChild(1).gameObject);
            data.SetTreeInstances(new[] { Tree(0.5f), Tree(0.75f) }, false);
            EditorUtility.SetDirty(data);
            yield return WaitFor(() => Root().transform.childCount == 2);
            Assert.AreSame(second, root.transform.GetChild(0).gameObject);
            Assert.IsTrue(first == null);
            data.SetTreeInstances(new[] { Tree(0.5f), Tree(0.85f) }, false);
            EditorUtility.SetDirty(data);
            yield return WaitFor(() => Mathf.Abs(root.transform.GetChild(1).position.x - source.transform.position.x - data.size.x * 0.85f) < 0.01f);
            Assert.AreSame(second, root.transform.GetChild(0).gameObject);
            Assert.AreEqual(revision, EditorUtility.GetDirtyCount(Mesh), "Tree painting must not rebuild the terrain or its dependent fields.");
            Assert.IsTrue(source.GetComponent<TerrainCollider>().enabled);
            Assert.AreEqual(0f, source.treeDistance, "Native trees must stay hidden while the fitted prefabs are displayed.");
        }

        private Component CreateRoad()
        {
            var go = new GameObject("LowPoly road test");
            go.transform.SetParent(source.transform, false);
            go.transform.localPosition = new Vector3(40, 0, 60);
            Component road = go.AddComponent(FindType("LowPolyRoad"));
            road.GetType().GetField("terrainSource").SetValue(road, source);
            road.GetComponent<MeshRenderer>().sharedMaterial = material;
            var spline = new Spline();
            spline.Add(new BezierKnot(new Vector3(-12, 10, -16)), TangentMode.AutoSmooth);
            spline.Add(new BezierKnot(new Vector3(0, 10, 0)), TangentMode.AutoSmooth);
            spline.Add(new BezierKnot(new Vector3(12, 10, 16)), TangentMode.AutoSmooth);
            road.GetComponent<SplineContainer>().Splines = new[] { spline };
            return road;
        }

        private void BuildRoad(Component road)
        {
            object[] args = { road, null, false };
            bool success = (bool)FindType("Editor.LowPolyWorldMeshBuilder").GetMethod("TryBuildRoad", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);
            Assert.IsTrue(success, args[1] as string);
            string guid = (string)road.GetType().GetField("generatedMeshGuid").GetValue(road);
            if (!string.IsNullOrEmpty(guid)) meshes.Add(AssetDatabase.GUIDToAssetPath(guid));
        }

        private bool WriteGpuHeightmap()
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture paint = RenderTexture.GetTemporary(data.heightmapTexture.descriptor);
            bool notified = false;
            TerrainCallbacks.HeightmapChangedCallback callback = (terrain, region, synced) =>
            {
                if (terrain == source && !synced)
                    notified = true;
            };
            TerrainCallbacks.heightmapChanged += callback;
            try
            {
                Graphics.Blit(Texture2D.grayTexture, paint);
                RenderTexture.active = paint;
                data.CopyActiveRenderTextureToHeightmap(new RectInt(0, 0, 33, 33), Vector2Int.zero,
                    TerrainHeightmapSyncControl.None);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(paint);
                TerrainCallbacks.heightmapChanged -= callback;
            }
            return notified;
        }

        [UnityTest]
        public IEnumerator DisablingLiveSyncLeavesTheMeshUnchanged()
        {
            Build();
            Set("liveSync", false);
            SetHeight(0.5f);
            double deadline = EditorApplication.timeSinceStartup + 0.4;
            while (EditorApplication.timeSinceStartup < deadline)
                yield return null;
            Assert.That(Mesh.bounds.center.y, Is.EqualTo(0f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator UndoAndRedoRestoreTheDerivedRelief()
        {
            Build();
            Undo.ClearAll();
            Undo.RegisterCompleteObjectUndo(data, "Test terrain sculpt");
            SetHeight(0.5f);
            Undo.FlushUndoRecordObjects();
            yield return WaitFor(() => Mathf.Abs(Mesh.bounds.center.y - 20f) < 0.01f);
            Undo.PerformUndo();
            yield return WaitFor(() => Mathf.Abs(Mesh.bounds.center.y) < 0.01f);
            Undo.PerformRedo();
            yield return WaitFor(() => Mathf.Abs(Mesh.bounds.center.y - 20f) < 0.01f);
        }

        private Mesh Mesh => target.GetComponent<MeshFilter>().sharedMesh;
        private object Get(string name) => target.GetType().GetField(name).GetValue(target);
        private void Set(string name, object value) => target.GetType().GetField(name).SetValue(target, value);

        private void Build()
        {
            FindType("Editor.LowPolyWorldMeshBuilder").GetMethod("BuildTerrain", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { target, material, null, false });
            meshes.Add(AssetDatabase.GUIDToAssetPath((string)Get("generatedMeshGuid")));
        }

        private void SetHeight(float height)
        {
            var heights = new float[33, 33];
            for (int z = 0; z < 33; z++)
                for (int x = 0; x < 33; x++)
                    heights[z, x] = height;
            data.SetHeights(0, 0, heights);
        }

        private void AddLayers()
        {
            var layers = new TerrainLayer[5];
            for (int i = 0; i < layers.Length; i++)
            {
                var texture = new Texture2D(2, 2);
                texture.SetPixels(Enumerable.Repeat(i == 4 ? Color.blue : Color.red, 4).ToArray());
                texture.Apply();
                layers[i] = new TerrainLayer { diffuseTexture = texture };
                owned.Add(texture);
                owned.Add(layers[i]);
            }
            data.terrainLayers = layers;
        }

        private void Paint(float blue)
        {
            var weights = new float[16, 16, 5];
            for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                {
                    weights[z, x, 0] = 1f - blue;
                    weights[z, x, 4] = blue;
                }
            data.SetAlphamaps(0, 0, weights);
        }

        private void AssertColor(Color expected)
        {
            foreach (Color color in Mesh.colors)
            {
                Assert.That(color.r, Is.EqualTo(expected.r).Within(0.005f));
                Assert.That(color.g, Is.EqualTo(expected.g).Within(0.005f));
                Assert.That(color.b, Is.EqualTo(expected.b).Within(0.005f));
            }
        }

        private static IEnumerator WaitFor(Func<bool> predicate)
        {
            double deadline = EditorApplication.timeSinceStartup + 4;
            while (!predicate() && EditorApplication.timeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(predicate(), "The low-poly mesh did not follow the Terrain edit.");
        }
    }
}
