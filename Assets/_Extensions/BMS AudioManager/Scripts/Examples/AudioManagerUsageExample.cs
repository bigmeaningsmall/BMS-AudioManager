using System.Collections;
using UnityEngine;

/// <summary>
/// LIVE API REFERENCE + TEST HARNESS for BMS Audio Manager.
///
/// This single component is both the copy-paste cheat sheet (every example is a short, separate
/// method) and a click-to-test panel. Run an example in Play mode from:
///   - its on-screen button (tabs at the top-left of the Game view), or
///   - its right-click [ContextMenu] entry on this component.
///
/// CONTENTS
///   1. Tracks          play, stop, pause, adjust, filter, delay, reverb, distortion, full control
///   2. Adaptive music  intensity sets, stem sets, music that follows the game
///   3. SFX             one-shots, 3D, loops, full control, pause and stop all
///   4. Game patterns   ducking under dialogue, pause menu
///   5. Banks           load, unload, check what is available
///   6. Queries         what is playing right now
///
/// SETUP
///   1. Run  BMS AudioManager -> Generate Sound Definitions  (builds SoundDefinitions, SoundBanks, SoundId).
///   2. Put an AudioManager in the scene and assign a bank that contains these sounds to its
///      Startup Banks (MasterBank = everything).
///   3. Add this component anywhere, assign the fields below, press Play.
///
/// KEY IDEAS
///   - Tracks (BGM/Ambient/Dialogue/Aux) are CHANNELS. Play puts a sound on a channel; Stop/Pause/
///     Adjust act on the channel (take an AudioTrackType), not a specific clip.
///   - SFX are fire-and-forget one-shots; the definition's clip + variations form the random pool.
///   - A SoundDefinition carries its own defaults (volume/pitch/fades/3D/variation/loop cue), so most
///     calls are one-liners. Its fade type decides between a crossfade and fade out, then in.
///   - Pass a SoundId (typed key, its bank must be loaded) or a SoundDefinition reference (always plays).
///   - Call AudioEvent from Start or later. In Awake the AudioManager may not be ready yet.
///   - The AudioManager survives scene changes, so music carries on until you play or stop something.
/// </summary>
public class AudioManagerUsageExample : MonoBehaviour
{
    [Header("Track SoundIds")]
    [Tooltip("A BGM/music sound.")]      public SoundId musicTrack;
    [Tooltip("An ambient/aux sound.")]   public SoundId ambientTrack;
    [Tooltip("A dialogue sound (not looping).")] public SoundId dialogueLine;

    [Header("SFX SoundIds")]
    [Tooltip("A one-shot SFX.")]         public SoundId sfxOneShot;
    [Tooltip("A loopable SFX.")]         public SoundId loopingSfx;

    [Header("SoundDefinition references (alternative to SoundId)")]
    [Tooltip("Any track definition - shows the direct asset-reference API.")]
    public SoundDefinition trackDef;
    [Tooltip("An SFX definition (ideally with variations).")]
    public SoundDefinition sfxDef;

    [Header("Adaptive music")]
    [Tooltip("Versions of one piece, calm to intense. Create -> BMS AudioManager -> Intensity Set.")]
    public IntensitySet intensitySet;
    [Tooltip("Layers of one arrangement. Create -> BMS AudioManager -> Stem Set.")]
    public StemSet stemSet;
    [Tooltip("The stem the single-stem examples fade.")]
    public string stemName = "Drums";
    [Tooltip("Let 'danger' choose the stem set's level, like a game would.")]
    public bool followDanger;
    [Tooltip("Stands in for your game: enemies nearby, low health, speed...")]
    [Range(0f, 1f)] public float danger;
    [Tooltip("Seconds it has to stay calmer before the music calms down.")]
    public float calmDownDelay = 4f;

    [Header("Banks")]
    [Tooltip("A bank to load and unload from code.")]
    public SoundBank bank;

    [Header("Quick test")]
    [Tooltip("Pick any sound; the 'Play (smart)' button auto-routes it to a track or SFX.")]
    public SoundId quickTestId;

    [Header("Options")]
    [Tooltip("Transform that 3D examples attach to (defaults to this object).")]
    public Transform attachPoint;
    [Tooltip("The normal music volume, returned to after ducking or a pause menu.")]
    [Range(0f, 1f)] public float musicVolume = 1f;

    private void Awake()
    {
        if (attachPoint == null) attachPoint = transform;
    }

    private void Update()
    {
        if (followDanger) FollowDanger();
    }

    private void OnDestroy()
    {
        if (gamePaused) Time.timeScale = 1f; // don't leave the game frozen
        UnloadBank();
    }

