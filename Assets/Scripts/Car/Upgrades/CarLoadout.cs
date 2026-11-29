using PurrNet.Packing;

namespace DwarfSimulator.Car
{
    public struct CarLoadout : IPackedAuto
    {
        public int Wheels;
        public int SteeringWheel;
        public int Engine;
        public int Brakes;
        public int Vision;

        public int Get(CarUpgradeSlot slot)
        {
            switch (slot)
            {
                case CarUpgradeSlot.Wheels: return Wheels;
                case CarUpgradeSlot.SteeringWheel: return SteeringWheel;
                case CarUpgradeSlot.Engine: return Engine;
                case CarUpgradeSlot.Brakes: return Brakes;
                case CarUpgradeSlot.Vision: return Vision;
                default: return 0;
            }
        }

        public CarLoadout With(CarUpgradeSlot slot, int id)
        {
            CarLoadout result = this;
            switch (slot)
            {
                case CarUpgradeSlot.Wheels: result.Wheels = id; break;
                case CarUpgradeSlot.SteeringWheel: result.SteeringWheel = id; break;
                case CarUpgradeSlot.Engine: result.Engine = id; break;
                case CarUpgradeSlot.Brakes: result.Brakes = id; break;
                case CarUpgradeSlot.Vision: result.Vision = id; break;
            }
            return result;
        }

        public CarUpgradeStats Stats()
        {
            var total = new CarUpgradeStats();
            for (int i = 0; i < CarUpgradeSlots.Count; i++)
            {
                CarUpgradeDefinition definition = CarUpgradeCatalog.Get(Get((CarUpgradeSlot)i));
                if (definition != null)
                    total += definition.Stats;
            }
            return total;
        }
    }
}
