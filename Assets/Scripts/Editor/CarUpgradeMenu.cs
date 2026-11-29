using System.IO;
using UnityEditor;
using UnityEngine;

namespace DwarfSimulator.Car.Editor
{
    public static class CarUpgradeMenu
    {
        private const string Folder = "Assets/Resources/Upgrades";

        private struct Preset
        {
            public string Name;
            public string Display;
            public CarUpgradeSlot Slot;
            public Color Color;
            public CarUpgradeStats Stats;
        }

        [MenuItem("DwarfSimulator/Upgrades/Create Default Definitions")]
        public static void CreateDefaults()
        {
            Directory.CreateDirectory(Folder);
            Preset[] presets =
            {
                new Preset
                {
                    Name = "Wheels_Sport", Display = "Roues sport", Slot = CarUpgradeSlot.Wheels,
                    Color = new Color(0.9f, 0.2f, 0.2f),
                    Stats = new CarUpgradeStats { gripBonus = 0.25f, rollingResistanceReduction = 0.1f }
                },
                new Preset
                {
                    Name = "Wheels_Offroad", Display = "Roues tout-terrain", Slot = CarUpgradeSlot.Wheels,
                    Color = new Color(0.3f, 0.5f, 0.2f),
                    Stats = new CarUpgradeStats { gripBonus = 0.4f, topSpeedBonus = -0.1f }
                },
                new Preset
                {
                    Name = "Steering_Sport", Display = "Volant sport", Slot = CarUpgradeSlot.SteeringWheel,
                    Color = new Color(0.95f, 0.75f, 0.1f),
                    Stats = new CarUpgradeStats { steerAngleBonus = 0.25f, turnSpeedBonus = 0.3f }
                },
                new Preset
                {
                    Name = "Engine_Turbo", Display = "Moteur turbo", Slot = CarUpgradeSlot.Engine,
                    Color = new Color(0.2f, 0.6f, 0.95f),
                    Stats = new CarUpgradeStats { torqueBonus = 0.4f, topSpeedBonus = 0.25f }
                },
                new Preset
                {
                    Name = "Brakes_Carbon", Display = "Freins carbone", Slot = CarUpgradeSlot.Brakes,
                    Color = new Color(0.25f, 0.25f, 0.3f),
                    Stats = new CarUpgradeStats { brakeBonus = 0.6f, downforce = 0.3f }
                },
                new Preset
                {
                    Name = "Vision_Goggles", Display = "Lunettes de pilote", Slot = CarUpgradeSlot.Vision,
                    Color = new Color(0.85f, 0.85f, 0.95f),
                    Stats = new CarUpgradeStats { blackoutDurationBonus = 1f, recoverySpeedBonus = 1f }
                }
            };

            foreach (Preset preset in presets)
            {
                string path = $"{Folder}/{preset.Name}.asset";
                if (File.Exists(path))
                    continue;
                var definition = ScriptableObject.CreateInstance<CarUpgradeDefinition>();
                var serialized = new SerializedObject(definition);
                serialized.FindProperty("displayName").stringValue = preset.Display;
                serialized.FindProperty("slot").enumValueIndex = (int)preset.Slot;
                serialized.FindProperty("color").colorValue = preset.Color;
                SetStats(serialized.FindProperty("stats"), preset.Stats);
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(definition, path);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        [MenuItem("DwarfSimulator/Upgrades/Create Loot Item")]
        public static void CreateLoot()
        {
            GameObject loot = ObjectFactory.CreateGameObject("Loot", typeof(LootItem));
            if (SceneView.lastActiveSceneView != null)
                loot.transform.position = SceneView.lastActiveSceneView.pivot;

            if (Selection.activeObject is CarUpgradeDefinition definition)
            {
                var serialized = new SerializedObject(loot.GetComponent<LootItem>());
                serialized.FindProperty("definition").objectReferenceValue = definition;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                loot.name = $"Loot_{definition.name}";
            }
            Selection.activeGameObject = loot;
        }

        [MenuItem("DwarfSimulator/Upgrades/Create Loot Spawn Point")]
        public static void CreateSpawnPoint()
        {
            GameObject point = ObjectFactory.CreateGameObject("LootSpawnPoint", typeof(LootSpawnPoint));
            if (SceneView.lastActiveSceneView != null)
                point.transform.position = SceneView.lastActiveSceneView.pivot;
            Selection.activeGameObject = point;
        }

        private static void SetStats(SerializedProperty property, CarUpgradeStats stats)
        {
            property.FindPropertyRelative("gripBonus").floatValue = stats.gripBonus;
            property.FindPropertyRelative("rollingResistanceReduction").floatValue = stats.rollingResistanceReduction;
            property.FindPropertyRelative("steerAngleBonus").floatValue = stats.steerAngleBonus;
            property.FindPropertyRelative("turnSpeedBonus").floatValue = stats.turnSpeedBonus;
            property.FindPropertyRelative("torqueBonus").floatValue = stats.torqueBonus;
            property.FindPropertyRelative("topSpeedBonus").floatValue = stats.topSpeedBonus;
            property.FindPropertyRelative("brakeBonus").floatValue = stats.brakeBonus;
            property.FindPropertyRelative("downforce").floatValue = stats.downforce;
            property.FindPropertyRelative("blackoutDurationBonus").floatValue = stats.blackoutDurationBonus;
            property.FindPropertyRelative("recoverySpeedBonus").floatValue = stats.recoverySpeedBonus;
        }
    }
}
