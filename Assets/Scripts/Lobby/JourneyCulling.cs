using System.Collections.Generic;
using DwarfSimulator.UI;
using Unity.Cinemachine;
using UnityEngine;

namespace DwarfSimulator.Lobby
{
    // The journey holds tens of thousands of props. Renderers are grouped into ground cells and hidden by distance;
    // colliders stay active so the server keeps simulating every crew correctly. The view distance and the vegetation
    // density come from the graphics settings, and the fog and camera far plane follow the view distance so nothing
    // beyond the fog is ever drawn.
    internal sealed class JourneyCulling : MonoBehaviour
    {
        private const float CellSize = 64f;
        private const float Hysteresis = 30f;

        private static readonly float[] ViewDistances = { 240f, 360f, 500f, 720f };
        private static readonly float[] DetailDistances = { 80f, 125f, 175f };
        private static readonly float[] VegetationDensity = { .4f, .7f, 1f };

        /// <summary>Camera position of the last culling pass, shared with animated ambience.</summary>
        internal static Vector3 Eye { get; private set; }
        internal static float AmbienceRange { get; private set; } = 140f;

        private sealed class Cell
        {
            public Vector3 Center;
            public bool Detail;
            public bool Visible = true;
            public readonly List<Renderer> Renderers = new();
            public readonly List<float> Keys = new();
        }

        private readonly List<Cell> _cells = new();
        private float _next;
        private int _cursor;
        private float _sceneryRange, _detailRange, _density = 1f;
        private bool _densityChanged;
        private Camera _camera;
        private float _lensRefresh;

        internal void Build(Transform root)
        {
            var cells = new Dictionary<(int, int, bool), Cell>();
            uint hash = 2166136261u;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                Bounds bounds = renderer.bounds;
                float size = bounds.size.magnitude;
                // Terrain chunks, the sea and animated swarms manage their own visibility.
                if (size > 90f || renderer.GetComponent<JourneyMotes>() || renderer.GetComponent<JourneyBirdFlock>())
                    continue;
                bool detail = size < 4.5f;
                var key = (Mathf.FloorToInt(bounds.center.x / CellSize), Mathf.FloorToInt(bounds.center.z / CellSize), detail);
                if (!cells.TryGetValue(key, out var cell))
                {
                    cell = new Cell
                    {
                        Center = new Vector3((key.Item1 + .5f) * CellSize, 0f, (key.Item2 + .5f) * CellSize),
                        Detail = detail
                    };
                    cells.Add(key, cell);
                }
                cell.Renderers.Add(renderer);
                // A stable pseudo-random key per renderer decides which details survive a lower density.
                unchecked { hash = (hash ^ (uint)cell.Renderers.Count) * 16777619u; }
                cell.Keys.Add((hash >> 8) / 16777216f);
            }
            _cells.AddRange(cells.Values);
            ApplySettings();
            GamePreferences.GraphicsChanged += ApplySettings;
        }

        private void OnDestroy() => GamePreferences.GraphicsChanged -= ApplySettings;

        private void ApplySettings()
        {
            float view = ViewDistances[Mathf.Clamp(GamePreferences.ViewDistance, 0, ViewDistances.Length - 1)];
            int vegetation = Mathf.Clamp(GamePreferences.Vegetation, 0, DetailDistances.Length - 1);
            _sceneryRange = view;
            _detailRange = Mathf.Min(view, DetailDistances[vegetation]);
            float density = VegetationDensity[vegetation];
            _densityChanged |= !Mathf.Approximately(density, _density);
            _density = density;
            AmbienceRange = Mathf.Min(160f, view * .6f);
            RenderSettings.fogStartDistance = view * .34f;
            RenderSettings.fogEndDistance = view;
            _next = 0f;
            _camera = null;
        }

        private void Update()
        {
            if (_cells.Count == 0 || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + .1f;
            if (Time.unscaledTime > _lensRefresh)
            {
                _lensRefresh = Time.unscaledTime + 3f;
                _camera = null;
            }
            var camera = Camera.main;
            if (!camera) return;
            if (camera != _camera)
            {
                _camera = camera;
                // Nothing past the fog is visible: do not even submit it. Cinemachine drives the lens, so set it there.
                float far = _sceneryRange + 60f;
                camera.farClipPlane = far;
                foreach (var virtualCamera in FindObjectsByType<CinemachineCamera>())
                {
                    var lens = virtualCamera.Lens;
                    lens.FarClipPlane = far;
                    virtualCamera.Lens = lens;
                }
            }
            Vector3 eye = camera.transform.position;
            Eye = eye;

            // Spread the work across frames; a full sweep takes well under a second. A density change refreshes all.
            int batch = _densityChanged ? _cells.Count : Mathf.Max(64, _cells.Count / 6);
            for (int i = 0; i < batch && i < _cells.Count; i++)
            {
                _cursor = (_cursor + 1) % _cells.Count;
                var cell = _cells[_cursor];
                float range = cell.Detail ? _detailRange : _sceneryRange;
                float dx = cell.Center.x - eye.x, dz = cell.Center.z - eye.z;
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                bool visible = cell.Visible ? distance < range + Hysteresis : distance < range;
                if (visible == cell.Visible && !(_densityChanged && cell.Detail)) continue;
                cell.Visible = visible;
                for (int r = 0; r < cell.Renderers.Count; r++)
                {
                    var renderer = cell.Renderers[r];
                    if (!renderer) continue;
                    bool show = visible && (!cell.Detail || cell.Keys[r] < _density);
                    renderer.forceRenderingOff = !show;
                }
            }
            _densityChanged = false;
        }
    }
}
