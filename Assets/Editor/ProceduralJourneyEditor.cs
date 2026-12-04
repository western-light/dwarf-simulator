using System.Diagnostics;
using DwarfSimulator.Lobby;
using UnityEditor;
using UnityEngine;

// Generates the journey in edit mode so routes can be inspected in the Scene view without entering Play mode.
[CustomEditor(typeof(ProceduralJourney))]
public sealed class ProceduralJourneyEditor : Editor
{
    private Vector2 _scroll;
    private string _filter = "";
    private string _status;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var journey = (ProceduralJourney)target;

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Editor preview", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            var seed = serializedObject.FindProperty("previewSeed");
            serializedObject.Update();
            EditorGUILayout.PropertyField(seed, new GUIContent("Seed"));
            serializedObject.ApplyModifiedProperties();

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Generate", GUILayout.Height(26)))
                    Generate(journey, journey.PreviewSeed);
                if (GUILayout.Button("Random seed", GUILayout.Height(26)))
                {
                    Undo.RecordObject(journey, "Random journey seed");
                    journey.PreviewSeed = Random.Range(int.MinValue, int.MaxValue);
                    EditorUtility.SetDirty(journey);
                    Generate(journey, journey.PreviewSeed);
                }
                if (GUILayout.Button("Clear", GUILayout.Height(26)))
                {
                    journey.ClearPreview();
                    _status = null;
                    SceneView.RepaintAll();
                }
            }
        }
        if (Application.isPlaying)
            EditorGUILayout.HelpBox("The preview is only available outside Play mode.", MessageType.Info);
        else
            EditorGUILayout.HelpBox("The preview is never saved with the scene and is cleared when entering Play mode.",
                MessageType.None);
        if (!string.IsNullOrEmpty(_status))
            EditorGUILayout.LabelField(_status, EditorStyles.miniLabel);

        var marks = journey.PreviewMarks;
        if (marks.Count == 0) return;
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Landmarks", EditorStyles.boldLabel);
        _filter = EditorGUILayout.TextField("Filter", _filter);
        _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.MaxHeight(260));
        foreach (var (label, position) in marks)
        {
            if (!string.IsNullOrEmpty(_filter) && label.IndexOf(_filter, System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label);
                if (GUILayout.Button("Go", GUILayout.Width(40)))
                    Focus(position);
            }
        }
        EditorGUILayout.EndScrollView();
    }

    private void Generate(ProceduralJourney journey, int seed)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            journey.GeneratePreview(seed);
            _status = $"Seed {seed} generated in {timer.ElapsedMilliseconds} ms";
            if (journey.PreviewMarks.Count > 0) Focus(journey.PreviewMarks[0].position);
        }
        catch (System.Exception exception)
        {
            journey.ClearPreview();
            _status = "Generation failed, see the Console.";
            UnityEngine.Debug.LogException(exception, journey);
        }
        SceneView.RepaintAll();
    }

    private static void Focus(Vector3 position)
    {
        var view = SceneView.lastActiveSceneView;
        if (!view) return;
        view.LookAt(position + Vector3.up * 4f, Quaternion.Euler(32f, view.rotation.eulerAngles.y, 0f), 70f);
    }

    [InitializeOnLoadMethod]
    private static void ClearPreviewsBeforePlay()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.ExitingEditMode) return;
            foreach (var journey in Object.FindObjectsByType<ProceduralJourney>())
                journey.ClearPreview();
        };
    }
}
