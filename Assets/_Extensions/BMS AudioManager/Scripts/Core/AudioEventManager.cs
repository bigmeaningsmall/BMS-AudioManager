using System;
using UnityEngine;

//define enums for fade types
public enum FadeType
{
    FadeInOut,
    Crossfade
}
public enum CollisionType
{
    Null,
    Collision,
    Trigger
}

public enum TriggerAction
{
    None,               // Do nothing
    Play,               // Play the track
    Stop,               // Stop the track
    Pause,              // Toggle pause
    AdjustParameters    // Re-apply current volume/pitch/spatial settings
}
public enum FadeTarget
{
    Ignore,         // Don't fade anything (instant change)
    FadeVolume,     // Fade volume only, pitch changes instantly
    FadePitch,      // Fade pitch only, volume changes instantly  
    FadeBoth        // Fade both volume and pitch
}

// A simple class to define delegates for audio-related events
public static class AudioEventManager
{
    
    //define a delegate for audio events - type of track is defined ion the parameters
    public delegate void AudioEvent_PlayAudio_Track(AudioTrackType trackType, int trackIndex, string trackName, float volume, float pitch, float spatialBlend, FadeType fadeType, float fadeDuration, FadeTarget fadeTarget, bool loop, float delay, Transform attachTo, string eventName, AudioClip directClip = null, float minDistance = 1f, float maxDistance = 500f, float loopCue = 0f, bool loopCueFade = false, FilterFade filterFade = FilterFade.None, float filterFadeCutoff = 0f);
    public delegate void AudioEvent_StopAudio_Track(AudioTrackType trackType, float fadeDuration, FadeTarget fadeTarget, float delay, string eventName);
    public delegate void AudioEvent_PauseAudio_Track(AudioTrackType trackType, float fadeDuration, FadeTarget fadeTarget, float delay, string eventName);
    public delegate void AudioEvent_AdjustAudio_Track(AudioTrackType trackType, float volume, float pitch, float spatialBlend, float fadeDuration, FadeTarget fadeTarget, bool loop, float delay, Transform attachTo, string eventName);

    public delegate void AudioEvent_PlayIntensity(AudioTrackType trackType, IntensitySet set, int level, Transform attachTo);
    public delegate void AudioEvent_SetIntensity(AudioTrackType trackType, int level, float fadeDuration);
    public delegate void AudioEvent_PlayStems(StemSet set, int level, Transform attachTo);
    public delegate void AudioEvent_SetStem(AudioTrackType trackType, string stemName, float volume, float fadeDuration);
    public delegate void AudioEvent_FilterTrack(AudioTrackType trackType, float lowPass, float highPass, float fadeDuration);
    public delegate void AudioEvent_TrackDelay(AudioTrackType trackType, float mix, float time, float feedback, float fadeDuration, bool cutEchoes);
    public delegate void AudioEvent_TrackDistortion(AudioTrackType trackType, float mix, float drive, float fadeDuration);
    public delegate void AudioEvent_TrackReverb(AudioTrackType trackType, float mix, float decay, float fadeDuration, bool cutTail);
    
    // Define a delegate for audio events - SFX

    public delegate void AudioEvent_PlaySFX(string[] soundName, float volume, float pitch, bool randomisePitch, float pitchRange, float spatialBlend, bool loop, float delay, float percentChanceToPlay, Transform attachTo, Vector3 position, float minDist, float maxDist, string eventName, AudioClip[] directClips = null);
    
    
    // ---------------------------------------------------------------------------------
    
    
    // --- Events --- Generic Audio Tracks 
    // playing ambient music
    public static AudioEvent_PlayAudio_Track PlayTrack;
    // stopping ambient music
    public static AudioEvent_StopAudio_Track StopTrack;
    // pausing ambient music
    public static AudioEvent_PauseAudio_Track PauseTrack;
    // updating ambient music
    public static AudioEvent_AdjustAudio_Track AdjustTrack;
    // starting an intensity set
    public static AudioEvent_PlayIntensity PlayIntensity;
    // changing the level of the intensity set or stem set that is playing
    public static AudioEvent_SetIntensity SetIntensity;
    // starting a stem set
    public static AudioEvent_PlayStems PlayStems;
    // fading one stem of the stem set that is playing
    public static AudioEvent_SetStem SetStem;
    // sweeping a track's low pass and high pass filters
    public static AudioEvent_FilterTrack FilterTrack;
    // adding echoes to a track
    public static AudioEvent_TrackDelay TrackDelay;
    // distorting a track
    public static AudioEvent_TrackDistortion TrackDistortion;
    // adding reverb to a track
    public static AudioEvent_TrackReverb TrackReverb;
    
    
    // --- Events --- SFX - OneShots
    // Multi-delegate for playing sound effects
    public static AudioEvent_PlaySFX PlaySFX;
    
    
}