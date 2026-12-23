using UnityEngine;

/// <summary>
/// Try out an Intensity Set in Play mode. Add this to any object in a scene with an AudioManager,
/// assign a set and press Play. Buttons appear in the top-right of the Game view: yellow is a level waiting for
/// its beat or bar, green is one that has started.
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

    // Counted from the tempo and first beat set on the Intensity Set
    private string BarAndBeat()
    {
        double time = AudioManager.Instance.GetTrackParameters(Track).clipProgress - set.firstBeat;
        int beat = Mathf.Max(0, (int)(time / set.BeatSeconds));
        return $"Bar {beat / set.beatsPerBar + 1}  Beat {beat % set.beatsPerBar + 1}   (switch: {set.switchOn})";
    }

    private void OnGUI()
    {
        if (AudioManager.Instance == null || set == null || set.GetLevel(0) == null) return;

        int current = AudioManager.Instance.GetIntensity(Track); // -1 when no set is playing

        GUILayout.BeginArea(new Rect(Screen.width - 270, 10, 260, Screen.height - 20));
        GUILayout.Label(current < 0 ? $"{set.name}: stopped" : $"{set.name}: level {current}");

        if (current >= 0) GUILayout.Label(BarAndBeat());

        for (int i = 0; i < set.LevelCount; i++)
        {
            if (set.GetLevel(i) == null) continue;
            GUI.color = i != current ? Color.white : AudioManager.Instance.IsIntensityWaiting(Track) ? Color.yellow : Color.green;
            if (!GUILayout.Button($"{i}: {set.GetLevel(i).name}")) continue;

            if (current < 0) AudioEvent.PlayIntensity(set, i);
            else AudioEvent.SetIntensity(Track, i, fadeOverride);
        }

        GUI.color = Color.white;
        if (GUILayout.Button("Stop")) AudioEvent.StopTrack(Track, 1f);
        GUILayout.EndArea();
    }
}