    // ============================================================ 1. TRACKS

    [ContextMenu("Track/Play (definition defaults)")]
    private void PlayMusic() => AudioEvent.PlayTrack(musicTrack);

    [ContextMenu("Track/Play at half volume")]
    private void PlayMusicQuiet() => AudioEvent.PlayTrack(musicTrack, 0.5f);

    [ContextMenu("Track/Play ambient 3D (attached)")]
    private void PlayAmbient3D() => AudioEvent.PlayTrack(ambientTrack, attachPoint);

    [ContextMenu("Track/Play ambient 3D (world position)")]
    private void PlayAmbientAtPosition() => AudioEvent.PlayTrack(ambientTrack, attachPoint.position); // stays there

    [ContextMenu("Track/Play via SoundDefinition reference")]
    private void PlayTrackByRef() => AudioEvent.PlayTrack(trackDef);

    [ContextMenu("Track/Play with a 3s fade")]
    private void PlayTrackSlowFade() => AudioEvent.PlayTrack(trackDef, 1f, 3f); // volume, fade duration

    [ContextMenu("Track/Play on another channel (Aux2)")]
    private void PlayTrackOnAux2() => AudioEvent.PlayTrack(AudioTrackType.Aux2, trackDef);

    [ContextMenu("Track/Play (smart dispatch by category)")]
    private void PlaySmart() => AudioEvent.Play(quickTestId); // routes to track or SFX automatically

    // Every setting by hand, for when the definition's defaults don't fit
    [ContextMenu("Track/Play with full control")]
    private void PlayTrackFull() => AudioEvent.PlayTrackFull(
        trackDef,
        volume: 0.8f,
        pitch: 1f,
        spatialBlend: 0f,                  // 0 = 2D, 1 = 3D
        fadeType: FadeType.Crossfade,      // or FadeInOut: fade the old one out first
        fadeDuration: 2f,
        fadeTarget: FadeTarget.FadeVolume, // or FadePitch, FadeBoth, Ignore
        loop: true,
        delay: 1f,                         // seconds before it starts
        attachTo: null,
        eventName: "Example");             // only a label, shown by AudioTrackParameterDisplay

    // A filter fade: opens up from muffled while the sound it replaces closes down. Usually set on the
    // definition (Filter Fade), so every call uses it.
    [ContextMenu("Track/Play with a low pass filter fade")]
    private void PlayTrackFilterFade() => AudioEvent.PlayTrackFull(
        trackDef, trackDef.volume, trackDef.pitch, trackDef.spatialBlend, FadeType.Crossfade, 3f, FadeTarget.FadeVolume,
        trackDef.loop, 0f, null, "Example", filterFade: FilterFade.LowPass); // or HighPass

    // Stop, pause, adjust and filter work on the channel, whatever is playing on it

    [ContextMenu("Control/Stop BGM (1.5s fade)")]
    private void StopBGM() => AudioEvent.StopTrack(AudioTrackType.BGM, 1.5f);

    [ContextMenu("Control/Stop the music track's channel (definition fade)")]
    private void StopMusicSymmetric() => AudioEvent.StopTrack(musicTrack); // uses the def's fade settings

    [ContextMenu("Control/Stop every track")]
    private void StopAllTracks()
    {
        foreach (AudioTrackType track in System.Enum.GetValues(typeof(AudioTrackType)))
            AudioEvent.StopTrack(track, 1f);
    }

    [ContextMenu("Control/Pause-Resume BGM (toggle)")]
    private void PauseBGM() => AudioEvent.PauseTrack(AudioTrackType.BGM, 0.5f);

    [ContextMenu("Control/Adjust BGM volume")]
    private void AdjustVolume() => AudioEvent.AdjustTrackVolume(AudioTrackType.BGM, 0.5f, 1f);

    [ContextMenu("Control/Adjust BGM volume + pitch")]
    private void AdjustVolumePitch() => AudioEvent.AdjustTrack(AudioTrackType.BGM, 0.8f, 1.1f, 1f);

    [ContextMenu("Control/Reset BGM volume + pitch")]
    private void ResetVolumePitch() => AudioEvent.AdjustTrack(AudioTrackType.BGM, musicVolume, 1f, 1f);

    // Filters stay on the channel, for later sounds too, until changed or cleared. In Hz: 22000 and 10 are fully open.

    [ContextMenu("Filter/Muffle BGM (underwater, behind a door)")]
    private void MuffleBGM() => AudioEvent.FilterTrack(AudioTrackType.BGM, lowPass: 500f, highPass: 10f, fadeDuration: 1.5f);

