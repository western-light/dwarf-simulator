using DwarfSimulator.Audio;
using DwarfSimulator.Player.Interactor;
using PurrNet;
using UnityEngine;

namespace DwarfSimulator.Car
{
    public partial class CarPlace
    {
        private const float DamageMessageRange = 20f;

        [SerializeField, Min(1f)] private float damageIgnoredMass = 150f;
        [SerializeField, Min(0f)] private float damageCooldown = 0.4f;
        [SerializeField, Range(0.01f, 1f)] private float repairAmount = 0.15f;
        [SerializeField, Min(0f)] private float repairCooldown = 1.5f;

        private readonly SyncVar<float> _health = new(1f);
        private CarDamageEffects _damageEffects;
        private int _damageStage;
        private float _nextDamage;
        private float _nextRepair;
        private Vector3 _lastFrameVelocity;
        private int _repairChoice = -1;

        public float Health => _health.value;
        public bool IsServerSimulated => isSpawned && isServer;
        public Rigidbody Body => _car.Rigidbody;

        private void InitializeDamage()
        {
            if (!TryGetComponent(out _damageEffects))
                _damageEffects = gameObject.AddComponent<CarDamageEffects>();

            Interactable interactable = GetComponent<Interactable>();
            _repairChoice = interactable.Choices != null ? interactable.Choices.Length : 0;
            interactable.AddChoice(CreateChoice("Reparer la voiture", RepairCar));
        }

        private void SubscribeDamage()
        {
            _damageEffects.Initialize(_car);
            _damageStage = CarDamage.Stage(_health.value);
            _nextDamage = 0f;
            _nextRepair = 0f;
            _health.onChanged += OnHealthChanged;
            OnHealthChanged(_health.value);
        }

        private void UnsubscribeDamage()
        {
            _health.onChanged -= OnHealthChanged;
            _damageEffects.SetHealth(1f);
        }

        private void OnHealthChanged(float health)
        {
            _upgrades.SetDamagePenalty(CarDamage.Penalty(health));
            _damageEffects.SetHealth(health);
        }

        private void TrackServerVelocity()
        {
            _lastFrameVelocity = _car.Velocity;
        }

        public void ServerDamage(float amount)
        {
            if (!IsServerSimulated || !float.IsFinite(amount) || amount <= 0f)
                return;
            SetHealth(_health.value - amount);
        }

        public void ServerRepair(float amount)
        {
            if (!IsServerSimulated || !float.IsFinite(amount) || amount <= 0f)
                return;
            SetHealth(_health.value + amount);
        }

        private void SetHealth(float value)
        {
            float clamped = Mathf.Clamp01(value);
            if (Mathf.Approximately(clamped, _health.value))
                return;
            _health.value = clamped;
            int stage = CarDamage.Stage(clamped);
            if (stage == _damageStage)
                return;
            _damageStage = stage;
            DamageStageObserversRpc((byte)stage);
        }

        private void ApplyImpact(Collision collision, float impactSpeed)
        {
            if (Time.time < _nextDamage)
                return;
            Rigidbody other = collision.rigidbody;
            if (other != null && other.mass < damageIgnoredMass)
                return;
            if (collision.collider.GetComponentInParent<Player.Player>() != null)
                return;

            _nextDamage = Time.time + damageCooldown;
            ServerDamage(CarDamage.FromImpact(impactSpeed));
            EjectOccupants(impactSpeed);
        }

        private void EjectOccupants(float impactSpeed)
        {
            SeatAssignments seats = _seats.value;
            SeatAssignments updated = seats;
            bool ejected = false;
            for (int seat = 0; seat < SeatAssignments.SeatCount; seat++)
            {
                PlayerID? id = seats.Occupant(seat);
                Transform seatTransform = SeatTransform(seat);
                if (!id.HasValue || seatTransform == null ||
                    !CarDamage.Ejects(seat >= SeatAssignments.FirstPassengerSeat, impactSpeed))
                    continue;

                float side = transform.InverseTransformPoint(seatTransform.position).x >= 0f ? 1f : -1f;
                Vector3 velocity = CarDamage.EjectVelocity(_lastFrameVelocity, transform.right * side);
                updated.SetOccupant(seat, null);
                EjectObserversRpc(id.Value, velocity);
                ejected = true;
            }
            if (!ejected)
                return;
            updated.SwapRequester = null;
            _seats.value = updated;
            PlayCarSound(GameSound.BodyImpact, transform.position);
        }

        [ObserversRpc]
        private void EjectObserversRpc(PlayerID target, Vector3 velocity)
        {
            if (!float.IsFinite(velocity.x) || !float.IsFinite(velocity.y) || !float.IsFinite(velocity.z))
                return;
            Player.Player player = ResolvePlayer(target);
            if (player != null)
                player.Eject(velocity);
        }

        [ObserversRpc]
        private void DamageStageObserversRpc(byte stage)
        {
            bool seated = false;
            for (int seat = 0; seat < _occupants.Length; seat++)
                seated |= IsLocalOccupant(seat);
            bool near = Player.Player.TryGetLocal(out Player.Player local) && local != null &&
                        (local.transform.position - transform.position).sqrMagnitude <=
                        DamageMessageRange * DamageMessageRange;
            if (seated || near)
                ShowLocalMessage(CarDamage.StageMessage(stage));
        }

        private static void ShowLocalMessage(string message)
        {
            InteractorUI ui = FindAnyObjectByType<InteractorUI>();
            if (ui != null)
                ui.ShowMessage(message);
            else
                Debug.LogWarning(message);
        }

        public void RepairCar(Player.Player player)
        {
            if (player != null && player.isOwner && isSpawned)
                RepairRpc();
        }

        private bool IsRepairVisible(Player.Player player)
        {
            return player != null && !player.IsSeated && _health.value < 0.999f;
        }

        private string RepairUnavailableReason(Player.Player player)
        {
            if (player == null)
                return "interaction indisponible";
            if (player.IsSeated)
                return "sortez de la voiture";
            if (_health.value >= 0.999f)
                return "voiture intacte";
            return null;
        }

        private string RepairChoiceName(string defaultName)
        {
            return $"{defaultName} ({CarDamage.Percent(_health.value)}%)";
        }

        [ServerRpc(requireOwnership: false)]
        private void RepairRpc(RPCInfo info = default)
        {
            if (!CanTouchUpgrades(info.sender, out _))
                return;
            if (_seats.value.Contains(info.sender))
            {
                UpgradeMessage(info.sender, "Sortez de la voiture pour la reparer");
                return;
            }
            if (_health.value >= 0.999f)
            {
                UpgradeMessage(info.sender, "La voiture est en parfait etat");
                return;
            }
            if (Time.time < _nextRepair)
                return;

            _nextRepair = Time.time + repairCooldown;
            ServerRepair(repairAmount);
            PlayCarSound(GameSound.UpgradeInstall, transform.position);
            UpgradeMessage(info.sender, $"Reparation : {CarDamage.Percent(_health.value)}%");
        }
    }
}
