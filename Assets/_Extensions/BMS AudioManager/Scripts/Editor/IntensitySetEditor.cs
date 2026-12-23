#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>Points out levels that can't stay in time with level 0.</summary>
[CustomEditor(typeof(IntensitySet))]
public class IntensitySetEditor : Editor
{
    private const float LENGTH_TOLERANCE = 0.02f;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        IntensitySet set = (IntensitySet)target;
        SoundDefinition first = set.GetLevel(0);

        for (int i = 0; i < set.LevelCount; i++)
        {
            SoundDefinition def = set.GetLevel(i);
            if (def == null)
            {
                EditorGUILayout.HelpBox($"Level {i} has no Sound Definition, or its definition has no clip.", MessageType.Error);
                continue;
            }
            if (first == null || i == 0) continue;

            float length = def.GetClip().length, firstLength = first.GetClip().length;
            if (Mathf.Abs(length - firstLength) > LENGTH_TOLERANCE)
                EditorGUILayout.HelpBox($"Level {i} is {length:F2}s long but level 0 is {firstLength:F2}s. They may not line up when switching.", MessageType.Warning);
            if (!Mathf.Approximately(def.loopCue, first.loopCue))
                EditorGUILayout.HelpBox($"Level {i} has a loop cue of {def.loopCue:F1}s but level 0 has {first.loopCue:F1}s. They will loop at different points.", MessageType.Warning);
        }
    }
}
#endif
