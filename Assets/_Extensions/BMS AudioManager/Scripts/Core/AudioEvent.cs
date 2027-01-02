using UnityEngine;

/// <summary>
/// Static helper class that provides easy-to-use overloads for AudioManager events
/// Place this in a separate script file: AudioManagerHelper.cs
/// </summary>
public static class AudioEvent
{
    // Clip playback is SoundDefinition / SoundId only. The legacy string- and index-based PlayTrack
    // overloads were removed when the Resources lookup was retired (bank-only workflow).

    // ==================== PLAY TRACK (SoundDefinition) OVERLOADS ====================
    // Asset-safe alternative to the string overloads above. The definition supplies the clip,
    // the channel (def.TrackType) and all default params; override args replace individual values.

    /// <summary>
    /// Play a SoundDefinition on its own channel using all of its default parameters.
    /// </summary>
    public static void PlayTrack(SoundDefinition def)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayTrack called with null SoundDefinition."); return; }
        SendTrack(def.TrackType, def.volume, def.pitch, def.spatialBlend,
            def.fadeType, def.fadeDuration, def.fadeTarget, def.loop, 0f, default(SoundPlace).Moved(def), "", def.GetRandomClip(), def.minDistance, def.maxDistance, def.loopCue, def.loopCueFade, def.filterFade, def.filterFadeCutoff);
    }

    /// <summary>
    /// Play a SoundDefinition with a volume override (other params from the definition).
    /// </summary>
    public static void PlayTrack(SoundDefinition def, float volume)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayTrack called with null SoundDefinition."); return; }
        SendTrack(def.TrackType, volume, def.pitch, def.spatialBlend,
            def.fadeType, def.fadeDuration, def.fadeTarget, def.loop, 0f, default(SoundPlace).Moved(def), "", def.GetRandomClip(), def.minDistance, def.maxDistance, def.loopCue, def.loopCueFade, def.filterFade, def.filterFadeCutoff);
    }

    /// <summary>
    /// Play a SoundDefinition with volume and fade-duration overrides.
    /// </summary>
    public static void PlayTrack(SoundDefinition def, float volume, float fadeDuration)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayTrack called with null SoundDefinition."); return; }
        SendTrack(def.TrackType, volume, def.pitch, def.spatialBlend,
            def.fadeType, fadeDuration, def.fadeTarget, def.loop, 0f, default(SoundPlace).Moved(def), "", def.GetRandomClip(), def.minDistance, def.maxDistance, def.loopCue, def.loopCueFade, def.filterFade, def.filterFadeCutoff);
    }

    /// <summary>
    /// Play a SoundDefinition attached to a transform (auto-spatialised when attachTo is set).
    /// </summary>
    public static void PlayTrack(SoundDefinition def, Transform attachTo)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayTrack called with null SoundDefinition."); return; }
        PlayTrack(def, SoundPlace.At(attachTo).Moved(def));
    }

    /// <summary>
    /// Play a SoundDefinition attached to a transform, moved from it. The offset replaces the definition's.
    /// </summary>
    /// <param name="offset">Metres to the right, up and forward of the transform, turning with it.</param>
    public static void PlayTrack(SoundDefinition def, Transform attachTo, Vector3 offset)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayTrack called with null SoundDefinition."); return; }
        PlayTrack(def, SoundPlace.At(attachTo).Moved(offset, def.NextRandomOffset()));
    }

    /// <summary>
    /// Play a SoundDefinition at a world position (3D).
    /// </summary>
    public static void PlayTrack(SoundDefinition def, Vector3 position)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayTrack called with null SoundDefinition."); return; }
        PlayTrack(def, SoundPlace.At(position).Moved(def));
    }

    private static void PlayTrack(SoundDefinition def, SoundPlace place)
        => SendTrack(def.TrackType, def.volume, def.pitch, place.IsNone ? def.spatialBlend : 1f,
            def.fadeType, def.fadeDuration, def.fadeTarget, def.loop, 0f, place, "", def.GetRandomClip(), def.minDistance, def.maxDistance, def.loopCue, def.loopCueFade, def.filterFade, def.filterFadeCutoff);

    /// <summary>
    /// Play a SoundDefinition on an explicit channel (override the definition's own type).
    /// </summary>
    public static void PlayTrack(AudioTrackType trackType, SoundDefinition def)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayTrack called with null SoundDefinition."); return; }
        SendTrack(trackType, def.volume, def.pitch, def.spatialBlend,
            def.fadeType, def.fadeDuration, def.fadeTarget, def.loop, 0f, default(SoundPlace).Moved(def), "", def.GetRandomClip(), def.minDistance, def.maxDistance, def.loopCue, def.loopCueFade, def.filterFade, def.filterFadeCutoff);
    }

    /// <summary>
    /// Play a SoundDefinition - full control passthrough (every param explicit).
    /// </summary>
    /// <param name="filterFade">Leave out to use the definition's own filter fade.</param>
    /// <param name="filterFadeCutoff">How far a filter fade given here closes, in Hz. 0 = automatic.</param>
    public static void PlayTrackFull(SoundDefinition def, float volume, float pitch, float spatialBlend,
        FadeType fadeType, float fadeDuration, FadeTarget fadeTarget, bool loop, float delay, Transform attachTo, string eventName,
        FilterFade? filterFade = null, float filterFadeCutoff = 0f)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayTrackFull called with null SoundDefinition."); return; }
        SendTrack(def.TrackType, volume, pitch, spatialBlend,
            fadeType, fadeDuration, fadeTarget, loop, delay, SoundPlace.At(attachTo).Moved(def), eventName, def.GetRandomClip(), def.minDistance, def.maxDistance, def.loopCue, def.loopCueFade,
            filterFade ?? def.filterFade, filterFade.HasValue ? filterFadeCutoff : def.filterFadeCutoff);
    }

    /// <summary>
    /// The PlayTrack event, or straight to the AudioManager for a place the event can't describe.
    /// </summary>
    internal static void SendTrack(AudioTrackType trackType, float volume, float pitch, float spatialBlend,
        FadeType fadeType, float fadeDuration, FadeTarget fadeTarget, bool loop, float delay, SoundPlace place, string eventName,
        AudioClip clip, float minDistance, float maxDistance, float loopCue, bool loopCueFade, FilterFade filterFade, float filterFadeCutoff)
    {
        bool moved = place.IsMoved && !(place.IsNone && spatialBlend <= 0f);
        if (!place.IsPoint && !moved)
            AudioEventManager.PlayTrack(trackType, -1, "", volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loop, delay,
                place.Target, eventName, clip, minDistance, maxDistance, loopCue, loopCueFade, filterFade, filterFadeCutoff);
        else if (HasManager("PlayTrack"))
            AudioManager.Instance.PlayTrackAt(trackType, -1, "", volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loop, delay,
                place, eventName, clip, minDistance, maxDistance, loopCue, loopCueFade, filterFade, filterFadeCutoff);
    }

    private static bool HasManager(string caller)
    {
        if (AudioManager.Instance != null) return true;
        AudioDebug.LogUsageWarning($"[AudioEvent] {caller} - no AudioManager in scene yet.");
        return false;
    }

    // ==================== INTENSITY ====================

    /// <summary>
    /// Play an Intensity Set on the channel its first level belongs to. If that set is already playing
    /// this only changes the level. Stop, pause and adjust it like any other track.
    /// </summary>
    public static void PlayIntensity(IntensitySet set, int level = 0, Transform attachTo = null)
    {
        SoundDefinition first = set != null ? set.GetLevel(0) : null;
        if (first == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayIntensity needs an Intensity Set with a sound in level 0."); return; }
        PlayIntensity(first.TrackType, set, level, attachTo);
    }

    /// <summary>
    /// Play an Intensity Set on an explicit channel.
    /// </summary>
    public static void PlayIntensity(AudioTrackType trackType, IntensitySet set, int level = 0, Transform attachTo = null)
    {
        if (AudioEventManager.PlayIntensity == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayIntensity - no AudioManager in scene yet."); return; }
        AudioEventManager.PlayIntensity(trackType, set, level, attachTo);
    }

    /// <summary>
    /// Play an Intensity Set at a world position (3D), on the channel its first level belongs to.
    /// </summary>
    public static void PlayIntensity(IntensitySet set, int level, Vector3 position)
    {
        SoundDefinition first = set != null ? set.GetLevel(0) : null;
        if (first == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayIntensity needs an Intensity Set with a sound in level 0."); return; }
        if (HasManager("PlayIntensity")) AudioManager.Instance.PlayIntensityAt(first.TrackType, set, level, SoundPlace.At(position));
    }

    /// <summary>
    /// Move the Intensity Set or Stem Set playing on a channel to another level, at the same position in the
    /// music. Safe to call every frame: asking for the current level does nothing.
    /// </summary>
    public static void SetIntensity(AudioTrackType trackType, int level)
        => SetIntensity(trackType, level, -1f);

    /// <summary>
    /// Change intensity level with a fade-duration override.
    /// </summary>
    public static void SetIntensity(AudioTrackType trackType, int level, float fadeDuration)
    {
        if (AudioEventManager.SetIntensity == null) { AudioDebug.LogUsageWarning("[AudioEvent] SetIntensity - no AudioManager in scene yet."); return; }
        AudioEventManager.SetIntensity(trackType, level, fadeDuration);
    }

    // ==================== STEMS ====================

    /// <summary>
    /// Play a Stem Set on its own channel. If it is already playing this only changes the level. Change level
    /// with SetIntensity, or one stem with SetStem. Stop, pause and adjust it like any other track.
    /// </summary>
    public static void PlayStems(StemSet set, int level = 0, Transform attachTo = null)
    {
        if (AudioEventManager.PlayStems == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayStems - no AudioManager in scene yet."); return; }
        AudioEventManager.PlayStems(set, level, attachTo);
    }

    /// <summary>
    /// Play a Stem Set at a world position (3D).
    /// </summary>
    public static void PlayStems(StemSet set, int level, Vector3 position)
    {
        if (HasManager("PlayStems")) AudioManager.Instance.PlayStemsAt(set, level, SoundPlace.At(position));
    }

    /// <summary>
    /// Fade one stem of the Stem Set playing on a channel, e.g. SetStem(AudioTrackType.BGM, "Drums", 0f).
    /// It stays there until the level changes.
    /// </summary>
    /// <param name="volume">0 to 1. The stem's own volume in the set still applies on top.</param>
    public static void SetStem(AudioTrackType trackType, string stemName, float volume)
        => SetStem(trackType, stemName, volume, -1f);

    /// <summary>
    /// Fade one stem with a fade-duration override.
    /// </summary>
    public static void SetStem(AudioTrackType trackType, string stemName, float volume, float fadeDuration)
    {
        if (AudioEventManager.SetStem == null) { AudioDebug.LogUsageWarning("[AudioEvent] SetStem - no AudioManager in scene yet."); return; }
        AudioEventManager.SetStem(trackType, stemName, volume, fadeDuration);
    }

    // ==================== STOP TRACK OVERLOADS ====================
    
    /// <summary>
    /// Stop track immediately
    /// </summary>
    public static void StopTrack(AudioTrackType trackType)
    {
        AudioEventManager.StopTrack(trackType, 0f, FadeTarget.FadeVolume, 0f, "");
    }
    
    /// <summary>
    /// Stop track with fade
    /// </summary>
    public static void StopTrack(AudioTrackType trackType, float fadeDuration)
    {
        AudioEventManager.StopTrack(trackType, fadeDuration, FadeTarget.FadeVolume, 0f, "");
    }
    
    /// <summary>
    /// Stop track with fade and target
    /// </summary>
    public static void StopTrack(AudioTrackType trackType, float fadeDuration, FadeTarget fadeTarget)
    {
        AudioEventManager.StopTrack(trackType, fadeDuration, fadeTarget, 0f, "");
    }

    /// <summary>
    /// Stop the channel a SoundDefinition plays on, using the definition's own fade duration and
    /// fade target - so stop is symmetric with PlayTrack(def). Stop is still channel-based: this
    /// stops whatever is currently on def.TrackType, not a specific clip.
    /// </summary>
    public static void StopTrack(SoundDefinition def)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] StopTrack called with null SoundDefinition."); return; }
        AudioEventManager.StopTrack(def.TrackType, def.fadeDuration, def.fadeTarget, 0f, "");
    }

    /// <summary>
    /// Stop the channel a SoundDefinition plays on with a duration override (fade target from the definition).
    /// </summary>
    public static void StopTrack(SoundDefinition def, float fadeDuration)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] StopTrack called with null SoundDefinition."); return; }
        AudioEventManager.StopTrack(def.TrackType, fadeDuration, def.fadeTarget, 0f, "");
    }
    
    // ==================== PAUSE TRACK OVERLOADS ====================
    
    /// <summary>
    /// Pause/unpause track immediately
    /// </summary>
    public static void PauseTrack(AudioTrackType trackType)
    {
        AudioEventManager.PauseTrack(trackType, 0f, FadeTarget.FadeVolume, 0f, "");
    }
    
    /// <summary>
    /// Pause/unpause track with fade
    /// </summary>
    public static void PauseTrack(AudioTrackType trackType, float fadeDuration)
    {
        AudioEventManager.PauseTrack(trackType, fadeDuration, FadeTarget.FadeVolume, 0f, "");
    }
    
    // ==================== ADJUST TRACK OVERLOADS ====================
    // These only change volume (and pitch). Everything else - spatial blend, loop - is carried over
    // from what the track is currently doing, so ducking a 3D ambient keeps it 3D and adjusting a
    // one-shot dialogue line doesn't make it loop.

    /// <summary>Reads the track's current pitch / spatial blend / loop so adjust calls leave them unchanged.</summary>
    private static void GetCurrentTrackSettings(AudioTrackType trackType, out float pitch, out float spatialBlend, out bool loop)
    {
        pitch = 1f;
        spatialBlend = 0f;
        loop = true;

        AudioTrackParamters current = AudioManager.Instance != null ? AudioManager.Instance.GetTrackParameters(trackType) : null;
        if (current != null)
        {
            pitch = current.pitch;
            spatialBlend = current.spatialBlend;
            loop = current.loop;
        }
    }

    /// <summary>
    /// Adjust track volume only
    /// </summary>
    public static void AdjustTrackVolume(AudioTrackType trackType, float volume)
    {
        GetCurrentTrackSettings(trackType, out float pitch, out float spatialBlend, out bool loop);
        AudioEventManager.AdjustTrack(trackType, volume, pitch, spatialBlend, 0f, FadeTarget.FadeVolume, loop, 0f, null, "");
    }

    /// <summary>
    /// Adjust track volume with fade
    /// </summary>
    public static void AdjustTrackVolume(AudioTrackType trackType, float volume, float fadeDuration)
    {
        GetCurrentTrackSettings(trackType, out float pitch, out float spatialBlend, out bool loop);
        AudioEventManager.AdjustTrack(trackType, volume, pitch, spatialBlend, fadeDuration, FadeTarget.FadeVolume, loop, 0f, null, "");
    }

    /// <summary>
    /// Adjust track volume and pitch
    /// </summary>
    public static void AdjustTrack(AudioTrackType trackType, float volume, float pitch)
    {
        GetCurrentTrackSettings(trackType, out _, out float spatialBlend, out bool loop);
        AudioEventManager.AdjustTrack(trackType, volume, pitch, spatialBlend, 0f, FadeTarget.FadeBoth, loop, 0f, null, "");
    }

    /// <summary>
    /// Adjust track with fade
    /// </summary>
    public static void AdjustTrack(AudioTrackType trackType, float volume, float pitch, float fadeDuration)
    {
        GetCurrentTrackSettings(trackType, out _, out float spatialBlend, out bool loop);
        AudioEventManager.AdjustTrack(trackType, volume, pitch, spatialBlend, fadeDuration, FadeTarget.FadeBoth, loop, 0f, null, "");
    }
    
    // ==================== FILTER ====================
    // Filters whatever is on a channel, and anything played on it later, until changed or cleared.
    // 22000 (low pass) and 10 (high pass) are fully open.

    /// <summary>
    /// Sweep a channel's low pass and high pass filters to new cutoffs, in Hz.
    /// </summary>
    /// <param name="lowPass">Lower is more muffled, e.g. 600 for underwater or behind a door.</param>
    /// <param name="highPass">Higher is thinner, e.g. 800 for a small radio.</param>
    public static void FilterTrack(AudioTrackType trackType, float lowPass, float highPass, float fadeDuration = 0f)
    {
        if (AudioEventManager.FilterTrack == null) { AudioDebug.LogUsageWarning("[AudioEvent] FilterTrack - no AudioManager in scene yet."); return; }
        AudioEventManager.FilterTrack(trackType, lowPass, highPass, fadeDuration);
    }

    /// <summary>
    /// Sweep only the low pass filter. The high pass stays as it is.
    /// </summary>
    public static void LowPassTrack(AudioTrackType trackType, float cutoff, float fadeDuration = 0f)
        => FilterTrack(trackType, cutoff, -1f, fadeDuration);

    /// <summary>
    /// Sweep only the high pass filter. The low pass stays as it is.
    /// </summary>
    public static void HighPassTrack(AudioTrackType trackType, float cutoff, float fadeDuration = 0f)
        => FilterTrack(trackType, -1f, cutoff, fadeDuration);

    /// <summary>
    /// Open both of a channel's filters again.
    /// </summary>
    public static void ClearFilter(AudioTrackType trackType, float fadeDuration = 0f)
        => FilterTrack(trackType, AudioTrackFilter.OPEN_LOW_PASS, AudioTrackFilter.OPEN_HIGH_PASS, fadeDuration);

    // ==================== DELAY ====================
    // Echoes on whatever is on a channel, and anything played on it later, until changed or cleared.
    // Not to be confused with the delay before a sound starts.

    /// <summary>
    /// Add echoes to a channel. Leave out the time and feedback to keep what they were.
    /// </summary>
    /// <param name="mix">How loud the first echo is: 1 is as loud as the sound itself, 0 is off.</param>
    /// <param name="time">Seconds between echoes, 0.05 to 2. For music, 60 / BPM is one beat.</param>
    /// <param name="feedback">How much of each echo comes back in the next, 0 (one echo) to 0.9 (a long trail).</param>
    /// <param name="fadeDuration">Seconds to bring in the mix and feedback. The time changes at once.</param>
    public static void TrackDelay(AudioTrackType trackType, float mix, float time = -1f, float feedback = -1f, float fadeDuration = 0f)
    {
        if (AudioEventManager.TrackDelay == null) { AudioDebug.LogUsageWarning("[AudioEvent] TrackDelay - no AudioManager in scene yet."); return; }
        AudioEventManager.TrackDelay(trackType, mix, time, feedback, fadeDuration, false);
    }

    /// <summary>
    /// Stop adding echoes to a channel. The ones already playing ring out.
    /// </summary>
    /// <param name="cutEchoes">Fade those out too, over the same time.</param>
    public static void ClearDelay(AudioTrackType trackType, float fadeDuration = 0f, bool cutEchoes = false)
    {
        if (AudioEventManager.TrackDelay == null) { AudioDebug.LogUsageWarning("[AudioEvent] ClearDelay - no AudioManager in scene yet."); return; }
        AudioEventManager.TrackDelay(trackType, 0f, -1f, -1f, fadeDuration, cutEchoes);
    }

    // ==================== REVERB ====================
    // On whatever is on a channel, and anything played on it later, until changed or cleared.

    /// <summary>
    /// Add reverb to a channel. Leave out the decay to keep what it was.
    /// </summary>
    /// <param name="mix">How loud it is: 1 is about as loud as the sound itself, 0 is off.</param>
    /// <param name="decay">Seconds the tail takes to die away: 0.5 is a room, 2.5 a hall, 10 vast.</param>
    public static void TrackReverb(AudioTrackType trackType, float mix, float decay = -1f, float fadeDuration = 0f)
    {
        if (AudioEventManager.TrackReverb == null) { AudioDebug.LogUsageWarning("[AudioEvent] TrackReverb - no AudioManager in scene yet."); return; }
        AudioEventManager.TrackReverb(trackType, mix, decay, fadeDuration, false);
    }

    /// <summary>
    /// Stop adding reverb to a channel. The tail already playing dies away naturally.
    /// </summary>
    /// <param name="cutTail">Fade that out too, over the same time.</param>
    public static void ClearReverb(AudioTrackType trackType, float fadeDuration = 0f, bool cutTail = false)
    {
        if (AudioEventManager.TrackReverb == null) { AudioDebug.LogUsageWarning("[AudioEvent] ClearReverb - no AudioManager in scene yet."); return; }
        AudioEventManager.TrackReverb(trackType, 0f, -1f, fadeDuration, cutTail);
    }

    /// <summary>
    /// Clear a channel's distortion, filter, delay and reverb together. Echoes and reverb already playing die away naturally.
    /// </summary>
    public static void ClearEffects(AudioTrackType trackType, float fadeDuration = 0f)
    {
        ClearDistortion(trackType, fadeDuration);
        ClearFilter(trackType, fadeDuration);
        ClearDelay(trackType, fadeDuration);
        ClearReverb(trackType, fadeDuration);
    }

    // ==================== DISTORTION ====================
    // On whatever is on a channel, and anything played on it later, until changed or cleared.

    /// <summary>
    /// Distort a channel. Leave out the drive to keep what it was.
    /// </summary>
    /// <param name="mix">How much of the sound is replaced by the distorted one: 1 is all of it, 0 is off.</param>
    /// <param name="drive">How hard it is distorted, 0 (barely) to 1 (fuzz). Loudness stays about the same.</param>
    public static void TrackDistortion(AudioTrackType trackType, float mix, float drive = -1f, float fadeDuration = 0f)
    {
        if (AudioEventManager.TrackDistortion == null) { AudioDebug.LogUsageWarning("[AudioEvent] TrackDistortion - no AudioManager in scene yet."); return; }
        AudioEventManager.TrackDistortion(trackType, mix, drive, fadeDuration);
    }

    /// <summary>
    /// Take the distortion off a channel.
    /// </summary>
    public static void ClearDistortion(AudioTrackType trackType, float fadeDuration = 0f)
    {
        if (AudioEventManager.TrackDistortion == null) { AudioDebug.LogUsageWarning("[AudioEvent] ClearDistortion - no AudioManager in scene yet."); return; }
        AudioEventManager.TrackDistortion(trackType, 0f, -1f, fadeDuration);
    }

    // SFX playback is SoundDefinition / SoundId only. The legacy string-based PlaySFX / PlaySFX3D /
    // PlayLoopedSFX / PlayRandomSFX overloads were removed with the Resources lookup (bank-only workflow).

    // ==================== SFX (SoundDefinition) OVERLOADS ====================
    // The definition's clip + variations form the random pool (def.GetClipPool());
    // defaults come from the definition, override args replace individual values.

    /// <summary>
    /// Play a SoundDefinition as a one-shot SFX using its default parameters.
    /// </summary>
    public static void PlaySFX(SoundDefinition def)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlaySFX called with null SoundDefinition."); return; }
        PlaySFX(def, default(SoundPlace).Moved(def), def.loop);
    }

    /// <summary>
    /// Play a SoundDefinition SFX with a volume override (explicit volume - no jitter).
    /// </summary>
    public static void PlaySFX(SoundDefinition def, float volume)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlaySFX called with null SoundDefinition."); return; }
        SendSFX(volume, def.pitch, def.randomizePitch, def.pitchRange, def.spatialBlend, def.loop, def.NextSfxDelay(), def.percentChanceToPlay, default(SoundPlace).Moved(def), def.minDistance, def.maxDistance, "", def.GetClipPool());
    }

    /// <summary>
    /// Play a SoundDefinition SFX attached to a transform (3D, auto-spatialised).
    /// </summary>
    public static void PlaySFX(SoundDefinition def, Transform attachTo)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlaySFX called with null SoundDefinition."); return; }
        PlaySFX(def, At(attachTo).Moved(def), def.loop);
    }

    /// <summary>
    /// Play a SoundDefinition SFX attached to a transform, moved from it. The offset replaces the definition's.
    /// </summary>
    /// <param name="offset">Metres to the right, up and forward of the transform, turning with it.</param>
    public static void PlaySFX(SoundDefinition def, Transform attachTo, Vector3 offset)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlaySFX called with null SoundDefinition."); return; }
        PlaySFX(def, At(attachTo).Moved(offset, def.NextRandomOffset()), def.loop);
    }

    /// <summary>
    /// Play a SoundDefinition SFX at a world position (3D).
    /// </summary>
    public static void PlaySFX(SoundDefinition def, Vector3 position)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlaySFX called with null SoundDefinition."); return; }
        PlaySFX(def, SoundPlace.At(position).Moved(def), def.loop);
    }

    /// <summary>
    /// Play a SoundDefinition SFX somewhere random around a transform (3D). It stays where it landed rather than following,
    /// e.g. birds around the player. The distances replace the definition's.
    /// </summary>
    /// <param name="radius">Furthest it can be, in metres.</param>
    /// <param name="minRadius">Closest it can be.</param>
    /// <param name="flat">Keep it level with the transform.</param>
    public static void PlaySFXAround(SoundDefinition def, Transform around, float radius, float minRadius = 0f, bool flat = false)
    {
        if (around == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlaySFXAround called with no transform."); return; }
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlaySFXAround called with null SoundDefinition."); return; }
        SoundPlace centre = SoundPlace.At(SoundPlace.At(around).Moved(def.positionOffset).Position);
        PlaySFX(def, centre.Moved(Vector3.zero, SoundPlace.RandomOffset(radius, minRadius, flat)), def.loop);
    }

    /// <summary>
    /// Play a SoundDefinition SFX somewhere random around a world position (3D).
    /// </summary>
    public static void PlaySFXAround(SoundDefinition def, Vector3 centre, float radius, float minRadius = 0f, bool flat = false)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlaySFXAround called with null SoundDefinition."); return; }
        PlaySFX(def, SoundPlace.At(centre).Moved(def.positionOffset, SoundPlace.RandomOffset(radius, minRadius, flat)), def.loop);
    }

    /// <summary>
    /// Play a SoundDefinition SFX with explicit 3D distance settings (overrides the def's min/max).
    /// </summary>
    public static void PlaySFX3D(SoundDefinition def, Transform attachTo, float minDist, float maxDist)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlaySFX3D called with null SoundDefinition."); return; }
        SendSFX(def.NextSfxVolume(), def.pitch, def.randomizePitch, def.pitchRange, 1f, def.loop, def.NextSfxDelay(), def.percentChanceToPlay, At(attachTo).Moved(def), minDist, maxDist, "", def.GetClipPool());
    }

    /// <summary>
    /// Play a looped SoundDefinition SFX (e.g. an engine or fire loop). Forces loop on.
    /// </summary>
    public static void PlayLoopedSFX(SoundDefinition def, Transform attachTo = null)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayLoopedSFX called with null SoundDefinition."); return; }
        PlaySFX(def, At(attachTo).Moved(def), true);
    }

    /// <summary>
    /// Play a looped SoundDefinition SFX at a world position (3D). Forces loop on.
    /// </summary>
    public static void PlayLoopedSFX(SoundDefinition def, Vector3 position)
    {
        if (def == null) { AudioDebug.LogUsageWarning("[AudioEvent] PlayLoopedSFX called with null SoundDefinition."); return; }
        PlaySFX(def, SoundPlace.At(position).Moved(def), true);
    }

    // A missing object counts as not attached for SFX
    private static SoundPlace At(Transform attachTo) => attachTo != null ? SoundPlace.At(attachTo) : default;

    private static void PlaySFX(SoundDefinition def, SoundPlace place, bool loop)
        => SendSFX(def.NextSfxVolume(), def.pitch, def.randomizePitch, def.pitchRange, place.IsNone ? def.spatialBlend : 1f, loop, def.NextSfxDelay(), def.percentChanceToPlay, place, def.minDistance, def.maxDistance, "", def.GetClipPool());

    /// <summary>
    /// The PlaySFX event, or straight to the AudioManager for a place the event can't describe.
    /// </summary>
    internal static void SendSFX(float volume, float pitch, bool randomizePitch, float pitchRange, float spatialBlend, bool loop, float delay, float percentChanceToPlay, SoundPlace place, float minDist, float maxDist, string eventName, AudioClip[] clips)
    {
        bool moved = place.IsMoved && !(place.IsNone && spatialBlend <= 0f);
        if (place.IsPoint)
            AudioEventManager.PlaySFX(null, volume, pitch, randomizePitch, pitchRange, spatialBlend, loop, delay, percentChanceToPlay, null, AudioManager.ExactPosition(place.Position), minDist, maxDist, eventName, clips);
        else if (!moved)
            AudioEventManager.PlaySFX(null, volume, pitch, randomizePitch, pitchRange, spatialBlend, loop, delay, percentChanceToPlay, place.Target, Vector3.zero, minDist, maxDist, eventName, clips);
        else if (HasManager("PlaySFX"))
            AudioManager.Instance.PlaySoundEffectAt(volume, pitch, randomizePitch, pitchRange, spatialBlend, loop, delay, percentChanceToPlay, place, minDist, maxDist, eventName, clips);
    }

    // ==================== SoundId (typed, string-free) OVERLOADS ====================
    // These resolve a SoundId to its SoundDefinition via the runtime registry, then reuse the
    // SoundDefinition overloads above. A SoundId only resolves if its bank is currently loaded.

    /// <summary>
    /// Resolves a SoundId to its loaded SoundDefinition. Returns null (with a warning) if the
    /// id is None, the AudioManager isn't ready, or the sound's bank isn't currently loaded.
    /// </summary>
    private static SoundDefinition Resolve(SoundId id, string caller)
    {
        if (id == SoundId.None)
        {
            AudioDebug.LogUsageWarning($"[AudioEvent] {caller} called with SoundId.None.");
            return null;
        }
        if (AudioManager.Instance == null)
        {
            AudioDebug.LogUsageWarning($"[AudioEvent] {caller}({id}) - no AudioManager in scene yet.");
            return null;
        }

        SoundDefinition def = AudioManager.Instance.Registry.Get((int)id);
        if (def == null)
            AudioDebug.LogUsageWarning($"[AudioEvent] {caller}({id}) - not loaded. Is its bank loaded (startupBanks / SceneAudioBank)?");
        return def;
    }

    // ---- Smart dispatch: routes to track or SFX based on the definition's audioType ----

    /// <summary>Play a sound by id - automatically routed to a track or SFX by its category.</summary>
    public static void Play(SoundId id)
    {
        SoundDefinition def = Resolve(id, "Play");
        if (def == null) return;
        if (def.audioType == AudioType.SFX) PlaySFX(def);
        else PlayTrack(def);
    }

    /// <summary>Play a sound by id attached to a transform - routed to a track or SFX by its category.</summary>
    public static void Play(SoundId id, Transform attachTo)
    {
        SoundDefinition def = Resolve(id, "Play");
        if (def == null) return;
        if (def.audioType == AudioType.SFX) PlaySFX(def, attachTo);
        else PlayTrack(def, attachTo);
    }

    /// <summary>Play a sound by id at a world position - routed to a track or SFX by its category.</summary>
    public static void Play(SoundId id, Vector3 position)
    {
        SoundDefinition def = Resolve(id, "Play");
        if (def == null) return;
        if (def.audioType == AudioType.SFX) PlaySFX(def, position);
        else PlayTrack(def, position);
    }

    // ---- Explicit track ----

    public static void PlayTrack(SoundId id)
    {
        SoundDefinition def = Resolve(id, "PlayTrack");
        if (def != null) PlayTrack(def);
    }

    public static void PlayTrack(SoundId id, float volume)
    {
        SoundDefinition def = Resolve(id, "PlayTrack");
        if (def != null) PlayTrack(def, volume);
    }

    public static void PlayTrack(SoundId id, Transform attachTo)
    {
        SoundDefinition def = Resolve(id, "PlayTrack");
        if (def != null) PlayTrack(def, attachTo);
    }

    public static void PlayTrack(SoundId id, Transform attachTo, Vector3 offset)
    {
        SoundDefinition def = Resolve(id, "PlayTrack");
        if (def != null) PlayTrack(def, attachTo, offset);
    }

    public static void PlayTrack(SoundId id, Vector3 position)
    {
        SoundDefinition def = Resolve(id, "PlayTrack");
        if (def != null) PlayTrack(def, position);
    }

    /// <summary>Stop the channel this sound plays on, using the definition's own fade settings.</summary>
    public static void StopTrack(SoundId id)
    {
        SoundDefinition def = Resolve(id, "StopTrack");
        if (def != null) StopTrack(def);
    }

    // ---- Explicit SFX ----

    public static void PlaySFX(SoundId id)
    {
        SoundDefinition def = Resolve(id, "PlaySFX");
        if (def != null) PlaySFX(def);
    }

    public static void PlaySFX(SoundId id, float volume)
    {
        SoundDefinition def = Resolve(id, "PlaySFX");
        if (def != null) PlaySFX(def, volume);
    }

    public static void PlaySFX(SoundId id, Transform attachTo)
    {
        SoundDefinition def = Resolve(id, "PlaySFX");
        if (def != null) PlaySFX(def, attachTo);
    }

    public static void PlaySFX(SoundId id, Vector3 position)
    {
        SoundDefinition def = Resolve(id, "PlaySFX");
        if (def != null) PlaySFX(def, position);
    }

    public static void PlaySFX(SoundId id, Transform attachTo, Vector3 offset)
    {
        SoundDefinition def = Resolve(id, "PlaySFX");
        if (def != null) PlaySFX(def, attachTo, offset);
    }

    public static void PlaySFXAround(SoundId id, Transform around, float radius, float minRadius = 0f, bool flat = false)
    {
        SoundDefinition def = Resolve(id, "PlaySFXAround");
        if (def != null) PlaySFXAround(def, around, radius, minRadius, flat);
    }

    public static void PlaySFXAround(SoundId id, Vector3 centre, float radius, float minRadius = 0f, bool flat = false)
    {
        SoundDefinition def = Resolve(id, "PlaySFXAround");
        if (def != null) PlaySFXAround(def, centre, radius, minRadius, flat);
    }

    public static void PlaySFX3D(SoundId id, Transform attachTo, float minDist, float maxDist)
    {
        SoundDefinition def = Resolve(id, "PlaySFX3D");
        if (def != null) PlaySFX3D(def, attachTo, minDist, maxDist);
    }

    public static void PlayLoopedSFX(SoundId id, Transform attachTo = null)
    {
        SoundDefinition def = Resolve(id, "PlayLoopedSFX");
        if (def != null) PlayLoopedSFX(def, attachTo);
    }

    public static void PlayLoopedSFX(SoundId id, Vector3 position)
    {
        SoundDefinition def = Resolve(id, "PlayLoopedSFX");
        if (def != null) PlayLoopedSFX(def, position);
    }
}