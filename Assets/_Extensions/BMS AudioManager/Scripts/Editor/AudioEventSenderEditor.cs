#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>Greys out the settings that aren't used while Use Definition Defaults is on.</summary>
[CustomEditor(typeof(AudioEventSender)), CanEditMultipleObjects]
public class AudioEventSenderEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        SerializedProperty useDefinition = serializedObject.FindProperty("useDefinitionDefaults");
        bool fromDefinition = useDefinition.boolValue && !useDefinition.hasMultipleDifferentValues;
        bool adjusts = Adjusts("onEnterAction") || Adjusts("onExitAction");

        SerializedProperty property = serializedObject.GetIterator();
        for (bool first = true; property.NextVisible(first); first = false)
        {
            bool ignored = fromDefinition && IsOverride(property.name) && !(adjusts && IsAdjusted(property.name));
            using (new EditorGUI.DisabledScope(ignored || property.name == "m_Script"))
                EditorGUILayout.PropertyField(property, true);

            if (property.name == "useDefinitionDefaults" && fromDefinition)
                EditorGUILayout.HelpBox(adjusts
                    ? "Playing uses the Sound Definition. Volume, pitch, spatial blend, loop and fade below are only for this zone's Adjust Parameters action."
                    : "Greyed out settings come from the Sound Definition. Untick to use the ones here instead.", MessageType.Info);

            if (property.name == "spatialBlend" && (!fromDefinition || adjusts) && property.floatValue <= 0f && IsAttached)
                EditorGUILayout.HelpBox("This is attached to something, but Spatial Blend is 0, so it will be 2D: as loud everywhere, wherever it is.", MessageType.Warning);
        }

        serializedObject.ApplyModifiedProperties();
    }

    // A custom position replaces these, and is always 3D
    private bool IsAttached => !serializedObject.FindProperty("useCustomPosition").boolValue
                               && (serializedObject.FindProperty("attachToThisTransform").boolValue
                                   || serializedObject.FindProperty("transformToAttachTo").objectReferenceValue != null);

    private bool Adjusts(string action)
    {
        SerializedProperty property = serializedObject.FindProperty(action);
        return property.hasMultipleDifferentValues || property.intValue == (int)TriggerAction.AdjustParameters;
    }

    // Replaced by the definition's. Matches AudioEventSender.PlayTrack.
    private static bool IsOverride(string setting)
        => IsAdjusted(setting) || setting == "fadeType" || setting == "filterFade" || setting == "filterFadeCutoff";

    // Always the sender's own for Adjust Parameters. Matches AudioEventSender.AdjustTrackParameters.
    private static bool IsAdjusted(string setting)
        => setting == "volume" || setting == "pitch" || setting == "spatialBlend" || setting == "loop"
        || setting == "fadeDuration" || setting == "fadeTarget";
}
#endif
