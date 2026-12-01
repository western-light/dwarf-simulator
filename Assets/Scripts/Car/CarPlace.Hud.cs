using DwarfSimulator.Player.Interactor;
using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Car
{
    public partial class CarPlace : IInteractionPresentation, IJourneyHudSource
    {
        private int _exitChoice = -1;
        private readonly SyncVar<byte> _driverFatigue = new();
        private float _nextVisionSend;

        private void InitializeJourneyInteractions()
        {
            _exitChoice = _interactable.Choices?.Length ?? 0;
            _interactable.AddChoice(CreateChoice("Exit vehicle", player =>
            {
                if (player != null && player.isOwner && isSpawned) LeaveSeatRpc();
            }));
        }

        private void UpdateJourneyState()
        {
            if (!isSpawned) return;
            if (!_journeyStartSaved) { _journeyStart = transform.position; _journeyRotation = Quaternion.Euler(0, transform.eulerAngles.y, 0); _journeyStartSaved = true; }
            if (isServer && transform.position.y < -30) RecoverJourney();
            if (Time.unscaledTime < _nextVisionSend) return;
            var driver = _occupants[SeatAssignments.TopSeat];
            if (driver == null || !driver.isOwner) return;
            _nextVisionSend = Time.unscaledTime + .25f;
            ReportVisionRpc((byte)Mathf.RoundToInt(DriverVision.Level * 255));
        }

        [ServerRpc(requireOwnership: false)]
        private void ReportVisionRpc(byte fatigue, RPCInfo info = default)
        {
            if (_seats.value.Top == info.sender) _driverFatigue.value = fatigue;
        }

        public JourneyHudData ReadHud(Player.Player player)
        {
            var seats = _seats.value;
            bool seated = player.IsSeated && player.SeatInteractable == _interactable;
            bool steering = seated && seats.Top == player.owner;
            bool pedals = seated && seats.Bottom == player.owner;
            return new JourneyHudData
            {
                VehicleKnown = true, Seated = seated, Steering = steering, Pedals = pedals,
                DriverPresent = seats.Top.HasValue, PedalsPresent = seats.Bottom.HasValue,
                DriverFatigue = steering ? DriverVision.Level : _driverFatigue.value / 255f,
                OwnFatigue = DriverVision.Level,
                Role = steering ? "Steering" : pedals ? "Pedals" : "Passenger",
                Speed = _audioState.value.Speed * 1.8f,
                SwapPending = seats.SwapRequester.HasValue
            };
        }

        public InteractionPresentation DescribeChoice(int index, Player.Player player)
        {
            if (index == _exitChoice)
                return new InteractionPresentation("Exit", "Leave vehicle", HudGlyph.Exit);
            if (index == _repairChoice)
                return new InteractionPresentation("Repair", $"Vehicle health: {CarDamage.Percent(_health.value)}%", HudGlyph.Upgrade);
            if (IsUpgradeChoice(index))
            {
                bool remove = TryGetUninstallSlot(index, out var slot);
                var carried = player != null && player.owner.HasValue ? LootItem.FindCarried(player.owner.Value) : null;
                var definition = remove ? CarUpgradeCatalog.Get(_loadout.value.Get(slot)) : carried != null ? carried.Definition : null;
                if (definition == null) return new InteractionPresentation(remove ? "Remove" : "Install", "No upgrade available.", HudGlyph.Upgrade);
                var previous = !remove ? CarUpgradeCatalog.Get(_loadout.value.Get(definition.Slot)) : null;
                return new InteractionPresentation((remove ? "Remove " : "Install ") + definition.DisplayName,
                    definition.Stats.WheelDescription() +
                    (previous != null ? "\nReplaces " + previous.DisplayName : ""), HudGlyph.Upgrade)
                { ShortTitle = (remove ? "Remove\n" : "Fit\n") + CarUpgradeSlots.Label(definition.Slot) };
            }
            string title = index == 0 ? "Steering" : index == 1 ? "Pedals" : "Passenger";
            string detail = index == 0 ? "Turn the wheel" : index == 1 ?
                "Accelerate & brake" : "Ride along";
            if (player != null && player.owner.HasValue && index < 2 && _seats.value.IsSwap(player.owner.Value, index == 0))
            {
                bool own = _seats.value.SwapRequester == player.owner;
                bool pending = _seats.value.SwapRequester.HasValue;
                title = own ? "Cancel swap" : pending ? "Accept swap" : "Swap roles";
                detail = own ? "Awaiting partner" : pending ? "Switch controls" : "Ask your partner";
            }
            return new InteractionPresentation(title, detail, index == 0 ? HudGlyph.Steering : index == 1 ? HudGlyph.Pedals : HudGlyph.Seat);
        }
    }
}
