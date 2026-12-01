using System;
using System.Reflection;
using DwarfSimulator.Player;
using DwarfSimulator.Player.Interactor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Object = UnityEngine.Object;

namespace DwarfSimulator.Tests
{
    public class JourneyHudTests
    {
        [TestCase(0, 1, 0)]
        [TestCase(1, 0, 1)]
        [TestCase(0, -1, 2)]
        [TestCase(-1, 0, 3)]
        [TestCase(-.001f, 1, 0)]
        public void WheelDirectionsFollowClockwiseLayout(float x, float y, int expected) =>
            Assert.AreEqual(expected, RadialSelection.Index(x, y, 4));

        [Test]
        public void WheelCentersRemainAlignedWhenChoicesDisappear()
        {
            for (int count = 1; count <= 10; count++)
                for (int i = 0; i < count; i++)
                {
                    double angle = i * Math.PI * 2 / count;
                    Assert.AreEqual(i, RadialSelection.Index((float)Math.Sin(angle), (float)Math.Cos(angle), count));
                }
            Assert.AreEqual(-1, RadialSelection.Index(0, 0, 4));
            Assert.AreEqual(-1, RadialSelection.Index(1, 1, 0));
        }

        // A missing CanvasRenderer used to leave only floating text in both the HUD and wheel.
        [TestCase(typeof(HudPanel))]
        [TestCase(typeof(HudArc))]
        [TestCase(typeof(HudSymbol))]
        public void HudShapesBringTheirRendererAndDrawFilledMeshes(Type type)
        {
            var go = new GameObject("HUD graphic", typeof(RectTransform));
            var mesh = new Mesh();
            try
            {
                go.GetComponent<RectTransform>().sizeDelta = new Vector2(100, 100);
                var graphic = (MaskableGraphic)go.AddComponent(type);
                Assert.IsNotNull(go.GetComponent<CanvasRenderer>(), "Procedural graphics must draw without requiring an Image component");
                using (var vertices = new VertexHelper())
                {
                    type.GetMethod("OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic,
                        null, new[] { typeof(VertexHelper) }, null).Invoke(graphic, new object[] { vertices });
                    vertices.FillMesh(mesh);
                }
                Assert.Greater(mesh.vertexCount, 0);
                Assert.IsTrue(Array.Exists(mesh.colors32, color => color.a > 0));
            }
            finally { Object.DestroyImmediate(mesh); Object.DestroyImmediate(go); }
        }

        [Test]
        public void SeatsAndUpgradesShareOneTenActionRing()
        {
            var root = new GameObject("HUD", typeof(RectTransform));
            try
            {
                var hud = root.AddComponent<JourneyHud>();
                hud.Build();
                var wheel = hud.WheelRoot.gameObject.AddComponent<InteractionWheelView>();
                wheel.Build(hud);
                var actions = new InteractionPresentation[10];
                actions[0] = new InteractionPresentation("Steering", "Turn", HudGlyph.Steering);
                for (int i = 1; i < actions.Length; i++)
                    actions[i] = new InteractionPresentation("Fit part", "+25% grip", HudGlyph.Upgrade);
                wheel.Present(actions, new string[10], 4);
                var sectors = hud.WheelRoot.Find("Wheel sectors");
                int labels = 0;
                foreach (var label in sectors.GetComponentsInChildren<TextMeshProUGUI>(true))
                {
                    labels++;
                    Assert.AreEqual(196, (label.rectTransform.anchoredPosition + Vector2.up * 19).magnitude, .01f);
                }
                Assert.AreEqual(10, labels, "Both seat and upgrade actions must be visible at once");
                Assert.AreEqual(10, Array.FindAll(sectors.GetComponentsInChildren<HudArc>(true), arc => arc.name.StartsWith("Sector ") && !arc.name.StartsWith("Sector rim")).Length);
                Assert.IsNull(hud.WheelRoot.Find("Groups"));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void CheckpointKeysAreStableAndSeparateScenesAndLocations()
        {
            var position = new Vector3(12.345f, 1.3f, 75.6f);
            int key = CampfireCheckpoint.StableKey("World", position);
            Assert.AreEqual(key, CampfireCheckpoint.StableKey("World", position));
            Assert.AreNotEqual(0, key);
            Assert.AreNotEqual(key, CampfireCheckpoint.StableKey("Other", position));
            Assert.AreNotEqual(key, CampfireCheckpoint.StableKey("World", position + Vector3.forward));
        }

        [Test]
        public void SuppliedFireAndWaterAssetsHaveRecoveryComponents()
        {
            var fire = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/prefabs/fire.prefab");
            Assert.IsNotNull(fire.GetComponent<CampfireCheckpoint>());
            Assert.IsNotEmpty(fire.GetComponentsInChildren<ParticleSystem>(true));
            var settings = new SerializedObject(fire.GetComponent<CampfireCheckpoint>());
            Assert.IsFalse(settings.FindProperty("alwaysLit").boolValue);
            Assert.GreaterOrEqual(settings.FindProperty("activationRadius").floatValue, 3);
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Packages/Low Poly Modular Terrain Pack/Terrain_Assets/Prefabs/Water" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab.name.StartsWith("Water_", StringComparison.Ordinal))
                    Assert.IsNotNull(prefab.GetComponent<JourneyHazard>(), path);
                else Assert.IsNull(prefab.GetComponent<JourneyHazard>(), "Underwater terrain must not kill players standing on dry ground");
            }
        }

        [Test]
        public void RotatedCampfireRespawnsAboveGroundInWorldSpace()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var campObject = new GameObject("Test checkpoint");
            try
            {
                Vector3 origin = new Vector3(10000, 5000, 10000);
                ground.transform.position = origin + Vector3.down * .2f;
                campObject.transform.position = origin;
                ground.transform.localScale = new Vector3(30, .4f, 30);
                campObject.transform.rotation = Quaternion.Euler(-90, 0, 20);
                var camp = campObject.AddComponent<CampfireCheckpoint>();
                Physics.SyncTransforms();
                Vector3 player = camp.RespawnPosition(0, false);
                Vector3 vehicle = camp.RespawnPosition(0, true);
                Assert.AreEqual(origin.y + .8f, player.y, .02f);
                Assert.AreEqual(origin.y + 1.2f, vehicle.y, .02f);
                Assert.Greater(Vector3.Distance(player, vehicle), 3);
            }
            finally { Object.DestroyImmediate(campObject); Object.DestroyImmediate(ground); }
        }

        [Test]
        public void WaterHazardStaysBelowSurfaceAndRespectsScaledTile()
        {
            var water = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                water.transform.position = new Vector3(10, -5, 20);
                water.transform.localScale = new Vector3(20, .1f, 30);
                var hazard = water.AddComponent<JourneyHazard>();
                if (!water.transform.Find("Water recovery volume"))
                    typeof(JourneyHazard).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(hazard, null);
                Physics.SyncTransforms();
                var trigger = water.transform.Find("Water recovery volume").GetComponent<BoxCollider>();
                var bounds = water.GetComponent<Renderer>().bounds;
                Assert.IsTrue(trigger.isTrigger);
                Assert.AreEqual(bounds.max.y - .25f, trigger.bounds.max.y, .02f);
                Assert.AreEqual(bounds.size.x, trigger.bounds.size.x, .02f);
                Assert.AreEqual(bounds.size.z, trigger.bounds.size.z, .02f);
            }
            finally { Object.DestroyImmediate(water); }
        }
    }
}
