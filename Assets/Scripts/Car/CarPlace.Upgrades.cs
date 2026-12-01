using DwarfSimulator.Player.Interactor;
using PurrNet;
using UnityEngine;
using UnityEngine.Events;
using DwarfSimulator.Audio;

namespace DwarfSimulator.Car
{
    public partial class CarPlace
    {
        [SerializeField, Min(0f)] private float upgradeReachTolerance = 0.5f;

        private void SpawnLoot()
        {
            if (!isServer)
                return;
            int spawned = LootSpawner.SpawnOnPoints();
            if (spawned > 0)
                Debug.Log($"{spawned} upgrade loot items spawned on LootSpawnPoints.", this);
        }

        private readonly SyncVar<CarLoadout> _loadout = new();

        private CarUpgrades _upgrades;
        private int _installChoice = -1;

        private int UninstallChoice(CarUpgradeSlot slot) => _installChoice + 1 + (int)slot;

        private bool IsUpgradeChoice(int choiceIndex) =>
            _installChoice >= 0 && choiceIndex >= _installChoice && choiceIndex <= _installChoice + CarUpgradeSlots.Count;

        private bool TryGetUninstallSlot(int choiceIndex, out CarUpgradeSlot slot)
        {
            slot = (CarUpgradeSlot)(choiceIndex - _installChoice - 1);
            return IsUpgradeChoice(choiceIndex) && choiceIndex != _installChoice;
        }

        private float BlackoutSeconds => blackoutSeconds * CarUpgradeStats.Factor(_upgrades.Stats.blackoutDurationBonus);

        private float RecoverySeconds => recoverySeconds / CarUpgradeStats.Factor(_upgrades.Stats.recoverySpeedBonus);

        private void InitializeUpgrades()
        {
            if (!TryGetComponent(out _upgrades))
                _upgrades = gameObject.AddComponent<CarUpgrades>();
            _upgrades.Initialize(_car, _cockpit);

            Interactable interactable = GetComponent<Interactable>();
            _installChoice = interactable.Choices != null ? interactable.Choices.Length : 0;
            interactable.AddChoice(CreateChoice("Installer l'amelioration", InstallUpgrade));
            for (int i = 0; i < CarUpgradeSlots.Count; i++)
            {
                var slot = (CarUpgradeSlot)i;
                interactable.AddChoice(CreateChoice($"Demonter : {CarUpgradeSlots.Label(slot)}",
                    player => UninstallUpgrade(player, slot)));
            }
        }

        private static Choice CreateChoice(string choiceName, UnityAction<Player.Player> action)
        {
            var choice = new Choice
            {
                Name = choiceName,
                Color = Color.white,
                MenuOnly = true,
                OnInteract = new UnityEvent<Player.Player>()
            };
            choice.OnInteract.AddListener(action);
            return choice;
        }

        private void OnLoadoutChanged(CarLoadout loadout)
        {
            _upgrades.Apply(loadout);
            Player.Player driver = _occupants[SeatAssignments.TopSeat];
            if (driver != null && driver.isOwner)
                DriverVision.SetDriving(true, BlackoutSeconds, RecoverySeconds);
        }

        public bool IsChoiceVisible(int choiceIndex, Player.Player player)
        {
            if (choiceIndex == _repairChoice)
                return IsRepairVisible(player);
            if (!IsUpgradeChoice(choiceIndex))
                return true;
            if (TryGetUninstallSlot(choiceIndex, out CarUpgradeSlot slot))
                return _loadout.value.Get(slot) != 0;
            return player != null && player.owner.HasValue && LootItem.FindCarried(player.owner.Value) != null;
        }

        private string UpgradeUnavailableReason(int choiceIndex, Player.Player player)
        {
            if (player == null || !player.owner.HasValue)
                return "interaction indisponible";
            LootItem carried = LootItem.FindCarried(player.owner.Value);
            if (TryGetUninstallSlot(choiceIndex, out CarUpgradeSlot slot))
            {
                if (_loadout.value.Get(slot) == 0)
                    return "rien a demonter";
                return carried != null ? "mains pleines" : null;
            }
            if (carried == null)
                return "aucun objet porte";
            return CarUpgradeCatalog.Contains(carried.Definition) ? null : "piece non enregistree";
        }

