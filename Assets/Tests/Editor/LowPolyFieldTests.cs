using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DwarfSimulator.Tests
{
    public class LowPolyFieldTests
    {
        private TerrainData data;
        private Terrain terrain;
        private Component lowPoly;
        private Component field;
        private Material material;
        private object surface;
        private readonly List<Object> owned = new List<Object>();
        private readonly HashSet<string> assets = new HashSet<string>();
        private static readonly Vector3[] Outline =
        {
            new Vector3(-12, 0, -12), new Vector3(12, 0, -12), new Vector3(12, 0, -2),
            new Vector3(0, 0, -2), new Vector3(0, 0, 12), new Vector3(-12, 0, 12)
        };

        private static Type TypeOf(string name)
        {
            const string prefix = "DwarfSimulator.LowPolyWorld.";
            Assembly assembly = name.StartsWith("Editor.", StringComparison.Ordinal)
                ? TypeCache.GetTypesDerivedFrom<EditorWindow>().First(type => type.FullName == prefix + "Editor.LowPolyWorldTool").Assembly
                : TypeCache.GetTypesDerivedFrom<MonoBehaviour>().First(type => type.FullName == prefix + "LowPolyField").Assembly;
            return assembly.GetType(prefix + name, true);
        }

        [SetUp]
        public void SetUp()
        {
            data = new TerrainData { heightmapResolution = 33, size = new Vector3(64, 20, 64) };
            owned.Add(data);
            var heights = new float[33, 33];
            for (int z = 0; z < 33; z++)
                for (int x = 0; x < 33; x++)
                    heights[z, x] = 0.1f + 0.4f * Mathf.Max(0, 1f - Vector2.Distance(new Vector2(x, z), new Vector2(16, 16)) / 18f);
            data.SetHeights(0, 0, heights);
            terrain = Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();
            terrain.transform.position = new Vector3(17, 9, -23);
            terrain.drawTreesAndFoliage = false;
            owned.Add(terrain.gameObject);
            material = new Material(Shader.Find("Dwarf Simulator/Low Poly Vertex Color"));
            owned.Add(material);
            var meshObject = new GameObject("FieldTestTerrain_" + Guid.NewGuid().ToString("N"));
            meshObject.transform.SetParent(terrain.transform, false);
            lowPoly = meshObject.AddComponent(TypeOf("LowPolyTerrainMesh"));
            Set(lowPoly, "sourceTerrain", terrain);
            Set(lowPoly, "resolution", 9);
            Invoke("Editor.LowPolyWorldMeshBuilder", "BuildTerrain", new object[] { lowPoly, material, null, false });
            Track(lowPoly, "generatedMeshGuid");
            surface = Activator.CreateInstance(TypeOf("Editor.LowPolyTerrainSurface"), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { lowPoly.GetComponent<MeshFilter>() }, null);
            var fieldObject = new GameObject("FieldTest_" + Guid.NewGuid().ToString("N"));
            fieldObject.transform.SetParent(terrain.transform, false);
            fieldObject.transform.localPosition = new Vector3(32, 0, 32);
            field = fieldObject.AddComponent(TypeOf("LowPolyField"));
            Set(field, "terrainSource", terrain);
            Set(field, "boundary", Outline.ToList());
            Set(field, "plantCorn", true);
            field.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        [TearDown]
        public void TearDown()
        {
            if (terrain != null)
            {
                foreach (Component component in terrain.GetComponentsInChildren(TypeOf("LowPolyField"), true))
                {
                    Track(component, "generatedSoilGuid");
                    Track(component, "generatedCornGuid");
                    Track(component, "generatedCornFarGuid");
                }
                Track(lowPoly, "generatedMeshGuid");
            }
            Undo.ClearAll();
            for (int i = owned.Count - 1; i >= 0; i--)
                if (owned[i] != null)
                    Object.DestroyImmediate(owned[i]);
            owned.Clear();
            foreach (string path in assets)
                AssetDatabase.DeleteAsset(path);
            assets.Clear();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ConcaveBoundaryIsCoveredExactlyInEitherWinding(bool reverse)
        {
            Set(field, "showFurrows", false);
            if (reverse)
                Set(field, "boundary", Outline.Reverse().ToList());
            var output = Create();
            Assert.That(ProjectedArea(output.Soil), Is.EqualTo(408).Within(0.01));
            Vector3[] vertices = output.Soil.vertices;
            int[] triangles = output.Soil.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 center = (vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3;
                Assert.IsTrue(InsideL(center), "The concave notch must remain outside the field.");
            }
        }

        [Test]
        public void FurrowsKeepTheBoundaryAndMatchTheVisibleTerrainFacets()
        {
            Set(field, "rowAngle", 37f);
            var output = Create();
            Assert.That(ProjectedArea(output.Soil), Is.EqualTo(408).Within(0.02));
            Vector3[] vertices = output.Soil.vertices;
            int[] triangles = output.Soil.triangles;
            foreach (Vector3 vertex in vertices)
                AssertOnGround(field.transform.TransformPoint(vertex));
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 center = (vertices[triangles[i]] + vertices[triangles[i + 1]] + vertices[triangles[i + 2]]) / 3;
                AssertOnGround(field.transform.TransformPoint(center));
            }
            Assert.Greater(output.Soil.colors.Distinct().Count(), 1);
        }

        [Test]
        public void CornRootsRespectTheConcaveEdgeMarginAndAreDeterministic()
        {
            Set(field, "rowAngle", 23f);
            var first = Create();
            var second = Create();
            Assert.Greater(first.Roots.Count, 50);
            Assert.Greater(first.Corn.vertexCount, first.Roots.Count * 60);
            CollectionAssert.AreEqual(first.Roots, second.Roots);
            CollectionAssert.AreEqual(first.Corn.vertices, second.Corn.vertices);
            foreach (Vector3 root in first.Roots)
            {
                AssertOnGround(root);
                Vector3 local = field.transform.InverseTransformPoint(root);
                Assert.IsTrue(InsideL(local));
                for (int i = 0; i < Outline.Length; i++)
                {
                    Vector2 a = new Vector2(Outline[i].x, Outline[i].z);
                    Vector2 b = new Vector2(Outline[(i + 1) % Outline.Length].x, Outline[(i + 1) % Outline.Length].z);
                    Vector2 p = new Vector2(local.x, local.z);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, b - a) / (b - a).sqrMagnitude);
                    Assert.That(Vector2.Distance(p, a + (b - a) * t), Is.GreaterThanOrEqualTo(0.649f));
                }
            }
        }

        [Test]
        public void BareFieldRemovesThePlantationAndKeepsTheSoil()
        {
            Assert.IsTrue(Build());
            GameObject crops = (GameObject)Get(field, "generatedCorn");
            Assert.IsTrue(crops.activeSelf);
            Set(field, "plantCorn", false);
            Assert.IsTrue(Build());
            Assert.IsFalse(crops.activeSelf);
            Assert.AreEqual(0, Get(field, "generatedPlantCount"));
            Assert.Greater(field.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0);
            Assert.AreEqual(0, crops.GetComponent<MeshFilter>().sharedMesh.vertexCount);
        }

        [Test]
        public void CrossingContourKeepsLastValidResultAndPlantBudgetAdaptsDensity()
        {
            Assert.IsTrue(Build());
            Mesh previous = field.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] before = previous.vertices;
            Set(field, "boundary", new List<Vector3>
            {
                new Vector3(-10, 0, -10), new Vector3(10, 0, 10),
                new Vector3(-10, 0, 10), new Vector3(10, 0, -10)
            });
            Assert.IsFalse(Build());
            Assert.AreSame(previous, field.GetComponent<MeshFilter>().sharedMesh);
            CollectionAssert.AreEqual(before, previous.vertices);
            Set(field, "boundary", Outline.ToList());
            Set(field, "maximumPlants", 5);
            Assert.IsTrue(Build());
            Assert.That((int)Get(field, "generatedPlantCount"), Is.InRange(1, 5));
            GameObject crops = (GameObject)Get(field, "generatedCorn");
            Assert.IsFalse(crops.GetComponent<MeshRenderer>().enabled);
            Assert.IsNotNull(crops.GetComponent(TypeOf("LowPolyFieldPlants")));
        }

        [Test]
        public void ATransformedFieldStillDrapesOntoTheGround()
        {
            field.transform.localRotation = Quaternion.Euler(0, 31, 0);
            field.transform.localScale = new Vector3(0.8f, 1.4f, 1.15f);
            var output = Create();
            foreach (Vector3 vertex in output.Soil.vertices)
                AssertOnGround(field.transform.TransformPoint(vertex));
            foreach (Vector3 root in output.Roots)
                AssertOnGround(root);
        }

        [Test]
        public void AFieldCanAlsoFollowTheUnityHeightmapDirectly()
        {
            Set(field, "followLowPolySurface", false);
            var heights = new float[33, 33];
            for (int z = 0; z < 33; z++)
                for (int x = 0; x < 33; x++)
                    heights[z, x] = 0.1f + x * 0.005f + z * 0.003f;
            data.SetHeights(0, 0, heights);
            var output = Create();
            Assert.That(ProjectedArea(output.Soil), Is.EqualTo(408).Within(0.02));
            foreach (Vector3 vertex in output.Soil.vertices)
            {
                Vector3 world = field.transform.TransformPoint(vertex);
                float expected = terrain.SampleHeight(world) + terrain.transform.position.y + 0.035f;
                Assert.That(world.y, Is.EqualTo(expected).Within(0.003f));
            }
            foreach (Vector3 root in output.Roots)
                Assert.That(root.y, Is.EqualTo(terrain.SampleHeight(root) + terrain.transform.position.y + 0.035f).Within(0.003f));
        }

        [Test]
        public void CollinearBorderPointsAreAccepted()
        {
            var outline = Outline.ToList();
            outline.Insert(1, new Vector3(0, 0, -12));
            Set(field, "boundary", outline);
            Assert.That(ProjectedArea(Create().Soil), Is.EqualTo(408).Within(0.02));
        }

        [Test]
        public void SoilFadesAtTheBoundaryAndStaysOpaqueInside()
        {
            var output = Create();
            Vector3[] vertices = output.Soil.vertices;
            Color[] colors = output.Soil.colors;
            int border = 0;
            int faded = 0;
            int interior = 0;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 point = vertices[i];
                float distance = float.PositiveInfinity;
                for (int edge = 0; edge < Outline.Length; edge++)
                {
                    Vector2 a = new Vector2(Outline[edge].x, Outline[edge].z);
                    Vector2 b = new Vector2(Outline[(edge + 1) % Outline.Length].x, Outline[(edge + 1) % Outline.Length].z);
                    Vector2 p = new Vector2(point.x, point.z);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, b - a) / (b - a).sqrMagnitude);
                    distance = Mathf.Min(distance, Vector2.Distance(p, a + (b - a) * t));
                }
                if (distance < 0.0001f)
                {
                    Assert.That(colors[i].a, Is.LessThan(0.001f));
                    border++;
                }
                if (distance > 4f)
                {
                    Assert.That(colors[i].a, Is.EqualTo(1f).Within(0.001f));
                    interior++;
                }
                if (colors[i].a > 0.05f && colors[i].a < 0.95f)
                    faded++;
            }
            Assert.Greater(border, 0);
            Assert.Greater(faded, 20);
            Assert.Greater(interior, 0);
            Assert.That(ProjectedArea(output.Soil), Is.EqualTo(408).Within(0.02f));
        }

        [Test]
        public void AZeroBlendWidthCanKeepAnOpaqueBorder()
        {
            Set(field, "borderBlendWidth", 0f);
            foreach (Color color in Create().Soil.colors)
                Assert.That(color.a, Is.EqualTo(1f));
        }

        [Test]
        public void OnlyTheSoilUsesAFadingMaterialEvenAfterRepeatedGeneration()
        {
            Assert.IsTrue(Build());
            Assert.IsTrue(Build());
            Material soil = field.GetComponent<MeshRenderer>().sharedMaterial;
            Material crops = ((GameObject)Get(field, "generatedCorn")).GetComponent<MeshRenderer>().sharedMaterial;
            Assert.IsTrue(soil.IsKeywordEnabled("_FIELD_FADE"));
            Assert.IsFalse(crops.IsKeywordEnabled("_FIELD_FADE"));
            Assert.That(soil.renderQueue, Is.EqualTo(3000));
            Assert.That(crops.renderQueue, Is.LessThan(3000));
            Assert.That(soil.GetFloat("_ZWrite"), Is.EqualTo(0f));
        }

        [Test]
        public void BorderEditingCanHitTheGeneratedColliderWhenTheSourceColliderIsDisabled()
        {
            MeshCollider collider = lowPoly.GetComponent<MeshCollider>();
            collider.sharedMesh = lowPoly.GetComponent<MeshFilter>().sharedMesh;
            collider.enabled = true;
            terrain.GetComponent<TerrainCollider>().enabled = false;
            Physics.SyncTransforms();
            Ray ray = new Ray(field.transform.position + Vector3.up * 100, Vector3.down);
            object[] args = { terrain, ray, default(RaycastHit) };
            Assert.IsTrue((bool)Invoke("Editor.LowPolyFieldEditor", "TryGroundHit", args));
            Assert.AreSame(collider, ((RaycastHit)args[2]).collider);
        }

        [Test]
        public void DuplicatedFieldsOwnSeparateSoilAndCornAssets()
        {
            Assert.IsTrue(Build());
            Component original = field;
            Mesh soil = original.GetComponent<MeshFilter>().sharedMesh;
            field = Object.Instantiate(field, terrain.transform);
            Assert.IsTrue(Build());
            Assert.AreNotSame(soil, field.GetComponent<MeshFilter>().sharedMesh);
            Assert.AreNotEqual(Get(original, "generatedSoilGuid"), Get(field, "generatedSoilGuid"));
            Assert.AreNotEqual(Get(original, "generatedCornGuid"), Get(field, "generatedCornGuid"));
        }

        [UnityTest]
        public IEnumerator TerrainSculptingRefitsSoilAndCornWithoutManualRegeneration()
        {
            Assert.IsTrue(Build());
            var heights = new float[33, 33];
            for (int z = 0; z < 33; z++)
                for (int x = 0; x < 33; x++)
                    heights[z, x] = 0.7f;
            data.SetHeights(0, 0, heights);
            yield return WaitFor(() => Mathf.Abs(field.GetComponent<MeshFilter>().sharedMesh.bounds.center.y - 14.035f) < 0.01f);
            GameObject crops = (GameObject)Get(field, "generatedCorn");
            Component instances = crops.GetComponent(TypeOf("LowPolyFieldPlants"));
            Vector3[] roots = (Vector3[])Get(instances, "roots");
            Assert.IsNotEmpty(roots);
            foreach (Vector3 root in roots)
                Assert.That(root.y, Is.EqualTo(14.035f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator UndoAndRedoRestoreThePlantationSettingAndGeometry()
        {
            Assert.IsTrue(Build());
            Undo.ClearAll();
            Undo.RegisterCompleteObjectUndo(field, "Test plantation");
            Set(field, "plantCorn", false);
            Invoke("Editor.LowPolyFieldLiveSync", "Queue", new object[] { field, false });
            Undo.FlushUndoRecordObjects();
            yield return WaitFor(() => !( (GameObject)Get(field, "generatedCorn")).activeSelf);
            Undo.PerformUndo();
            yield return WaitFor(() => ((GameObject)Get(field, "generatedCorn")).activeSelf && (int)Get(field, "generatedPlantCount") > 0);
            Undo.PerformRedo();
            yield return WaitFor(() => !((GameObject)Get(field, "generatedCorn")).activeSelf);
        }

        [UnityTest]
        public IEnumerator FieldRecalculationWaitsUntilTheTerrainGestureEnds()
        {
            Assert.IsTrue(Build());
            Mesh soil = field.GetComponent<MeshFilter>().sharedMesh;
            Bounds before = soil.bounds;
            Type sync = TypeOf("Editor.LowPolyTerrainLiveSync");
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            sync.GetMethod("BeginGesture", flags).Invoke(null, new object[] { terrain });
            try
            {
                var heights = new float[33, 33];
                for (int z = 0; z < 33; z++)
                    for (int x = 0; x < 33; x++) heights[z, x] = 0.7f;
                data.SetHeights(0, 0, heights);
                yield return WaitFor(() => !lowPoly.GetComponent<MeshRenderer>().enabled);
                double deadline = EditorApplication.timeSinceStartup + 0.3;
                while (EditorApplication.timeSinceStartup < deadline) yield return null;
                Assert.AreEqual(before, soil.bounds);
            }
            finally { sync.GetMethod("EndGesture", flags).Invoke(null, null); }
            yield return WaitFor(() => Mathf.Abs(soil.bounds.center.y - 14.035f) < 0.01f);
        }

        [Test]
        public void ClickDrawingSupportsMoreThanFivePoints()
        {
            Invoke("Editor.LowPolyFieldDrawing", "Begin", new object[] { field, false });
            try
            {
                foreach (Vector3 point in new[]
                {
                    new Vector3(-10, 0, -10), new Vector3(0, 0, -12), new Vector3(10, 0, -10), new Vector3(12, 0, 0),
                    new Vector3(10, 0, 10), new Vector3(0, 0, 12), new Vector3(-10, 0, 10), new Vector3(-12, 0, 0)
                }) Invoke("Editor.LowPolyFieldDrawing", "AddPoint", new object[] { field.transform.TransformPoint(point) });
                Assert.IsNull(field.GetComponent<MeshFilter>().sharedMesh, "Do not generate a mesh on each click.");
                Assert.IsTrue((bool)Invoke("Editor.LowPolyFieldDrawing", "Finish", new object[0]));
                Assert.AreEqual(8, ((List<Vector3>)Get(field, "boundary")).Count);
                Assert.Greater(field.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0);
            }
            finally { Invoke("Editor.LowPolyFieldDrawing", "Cancel", new object[0]); }
        }

        [Test]
        public void ClickDrawingCancellationPreservesTheExistingContour()
        {
            var before = ((List<Vector3>)Get(field, "boundary")).ToArray();
            Invoke("Editor.LowPolyFieldDrawing", "Begin", new object[] { field, false });
            Invoke("Editor.LowPolyFieldDrawing", "AddPoint", new object[] { field.transform.position });
            Invoke("Editor.LowPolyFieldDrawing", "Cancel", new object[0]);
            CollectionAssert.AreEqual(before, (List<Vector3>)Get(field, "boundary"));
            Assert.IsNotNull(field);
        }

        [Test]
        public void ClickDrawingRejectsACrossingContourWithoutReplacingTheOldOne()
        {
            var before = ((List<Vector3>)Get(field, "boundary")).ToArray();
            Invoke("Editor.LowPolyFieldDrawing", "Begin", new object[] { field, false });
            try
            {
                foreach (Vector3 point in new[] { new Vector3(-10, 0, -10), new Vector3(10, 0, 10),
                    new Vector3(-10, 0, 10), new Vector3(10, 0, -10) })
                    Invoke("Editor.LowPolyFieldDrawing", "AddPoint", new object[] { field.transform.TransformPoint(point) });
                Assert.IsFalse((bool)Invoke("Editor.LowPolyFieldDrawing", "Finish", new object[0]));
                CollectionAssert.AreEqual(before, (List<Vector3>)Get(field, "boundary"));
                Assert.IsTrue((bool)Invoke("Editor.LowPolyFieldDrawing", "IsDrawing", new object[] { field }));
            }
            finally { Invoke("Editor.LowPolyFieldDrawing", "Cancel", new object[0]); }
        }

        private (Mesh Soil, Mesh Corn, List<Vector3> Roots) Create()
        {
            object[] args = { field, null, null, null, null, null };
            Assert.IsTrue((bool)Invoke("Editor.LowPolyFieldBuilder", "TryCreateMeshes", args), args[5] as string);
            owned.Add((Mesh)args[1]);
            owned.Add((Mesh)args[2]);
            return ((Mesh)args[1], (Mesh)args[2], (List<Vector3>)args[3]);
        }

        private bool Build()
        {
            object[] args = { field, null, false };
            bool result = (bool)Invoke("Editor.LowPolyFieldBuilder", "TryBuild", args);
            Track(field, "generatedSoilGuid");
            Track(field, "generatedCornGuid");
            Track(field, "generatedCornFarGuid");
            return result;
        }

        private void AssertOnGround(Vector3 point)
        {
            object[] args = { point, 0f, 0, Vector2.zero };
            Assert.IsTrue((bool)surface.GetType().GetMethod("Sample", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(surface, args));
            Assert.That(point.y, Is.EqualTo((float)args[1] + 0.035f).Within(0.003f));
        }

        private float ProjectedArea(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            double area = 0;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 ab = vertices[triangles[i + 1]] - vertices[triangles[i]];
                Vector3 ac = vertices[triangles[i + 2]] - vertices[triangles[i]];
                area += Mathf.Abs(ab.x * ac.z - ab.z * ac.x) * 0.5;
            }
            return (float)area;
        }

        private static bool InsideL(Vector3 point) => point.x >= -12.001f && point.x <= 12.001f &&
            point.z >= -12.001f && point.z <= 12.001f && (point.x <= 0.001f || point.z <= -1.999f);

        private void Track(Component component, string name)
        {
            if (component == null)
                return;
            string guid = (string)Get(component, name);
            if (!string.IsNullOrEmpty(guid))
                assets.Add(AssetDatabase.GUIDToAssetPath(guid));
        }

        private static object Get(Component component, string name) => component.GetType().GetField(name).GetValue(component);
        private static void Set(Component component, string name, object value) => component.GetType().GetField(name).SetValue(component, value);
        private static object Invoke(string type, string method, object[] args) =>
            TypeOf(type).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);

        private static IEnumerator WaitFor(Func<bool> predicate)
        {
            double deadline = EditorApplication.timeSinceStartup + 5;
            while (!predicate() && EditorApplication.timeSinceStartup < deadline)
                yield return null;
            Assert.IsTrue(predicate(), "The field did not follow the edit.");
        }
    }
}