    [ContextMenu("Filter/Thin BGM (small radio)")]
    private void ThinBGM() => AudioEvent.FilterTrack(AudioTrackType.BGM, lowPass: 4000f, highPass: 600f, fadeDuration: 1.5f);

    [ContextMenu("Filter/Clear BGM")]
    private void ClearBGMFilter() => AudioEvent.ClearFilter(AudioTrackType.BGM, 1f);

    // One filter by itself, following a value. Call it as often as you like. Here far away is muffled.
    private void FilterByDistance(float distance, float maxDistance)
        => AudioEvent.LowPassTrack(AudioTrackType.BGM, Mathf.Lerp(22000f, 500f, distance / maxDistance), 0.1f);

    // Delay adds echoes to a channel, for later sounds too, until cleared. Echoes already playing ring out, even
    // when the sound that made them has stopped. For a time that fits the music, 60 / BPM is one beat.

    [ContextMenu("Delay/Add echoes to BGM")]
    private void EchoBGM() => AudioEvent.TrackDelay(AudioTrackType.BGM, mix: 0.4f, time: 0.375f, feedback: 0.45f, fadeDuration: 1f);

    [ContextMenu("Delay/Clear BGM (echoes ring out)")]
    private void ClearBGMDelay() => AudioEvent.ClearDelay(AudioTrackType.BGM, 1f);

    // Catch one moment of the music and let it repeat over what comes next
    [ContextMenu("Delay/Throw one echo")]
    private void ThrowEcho() => StartCoroutine(ThrowEchoRoutine());

    private IEnumerator ThrowEchoRoutine()
    {
        AudioEvent.TrackDelay(AudioTrackType.BGM, mix: 0.8f, time: 0.375f, feedback: 0.6f);
        yield return new WaitForSecondsRealtime(0.375f);
        AudioEvent.ClearDelay(AudioTrackType.BGM);
    }

    // A dramatic ending: the music stops dead and its last moment echoes away
    [ContextMenu("Delay/Echo out and stop BGM")]
    private void EchoOutBGM() => StartCoroutine(EchoOutRoutine());

    private IEnumerator EchoOutRoutine()
    {
        yield return ThrowEchoRoutine();
        AudioEvent.StopTrack(AudioTrackType.BGM);
    }

    // Reverb puts a channel in a space, for later sounds too, until cleared. The tail rings out by itself.

    [ContextMenu("Reverb/BGM in a small room")]
    private void ReverbRoom() => AudioEvent.TrackReverb(AudioTrackType.BGM, mix: 0.3f, decay: 0.6f, fadeDuration: 1f);

    [ContextMenu("Reverb/BGM in a cathedral")]
    private void ReverbCathedral() => AudioEvent.TrackReverb(AudioTrackType.BGM, mix: 0.5f, decay: 6f, fadeDuration: 1f);

    [ContextMenu("Reverb/Clear BGM (tail rings out)")]
    private void ClearBGMReverb() => AudioEvent.ClearReverb(AudioTrackType.BGM, 1f);

    // Muffled and far away: less treble, lots of reverb, and the sound itself turned down
    [ContextMenu("Reverb/BGM in the distance")]
    private void DistantBGM()
    {
        AudioEvent.LowPassTrack(AudioTrackType.BGM, 1200f, 2f);
        AudioEvent.TrackReverb(AudioTrackType.BGM, mix: 1f, decay: 4f, fadeDuration: 2f);
        AudioEvent.AdjustTrackVolume(AudioTrackType.BGM, musicVolume * 0.4f, 2f);
    }

    // Distortion replaces the sound with a crunchier one, for later sounds too, until cleared. The mix blends the two.

    [ContextMenu("Distortion/Warm up BGM")]
    private void WarmBGM() => AudioEvent.TrackDistortion(AudioTrackType.BGM, mix: 0.5f, drive: 0.4f, fadeDuration: 1f);

    [ContextMenu("Distortion/Fuzz BGM")]
    private void FuzzBGM() => AudioEvent.TrackDistortion(AudioTrackType.BGM, mix: 1f, drive: 0.9f, fadeDuration: 1f);

    // Distortion comes before the filter, so the two together make a small, overloaded speaker
    [ContextMenu("Distortion/BGM on a broken radio")]
    private void BrokenRadioBGM()
    {
        AudioEvent.TrackDistortion(AudioTrackType.BGM, mix: 1f, drive: 0.8f, fadeDuration: 1f);
        AudioEvent.FilterTrack(AudioTrackType.BGM, lowPass: 3000f, highPass: 500f, fadeDuration: 1f);
    }

