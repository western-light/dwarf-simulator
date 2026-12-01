using UnityEditor;
using UnityEngine;

namespace DwarfSimulator.Player.Editor
{
    [CustomEditor(typeof(CampfireCheckpoint))]
    internal sealed class CampfireCheckpointEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var checkpoint = (CampfireCheckpoint)target;
            if (GUILayout.Button(checkpoint.VehicleRespawnPoint ? "Sélectionner le point voiture" : "Créer un point voiture"))
            {
                var point = checkpoint.VehicleRespawnPoint;
                if (!point)
                {
                    point = new GameObject("Point de reprise · Voiture").transform;
                    Undo.RegisterCreatedObjectUndo(point.gameObject, "Créer un point voiture");
                    Undo.SetTransformParent(point, checkpoint.transform, "Créer un point voiture");
                    point.SetPositionAndRotation(checkpoint.RespawnPosition(0, true), Quaternion.Euler(0, checkpoint.transform.eulerAngles.y, 0));
                    serializedObject.FindProperty("vehicleRespawnPoint").objectReferenceValue = point;
                    serializedObject.ApplyModifiedProperties();
                }

                Selection.activeTransform = point;
                EditorGUIUtility.PingObject(point);
            }
        }
    }
}
