using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// A reusable, asset-safe "sound asset" that holds an AudioClip plus its default
/// playback parameters. Senders reference a SoundDefinition directly (drag-drop) instead
/// of relying on a string/index lookup into Resources.
///
/// This is the single choke point for clip retrieval: today GetClip() returns a direct
/// reference, but it can later be swapped to an Addressables async load WITHOUT touching
/// AudioTrack, the senders, or the event delegates.
/// </summary>
[CreateAssetMenu(fileName = "SoundDef", menuName = "BMS AudioManager/Sound Definition")]
public class SoundDefinition : ScriptableObject
{
    [Header("Identity")]
    [Tooltip("Stable unique id - assigned by the generator and used as the SoundId enum value. Do not edit. 0 = unassigned (run Generate Sound Definitions).")]
    public int id;

    [Header("Clip")]
    [Tooltip("Primary audio clip for this sound.")]
    public AudioClip clip;

    [Tooltip("Optional extra clips. When present, one is picked at random per play across clip + variations - for SFX one-shots AND track playback (e.g. a random intro/ambient bed). Empty = always the primary clip.")]
    public AudioClip[] variations;

    [Tooltip("Category this sound belongs to. Set automatically by the generator from the source folder.")]
    public AudioType audioType = AudioType.BGM;

    /// <summary>
    /// The track channel this definition routes to when played via AudioEvent.PlayTrack(def).
    /// AudioType includes SFX/Null which are not valid track channels - those fall back to Aux1
    /// with a warning (an SFX definition should be played via PlaySFX, not PlayTrack).
    /// </summary>
    public AudioTrackType TrackType
    {
        get
        {
            switch (audioType)
            {
                case AudioType.BGM:      return AudioTrackType.BGM;
                case AudioType.Ambient:  return AudioTrackType.Ambient;
                case AudioType.Dialogue: return AudioTrackType.Dialogue;
                case AudioType.Aux1:     return AudioTrackType.Aux1;
                case AudioType.Aux2:     return AudioTrackType.Aux2;
                default:
                    AudioDebug.LogUsageWarning($"[SoundDefinition] '{name}' has audioType {audioType}, which is not a track channel. Falling back to Aux1. Use PlaySFX for SFX definitions.");
                    return AudioTrackType.Aux1;
            }
        }
    }

    [Header("Default Playback Parameters")]
    [Range(0f, 1f)] public float volume = 1f;
    [Range(0f, 2f)] public float pitch = 1f;
    public bool loop = true;
    [Range(0f, 1f)] public float spatialBlend = 0f;

    [Header("Loop Cue (BGM, Ambient, Aux1, Aux2)")]
    [Tooltip("Seconds before the end of the clip at which the looped copy starts, so the ending overlaps the new beginning. 0 = normal loop. Needs 'loop' on. Capped at half the clip length.")]
    [Min(0f)] public float loopCue = 0f;
    [Tooltip("Crossfade the two copies over the overlap. Leave off when the audio already has its own fades; turn on when it ends abruptly.")]
    public bool loopCueFade = false;

    [Header("Default Fade")]
    public FadeType fadeType = FadeType.FadeInOut;
    [Range(0f, 10f)] public float fadeDuration = 0.5f;
    public FadeTarget fadeTarget = FadeTarget.FadeBoth;
    [Tooltip("Tracks only. Also sweep a filter over the fade. Low Pass opens this sound up from muffled while the old one closes down; High Pass fills it in from thin while the old one thins out.")]
    public FilterFade filterFade = FilterFade.None;
    [Tooltip("How far the filter closes, in Hz. 0 = automatic (200 for Low Pass, 3000 for High Pass).")]
    [Range(0f, 22000f)] public float filterFadeCutoff = 0f;

    [Header("SFX Variation (one-shots only)")]
    [Tooltip("These are applied by PlaySFX one-shots. Track playback ignores them.")]
    public bool randomizePitch = false;
    [Tooltip("Pitch is randomised within +/- this range around 'pitch'.")]
    [Range(0f, 1f)] public float pitchRange = 0.1f;
    [Tooltip("Volume is randomised within +/- this range around 'volume' (0 = no jitter).")]
    [Range(0f, 1f)] public float volumeRange = 0f;
    [Tooltip("Chance (0-100) that a PlaySFX call actually plays. 100 = always.")]
    [Range(0f, 100f)] public float percentChanceToPlay = 100f;
    [Tooltip("Randomise the delay between 0 and 'delay' on each play.")]
    public bool randomizeDelay = false;
    [Tooltip("Delay before the SFX starts (seconds). With 'randomizeDelay', this is the maximum.")]
    [Range(0f, 5f)] public float delay = 0f;

