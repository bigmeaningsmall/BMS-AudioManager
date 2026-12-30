using UnityEngine;

/// <summary>
/// Try out a Stem Set in Play mode. Add this to any object in a scene with an AudioManager, assign a set and
/// press Play. The Game view gets a button per level, and an On/Off button per stem with its live volume. Yellow is
/// waiting for its beat or bar.
/// </summary>
public class StemTest : MonoBehaviour
{
    public StemSet set;
    public bool playOnStart = true;

    [Tooltip("Seconds to fade stems. -1 uses the set's own fade.")]
    public float fadeOverride = -1f;

    private void Start()
    {
        if (playOnStart) AudioEvent.PlayStems(set);
    }

    // Counted from the tempo and first beat set on the Stem Set
    private string BarAndBeat()
    {
        double time = AudioManager.Instance.GetTrackParameters(set.trackType).clipProgress - set.firstBeat;
        int beat = Mathf.Max(0, (int)(time / set.BeatSeconds));
        return $"Bar {beat / set.beatsPerBar + 1}  Beat {beat % set.beatsPerBar + 1}   (switch: {set.switchOn})";
    }

    private void OnGUI()
    {
        AudioManager manager = AudioManager.Instance;
        if (manager == null || set == null) return;

        AudioTrackType track = set.trackType;
        int current = manager.GetIntensity(track); // -1 when no set is playing
        bool waiting = manager.IsIntensityWaiting(track);

        GUILayout.BeginArea(new Rect(Screen.width - 270, 10, 260, Screen.height - 20));
        GUILayout.Label(current < 0 ? $"{set.name}: stopped" : $"{set.name}: level {current}");
        if (current >= 0) GUILayout.Label(BarAndBeat());

        for (int i = 0; i < set.LevelCount; i++)
        {
            GUI.color = i != current ? Color.white : waiting ? Color.yellow : Color.green;
            if (!GUILayout.Button($"{i}: {set.levels[i]}")) continue;

            if (current < 0) AudioEvent.PlayStems(set, i);
            else AudioEvent.SetIntensity(track, i, fadeOverride);
        }

        GUI.color = Color.white;
        if (current < 0 && set.LevelCount == 0 && GUILayout.Button("Play")) AudioEvent.PlayStems(set);

        if (current >= 0)
        {
            GUILayout.Space(10);
            for (int i = 0; i < set.StemCount; i++)
            {
                string stem = set.stems[i].name;
                float volume = manager.GetStem(track, stem); // where it is, or is fading to
                float now = manager.GetStemNow(track, stem);

                GUI.color = volume > 0f ? Color.green : Color.white;
                if (!Mathf.Approximately(volume, now)) GUI.color = Color.yellow;
                if (GUILayout.Button($"{stem}: {(volume > 0f ? "on" : "off")}  ({now:F2})"))
                    AudioEvent.SetStem(track, stem, volume > 0f ? 0f : 1f, fadeOverride);
            }
            GUI.color = Color.white;
            GUILayout.Space(10);
        }

        if (GUILayout.Button("Stop")) AudioEvent.StopTrack(track, 1f);
        GUILayout.EndArea();
    }
}
