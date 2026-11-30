using System.Collections.Generic;
using DwarfSimulator.Player.Interactor;
using PurrNet;
using PurrNet.Packing;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using DwarfSimulator.Audio;

namespace DwarfSimulator.Car
{
    [RequireComponent(typeof(Interactable))]
    public class LootItem : NetworkBehaviour, IInteractionAvailability
    {
        public struct LootState : IPackedAuto
        {
            public int DefinitionId;
            public PlayerID? Carrier;
            public bool Stored;
            public bool Placed;
            public Vector3 Position;
            public float Yaw;
        }

        private static readonly List<LootItem> Instances = new List<LootItem>();
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private CarUpgradeDefinition definition;
        [SerializeField] private Vector3 carryOffset = new Vector3(0f, 1.15f, 0.6f);
        [SerializeField, Min(0f)] private float dropDistance = 1.2f;
        [SerializeField, Min(0f)] private float restHeight = 0.35f;
        [SerializeField, Min(0f)] private float reachTolerance = 1.5f;
        [SerializeField, Min(0.05f)] private float fallbackSize = 0.4f;

        [Header("Idle")]
        [SerializeField, Min(0f)] private float bobHeight = 0.08f;
        [SerializeField, Min(0f)] private float bobSpeed = 2f;
        [SerializeField] private float spinSpeed = 40f;
        [SerializeField, Min(0.1f)] private float settleSpeed = 12f;

        [Header("Shine")]
        [SerializeField, Min(0f)] private float glowIntensity = 0.5f;
        [SerializeField, Min(0f)] private float lightIntensity = 0.5f;
        [SerializeField, Min(0f)] private float lightRange = 2f;

        private readonly SyncVar<LootState> _state = new();

        private Interactable _interactable;
        private Collider[] _colliders;
        private GameObject _visual;
        private CarUpgradeDefinition _visualDefinition;
        private bool _collidersEnabled = true;
        private bool _visualActive = true;
        private Light _shine;
        private float _phase;
        private InputAction _dropAction;
        private Player.Player _hintTarget;
        private string _hintText;
        private string _hintLabel;
        private bool _hintSeated;
        private string _dropBinding = "?";

        public CarUpgradeDefinition Definition
        {
            get
            {
                int id = _state.value.DefinitionId;
                return id > 0 ? CarUpgradeCatalog.Get(id) : definition;
            }
        }

        public bool IsStored => _state.value.Stored;

        public static IReadOnlyList<LootItem> All => Instances;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Instances.Clear();

        public static LootItem FindCarried(PlayerID player)
        {
            foreach (LootItem item in Instances)
                if (item != null && item._state.value.Carrier == player)
                    return item;
            return null;
        }

        public static LootItem FindStored()
        {
            foreach (LootItem item in Instances)
                if (item != null && item.isSpawned && item.IsStored)
                    return item;
            return null;
        }

        private void Awake()
        {
            Instances.Add(this);
            _phase = Random.value * Mathf.PI * 2f;
            _interactable = GetComponent<Interactable>();
            _colliders = GetComponentsInChildren<Collider>(true);
            if (_colliders.Length == 0)
            {
                var sphere = gameObject.AddComponent<SphereCollider>();
                sphere.radius = fallbackSize * 0.75f;
                _colliders = new Collider[] { sphere };
            }

            var pickUp = new Choice
            {
                Name = "Ramasser",
                Color = Color.white,
                Default = true,
                OnInteract = new UnityEvent<Player.Player>()
            };
            pickUp.OnInteract.AddListener(PickUp);
            _interactable.AddChoice(pickUp);

            _shine = new GameObject("Shine").AddComponent<Light>();
            _shine.transform.SetParent(transform, false);
            _shine.transform.localPosition = Vector3.up * 0.6f;
            _shine.type = LightType.Point;
            _shine.shadows = LightShadows.None;
            _shine.range = lightRange;

            RefreshVisual();
        }

        protected override void OnDestroy()
        {
            Instances.Remove(this);
            ClearHint();
            base.OnDestroy();
        }

        protected override void OnSpawned()
        {
            base.OnSpawned();
            _dropAction = InputSystem.actions?.FindAction("Crouch");
            _dropBinding = DropBinding();
            _hintLabel = null;

            if (isServer && _state.value.DefinitionId == 0)
            {
                LootState state = _state.value;
                state.DefinitionId = CarUpgradeCatalog.IdOf(definition);
                _state.value = state;
            }

            _state.onChanged += OnStateChanged;
            RefreshVisual();
        }

        protected override void OnDespawned()
        {
            _state.onChanged -= OnStateChanged;
            ClearHint();
            base.OnDespawned();
        }

        private void OnStateChanged(LootState state) => RefreshVisual();

        public string UnavailableReason(int choiceIndex, Player.Player player)
        {
            if (!isSpawned)
                return "objet indisponible";
            LootState state = _state.value;
            return state.Carrier.HasValue || state.Stored ? "objet deja pris" : null;
        }

