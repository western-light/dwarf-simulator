using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.Player.Interactor
{
    [DisallowMultipleComponent]
    public class InteractableGlow : MonoBehaviour
    {
        private const string ShaderPath = "Shaders/InteractableGlow";
        private const float ScanInterval = 0.5f;
        private const float FocusBoost = 1.8f;
        private const float FadeSpeed = 6f;

        private sealed class Shell
        {
            public Renderer Source;
            public Renderer Glow;
            public Material[] OriginalMaterials;
        }

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static Material _material;
        private static bool _shaderMissing;

        private readonly List<Shell> _shells = new List<Shell>();
        private readonly HashSet<Renderer> _known = new HashSet<Renderer>();
        private readonly List<Renderer> _scanBuffer = new List<Renderer>();
        private MaterialPropertyBlock _block;
        private Color _color = new Color(1f, 0.82f, 0.35f);
        private float _intensity = 0.3f;
        private float _current;
        private float _nextScan;

        public bool Focused { get; set; }
        public bool Suppressed { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _material = null;
            _shaderMissing = false;
        }

        private static Material SharedMaterial
        {
            get
            {
                if (_material != null || _shaderMissing)
                    return _material;
                Shader shader = Resources.Load<Shader>(ShaderPath);
                if (shader == null || !shader.isSupported)
                {
                    _shaderMissing = true;
                    Debug.LogError($"Glow shader 'Resources/{ShaderPath}' is missing or unsupported.");
                    return null;
                }
                _material = new Material(shader) { name = "InteractableGlow", hideFlags = HideFlags.HideAndDontSave };
                return _material;
            }
        }

        public void Configure(Color color, float intensity)
        {
            _color = color;
            _intensity = Mathf.Max(0f, intensity);
        }

        public void Rescan()
        {
            _nextScan = Time.unscaledTime + ScanInterval;
            Material material = SharedMaterial;
            if (material == null)
                return;
            GetComponentsInChildren(true, _scanBuffer);
            foreach (Renderer renderer in _scanBuffer)
            {
                if (_known.Contains(renderer))
                    continue;
                _known.Add(renderer);
                Shell shell = CreateShell(renderer, material);
                if (shell == null)
                    continue;
                _shells.Add(shell);
                _known.Add(shell.Glow);
            }
        }

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            _current = _intensity;
            Rescan();
        }

        private void OnDestroy()
        {
            foreach (Shell shell in _shells)
                Release(shell);
            _shells.Clear();
            _known.Clear();
        }

        private void LateUpdate()
        {
            if (Time.unscaledTime >= _nextScan)
                Rescan();

            float target = Suppressed ? 0f : _intensity * (Focused ? FocusBoost : 1f);
            _current = Mathf.MoveTowards(_current, target, FadeSpeed * Time.deltaTime);
            _block.SetColor(ColorId, _color);
            _block.SetFloat(IntensityId, _current);

            for (int i = _shells.Count - 1; i >= 0; i--)
            {
                Shell shell = _shells[i];
                if (shell.Source == null || shell.Glow == null)
                {
                    Release(shell);
                    _known.Remove(shell.Source);
                    _known.Remove(shell.Glow);
                    _shells.RemoveAt(i);
                    continue;
                }
                if (shell.Glow == shell.Source)
                {
                    shell.Glow.SetPropertyBlock(_block, shell.OriginalMaterials.Length);
                    continue;
                }
                shell.Glow.enabled = shell.Source.enabled && _current > 0f;
                shell.Glow.SetPropertyBlock(_block);
            }
        }

        private static Shell CreateShell(Renderer source, Material material)
        {
            if (source is SkinnedMeshRenderer skinned)
            {
                Material[] original = skinned.sharedMaterials;
                var appended = new Material[original.Length + 1];
                original.CopyTo(appended, 0);
                appended[original.Length] = material;
                skinned.sharedMaterials = appended;
                return new Shell { Source = skinned, Glow = skinned, OriginalMaterials = original };
            }

            if (source is not MeshRenderer || !source.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                return null;

            var shellObject = new GameObject("Glow");
            shellObject.layer = source.gameObject.layer;
            shellObject.transform.SetParent(source.transform, false);
            shellObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var glow = shellObject.AddComponent<MeshRenderer>();
            var materials = new Material[Mathf.Max(1, filter.sharedMesh.subMeshCount)];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = material;
            glow.sharedMaterials = materials;
            glow.shadowCastingMode = ShadowCastingMode.Off;
            glow.receiveShadows = false;
            glow.lightProbeUsage = LightProbeUsage.Off;
            glow.reflectionProbeUsage = ReflectionProbeUsage.Off;
            glow.enabled = source.enabled;
            return new Shell { Source = source, Glow = glow };
        }

        private static void Release(Shell shell)
        {
            if (shell.Glow != null && shell.Glow == shell.Source)
                shell.Glow.sharedMaterials = shell.OriginalMaterials;
            else if (shell.Glow != null)
                Destroy(shell.Glow.gameObject);
        }
    }
}
