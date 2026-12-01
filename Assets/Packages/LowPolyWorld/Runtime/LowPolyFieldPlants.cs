using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.LowPolyWorld
{
    [ExecuteAlways, AddComponentMenu("")]
    public sealed class LowPolyFieldPlants : MonoBehaviour
    {
        public Vector3[] roots = new Vector3[0];
        public Mesh nearMesh, farMesh;
        public Material material;
        public int seed;
        public float variation = 0.16f, detailDistance = 48f, viewDistance = 380f, plantHeight = 2.5f;
        private const float PatchSize = 12f;
        private const int DistantStride = 4;
        private sealed class Patch
        {
            internal Matrix4x4[] full, distant;
            internal Bounds bounds;
        }
        private Patch[] patches;
        private readonly Matrix4x4[] nearBatch = new Matrix4x4[1023], farBatch = new Matrix4x4[1023];
        private readonly Plane[] planes = new Plane[6];
        private Matrix4x4 lastTransform;
        private Bounds worldBounds;

        private void OnEnable()
        {
            Invalidate();
            RenderPipelineManager.beginCameraRendering += RenderCamera;
            Camera.onPreCull += RenderBuiltin;
        }
        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= RenderCamera;
            Camera.onPreCull -= RenderBuiltin;
        }
        public void Invalidate() => patches = null;
        private void RenderBuiltin(Camera camera) { if (GraphicsSettings.currentRenderPipeline == null) Draw(camera); }
        private void RenderCamera(ScriptableRenderContext context, Camera camera) => Draw(camera);

        // Bake spatial patches once. Drawing examines patches, not tens of thousands of individual plants.
        private void Prepare(Matrix4x4 toWorld)
        {
            var groups = new Dictionary<Vector2Int, List<Matrix4x4>>();
            var random = new System.Random(seed);
            foreach (Vector3 root in roots)
            {
                Vector3 world = toWorld.MultiplyPoint3x4(root);
                var key = new Vector2Int(Mathf.FloorToInt(world.x / PatchSize), Mathf.FloorToInt(world.z / PatchSize));
                if (!groups.TryGetValue(key, out List<Matrix4x4> matrices))
                    groups[key] = matrices = new List<Matrix4x4>();
                float scale = 1f + ((float)random.NextDouble() * 2f - 1f) * variation;
                matrices.Add(Matrix4x4.TRS(world, Quaternion.Euler(0, (float)random.NextDouble() * 360f, 0), Vector3.one * scale));
            }
            patches = new Patch[groups.Count];
            int index = 0;
            foreach (var group in groups)
            {
                Matrix4x4[] full = group.Value.ToArray();
                var patch = new Patch { full = full, distant = new Matrix4x4[(full.Length + DistantStride - 1) / DistantStride] };
                patch.bounds = new Bounds(full[0].GetColumn(3), Vector3.zero);
                for (int i = 0; i < full.Length; i++) patch.bounds.Encapsulate((Vector3)full[i].GetColumn(3));
                for (int i = 0; i < patch.distant.Length; i++)
                {
                    Matrix4x4 matrix = full[Mathf.Min(i * DistantStride + i % DistantStride, full.Length - 1)];
                    // Each distant canopy covers four neighbouring plants, preserving the visual density.
                    patch.distant[i] = matrix * Matrix4x4.Scale(new Vector3(2f, 1f, 2f));
                }
                patch.bounds.Expand(plantHeight * 4f);
                patches[index++] = patch;
                if (index == 1) worldBounds = patch.bounds;
                else worldBounds.Encapsulate(patch.bounds);
            }
            lastTransform = toWorld;
        }

        private void Draw(Camera camera)
        {
            if (!isActiveAndEnabled || material == null || nearMesh == null || roots == null || roots.Length == 0 ||
                camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection ||
                (camera.cullingMask & (1 << gameObject.layer)) == 0) return;
            Matrix4x4 toWorld = transform.localToWorldMatrix;
            if (patches == null || toWorld != lastTransform) Prepare(toWorld);
            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            Vector3 eye = camera.transform.position;
            float maxSquared = viewDistance * viewDistance, nearSquared = detailDistance * detailDistance;
            float densityDistance = Mathf.Max(90f, detailDistance * 2.5f);
            float densitySquared = densityDistance * densityDistance;
            if (worldBounds.SqrDistance(eye) > maxSquared || !GeometryUtility.TestPlanesAABB(planes, worldBounds)) return;
            int nearCount = 0, farCount = 0;
            foreach (Patch patch in patches)
            {
                float distance = patch.bounds.SqrDistance(eye);
                if (distance > maxSquared || !GeometryUtility.TestPlanesAABB(planes, patch.bounds)) continue;
                if (distance <= nearSquared || farMesh == null)
                    Append(patch.full, nearMesh, nearBatch, ref nearCount, camera);
                else
                    Append(distance <= densitySquared ? patch.full : patch.distant, farMesh, farBatch, ref farCount, camera);
            }
            if (nearCount > 0) Submit(nearMesh, nearBatch, nearCount, camera);
            if (farCount > 0) Submit(farMesh, farBatch, farCount, camera);
        }

        private void Append(Matrix4x4[] source, Mesh mesh, Matrix4x4[] batch, ref int count, Camera camera)
        {
            int offset = 0;
            while (offset < source.Length)
            {
                int copied = Mathf.Min(batch.Length - count, source.Length - offset);
                Array.Copy(source, offset, batch, count, copied);
                count += copied;
                offset += copied;
                if (count == batch.Length) { Submit(mesh, batch, count, camera); count = 0; }
            }
        }

        private void Submit(Mesh mesh, Matrix4x4[] matrices, int count, Camera camera)
        {
            if (SystemInfo.supportsInstancing)
                Graphics.DrawMeshInstanced(mesh, 0, material, matrices, count, null, ShadowCastingMode.Off,
                    false, gameObject.layer, camera, LightProbeUsage.Off);
            else
                for (int i = 0; i < count; i++) Graphics.DrawMesh(mesh, matrices[i], material, gameObject.layer, camera,
                    0, null, ShadowCastingMode.Off, false);
        }
    }
}
