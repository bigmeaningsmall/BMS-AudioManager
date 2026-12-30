#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>Edits the volume of each stem in each level, and points out stems that can't stay in time.</summary>
[CustomEditor(typeof(StemSet))]
public class StemSetEditor : Editor
{
    private const float LENGTH_TOLERANCE = 0.02f;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        serializedObject.Update();
        DrawLevels();
        serializedObject.ApplyModifiedProperties();

        DrawWarnings((StemSet)target);
    }

    private void DrawLevels()
    {
        SerializedProperty levels = serializedObject.FindProperty("levels");
        SerializedProperty stems = serializedObject.FindProperty("stems");

        // Newly added stems and levels start with the volumes of the one before
        for (int s = 0; s < stems.arraySize; s++)
        {
            SerializedProperty volumes = Volumes(stems, s);
            if (volumes.arraySize != levels.arraySize) volumes.arraySize = levels.arraySize;
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Levels", EditorStyles.boldLabel);
        if (levels.arraySize == 0)
            EditorGUILayout.HelpBox("With no levels every stem plays at full volume. Add levels, calmest first, to change the mix with SetIntensity.", MessageType.Info);

        int remove = -1;
        for (int l = 0; l < levels.arraySize; l++)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(levels.GetArrayElementAtIndex(l), new GUIContent($"Level {l}"));
            if (GUILayout.Button("Remove", GUILayout.Width(65))) remove = l;
            EditorGUILayout.EndHorizontal();

            EditorGUI.indentLevel++;
            for (int s = 0; s < stems.arraySize; s++)
            {
                string stem = stems.GetArrayElementAtIndex(s).FindPropertyRelative("name").stringValue;
                EditorGUILayout.Slider(Volumes(stems, s).GetArrayElementAtIndex(l), 0f, 1f, string.IsNullOrEmpty(stem) ? $"Stem {s}" : stem);
            }
            EditorGUI.indentLevel--;
            EditorGUILayout.EndVertical();
        }

        if (GUILayout.Button("Add Level"))
        {
            levels.arraySize++;
            levels.GetArrayElementAtIndex(levels.arraySize - 1).stringValue = $"Level {levels.arraySize - 1}";
        }
        if (remove < 0) return;

        levels.DeleteArrayElementAtIndex(remove);
        for (int s = 0; s < stems.arraySize; s++) Volumes(stems, s).DeleteArrayElementAtIndex(remove);
    }

    private static SerializedProperty Volumes(SerializedProperty stems, int stem)
        => stems.GetArrayElementAtIndex(stem).FindPropertyRelative("levelVolumes");

    private static void DrawWarnings(StemSet set)
    {
        int longest = set.LongestStem;
        if (longest < 0)
        {
            EditorGUILayout.HelpBox("Add at least one stem with a clip.", MessageType.Error);
            return;
        }

        float length = set.stems[longest].clip.length;
        HashSet<string> names = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < set.StemCount; i++)
        {
            StemSet.Stem stem = set.stems[i];
            if (stem.clip == null)
                EditorGUILayout.HelpBox($"Stem {i} has no clip, so it won't play.", MessageType.Warning);
            else if (length - stem.clip.length > LENGTH_TOLERANCE)
                EditorGUILayout.HelpBox($"'{stem.name}' is {stem.clip.length:F2}s long but '{set.stems[longest].name}' is {length:F2}s. It will be silent for the difference. Export every stem at the same length.", MessageType.Warning);

            if (string.IsNullOrEmpty(stem.name) || !names.Add(stem.name))
                EditorGUILayout.HelpBox($"Stem {i} needs its own name to be faded with SetStem.", MessageType.Warning);
        }

        if (set.switchOn != IntensitySwitch.Immediately)
            IntensitySetEditor.DrawBars(length, set.loopCue, set.BarSeconds);
    }
}
#endif
