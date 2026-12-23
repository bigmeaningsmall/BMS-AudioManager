using UnityEngine;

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

    public int LevelCount => levels != null ? levels.Length : 0;

    /// <summary>The definition for a level, or null when that level is missing or has no clip.</summary>
    public SoundDefinition GetLevel(int level)
    {
        if (level < 0 || level >= LevelCount) return null;
        SoundDefinition def = levels[level];
        return def != null && def.GetClip() != null ? def : null;
    }
}
