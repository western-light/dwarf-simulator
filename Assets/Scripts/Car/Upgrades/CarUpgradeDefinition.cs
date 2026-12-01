using System;
using UnityEngine;

namespace DwarfSimulator.Car
{
    public enum TireTread { Road, OffRoad, Snow }

    [CreateAssetMenu(menuName = "DwarfSimulator/Car Upgrade", fileName = "CarUpgrade")]
    public class CarUpgradeDefinition : ScriptableObject
    {
        [SerializeField] private string displayName;
        [SerializeField] private CarUpgradeSlot slot;
        [SerializeField] private CarUpgradeStats stats;
        [SerializeField] private TireTread tireTread;
        [SerializeField] private Color color = Color.white;

        [Header("Visual")]
        [SerializeField] private GameObject visualPrefab;
        [SerializeField] private Vector3 visualPosition;
        [SerializeField] private Vector3 visualEuler;
        [SerializeField] private Vector3 visualScale = Vector3.one;
        [SerializeField] private bool mirrorOnLeftSide = true;

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public CarUpgradeSlot Slot => slot;
        public CarUpgradeStats Stats => stats;
        public TireTread Tread => slot == CarUpgradeSlot.Wheels ? tireTread : TireTread.Road;
        public Color Color => color;
        public GameObject VisualPrefab => visualPrefab;
        public Vector3 VisualPosition => visualPosition;
        public Vector3 VisualEuler => visualEuler;
        public Vector3 VisualScale => visualScale;
        public bool MirrorOnLeftSide => mirrorOnLeftSide;

        private void OnValidate()
        {
            if (visualScale == Vector3.zero)
                visualScale = Vector3.one;
            if (string.IsNullOrWhiteSpace(displayName))
                displayName = name;
        }
    }

    public static class CarUpgradeCatalog
    {
        private const string ResourceFolder = "Upgrades";

        private static CarUpgradeDefinition[] _all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _all = null;

        private static CarUpgradeDefinition[] All
        {
            get
            {
                if (_all == null)
                {
                    CarUpgradeDefinition[] loaded = Resources.LoadAll<CarUpgradeDefinition>(ResourceFolder);
                    Array.Sort(loaded, (a, b) => string.CompareOrdinal(a.name, b.name));
                    _all = loaded;
                }
                return _all;
            }
        }

        public static int Count => All.Length;

        public static bool Contains(CarUpgradeDefinition definition) =>
            definition != null && Array.IndexOf(All, definition) >= 0;

        public static int IdOf(CarUpgradeDefinition definition)
        {
            if (definition == null)
                return 0;
            int index = Array.IndexOf(All, definition);
            if (index >= 0)
                return index + 1;
            Debug.LogError($"Upgrade '{definition.name}' must be stored in a Resources/{ResourceFolder} folder.",
                definition);
            return 0;
        }

        public static CarUpgradeDefinition Get(int id)
        {
            CarUpgradeDefinition[] all = All;
            return id > 0 && id <= all.Length ? all[id - 1] : null;
        }
    }
}
