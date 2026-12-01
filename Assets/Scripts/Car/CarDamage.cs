using UnityEngine;

namespace DwarfSimulator.Car
{
    public static class CarDamage
    {
        public const float IgnoreBelowSpeed = 4f;
        public const float DamagePerMetrePerSecond = 0.035f;
        public const float PassengerEjectSpeed = 11f;
        public const float DriverEjectSpeed = 16f;
        public const float MaxEjectVelocity = 18f;
        public const float MaxTorquePenalty = 0.85f;
        public const float MaxTopSpeedPenalty = 0.6f;

        public static float FromImpact(float impactSpeed)
        {
            if (!float.IsFinite(impactSpeed) || impactSpeed < IgnoreBelowSpeed)
                return 0f;
            return Mathf.Min(1f, (impactSpeed - IgnoreBelowSpeed) * DamagePerMetrePerSecond);
        }

        public static bool Ejects(bool passengerSeat, float impactSpeed)
        {
            return impactSpeed >= (passengerSeat ? PassengerEjectSpeed : DriverEjectSpeed);
        }

        public static Vector3 EjectVelocity(Vector3 carVelocity, Vector3 outward)
        {
            Vector3 velocity = carVelocity * 0.85f + outward.normalized * 2.5f + Vector3.up * 3.5f;
            return Vector3.ClampMagnitude(velocity, MaxEjectVelocity);
        }

        public static CarUpgradeStats Penalty(float health)
        {
            float missing = 1f - Mathf.Clamp01(health);
            return new CarUpgradeStats
            {
                torqueBonus = -MaxTorquePenalty * missing,
                topSpeedBonus = -MaxTopSpeedPenalty * missing
            };
        }

        public static int Percent(float health) => Mathf.RoundToInt(Mathf.Clamp01(health) * 100f);

        public static int Stage(float health)
        {
            if (health <= 0.001f)
                return 3;
            if (health <= 0.3f)
                return 2;
            if (health <= 0.6f)
                return 1;
            return 0;
        }

        public static string StageMessage(int stage)
        {
            switch (stage)
            {
                case 1: return "La voiture fume...";
                case 2: return "Le moteur est en feu, reparez vite !";
                case 3: return "Moteur hors service ! Reparez la voiture";
                default: return "La voiture est en meilleur etat";
            }
        }

        public static float Smoke(float health) => Mathf.Clamp01((0.7f - Mathf.Clamp01(health)) / 0.7f);
    }
}
