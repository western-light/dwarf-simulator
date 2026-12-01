using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace DwarfSimulator.LowPolyWorld.Editor
{
    internal static class LowPolyFieldBuilder
    {
        private const int MaximumVertices = 2000000;
        private const string UndoLabel = "Generer le champ low-poly";

        private sealed class MeshData
        {
            private readonly Matrix4x4 toLocal;
            private readonly Matrix4x4 toLocalNormal;
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Vector3> normals = new List<Vector3>();
            private readonly List<Color> colors = new List<Color>();
            private readonly List<int> indices = new List<int>();
            private readonly List<Vector2> uv = new List<Vector2>();
            private readonly Vector2 across, origin;
            private readonly LowPolyField border;
            private readonly List<Vector2> boundary;
            internal int Count => vertices.Count;

            internal MeshData(Transform transform, LowPolyField border = null, List<Vector2> boundary = null)
            {
                toLocal = transform != null ? transform.worldToLocalMatrix : Matrix4x4.identity;
                toLocalNormal = transform != null ? transform.localToWorldMatrix.transpose : Matrix4x4.identity;
                this.border = border;
                this.boundary = boundary;
                if (border != null)
                {
                    Vector3 direction = transform.TransformDirection(Quaternion.Euler(0, border.rowAngle, 0) * Vector3.forward);
                    across = new Vector2(direction.z, -direction.x).normalized;
                    origin = LowPolyFieldGeometry.XZ(transform.position);
                }
            }

            internal void Face(Vector3 a, Vector3 b, Vector3 c, Color color, bool doubleSided = false)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 0.0000000001f)
                    return;
                normal = toLocalNormal.MultiplyVector(normal.normalized).normalized;
                Add(a, normal, color); Add(b, normal, color); Add(c, normal, color);
                if (doubleSided)
                {
                    Add(c, -normal, color); Add(b, -normal, color); Add(a, -normal, color);
                }
            }

            internal void SoilFace(Vector3 a, Vector3 b, Vector3 c, Color tint, int depth = 0)
            {
                if (vertices.Count > MaximumVertices)
                    return;
                if (border == null || border.borderBlendWidth <= 0f)
                {
                    Face(a, b, c, tint);
                    return;
                }
                float ab = (LowPolyFieldGeometry.XZ(a) - LowPolyFieldGeometry.XZ(b)).sqrMagnitude;
                float bc = (LowPolyFieldGeometry.XZ(b) - LowPolyFieldGeometry.XZ(c)).sqrMagnitude;
                float ca = (LowPolyFieldGeometry.XZ(c) - LowPolyFieldGeometry.XZ(a)).sqrMagnitude;
                float longest = Mathf.Sqrt(Mathf.Max(ab, Mathf.Max(bc, ca)));
                float distance = Mathf.Min(LowPolyFieldGeometry.DistanceToBoundary(boundary, LowPolyFieldGeometry.XZ(a)),
                    Mathf.Min(LowPolyFieldGeometry.DistanceToBoundary(boundary, LowPolyFieldGeometry.XZ(b)),
                        LowPolyFieldGeometry.DistanceToBoundary(boundary, LowPolyFieldGeometry.XZ(c))));
                float step = Mathf.Clamp(border.borderBlendWidth * 0.85f, 0.6f, 3f);
                if (depth < 14 && longest > step && distance < border.borderBlendWidth * 1.75f + longest)
                {
                    if (ab >= bc && ab >= ca)
                    {
                        Vector3 mid = (a + b) * 0.5f;
                        SoilFace(a, mid, c, tint, depth + 1); SoilFace(mid, b, c, tint, depth + 1);
                    }
                    else if (bc >= ca)
                    {
                        Vector3 mid = (b + c) * 0.5f;
                        SoilFace(a, b, mid, tint, depth + 1); SoilFace(a, mid, c, tint, depth + 1);
                    }
                    else
                    {
                        Vector3 mid = (c + a) * 0.5f;
                        SoilFace(a, b, mid, tint, depth + 1); SoilFace(mid, b, c, tint, depth + 1);
                    }
                    return;
                }
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 0.0000000001f || vertices.Count > MaximumVertices)
                    return;
                normal = toLocalNormal.MultiplyVector(normal.normalized).normalized;
                Add(a, normal, EdgeColor(a, tint)); Add(b, normal, EdgeColor(b, tint)); Add(c, normal, EdgeColor(c, tint));
            }

            private Color EdgeColor(Vector3 point, Color tint)
            {
                tint.a = BorderOpacity(border, boundary, LowPolyFieldGeometry.XZ(point));
                return tint;
            }

            private void Add(Vector3 point, Vector3 normal, Color color)
            {
                indices.Add(vertices.Count);
                vertices.Add(toLocal.MultiplyPoint3x4(point));
                normals.Add(normal);
                colors.Add(color);
                uv.Add(new Vector2(Vector2.Dot(LowPolyFieldGeometry.XZ(point) - origin, across), 0));
            }

            internal Mesh Create(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        internal static List<Vector2> WorldBoundary(LowPolyField field)
        {
            var result = new List<Vector2>();
            if (field.boundary != null)
                foreach (Vector3 point in field.boundary)
                    result.Add(LowPolyFieldGeometry.XZ(field.transform.TransformPoint(point)));
            return result;
        }

        internal static bool TryCreateMeshes(LowPolyField field, out Mesh soil, out Mesh corn,
            out List<Vector3> roots, out Terrain source, out string message) =>
            TryCreateGeometry(field, out soil, out corn, out roots, out source, out message, false);

        private static bool TryCreateGeometry(LowPolyField field, out Mesh soil, out Mesh corn,
            out List<Vector3> roots, out Terrain source, out string message, bool templates)
        {
            soil = null;
            corn = null;
            roots = new List<Vector3>();
            source = null;
            if (field == null || EditorUtility.IsPersistent(field) || !field.gameObject.scene.isLoaded)
            {
                message = "Selectionne un champ ouvert dans la scene.";
                return false;
            }
            List<Vector2> boundary = WorldBoundary(field);
            if (!LowPolyFieldGeometry.TryTriangulate(boundary, out List<int> outlineTriangles, out message))
                return false;
            var ground = new LowPolyFieldGround(field, boundary);
            source = ground.Source;
            if (source == null || source.terrainData == null)
            {
                message = "Assigne un Terrain source sous cette parcelle.";
                return false;
            }
            if (!ValidSettings(field))
            {
                message = "Les espacements, la hauteur du mais et le decalage du sol doivent etre des valeurs finies positives.";
                return false;
            }
            Vector3 direction3 = field.transform.TransformDirection(Quaternion.Euler(0, field.rowAngle, 0) * Vector3.forward);
            Vector2 along = LowPolyFieldGeometry.XZ(direction3).normalized;
            if (along.sqrMagnitude < 0.01f)
                along = Vector2.up;
            Vector2 across = new Vector2(along.y, -along.x);
            Vector2 origin = LowPolyFieldGeometry.XZ(field.transform.position);
            var bounds = new Bounds(new Vector3(boundary[0].x, 0, boundary[0].y), Vector3.zero);
            foreach (Vector2 point in boundary)
                bounds.Encapsulate(new Vector3(point.x, 0, point.y));
            var triangles = new List<Vector3>();
            if (!ground.CollectTriangles(bounds, triangles, out message))
                return false;
            if (!TryPlantRoots(field, boundary, ground, origin, across, along, roots, out message))
                return false;

            var soilData = new MeshData(field.transform, field, boundary);
            var a = new Vector3[16];
            var b = new Vector3[16];
            for (int t = 0; t < triangles.Count; t += 3)
                for (int p = 0; p < outlineTriangles.Count; p += 3)
                {
                    Vector2 pa = boundary[outlineTriangles[p]];
                    Vector2 pb = boundary[outlineTriangles[p + 1]];
                    Vector2 pc = boundary[outlineTriangles[p + 2]];
                    if (!Overlaps(triangles[t], triangles[t + 1], triangles[t + 2], pa, pb, pc))
                        continue;
                    a[0] = triangles[t]; a[1] = triangles[t + 1]; a[2] = triangles[t + 2];
                    int count = ClipEdge(a, 3, b, pa, pb);
                    count = ClipEdge(b, count, a, pb, pc);
                    count = ClipEdge(a, count, b, pc, pa);
                    if (count < 3)
                        continue;
                    Color tint = field.soilColor * (1f + (Noise(t, p, field.seed) - 0.5f) * field.soilVariation);
                    tint.a = 1f;
                    AddPolygon(soilData, b, count, tint, field.surfaceOffset);
                    if (soilData.Count > MaximumVertices)
                    {
                        message = "Le sol du champ est trop detaille. Augmente l'espacement des sillons ou reduis la parcelle.";
                        return false;
                    }
                }
            if (soilData.Count == 0)
            {
                message = "Le contour ne recouvre pas le Terrain source.";
                return false;
            }
            var cornData = new MeshData(templates ? null : field.transform);
            if (templates) { if (field.plantCorn) AddCorn(cornData, Vector3.zero, field, 0); }
            else for (int i = 0; i < roots.Count; i++) AddCorn(cornData, roots[i], field, i);
            soil = soilData.Create("LP_Field_Soil_" + field.name);
            corn = cornData.Create("LP_Field_Corn_" + field.name);
            message = $"Champ genere : {roots.Count} plant(s) de mais. Le sol suit le relief dans le contour.";
            return true;
        }

        private static bool ValidSettings(LowPolyField field) =>
            Positive(field.rowSpacing) && Positive(field.plantSpacing) && Positive(field.cornHeight) &&
            Positive(field.surfaceOffset) && !float.IsNaN(field.rowAngle) && !float.IsInfinity(field.rowAngle) &&
            field.edgeMargin >= 0 && !float.IsInfinity(field.edgeMargin) &&
            field.borderBlendWidth >= 0 && !float.IsInfinity(field.borderBlendWidth);

        private static bool Positive(float value) => value > 0 && !float.IsInfinity(value);

        private static bool Overlaps(Vector3 a, Vector3 b, Vector3 c, Vector2 p, Vector2 q, Vector2 r) =>
            Mathf.Min(a.x, Mathf.Min(b.x, c.x)) <= Mathf.Max(p.x, Mathf.Max(q.x, r.x)) &&
            Mathf.Max(a.x, Mathf.Max(b.x, c.x)) >= Mathf.Min(p.x, Mathf.Min(q.x, r.x)) &&
            Mathf.Min(a.z, Mathf.Min(b.z, c.z)) <= Mathf.Max(p.y, Mathf.Max(q.y, r.y)) &&
            Mathf.Max(a.z, Mathf.Max(b.z, c.z)) >= Mathf.Min(p.y, Mathf.Min(q.y, r.y));

        private static int ClipEdge(Vector3[] input, int count, Vector3[] output, Vector2 a, Vector2 b)
        {
            Vector2 edge = b - a;
            Vector2 normal = new Vector2(-edge.y, edge.x);
            return LowPolyFieldGeometry.Clip(input, count, output, normal, Vector2.Dot(a, normal));
        }

        private static void AddPolygon(MeshData mesh, Vector3[] polygon, int count, Color tint, float offset)
        {
            Vector3 lift = Vector3.up * offset;
            for (int i = 1; i < count - 1; i++)
                mesh.SoilFace(polygon[0] + lift, polygon[i] + lift, polygon[i + 1] + lift, tint);
        }

        private static float BorderOpacity(LowPolyField field, List<Vector2> boundary, Vector2 point)
        {
            if (field.borderBlendWidth <= 0)
                return 1f;
            float noise = Mathf.PerlinNoise(point.x * 0.43f + field.seed * 0.01f, point.y * 0.43f);
            float width = field.borderBlendWidth * (1f + (noise * 2f - 1f) * field.borderIrregularity);
            float distance = LowPolyFieldGeometry.DistanceToBoundary(boundary, point);
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(distance / Mathf.Max(width, 0.001f)));
        }

        private static bool TryPlantRoots(LowPolyField field, List<Vector2> boundary, LowPolyFieldGround ground,
            Vector2 origin, Vector2 across, Vector2 along, List<Vector3> roots, out string message)
        {
            message = null;
            if (!field.plantCorn)
            {
                field.generatedRowSpacing = field.rowSpacing;
                return true;
            }
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (Vector2 point in boundary)
            {
                Vector2 local = new Vector2(Vector2.Dot(point - origin, across), Vector2.Dot(point - origin, along));
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }
            float rowSpacing = Mathf.Max(0.3f, field.rowSpacing);
            float plantSpacing = Mathf.Max(0.25f, field.plantSpacing);
            int maximum = Mathf.Clamp(field.maximumPlants, 1, 250000);
            float candidates = (max.x - min.x + rowSpacing * 2f) * (max.y - min.y + plantSpacing * 2f) / (rowSpacing * plantSpacing);
            float area = 0f;
            for (int i = 0; i < boundary.Count; i++)
                area += LowPolyFieldGeometry.Cross(boundary[i] - origin, boundary[(i + 1) % boundary.Count] - origin);
            float expectedPlants = Mathf.Abs(area) * 0.5f / (rowSpacing * plantSpacing);
            // Concave parcels should not lose density because their bounding rectangle contains empty land.
            float densityScale = Mathf.Max(1f, Mathf.Sqrt(expectedPlants / Mathf.Max(1f, maximum * 0.98f)));
            densityScale = Mathf.Max(densityScale, Mathf.Sqrt(candidates / 2000000f));
            rowSpacing *= densityScale;
            plantSpacing *= densityScale;
            field.generatedRowSpacing = rowSpacing;
            int firstRow = Mathf.FloorToInt(min.x / rowSpacing);
            int lastRow = Mathf.CeilToInt(max.x / rowSpacing);
            int firstPlant = Mathf.FloorToInt(min.y / plantSpacing);
            int lastPlant = Mathf.CeilToInt(max.y / plantSpacing);
            for (int row = firstRow; row <= lastRow; row++)
                for (int plant = firstPlant; plant <= lastPlant; plant++)
                {
                    float x = row * rowSpacing + (Noise(row, plant, field.seed) - 0.5f) * field.plantJitter * rowSpacing;
                    float z = plant * plantSpacing + (Noise(row, plant, field.seed + 17) - 0.5f) * field.plantJitter * plantSpacing;
                    Vector2 point = origin + across * x + along * z;
                    if (!LowPolyFieldGeometry.Contains(boundary, point) ||
                        LowPolyFieldGeometry.DistanceToBoundary(boundary, point) < field.edgeMargin)
                        continue;
                    if (field.thinPlantsAtBorder && Noise(row, plant, field.seed + 139) > BorderOpacity(field, boundary, point))
                        continue;
                    Vector3 root = new Vector3(point.x, 0, point.y);
                    if (!ground.Sample(root, out float height))
                        continue;
                    root.y = height + field.surfaceOffset;
                    roots.Add(root);
                    if (roots.Count >= maximum) return true;
                }
            return true;
        }

        private static void AddCorn(MeshData mesh, Vector3 root, LowPolyField field, int index)
        {
            float height = Mathf.Max(0.2f, field.cornHeight) *
                (1f + (Noise(index, 7, field.seed) * 2f - 1f) * field.plantVariation);
            float yaw = Noise(index, 13, field.seed) * Mathf.PI * 2;
            Vector3 right = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            Color leaf = field.leafColor * Mathf.Lerp(0.9f, 1.1f, Noise(index, 29, field.seed));
            // Four-sided tapered stalk, six broad leaves, an ear and a golden tassel.
            for (int side = 0; side < 4; side++)
            {
                float a = side * Mathf.PI * 0.5f;
                float b = (side + 1) * Mathf.PI * 0.5f;
                Vector3 directionA = right * Mathf.Cos(a) + forward * Mathf.Sin(a);
                Vector3 directionB = right * Mathf.Cos(b) + forward * Mathf.Sin(b);
                Vector3 baseA = root + directionA * height * 0.014f;
                Vector3 baseB = root + directionB * height * 0.014f;
                Vector3 topA = root + Vector3.up * height * 0.88f + directionA * height * 0.005f;
                Vector3 topB = root + Vector3.up * height * 0.88f + directionB * height * 0.005f;
                mesh.Face(baseA, topA, topB, field.stalkColor);
                mesh.Face(baseA, topB, baseB, field.stalkColor);
            }
            for (int i = 0; i < 6; i++)
            {
                float angle = yaw + i * 2.45f;
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                Vector3 width = Vector3.Cross(Vector3.up, direction) * height * 0.065f;
                Vector3 start = root + Vector3.up * height * (0.18f + i * 0.105f);
                Vector3 middle = start + direction * height * 0.22f + Vector3.up * height * 0.09f;
                Vector3 tip = start + direction * height * (0.40f - i * 0.018f) + Vector3.up * height * 0.025f;
                mesh.Face(start, middle - width, middle + width, leaf, true);
                mesh.Face(middle - width, tip, middle + width, leaf * 0.94f, true);
            }
            Vector3 ear = root + Vector3.up * height * 0.56f + right * height * 0.035f;
            Vector3 axis = (Vector3.up + right * 0.3f).normalized * height * 0.09f;
            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f;
                float b = (i + 1) * Mathf.PI * 0.5f;
                Vector3 ra = (right * Mathf.Cos(a) + forward * Mathf.Sin(a)) * height * 0.03f;
                Vector3 rb = (right * Mathf.Cos(b) + forward * Mathf.Sin(b)) * height * 0.03f;
                mesh.Face(ear + axis, ear + rb, ear + ra, field.cornColor);
                mesh.Face(ear - axis, ear + ra, ear + rb, field.cornColor * 0.9f);
            }
            for (int i = 0; i < 3; i++)
            {
                Vector3 spread = Quaternion.Euler(0, i * 60, 0) * right * height * 0.05f;
                Vector3 start = root + Vector3.up * height * 0.84f;
                mesh.Face(start - spread * 0.25f, root + Vector3.up * height + spread,
                    start + spread, field.cornColor * 0.8f, true);
            }
        }

        private static float Noise(int x, int z, int seed)
        {
            unchecked
            {
                uint value = (uint)(x * 374761393 + z * 668265263 + seed * 1442695041);
                value = (value ^ (value >> 13)) * 1274126177u;
                return ((value ^ (value >> 16)) & 0x00FFFFFF) / 16777215f;
            }
        }

        internal static bool TryBuild(LowPolyField field, out string message, bool liveUpdate = false)
        {
            if (!liveUpdate) LowPolyTerrainLiveSync.FlushPending();
            if (!TryCreateGeometry(field, out Mesh soil, out Mesh corn, out List<Vector3> roots,
                out Terrain source, out message, true))
                return false;
            Material material = field.GetComponent<MeshRenderer>().sharedMaterial;
            if (material == null || material.shader == null || material.shader.name != "Dwarf Simulator/Low Poly Vertex Color" ||
                material.IsKeywordEnabled("_FIELD_FADE"))
                material = LowPolyWorldMeshBuilder.EnsureMaterial();
            if (material == null)
            {
                Object.DestroyImmediate(soil);
                Object.DestroyImmediate(corn);
                message = "Le materiau Low Poly World est indisponible.";
                return false;
            }
            MeshFilter filter = field.GetComponent<MeshFilter>();
            MeshRenderer renderer = field.GetComponent<MeshRenderer>();
            if (!liveUpdate)
                Undo.RecordObjects(new Object[] { field, filter, renderer }, UndoLabel);
            foreach (LowPolyField other in Resources.FindObjectsOfTypeAll<LowPolyField>())
                if (other != field && ((!string.IsNullOrEmpty(field.generatedSoilGuid) && other.generatedSoilGuid == field.generatedSoilGuid) ||
                    (!string.IsNullOrEmpty(field.generatedCornGuid) && other.generatedCornGuid == field.generatedCornGuid)))
                {
                    field.generatedSoilGuid = null;
                    field.generatedCornGuid = null;
                    field.generatedCornFarGuid = null;
                    break;
                }
            filter.sharedMesh = LowPolyWorldMeshBuilder.SaveMesh(soil, field.name + "_Soil", ref field.generatedSoilGuid, !liveUpdate);
            renderer.sharedMaterial = EnsureSoilMaterial(material);
            renderer.receiveShadows = false;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (field.generatedCorn == null || field.generatedCorn.transform.parent != field.transform)
            {
                field.generatedCorn = new GameObject("LP Corn", typeof(MeshFilter), typeof(MeshRenderer));
                field.generatedCorn.transform.SetParent(field.transform, false);
                if (!liveUpdate)
                    Undo.RegisterCreatedObjectUndo(field.generatedCorn, UndoLabel);
            }
            GameObject crops = field.generatedCorn;
            MeshFilter cornFilter = crops.GetComponent<MeshFilter>();
            MeshRenderer cornRenderer = crops.GetComponent<MeshRenderer>();
            if (!liveUpdate)
                Undo.RecordObjects(new Object[] { crops, crops.transform, cornFilter, cornRenderer }, UndoLabel);
            crops.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            crops.transform.localScale = Vector3.one;
            cornFilter.sharedMesh = LowPolyWorldMeshBuilder.SaveMesh(corn, field.name + "_Corn", ref field.generatedCornGuid, !liveUpdate);
            cornRenderer.sharedMaterial = material;
            cornRenderer.receiveShadows = false;
            cornRenderer.enabled = false;
            crops.layer = field.gameObject.layer;
            LowPolyFieldPlants plants = crops.GetComponent<LowPolyFieldPlants>();
            if (plants == null) plants = liveUpdate ? crops.AddComponent<LowPolyFieldPlants>() : Undo.AddComponent<LowPolyFieldPlants>(crops);
            else if (!liveUpdate) Undo.RecordObject(plants, UndoLabel);
            plants.hideFlags = HideFlags.HideInInspector;
            plants.roots = roots.ConvertAll(field.transform.InverseTransformPoint).ToArray();
            plants.nearMesh = cornFilter.sharedMesh;
            plants.farMesh = LowPolyWorldMeshBuilder.SaveMesh(CreateFarCorn(field), field.name + "_CornFar", ref field.generatedCornFarGuid, !liveUpdate);
            if (!material.enableInstancing) { material.enableInstancing = true; EditorUtility.SetDirty(material); }
            plants.material = material;
            plants.seed = field.seed;
            plants.variation = field.plantVariation;
            plants.detailDistance = Mathf.Max(5f, field.cornDetailDistance);
            plants.viewDistance = Mathf.Max(plants.detailDistance, field.cornViewDistance);
            plants.plantHeight = field.cornHeight * (1f + field.plantVariation);
            plants.Invalidate();
            field.ApplySurfaceSettings();
            crops.SetActive(field.plantCorn && roots.Count > 0);
            field.terrainSource = source;
            field.generatedPlantCount = roots.Count;
            foreach (Object changed in new Object[] { field, filter, renderer, crops, crops.transform, cornFilter, cornRenderer, plants })
            {
                EditorUtility.SetDirty(changed);
                PrefabUtility.RecordPrefabInstancePropertyModifications(changed);
            }
            EditorSceneManager.MarkSceneDirty(field.gameObject.scene);
            LowPolyFieldLiveSync.AcceptSnapshot(field);
            return true;
        }

        private static Mesh CreateFarCorn(LowPolyField field)
        {
            var data = new MeshData(null);
            if (field.plantCorn)
            {
                float height = field.cornHeight;
                Vector3 crown = Vector3.up * height * 0.83f;
                for (int i = 0; i < 4; i++)
                {
                    float a = (i + 0.5f) * Mathf.PI * 0.5f;
                    float b = (i + 1.5f) * Mathf.PI * 0.5f;
                    Vector3 sideA = new Vector3(Mathf.Cos(a) * 0.43f, 0.55f, Mathf.Sin(a) * 0.43f) * height;
                    Vector3 sideB = new Vector3(Mathf.Cos(b) * 0.43f, 0.55f, Mathf.Sin(b) * 0.43f) * height;
                    data.Face(crown, sideB, sideA, field.leafColor * (0.9f + i * 0.05f), true);
                    // Close the canopy down to an embedded base. Widened distant instances must
                    // remain rooted on slopes instead of showing an empty band under their leaves.
                    Vector3 footA = new Vector3(sideA.x * 0.35f, -height * 0.4f, sideA.z * 0.35f);
                    Vector3 footB = new Vector3(sideB.x * 0.35f, -height * 0.4f, sideB.z * 0.35f);
                    Color lowerLeaves = field.leafColor * (0.72f + i * 0.035f);
                    data.Face(sideA, sideB, footA, lowerLeaves);
                    data.Face(sideB, footB, footA, lowerLeaves);
                }
                // A narrow golden tassel preserves the maize silhouette above the leafy canopy.
                Vector3 basePoint = Vector3.up * height * 0.78f;
                data.Face(basePoint - Vector3.right * height * 0.035f, Vector3.up * height,
                    basePoint + Vector3.right * height * 0.035f, field.cornColor, true);
            }
            return data.Create("LP_Field_CornFar_" + field.name);
        }

        private static Material EnsureSoilMaterial(Material baseMaterial)
        {
            const string path = LowPolyWorldMeshBuilder.GeneratedRoot + "/M_LowPolyFieldSoil.mat";
            Material soil = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (soil != null && soil.shader == baseMaterial.shader && soil.IsKeywordEnabled("_FIELD_FADE") && soil.IsKeywordEnabled("_FIELD_SOIL") &&
                soil.renderQueue == (int)RenderQueue.Transparent && soil.GetFloat("_ZWrite") == 0f)
                return soil;
            if (soil == null)
            {
                soil = new Material(baseMaterial) { name = "M_LowPolyFieldSoil" };
                AssetDatabase.CreateAsset(soil, path);
            }
            soil.shader = baseMaterial.shader;
            soil.EnableKeyword("_FIELD_FADE");
            soil.EnableKeyword("_FIELD_SOIL");
            soil.SetFloat("_DepthBias", -2f);
            soil.SetFloat("_DepthSlopeBias", -1f);
            soil.SetOverrideTag("RenderType", "Transparent");
            soil.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            soil.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            soil.SetFloat("_ZWrite", 0f);
            soil.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(soil);
            return soil;
        }
    }
}
