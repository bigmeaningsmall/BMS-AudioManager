using UnityEngine;

/// <summary>
/// Try out an Intensity Set in Play mode. Add this to any object in a scene with an AudioManager,
/// assign a set and press Play. Buttons appear in the top-right of the Game view.
/// </summary>
public class IntensityTest : MonoBehaviour
{
    public IntensitySet set;
    public bool playOnStart = true;

    [Tooltip("Seconds to crossfade between levels. -1 uses the set's own fade.")]
    public float fadeOverride = -1f;

    // The set plays on the channel its first level belongs to
    private AudioTrackType Track => set.GetLevel(0).TrackType;

    private void Start()
    {
        if (playOnStart) AudioEvent.PlayIntensity(set);
    }

    private void OnGUI()
    {
        if (AudioManager.Instance == null || set == null || set.GetLevel(0) == null) return;

        int current = AudioManager.Instance.GetIntensity(Track); // -1 when no set is playing

        GUILayout.BeginArea(new Rect(Screen.width - 270, 10, 260, Screen.height - 20));
        GUILayout.Label(current < 0 ? $"{set.name}: stopped" : $"{set.name}: level {current}");

        for (int i = 0; i < set.LevelCount; i++)
        {
            if (set.GetLevel(i) == null) continue;
            GUI.color = i == current ? Color.green : Color.white;
            if (!GUILayout.Button($"{i}: {set.GetLevel(i).name}")) continue;

            if (current < 0) AudioEvent.PlayIntensity(set, i);
            else AudioEvent.SetIntensity(Track, i, fadeOverride);
        }

        GUI.color = Color.white;
        if (GUILayout.Button("Stop")) AudioEvent.StopTrack(Track, 1f);
        GUILayout.EndArea();
    }
}