    [Header("3D Settings (spatialised tracks + SFX)")]
    [Tooltip("Full volume up to this distance, then quieter further away. Used by tracks and SFX whenever they are 3D.")]
    [Range(0f, 100f)] public float minDistance = 1f;
    [Tooltip("Silent from this distance on.")]
    [Range(1f, 500f)] public float maxDistance = 500f;
    [Tooltip("Moves the sound from where it is played, in metres: right, up and forward. Turns with the object it is attached to, e.g. Y 1.8 for head height, Z -2 for behind.")]
    public Vector3 positionOffset = Vector3.zero;
    [Tooltip("Each play lands somewhere random within this many metres. 0 = off. Attached sounds keep that distance as they follow.")]
    [Min(0f)] public float randomRadius = 0f;
    [Tooltip("The random position is never closer than this.")]
    [Min(0f)] public float randomMinRadius = 0f;
    [Tooltip("Keep the random position level, for sounds on the ground.")]
    public bool randomFlat = false;

    /// <summary>Volume for this play - jittered within +/- volumeRange when set, else the base volume.</summary>
    public float NextSfxVolume()
        => volumeRange > 0f ? Mathf.Clamp01(Random.Range(volume - volumeRange, volume + volumeRange)) : volume;

    /// <summary>Delay for this play - randomised in [0, delay] when randomizeDelay is set, else the fixed delay.</summary>
    public float NextSfxDelay()
        => randomizeDelay ? Random.Range(0f, delay) : delay;

    /// <summary>
    /// Returns the primary clip. The ONLY way callers should obtain the clip - keep it this
    /// way so the retrieval strategy (direct ref now, Addressables later) stays swappable here.
    /// </summary>
    public AudioClip GetClip() => clip;

    /// <summary>Where the next play lands, in metres from where it is played.</summary>
    internal Vector3 NextRandomOffset() => SoundPlace.RandomOffset(randomRadius, randomMinRadius, randomFlat);

    /// <summary>
    /// Spatial blend for playing attached to something or at a position: the definition's own, or fully 3D if that is 0,
    /// as where a sound is can't be heard in 2D.
    /// </summary>
    internal float PlacedSpatialBlend => spatialBlend > 0f ? spatialBlend : 1f;

    /// <summary>
    /// Returns a random clip from the pool of (clip + variations). Falls back to the primary
    /// clip when no variations are set. Used for both SFX one-shot variety and track playback
    /// (picked once per Play - a looping track repeats the chosen clip, it doesn't reshuffle mid-loop).
    /// </summary>
    public AudioClip GetRandomClip()
    {
        if (variations == null || variations.Length == 0)
            return clip;

        // Build the pool lazily-ish: primary clip plus any non-null variations
        int validVariations = 0;
        for (int i = 0; i < variations.Length; i++)
            if (variations[i] != null) validVariations++;

        if (validVariations == 0) return clip;

        // index 0 represents the primary clip; 1..validVariations map to variations
        int poolSize = (clip != null ? 1 : 0) + validVariations;
        int pick = Random.Range(0, poolSize);

        if (clip != null)
        {
            if (pick == 0) return clip;
            pick -= 1;
        }

        for (int i = 0; i < variations.Length; i++)
        {
            if (variations[i] == null) continue;
            if (pick == 0) return variations[i];
            pick--;
        }

        return clip;
    }

    /// <summary>
    /// Returns the full clip pool (primary + non-null variations) for callers that want to do
    /// their own selection (e.g. the SFX manager's existing random-pick logic).
    /// </summary>
    public AudioClip[] GetClipPool()
    {
        var pool = new System.Collections.Generic.List<AudioClip>();
        if (clip != null) pool.Add(clip);
        if (variations != null)
        {
            foreach (var v in variations)
                if (v != null) pool.Add(v);
        }
        return pool.ToArray();
    }
}