    [ContextMenu("Distortion/Clear BGM")]
    private void ClearBGMDistortion() => AudioEvent.ClearDistortion(AudioTrackType.BGM, 1f);

    [ContextMenu("Effects/Clear all BGM effects")]
    private void ClearBGMEffects()
    {
        AudioEvent.ClearEffects(AudioTrackType.BGM, 2f); // distortion, filter, delay and reverb
        AudioEvent.AdjustTrackVolume(AudioTrackType.BGM, musicVolume, 2f);
    }

    // ============================================================ 2. ADAPTIVE MUSIC
    // Fade time and whether changes wait for the next beat or bar are set on the assets.

    // ---- Intensity Set: one full mix at a time, crossfading to another at the same position ----

    // The set plays on the channel its first level belongs to
    private AudioTrackType IntensityTrack => intensitySet.GetLevel(0).TrackType;

    [ContextMenu("Intensity/Play at level 0")]
    private void PlayIntensity() => AudioEvent.PlayIntensity(intensitySet); // or (intensitySet, 1) to start at level 1

    [ContextMenu("Intensity/Up a level")]
    private void IntensityUp() => ChangeLevel(IntensityTrack, 1);

    [ContextMenu("Intensity/Down a level")]
    private void IntensityDown() => ChangeLevel(IntensityTrack, -1);

    [ContextMenu("Intensity/Level 0 with a 5s fade")]
    private void IntensityCalmSlowly() => AudioEvent.SetIntensity(IntensityTrack, 0, 5f);

    // ---- Stem Set: all layers play together, each level is a mix of them ----

    [ContextMenu("Stems/Play at level 0")]
    private void PlayStems() => AudioEvent.PlayStems(stemSet); // or (stemSet, 2) to start at level 2

    [ContextMenu("Stems/Up a level")]
    private void StemsUp() => ChangeLevel(stemSet.trackType, 1);

    [ContextMenu("Stems/Down a level")]
    private void StemsDown() => ChangeLevel(stemSet.trackType, -1);

    // One stem by name. It stays there until the level changes.
    [ContextMenu("Stems/Fade one stem out")]
    private void StemOut() => AudioEvent.SetStem(stemSet.trackType, stemName, 0f);

    [ContextMenu("Stems/Fade one stem in (0.5s)")]
    private void StemIn() => AudioEvent.SetStem(stemSet.trackType, stemName, 1f, 0.5f);

    // ---- Both kinds of set ----

    // GetIntensity is -1 when no set is playing. Levels past either end are clamped.
    private void ChangeLevel(AudioTrackType track, int change)
    {
        int level = AudioManager.Instance.GetIntensity(track);
        if (level >= 0) AudioEvent.SetIntensity(track, Mathf.Max(0, level + change));
    }

    // Music that follows the game. Call it every frame: asking for the current level does nothing.
    // It rises straight away, but waits before calming down so the music doesn't flicker.
    private float calmAt;

    private void FollowDanger()
    {
        if (AudioManager.Instance == null || stemSet == null) return;

        int current = AudioManager.Instance.GetIntensity(stemSet.trackType);
        if (current < 0) return; // not playing

        int wanted = Mathf.RoundToInt(danger * (stemSet.LevelCount - 1));

        if (wanted >= current) calmAt = Time.time + calmDownDelay;
        if (wanted > current || Time.time >= calmAt)
            AudioEvent.SetIntensity(stemSet.trackType, wanted);
    }

    // ============================================================ 3. SFX

    [ContextMenu("SFX/One-shot (2D)")]
    private void Sfx2D() => AudioEvent.PlaySFX(sfxOneShot);

    [ContextMenu("SFX/One-shot at half volume")]
    private void SfxQuiet() => AudioEvent.PlaySFX(sfxOneShot, 0.5f);

    [ContextMenu("SFX/One-shot 3D (attached)")]
    private void Sfx3D() => AudioEvent.PlaySFX(sfxOneShot, attachPoint);

    [ContextMenu("SFX/One-shot 3D (world position)")]
    private void SfxAtPosition() => AudioEvent.PlaySFX(sfxOneShot, attachPoint.position);

    // Metres right, up and forward, turning with attachPoint. Can also be set on the definition.
    [ContextMenu("SFX/One-shot 3D (2m behind)")]
    private void SfxBehind() => AudioEvent.PlaySFX(sfxOneShot, attachPoint, new Vector3(0f, 0f, -2f));

    // Birds, creaks, distant shots...: 5 to 15 metres away, somewhere else each time
    [ContextMenu("SFX/One-shot 3D (random position around)")]
    private void SfxAround() => AudioEvent.PlaySFXAround(sfxOneShot, attachPoint, 15f, 5f);