        private string UpgradeChoiceName(int choiceIndex, Player.Player player, string defaultName)
        {
            if (TryGetUninstallSlot(choiceIndex, out CarUpgradeSlot slot))
            {
                CarUpgradeDefinition installed = CarUpgradeCatalog.Get(_loadout.value.Get(slot));
                return installed != null ? $"Demonter {installed.DisplayName}" : defaultName;
            }

            if (player == null || !player.owner.HasValue)
                return defaultName;
            LootItem item = LootItem.FindCarried(player.owner.Value);
            CarUpgradeDefinition definition = item != null ? item.Definition : null;
            if (definition == null)
                return defaultName;
            CarUpgradeDefinition current = CarUpgradeCatalog.Get(_loadout.value.Get(definition.Slot));
            return current != null
                ? $"Installer {definition.DisplayName} (remplace {current.DisplayName})"
                : $"Installer {definition.DisplayName}";
        }

        public void InstallUpgrade(Player.Player player)
        {
            if (player != null && player.isOwner && isSpawned)
                InstallUpgradeRpc();
        }

        public void UninstallUpgrade(Player.Player player, CarUpgradeSlot slot)
        {
            if (player != null && player.isOwner && isSpawned)
                UninstallUpgradeRpc(slot);
        }

        private bool CanTouchUpgrades(PlayerID sender, out Player.Player player)
        {
            if (!Player.Player.TryGetPlayer(sender, out player))
            {
                UpgradeMessage(sender, "Joueur indisponible");
                return false;
            }
            if (_seats.value.Contains(sender))
                return true;
            if (player.IsSeated || !player.TryGetComponent(out Player.PlayerInteract interaction) ||
                !TryGetInteractionDistance(player.transform.position + Vector3.up * 0.8f, out float distance) ||
                distance > interaction.InteractDistance + upgradeReachTolerance)
            {
                UpgradeMessage(sender, "Trop loin");
                return false;
            }
            return true;
        }

        [ServerRpc(requireOwnership: false)]
        private void InstallUpgradeRpc(RPCInfo info = default)
        {
            if (!CanTouchUpgrades(info.sender, out _))
                return;
            LootItem item = LootItem.FindCarried(info.sender);
            CarUpgradeDefinition definition = item != null ? item.Definition : null;
            if (definition == null)
            {
                UpgradeMessage(info.sender, "Aucun objet porte");
                return;
            }
            int id = CarUpgradeCatalog.IdOf(definition);
            if (id == 0)
            {
                UpgradeMessage(info.sender, "Piece non enregistree dans Resources/Upgrades");
                return;
            }

            CarLoadout loadout = _loadout.value;
            int previousId = loadout.Get(definition.Slot);
            _loadout.value = loadout.With(definition.Slot, id);
            PlayCarSound(GameSound.UpgradeInstall, transform.position);

            CarUpgradeDefinition previous = CarUpgradeCatalog.Get(previousId);
            if (previous != null)
            {
                item.ServerSwap(previousId);
                UpgradeMessage(info.sender,
                    $"{definition.DisplayName} installe : {definition.Stats.Describe()}\nVous recuperez : {previous.DisplayName}");
            }
            else
            {
                item.ServerStore();
                UpgradeMessage(info.sender, $"{definition.DisplayName} installe : {definition.Stats.Describe()}");
            }
        }

        [ServerRpc(requireOwnership: false)]
        private void UninstallUpgradeRpc(CarUpgradeSlot slot, RPCInfo info = default)
        {
            if (!CanTouchUpgrades(info.sender, out _))
                return;
            CarLoadout loadout = _loadout.value;
            int id = loadout.Get(slot);
            if (id == 0)
            {
                UpgradeMessage(info.sender, "Rien a demonter");
                return;
            }
            if (LootItem.FindCarried(info.sender) != null)
            {
                UpgradeMessage(info.sender, "Vous avez deja les mains pleines");
                return;
            }
            LootItem container = LootItem.FindStored();
            if (container == null)
            {
                Debug.LogError("No stored loot item is available to hold the removed upgrade.", this);
                UpgradeMessage(info.sender, "Piece impossible a demonter");
                return;
            }

            _loadout.value = loadout.With(slot, 0);
            container.ServerGive(id, info.sender);
            PlayCarSound(GameSound.UpgradeRemove, transform.position);
            CarUpgradeDefinition removed = CarUpgradeCatalog.Get(id);
            UpgradeMessage(info.sender, $"{(removed != null ? removed.DisplayName : "Piece")} demonte");
        }

        [TargetRpc]
        private void UpgradeMessage(PlayerID target, string message)
        {
            InteractorUI ui = FindAnyObjectByType<InteractorUI>();
            if (ui != null)
                ui.ShowMessage(message);
            else
                Debug.LogWarning(message, this);
        }
    }
}