        private void Update()
        {
            if (!isSpawned || _dropAction == null || !_dropAction.WasPressedThisFrame())
                return;
            if (TryGetCarrier(out Player.Player carrier) && carrier.isOwner && !carrier.IsSeated)
                DropRpc();
        }

        private void LateUpdate()
        {
            if (!isSpawned)
                return;

            LootState state = _state.value;
            _shine.enabled = !state.Stored && !state.Carrier.HasValue;
            if (state.Stored)
            {
                ClearHint();
                SetCollidersEnabled(false);
                SetVisualActive(false);
                return;
            }

            if (state.Carrier.HasValue)
            {
                SetCollidersEnabled(false);
                if (TryGetCarrier(out Player.Player carrier))
                {
                    Transform body = carrier.transform;
                    transform.SetPositionAndRotation(body.TransformPoint(carryOffset), body.rotation);
                    SetVisualActive(!carrier.IsSeated);
                    ResetIdle();
                    UpdateHint(carrier);
                }
                else if (isServer)
                {
                    ServerPlace(GroundPoint(transform.position + Vector3.up), transform.eulerAngles.y);
                }
                return;
            }

            ClearHint();
            SetCollidersEnabled(true);
            SetVisualActive(true);
            if (state.Placed)
            {
                float t = 1f - Mathf.Exp(-settleSpeed * Time.deltaTime);
                transform.SetPositionAndRotation(
                    Vector3.Lerp(transform.position, state.Position, t),
                    Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, state.Yaw, 0f), t));
            }
            AnimateIdle();
        }

        private bool TryGetCarrier(out Player.Player carrier)
        {
            carrier = null;
            PlayerID? id = _state.value.Carrier;
            return id.HasValue && Player.Player.TryGetPlayer(id.Value, out carrier) && carrier.isSpawned;
        }

        private void AnimateIdle()
        {
            if (_visual == null)
                return;
            float time = Time.time * bobSpeed + _phase;
            _visual.transform.localPosition = Vector3.up * (Mathf.Sin(time) * bobHeight);
            _visual.transform.localRotation = Quaternion.Euler(0f, Time.time * spinSpeed + _phase * Mathf.Rad2Deg, 0f);
            _shine.intensity = lightIntensity * (0.75f + 0.25f * Mathf.Sin(time * 1.7f));
        }

        private void ResetIdle()
        {
            if (_visual == null)
                return;
            _visual.transform.localPosition = Vector3.zero;
            _visual.transform.localRotation = Quaternion.identity;
        }

        private void UpdateHint(Player.Player carrier)
        {
            if (!carrier.isOwner)
            {
                ClearHint();
                return;
            }
            if (_hintTarget != carrier)
                ClearHint();
            _hintTarget = carrier;
            CarUpgradeDefinition current = Definition;
            string label = current != null ? current.DisplayName : "objet";
            if (_hintLabel != label || _hintSeated != carrier.IsSeated)
            {
                _hintLabel = label;
                _hintSeated = carrier.IsSeated;
                _hintText = _hintSeated ? $"Porte : {label}" : $"Porte : {label} | {_dropBinding} : lacher";
            }
            carrier.CarryHint = _hintText;
        }

        private void ClearHint()
        {
            if (_hintTarget != null && ReferenceEquals(_hintTarget.CarryHint, _hintText))
                _hintTarget.CarryHint = null;
            _hintTarget = null;
        }

        private void SetCollidersEnabled(bool value)
        {
            if (_collidersEnabled == value)
                return;
            _collidersEnabled = value;
            foreach (Collider collider in _colliders)
                if (collider != null)
                    collider.enabled = value;
        }

        private void SetVisualActive(bool value)
        {
            if (_visualActive == value || _visual == null)
                return;
            _visualActive = value;
            _visual.SetActive(value);
        }

        private void RefreshVisual()
        {
            CarUpgradeDefinition current = Definition;
            if (_visual != null && _visualDefinition == current)
                return;

            if (_visual != null)
                Destroy(_visual);
            _visualDefinition = current;

            _visual = current != null && current.VisualPrefab != null
                ? Instantiate(current.VisualPrefab, transform)
                : CreateFallbackVisual(current);
            foreach (Collider collider in _visual.GetComponentsInChildren<Collider>())
                Destroy(collider);
            foreach (Rigidbody body in _visual.GetComponentsInChildren<Rigidbody>())
                Destroy(body);
            _visual.SetActive(_visualActive);
            ResetIdle();

            _interactable.SetDisplayName(current != null
                ? $"{current.DisplayName} [{CarUpgradeSlots.Label(current.Slot)}]"
                : "Objet");
            Color shine = ShineColor(current != null ? current.Color : Color.white);
            _interactable.SetGlow(shine, glowIntensity);
            _shine.color = shine;
        }

        private static Color ShineColor(Color color)
        {
            Color.RGBToHSV(color, out float hue, out float saturation, out _);
            return Color.HSVToRGB(hue, Mathf.Min(saturation, 0.75f), 1f);
        }

        private GameObject CreateFallbackVisual(CarUpgradeDefinition current)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Visual";
            cube.transform.SetParent(transform, false);
            cube.transform.localScale = Vector3.one * fallbackSize;
            Color color = current != null ? current.Color : Color.gray;
            var block = new MaterialPropertyBlock();
            block.SetColor(BaseColorId, color);
            block.SetColor(ColorId, color);
            cube.GetComponent<Renderer>().SetPropertyBlock(block);
            return cube;
        }

        private void PickUp(Player.Player player)
        {
            if (player != null && player.isOwner && isSpawned)
                PickUpRpc();
        }

        [ServerRpc(requireOwnership: false)]
        private void PickUpRpc(RPCInfo info = default)
        {
            LootState state = _state.value;
            if (state.Carrier.HasValue || state.Stored)
            {
                Notify(info.sender, "Objet deja pris");
                return;
            }
            if (!Player.Player.TryGetPlayer(info.sender, out var player))
                return;
            if (player.IsSeated)
            {
                Notify(info.sender, "Impossible de ramasser assis");
                return;
            }
            if (!IsInReach(player))
            {
                Notify(info.sender, "Trop loin");
                return;
            }

            LootItem held = FindCarried(info.sender);
            if (held != null)
                held.ServerDrop(player);

            state.Carrier = info.sender;
            _state.value = state;
            LootSoundObserversRpc((byte)GameSound.LootPickup, transform.position, (ushort)Random.Range(0, 65536));
            CarUpgradeDefinition current = Definition;
            if (current != null)
                Notify(info.sender,
                    $"{current.DisplayName} : {current.Stats.Describe()}\nMaintenir Interagir sur la voiture pour l'installer");
        }

        [ServerRpc(requireOwnership: false)]
        private void DropRpc(RPCInfo info = default)
        {
            if (_state.value.Carrier != info.sender)
                return;
            if (Player.Player.TryGetPlayer(info.sender, out var player) && !player.IsSeated)
                ServerDrop(player);
        }

        private void ServerDrop(Player.Player player)
        {
            Transform body = player.transform;
            Vector3 point = GroundPoint(body.position + body.forward * dropDistance + Vector3.up * 2f);
            ServerPlace(point, body.eulerAngles.y);
            LootSoundObserversRpc((byte)GameSound.LootDrop, point, (ushort)Random.Range(0, 65536));
        }

        [ObserversRpc]
        private void LootSoundObserversRpc(byte soundId, Vector3 position, ushort seed) => GameAudio.Play((GameSound)soundId, position, seed);

        public void ServerPlace(Vector3 position, float yaw)
        {
            LootState state = _state.value;
            state.Carrier = null;
            state.Stored = false;
            state.Placed = true;
            state.Position = position;
            state.Yaw = yaw;
            _state.value = state;
        }

        public void ServerSwap(int definitionId)
        {
            LootState state = _state.value;
            state.DefinitionId = definitionId;
            _state.value = state;
        }

        public void ServerStore()
        {
            LootState state = _state.value;
            state.Carrier = null;
            state.Stored = true;
            _state.value = state;
        }

        public void ServerGive(int definitionId, PlayerID player)
        {
            LootState state = _state.value;
            state.DefinitionId = definitionId;
            state.Carrier = player;
            state.Stored = false;
            _state.value = state;
        }

        private Vector3 GroundPoint(Vector3 origin)
        {
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 8f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
                return hit.point + Vector3.up * restHeight;
            return origin - Vector3.up;
        }

        private bool IsInReach(Player.Player player)
        {
            if (!player.TryGetComponent(out Player.PlayerInteract interaction))
                return false;
            Vector3 origin = player.transform.position + Vector3.up * 0.8f;
            float best = float.PositiveInfinity;
            foreach (Collider collider in _colliders)
                if (collider != null && collider.enabled)
                    best = Mathf.Min(best, Vector3.Distance(origin, collider.ClosestPoint(origin)));
            return best <= interaction.InteractDistance + reachTolerance;
        }

        private string DropBinding()
        {
            if (_dropAction == null)
                return "?";
            for (int i = 0; i < _dropAction.bindings.Count; i++)
            {
                string path = _dropAction.bindings[i].effectivePath;
                if (path != null && path.StartsWith("<Keyboard>"))
                    return _dropAction.GetBindingDisplayString(i);
            }
            return _dropAction.GetBindingDisplayString(0);
        }

        [TargetRpc]
        private void Notify(PlayerID target, string message)
        {
            InteractorUI ui = FindAnyObjectByType<InteractorUI>();
            if (ui != null)
                ui.ShowMessage(message);
            else
                Debug.LogWarning(message, this);
        }
    }
}
