namespace DwarfSimulator.Player
{
    public static class PlayerDeathRules
    {
        public const float LethalFallSpeed = 18f;
        public const float LethalCrushSpeed = 7f;
        public const float MinLandingNormalY = 0.5f;
        public const float ShatterDuration = 3f;
        public const float MaxShatterVelocity = 20f;
        public const float ShatterBurst = 3.5f;

        public static bool IsLethalFall(float downwardSpeed)
        {
            return float.IsFinite(downwardSpeed) && downwardSpeed >= LethalFallSpeed;
        }

        public static bool IsCrushing(float impactSpeed)
        {
            return float.IsFinite(impactSpeed) && impactSpeed >= LethalCrushSpeed;
        }
    }
}