    [ContextMenu("SFX/One-shot 3D (explicit distances)")]
    private void Sfx3DCustom() => AudioEvent.PlaySFX3D(sfxOneShot, attachPoint, 2f, 25f);

    [ContextMenu("SFX/Looped (attached)")]
    private void SfxLooped() => AudioEvent.PlayLoopedSFX(loopingSfx, attachPoint); // ends if attachPoint is destroyed

    // Footsteps, gunshots...: put every version in one definition's variations and call this each time
    [ContextMenu("SFX/Via SoundDefinition reference (random variation)")]
    private void SfxByRef() => AudioEvent.PlaySFX(sfxDef, attachPoint);

    // Every setting by hand. Pitch, chance and delay can also be set on the definition.
    [ContextMenu("SFX/Full control (delayed, 50% chance)")]
    private void SfxFull()
    {
        if (sfxDef == null) return;
        AudioEventManager.PlaySFX(
            soundName: null,               // not used
            volume: 0.8f,
            pitch: 1f,
            randomisePitch: true,
            pitchRange: 0.2f,              // pitch 0.8 to 1.2
            spatialBlend: 1f,              // 0 = 2D, 1 = 3D
            loop: false,
            delay: 0.5f,                   // seconds
            percentChanceToPlay: 50f,
            attachTo: attachPoint,         // or null, and set position
            position: Vector3.zero,
            minDist: 1f,
            maxDist: 30f,
            eventName: "Example",
            directClips: sfxDef.GetClipPool());
    }

    [ContextMenu("SFX/Stop all SFX")]
    private void StopAllSfx() { if (AudioManager.Instance != null) AudioManager.Instance.StopAllSFX(); }

    [ContextMenu("SFX/Stop looped SFX")]
    private void StopLoopedSfx() { if (AudioManager.Instance != null) AudioManager.Instance.StopAllLoopedSFX(); }

    [ContextMenu("SFX/Cancel delayed SFX")]
    private void CancelDelayedSfx() { if (AudioManager.Instance != null) AudioManager.Instance.CancelAllDelayedSFX(); }

    [ContextMenu("SFX/Toggle pause all SFX")]
    private void TogglePauseSfx() { if (AudioManager.Instance != null) AudioManager.Instance.TogglePauseAllSFX(); }

    // Scales SFX started from now on, e.g. for an options menu slider
    private void SetSfxVolume(float volume) { if (AudioManager.Instance != null) AudioManager.Instance.GlobalSFXAttenuation = volume; }

    [ContextMenu("SFX/Halve SFX volume")]
    private void HalveSfxVolume() => SetSfxVolume(0.5f);

    // ============================================================ 4. GAME PATTERNS

    private bool ducked;
    private bool gamePaused;
    private Coroutine duckRoutine;

    // One place decides the music volume, so ducking and the pause menu can overlap. In your game, keep this
    // on an object that lives as long as the music does.
    private void UpdateMusicVolume(float fade)
    {
        float volume = musicVolume;
        if (ducked) volume *= 0.2f;
        if (gamePaused) volume *= 0.4f;
        AudioEvent.AdjustTrackVolume(AudioTrackType.BGM, volume, fade);
    }

    [ContextMenu("Pattern/Duck for dialogue")]
    private void DuckForDialogue()
    {
        if (duckRoutine != null) StopCoroutine(duckRoutine); // a new line takes over from the last
        duckRoutine = StartCoroutine(DuckRoutine());
    }

    private IEnumerator DuckRoutine()
    {
        ducked = true;
        UpdateMusicVolume(0.4f);
        AudioEvent.PlayTrack(dialogueLine);

        // Until the line has finished, however long it is. Never ends if the definition loops.
        while (GetState(AudioTrackType.Dialogue) != AudioTrackState.Stopped) yield return null;

        ducked = false;
        UpdateMusicVolume(1f);
        duckRoutine = null;
    }

    // Freezes the game, SFX and dialogue, and keeps quieter, muffled music going. Track fades still run at
    // timeScale 0, and SFX played while paused (menu clicks) are heard.
    [ContextMenu("Pattern/Toggle pause menu")]
    private void TogglePauseMenu()
    {
        gamePaused = !gamePaused;
        Time.timeScale = gamePaused ? 0f : 1f;

        AudioManager.Instance.PauseAllSFX(gamePaused);
        UpdateMusicVolume(0.5f);
        if (gamePaused) AudioEvent.LowPassTrack(AudioTrackType.BGM, 800f, 0.5f);
        else AudioEvent.ClearFilter(AudioTrackType.BGM, 0.5f);

        // PauseTrack is a toggle, so only call it when it will do what we want
        AudioTrackState dialogue = GetState(AudioTrackType.Dialogue);
        bool isPaused = dialogue == AudioTrackState.Paused;
        if (dialogue != AudioTrackState.Stopped && isPaused != gamePaused)
            AudioEvent.PauseTrack(AudioTrackType.Dialogue);
    }

