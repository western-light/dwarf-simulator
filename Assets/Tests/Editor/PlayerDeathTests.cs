using DwarfSimulator.Player;
using NUnit.Framework;

namespace DwarfSimulator.Tests
{
    public class PlayerDeathTests
    {
        [Test]
        public void OnlyVeryHighFallsAreLethal()
        {
            Assert.IsFalse(PlayerDeathRules.IsLethalFall(0f));
            Assert.IsFalse(PlayerDeathRules.IsLethalFall(PlayerDeathRules.LethalFallSpeed - 0.1f));
            Assert.IsTrue(PlayerDeathRules.IsLethalFall(PlayerDeathRules.LethalFallSpeed));
            Assert.IsFalse(PlayerDeathRules.IsLethalFall(float.NaN));
        }

        [Test]
        public void OnlyFastVehicleImpactsCrushAPlayer()
        {
            Assert.IsFalse(PlayerDeathRules.IsCrushing(2f));
            Assert.IsFalse(PlayerDeathRules.IsCrushing(PlayerDeathRules.LethalCrushSpeed - 0.1f));
            Assert.IsTrue(PlayerDeathRules.IsCrushing(PlayerDeathRules.LethalCrushSpeed));
            Assert.IsFalse(PlayerDeathRules.IsCrushing(float.PositiveInfinity));
        }
    }
}
