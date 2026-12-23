using UnityEngine;

/// <summary>When an intensity set may move to another level.</summary>
public enum IntensitySwitch
{
    Immediately,
    NextBeat,
    NextBar
}

/// <summary>
/// Versions of the same piece of music, ordered from calm to intense. Play it with
/// AudioEvent.PlayIntensity, then move between levels with AudioEvent.SetIntensity: the new level
/// crossfades in at the same position in the music. Deciding when to change level is up to the game.
/// </summary>
[CreateAssetMenu(fileName = "IntensitySet", menuName = "BMS AudioManager/Intensity Set")]
public class IntensitySet : ScriptableObject
{
    [Tooltip("One Sound Definition per level, calmest first (level 0). They should have the same length, tempo and loop cue to stay in time.")]
    public SoundDefinition[] levels;

    [Tooltip("Seconds to crossfade from one level to another.")]
    [Range(0f, 10f)] public float fadeDuration = 2f;

    [Header("Musical Timing")]
    [Tooltip("Immediately: start fading straight away. Next Beat / Next Bar: time the crossfade to finish on a beat or bar line, so the new level is at full volume when it lands.")]
    public IntensitySwitch switchOn = IntensitySwitch.Immediately;

    [Tooltip("Beats per minute of the music. Only used by Next Beat and Next Bar.")]
    [Min(1f)] public float tempo = 120f;

    [Tooltip("Beats in a bar, counted at the tempo above.")]
    [Min(1)] public int beatsPerBar = 4;

    [Tooltip("Seconds into the clip where bar 1 starts. 0 unless there is silence or a pickup before it.")]
    [Min(0f)] public float firstBeat = 0f;

    public double BeatSeconds => 60.0 / Mathf.Max(tempo, 1f);
    public double BarSeconds => BeatSeconds * Mathf.Max(beatsPerBar, 1);

    /// <summary>Clip seconds between the points a switch can land on, or 0 when it doesn't have to wait.</summary>
    public double SwitchGrid => switchOn == IntensitySwitch.NextBar ? BarSeconds : switchOn == IntensitySwitch.NextBeat ? BeatSeconds : 0;

    /// <summary>
    /// The first beat or bar line (see switchOn) at or after a clip time. Past the loop point it counts from
    /// the start of the next loop, so the result can be later than the end of the clip.
    /// </summary>
    public double NextSwitchPoint(double clipTime, double loopPoint)
    {
        double grid = SwitchGrid;
        if (grid <= 0) return clipTime;
        double line = NextLine(clipTime, grid);
        return line <= loopPoint + 0.001 ? line : loopPoint + NextLine(System.Math.Max(clipTime - loopPoint, 0), grid);
    }

    private double NextLine(double time, double grid)
        => firstBeat + System.Math.Ceiling((time - firstBeat) / grid - 0.0001) * grid;

    public int LevelCount => levels != null ? levels.Length : 0;

    /// <summary>The definition for a level, or null when that level is missing or has no clip.</summary>
    public SoundDefinition GetLevel(int level)
    {
        if (level < 0 || level >= LevelCount) return null;
        SoundDefinition def = levels[level];
        return def != null && def.GetClip() != null ? def : null;
    }
}
