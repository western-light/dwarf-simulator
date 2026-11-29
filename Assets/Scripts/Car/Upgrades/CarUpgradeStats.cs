using System;
using System.Collections.Generic;
using UnityEngine;

namespace DwarfSimulator.Car
{
    public enum CarUpgradeSlot
    {
        Wheels,
        SteeringWheel,
        Engine,
        Brakes,
        Vision
    }

    public static class CarUpgradeSlots
    {
        public const int Count = 5;

        public static string Label(CarUpgradeSlot slot)
        {
            switch (slot)
            {
                case CarUpgradeSlot.Wheels: return "Roues";
                case CarUpgradeSlot.SteeringWheel: return "Volant";
                case CarUpgradeSlot.Engine: return "Moteur";
                case CarUpgradeSlot.Brakes: return "Freins";
                case CarUpgradeSlot.Vision: return "Vision";
                default: return slot.ToString();
            }
        }
    }

    [Serializable]
    public struct CarUpgradeStats
    {
        [Range(-0.9f, 3f)] public float gripBonus;
        [Range(0f, 0.9f)] public float rollingResistanceReduction;
        [Range(-0.9f, 3f)] public float steerAngleBonus;
        [Range(-0.9f, 3f)] public float turnSpeedBonus;
        [Range(-0.9f, 3f)] public float torqueBonus;
        [Range(-0.9f, 3f)] public float topSpeedBonus;
        [Range(-0.9f, 3f)] public float brakeBonus;
        [Min(0f)] public float downforce;
        [Range(-0.9f, 5f)] public float blackoutDurationBonus;
        [Range(-0.9f, 5f)] public float recoverySpeedBonus;

        public static CarUpgradeStats operator +(CarUpgradeStats a, CarUpgradeStats b)
        {
            return new CarUpgradeStats
            {
                gripBonus = a.gripBonus + b.gripBonus,
                rollingResistanceReduction = Mathf.Clamp(a.rollingResistanceReduction + b.rollingResistanceReduction,
                    0f, 0.9f),
                steerAngleBonus = a.steerAngleBonus + b.steerAngleBonus,
                turnSpeedBonus = a.turnSpeedBonus + b.turnSpeedBonus,
                torqueBonus = a.torqueBonus + b.torqueBonus,
                topSpeedBonus = a.topSpeedBonus + b.topSpeedBonus,
                brakeBonus = a.brakeBonus + b.brakeBonus,
                downforce = a.downforce + b.downforce,
                blackoutDurationBonus = a.blackoutDurationBonus + b.blackoutDurationBonus,
                recoverySpeedBonus = a.recoverySpeedBonus + b.recoverySpeedBonus
            };
        }

        public static float Factor(float bonus) => Mathf.Max(0.1f, 1f + bonus);

        public string Describe()
        {
            var parts = new List<string>();
            AddPercent(parts, "adherence", gripBonus);
            AddPercent(parts, "roulement", -rollingResistanceReduction);
            AddPercent(parts, "braquage", steerAngleBonus);
            AddPercent(parts, "virages", turnSpeedBonus);
            AddPercent(parts, "couple", torqueBonus);
            AddPercent(parts, "vitesse max", topSpeedBonus);
            AddPercent(parts, "freinage", brakeBonus);
            AddPercent(parts, "tenue de vue", blackoutDurationBonus);
            AddPercent(parts, "recuperation de vue", recoverySpeedBonus);
            if (downforce > 0f)
                parts.Add($"+{downforce:0.##} appui");
            return parts.Count == 0 ? "aucun effet" : string.Join(", ", parts);
        }

        private static void AddPercent(List<string> parts, string label, float value)
        {
            if (Mathf.Approximately(value, 0f))
                return;
            parts.Add($"{(value > 0f ? "+" : "")}{Mathf.RoundToInt(value * 100f)}% {label}");
        }
    }
}
