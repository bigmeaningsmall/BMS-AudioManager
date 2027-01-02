using System;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Layers of one arrangement (e.g. drums, bass, harmony, melody) that play together and stay in time, so
/// each can be faded in and out while the music carries on. Play it with AudioEvent.PlayStems, then change
/// the mix with AudioEvent.SetIntensity (a whole level) or AudioEvent.SetStem (one stem).
/// </summary>
[CreateAssetMenu(fileName = "StemSet", menuName = "BMS AudioManager/Stem Set")]
public class StemSet : ScriptableObject
{
    [Serializable]
    public class Stem
    {
        [Tooltip("Used to fade this stem from code, e.g. \"Drums\".")]
        public string name;
        public AudioClip clip;
        [Tooltip("This stem's volume when it is fully in. Levels scale it.")]
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("Optional. Leave empty to use the track's own mixer group.")]
        public AudioMixerGroup mixerGroup;

        // Volume in each level. Kept on the stem so reordering stems can't mix them up.
        [HideInInspector] public float[] levelVolumes = Array.Empty<float>();
    }

    [Header("Stems")]
    [Tooltip("Export every stem from the same start point at the same length, so they line up.")]
    public Stem[] stems = Array.Empty<Stem>();

    // Edited in the Levels section of the inspector
    [HideInInspector] public string[] levels = Array.Empty<string>();

    [Header("Playback")]
    public AudioTrackType trackType = AudioTrackType.BGM;
    [Range(0f, 1f)] public float volume = 1f;
    [Tooltip("How this set takes over from whatever is playing on the track.")]
    public FadeType startFadeType = FadeType.Crossfade;
    [Tooltip("Seconds to fade in when the set starts.")]
    [Range(0f, 10f)] public float startFade = 1f;
    [Tooltip("Also sweep a filter over the start fade. Low Pass opens this set up from muffled while the old sound closes down; High Pass fills it in from thin while the old one thins out.")]
    public FilterFade startFilterFade = FilterFade.None;
    [Tooltip("How far the filter closes, in Hz. 0 = automatic (200 for Low Pass, 3000 for High Pass).")]
    [Range(0f, 22000f)] public float startFilterCutoff = 0f;

    public bool loop = true;
    [Tooltip("Seconds before the end of the stems at which the next loop starts, so the endings overlap the new beginning. 0 = loop at the end.")]
    [Min(0f)] public float loopCue = 0f;
    [Tooltip("Crossfade the overlap. Leave off when the stems already end with their own fade or reverb tail.")]
    public bool loopCueFade = false;

    [Tooltip("0 = 2D, 1 = 3D. Always 3D when attached to an object.")]
    [Range(0f, 1f)] public float spatialBlend = 0f;
    [Min(0f)] public float minDistance = 1f;
    [Min(0f)] public float maxDistance = 500f;
    [Tooltip("3D only. Moves the set from where it is played, in metres: right, up and forward. Turns with the object it is attached to.")]
    public Vector3 positionOffset = Vector3.zero;

    [Header("Changing the Mix")]
    [Tooltip("Seconds to fade stems when the level changes or a stem is set.")]
    [Range(0f, 10f)] public float fadeDuration = 2f;

    [Tooltip("Immediately: start fading straight away. Next Beat / Next Bar: time the fade to finish on a beat or bar line. Use a fade of 0 for a hard entry on the line.")]
    public IntensitySwitch switchOn = IntensitySwitch.Immediately;

    [Tooltip("Beats per minute of the music. Only used by Next Beat and Next Bar.")]
    [Min(1f)] public float tempo = 120f;

    [Tooltip("Beats in a bar, counted at the tempo above.")]
    [Min(1)] public int beatsPerBar = 4;

    [Tooltip("Seconds into the stems where bar 1 starts. 0 unless there is silence or a pickup before it.")]
    [Min(0f)] public float firstBeat = 0f;

    public double BeatSeconds => MusicTiming.BeatSeconds(tempo);
    public double BarSeconds => MusicTiming.BarSeconds(tempo, beatsPerBar);

    /// <summary>Clip seconds between the points a change can land on, or 0 when it doesn't have to wait.</summary>
    public double SwitchGrid => MusicTiming.Grid(switchOn, tempo, beatsPerBar);

    public int StemCount => stems != null ? stems.Length : 0;
    public int LevelCount => levels != null ? levels.Length : 0;

    /// <summary>A stem's volume (0-1) in a level. Every stem is fully in when the set has no levels.</summary>
    public float GetLevelVolume(int level, int stem)
    {
        if (LevelCount == 0) return 1f;
        float[] volumes = stems[stem].levelVolumes;
        return volumes != null && level >= 0 && level < volumes.Length ? Mathf.Clamp01(volumes[level]) : 0f;
    }

    /// <summary>The position of a stem by name (ignoring case), or -1.</summary>
    public int IndexOf(string stemName)
    {
        for (int i = 0; i < StemCount; i++)
            if (string.Equals(stems[i].name, stemName, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>The longest stem, which the others are timed against, or -1 when no stem has a clip.</summary>
    public int LongestStem
    {
        get
        {
            int longest = -1;
            for (int i = 0; i < StemCount; i++)
                if (stems[i].clip != null && (longest < 0 || stems[i].clip.length > stems[longest].clip.length)) longest = i;
            return longest;
        }
    }
}