    // ============================================================ 5. BANKS
    // No code needed for most games: AudioManager Startup Banks are always loaded, and a SceneAudioBank
    // component loads its banks while it is enabled.
    // A SoundId only plays while a bank containing it is loaded. If several do (MasterBank has everything),
    // it stays available until the last of them is unloaded, so match every load with one unload.

    private bool bankLoaded;

    [ContextMenu("Bank/Load")]
    private void LoadBank()
    {
        if (bank == null || bankLoaded || AudioManager.Instance == null) return;
        AudioManager.Instance.LoadBank(bank);
        bankLoaded = true;
    }

    [ContextMenu("Bank/Unload")]
    private void UnloadBank()
    {
        if (!bankLoaded || AudioManager.Instance == null) return;
        AudioManager.Instance.UnloadBank(bank);
        bankLoaded = false;
    }

    [ContextMenu("Bank/Log which of its sounds are available")]
    private void LogBank()
    {
        if (bank == null || AudioManager.Instance == null) return;
        foreach (SoundDefinition def in bank.sounds)
            if (def != null) Debug.Log($"[Example] {def.name}: {(AudioManager.Instance.Registry.Contains(def) ? "available" : "not loaded")}");
    }

    // The definition behind a SoundId, or null when it isn't loaded
    private static SoundDefinition Find(SoundId id)
        => AudioManager.Instance != null ? AudioManager.Instance.Registry.Get((int)id) : null;

    // ============================================================ 6. QUERIES

    // GetTrackParameters is null until something has played on the channel
    private static AudioTrackState GetState(AudioTrackType track)
    {
        AudioTrackParamters info = AudioManager.Instance != null ? AudioManager.Instance.GetTrackParameters(track) : null;
        return info != null ? info.trackState : AudioTrackState.Stopped;
    }

    [ContextMenu("Query/Log music position")]
    private void LogMusicPosition()
    {
        if (GetState(AudioTrackType.BGM) == AudioTrackState.Stopped) { Debug.Log("[Example] BGM is stopped"); return; }

        AudioTrackParamters info = AudioManager.Instance.GetTrackParameters(AudioTrackType.BGM);
        Debug.Log($"[Example] BGM {info.trackState}: {info.clipProgress:F1}s of {info.clipLength:F1}s, volume {info.volume:F2}, pitch {info.pitch:F2}");
    }

    [ContextMenu("Query/Log stem volume")]
    private void LogStem()
    {
        if (stemSet == null || AudioManager.Instance == null) return;
        float target = AudioManager.Instance.GetStem(stemSet.trackType, stemName); // -1 when it isn't playing
        float now = AudioManager.Instance.GetStemNow(stemSet.trackType, stemName); // part way through a fade
        Debug.Log($"[Example] {stemName}: {now:F2}, going to {target:F2}");
    }

    [ContextMenu("Query/Log active SFX")]
    private void LogActiveSfx()
    {
        if (AudioManager.Instance == null) return;
        string names = string.Join(", ", AudioManager.Instance.GetActiveSFXNames());
        Debug.Log($"[Example] Active SFX: {AudioManager.Instance.GetActiveSFXCount()} ({names}) | All paused: {AudioManager.Instance.AllSFXPaused}");
    }

    [ContextMenu("Query/Log quick test sound's definition")]
    private void LogDefinition()
    {
        SoundDefinition def = Find(quickTestId);
        Debug.Log(def != null ? $"[Example] {quickTestId}: {def.audioType}, volume {def.volume}, loop {def.loop}" : $"[Example] {quickTestId} isn't loaded");
    }

    // ============================================================ ON-SCREEN TEST PANEL (nothing to copy below here)

    private static readonly string[] Tabs = { "Tracks", "Adaptive", "SFX", "Game" };
    private int _tab;
    private Vector2 _scroll;

