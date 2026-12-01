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
                case CarUpgradeSlot.Wheels: return "Wheels";
                case CarUpgradeSlot.SteeringWheel: return "Steering";
                case CarUpgradeSlot.Engine: return "Engine";
                case CarUpgradeSlot.Brakes: return "Brakes";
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
            AddPercent(parts, "grip", gripBonus);
            AddPercent(parts, "rolling resistance", -rollingResistanceReduction);
            AddPercent(parts, "steering angle", steerAngleBonus);
            AddPercent(parts, "turn speed", turnSpeedBonus);
            AddPercent(parts, "torque", torqueBonus);
            AddPercent(parts, "top speed", topSpeedBonus);
            AddPercent(parts, "braking", brakeBonus);
            AddPercent(parts, "vision endurance", blackoutDurationBonus);
            AddPercent(parts, "vision recovery", recoverySpeedBonus);
            if (downforce > 0f)
                parts.Add($"+{downforce:0.##} downforce");
            return parts.Count == 0 ? "no effect" : string.Join(", ", parts);
        }

        public string WheelDescription()
        {
            return Describe().Replace("rolling resistance", "drag").Replace("steering angle", "steering")
                .Replace("turn speed", "turning").Replace("top speed", "speed")
                .Replace("vision endurance", "vision").Replace("vision recovery", "recovery");
        }

        private static void AddPercent(List<string> parts, string label, float value)
        {
            if (Mathf.Approximately(value, 0f))
                return;
            parts.Add($"{(value > 0f ? "+" : "")}{Mathf.RoundToInt(value * 100f)}% {label}");
        }
    }
}
