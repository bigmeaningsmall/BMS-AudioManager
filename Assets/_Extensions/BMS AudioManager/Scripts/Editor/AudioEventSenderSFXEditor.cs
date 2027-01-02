#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>Greys out the settings that aren't used while Use Definition Defaults is on.</summary>
[CustomEditor(typeof(AudioEventSenderSFX)), CanEditMultipleObjects]
public class AudioEventSenderSFXEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        SerializedProperty useDefinition = serializedObject.FindProperty("useDefinitionDefaults");
        bool fromDefinition = useDefinition.boolValue && !useDefinition.hasMultipleDifferentValues;

        SerializedProperty property = serializedObject.GetIterator();
        for (bool first = true; property.NextVisible(first); first = false)
        {
            bool ignored = fromDefinition && IsOverride(property.name);
            using (new EditorGUI.DisabledScope(ignored || property.name == "m_Script"))
                EditorGUILayout.PropertyField(property, true);

            if (property.name == "useDefinitionDefaults" && fromDefinition)
                EditorGUILayout.HelpBox("Greyed out settings come from the Sound Definition. Untick to use the ones here instead.", MessageType.Info);

            if (property.name == "spatialBlend" && !fromDefinition && property.floatValue <= 0f && IsAttached)
                EditorGUILayout.HelpBox("This is attached to something, but Spatial Blend is 0, so it will be 2D: as loud everywhere, wherever it is.", MessageType.Warning);
        }

        serializedObject.ApplyModifiedProperties();
    }

    // A custom position replaces these, and is always 3D
    private bool IsAttached => !serializedObject.FindProperty("useCustomPosition").boolValue
                               && (serializedObject.FindProperty("attachSoundToThisTransform").boolValue
                                   || serializedObject.FindProperty("transformToAttachTo").objectReferenceValue != null);

    // Replaced by the definition's. Matches AudioEventSenderSFX.PlaySFX.
    private static bool IsOverride(string setting)
        => setting == "volume" || setting == "pitch" || setting == "randomisePitch" || setting == "pitchRange"
        || setting == "spatialBlend" || setting == "loop" || setting == "randomiseDelay" || setting == "eventDelay"
        || setting == "percentageChanceToPlay" || setting == "useCustom3DSettings"
        || setting == "minDistance" || setting == "maxDistance";
}
#endif