    private void OnGUI()
    {
        GUILayout.BeginArea(new Rect(10, 10, 290, Screen.height - 20), GUI.skin.box);
        Title("BMS Audio - API Examples");

        if (AudioManager.Instance == null)
        {
            GUILayout.Label("No AudioManager in the scene.");
            GUILayout.EndArea();
            return;
        }

        _tab = GUILayout.Toolbar(_tab, Tabs);
        _scroll = GUILayout.BeginScrollView(_scroll);
        if (_tab == 0) TracksTab();
        else if (_tab == 1) AdaptiveTab();
        else if (_tab == 2) SfxTab();
        else GameTab();
        GUILayout.EndScrollView();

        Title("Now playing");
        foreach (AudioTrackType track in System.Enum.GetValues(typeof(AudioTrackType)))
            GUILayout.Label(Describe(track));

        GUILayout.EndArea();
    }

    private void TracksTab()
    {
        Title("Play");
        if (Button("Play music (defaults)", musicTrack != SoundId.None)) PlayMusic();
        if (Button("Play music @ 0.5 volume", musicTrack != SoundId.None)) PlayMusicQuiet();
        if (Button("Play ambient 3D (attached)", ambientTrack != SoundId.None)) PlayAmbient3D();
        if (Button("Play ambient 3D (world pos)", ambientTrack != SoundId.None)) PlayAmbientAtPosition();
        if (Button("Play via SoundDefinition ref", trackDef != null)) PlayTrackByRef();
        if (Button("Play ref with a 3s fade", trackDef != null)) PlayTrackSlowFade();
        if (Button("Play ref with a filter fade (3s)", trackDef != null)) PlayTrackFilterFade();
        if (Button("Play ref on Aux2", trackDef != null)) PlayTrackOnAux2();
        if (Button("Play ref, full control (1s delay)", trackDef != null)) PlayTrackFull();
        if (Button($"Play (smart: {quickTestId})", quickTestId != SoundId.None)) PlaySmart();

        Title("Control (channel)");
        if (Button("Stop BGM (1.5s fade)")) StopBGM();
        if (Button("Stop music chan (def fade)", musicTrack != SoundId.None)) StopMusicSymmetric();
        if (Button("Stop every track")) StopAllTracks();
        if (Button("Pause / Resume BGM")) PauseBGM();
        if (Button("Adjust BGM volume")) AdjustVolume();
        if (Button("Adjust BGM volume + pitch")) AdjustVolumePitch();
        if (Button("Reset BGM volume + pitch")) ResetVolumePitch();
        if (Button("Log music position")) LogMusicPosition();

        Title("Filter (channel)");
        GUILayout.Label($"BGM low pass {AudioManager.Instance.GetLowPass(AudioTrackType.BGM):F0} Hz, high pass {AudioManager.Instance.GetHighPass(AudioTrackType.BGM):F0} Hz");
        if (Button("Muffle BGM")) MuffleBGM();
        if (Button("Thin BGM out")) ThinBGM();
        if (Button("Clear BGM filter")) ClearBGMFilter();

        Title("Delay (channel)");
        GUILayout.Label($"BGM echoes at {AudioManager.Instance.GetDelayMix(AudioTrackType.BGM):P0}");
        if (Button("Add echoes to BGM")) EchoBGM();
        if (Button("Throw one echo")) ThrowEcho();
        if (Button("Echo out and stop BGM")) EchoOutBGM();
        if (Button("Clear BGM delay")) ClearBGMDelay();

        Title("Reverb (channel)");
        GUILayout.Label($"BGM reverb at {AudioManager.Instance.GetReverbMix(AudioTrackType.BGM):P0}");
        if (Button("BGM in a small room")) ReverbRoom();
        if (Button("BGM in a cathedral")) ReverbCathedral();
        if (Button("BGM in the distance")) DistantBGM();
        if (Button("Clear BGM reverb")) ClearBGMReverb();

        Title("Distortion (channel)");
        GUILayout.Label($"BGM distortion at {AudioManager.Instance.GetDistortionMix(AudioTrackType.BGM):P0}");
        if (Button("Warm up BGM")) WarmBGM();
        if (Button("Fuzz BGM")) FuzzBGM();
        if (Button("BGM on a broken radio")) BrokenRadioBGM();
        if (Button("Clear BGM distortion")) ClearBGMDistortion();
        if (Button("Clear all BGM effects")) ClearBGMEffects();
    }

    private void AdaptiveTab()
    {
        Title("Intensity Set");
        if (intensitySet == null || intensitySet.GetLevel(0) == null) GUILayout.Label("Assign an Intensity Set to try this.");
        else
        {
            GUILayout.Label(DescribeLevel(IntensityTrack, intensitySet.name));
            if (Button("Play at level 0")) PlayIntensity();
            if (Button("Up a level")) IntensityUp();
            if (Button("Down a level")) IntensityDown();
            if (Button("Level 0 with a 5s fade")) IntensityCalmSlowly();
        }

        Title("Stem Set");
        if (stemSet == null) { GUILayout.Label("Assign a Stem Set to try this."); return; }

        GUILayout.Label(DescribeLevel(stemSet.trackType, stemSet.name));
        if (Button("Play at level 0")) PlayStems();
        if (Button("Up a level")) StemsUp();
        if (Button("Down a level")) StemsDown();
        if (Button($"Fade {stemName} out")) StemOut();
        if (Button($"Fade {stemName} in")) StemIn();
        if (Button($"Log {stemName} volume")) LogStem();

        Title("Follow the game (stems)");
        followDanger = GUILayout.Toggle(followDanger, " Danger picks the level");
        GUILayout.Label($"Danger: {danger:F2}");
        danger = GUILayout.HorizontalSlider(danger, 0f, 1f);
        GUILayout.Space(10);
    }

    private void SfxTab()
    {
        Title("Play");
        if (Button("One-shot (2D)", sfxOneShot != SoundId.None)) Sfx2D();
        if (Button("One-shot @ 0.5 volume", sfxOneShot != SoundId.None)) SfxQuiet();
        if (Button("One-shot 3D (attached)", sfxOneShot != SoundId.None)) Sfx3D();
        if (Button("One-shot 3D (world pos)", sfxOneShot != SoundId.None)) SfxAtPosition();
        if (Button("One-shot 3D (2m behind)", sfxOneShot != SoundId.None)) SfxBehind();
        if (Button("One-shot 3D (random around)", sfxOneShot != SoundId.None)) SfxAround();
        if (Button("One-shot 3D (custom dist)", sfxOneShot != SoundId.None)) Sfx3DCustom();
        if (Button("Looped (attached)", loopingSfx != SoundId.None)) SfxLooped();
        if (Button("Via SoundDefinition ref", sfxDef != null)) SfxByRef();
        if (Button("Full control (0.5s delay, 50%)", sfxDef != null)) SfxFull();

        Title("All SFX");
        if (Button("Stop all SFX")) StopAllSfx();
        if (Button("Stop looped SFX")) StopLoopedSfx();
        if (Button("Cancel delayed SFX")) CancelDelayedSfx();
        if (Button("Toggle pause all SFX")) TogglePauseSfx();
        if (Button("Halve SFX volume")) HalveSfxVolume();
        if (Button("Log active SFX")) LogActiveSfx();

        float volume = AudioManager.Instance.GlobalSFXAttenuation;
        GUILayout.Label($"SFX volume: {volume:F2}");
        float changed = GUILayout.HorizontalSlider(volume, 0f, 1f);
        if (changed != volume) SetSfxVolume(changed);
        GUILayout.Space(10);
    }

    private void GameTab()
    {
        Title("Patterns");
        if (Button("Duck for dialogue", dialogueLine != SoundId.None)) DuckForDialogue();
        if (Button(gamePaused ? "Close pause menu" : "Open pause menu")) TogglePauseMenu();

        Title("Banks");
        GUILayout.Label($"{AudioManager.Instance.Registry.Count} sounds available");
        string bankName = bank != null ? bank.Label : "(none assigned)";
        if (Button($"Load {bankName}", bank != null && !bankLoaded)) LoadBank();
        if (Button($"Unload {bankName}", bankLoaded)) UnloadBank();
        if (Button("Log which of its sounds are available", bank != null)) LogBank();
        if (Button("Log the quick test sound", quickTestId != SoundId.None)) LogDefinition();
    }

    private static string Describe(AudioTrackType track)
    {
        if (GetState(track) == AudioTrackState.Stopped) return $"{track}: -";
        AudioTrackParamters info = AudioManager.Instance.GetTrackParameters(track);
        return $"{track}: {info.trackState}  {info.clipProgress:F1}s  vol {info.volume:F2}";
    }

    private static string DescribeLevel(AudioTrackType track, string setName)
    {
        int level = AudioManager.Instance.GetIntensity(track); // -1 when no set is playing
        if (level < 0) return $"{setName} ({track}): stopped";
        return $"{track}: level {level}{(AudioManager.Instance.IsIntensityWaiting(track) ? " (waiting)" : "")}";
    }

    private static bool Button(string label, bool available = true)
    {
        GUI.enabled = available;
        bool clicked = GUILayout.Button(label);
        GUI.enabled = true;
        return clicked;
    }

    private static void Title(string title)
    {
        GUILayout.Space(6);
        GUILayout.Label($"<b>{title}</b>", new GUIStyle(GUI.skin.label) { richText = true });
    }
}
