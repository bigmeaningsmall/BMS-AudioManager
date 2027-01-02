# BMS Audio Manager - Code API Reference

**See also:** [README](ReadMe.md) (overview & core concepts) · [Inspector & Editor Usage](Usage-Editor-Inspector.md) (no-code zones) · [Changelog](CHANGELOG.md)

> **Bank-only workflow.** Audio is no longer loaded from `Resources` by string name. Clips live in
> **SoundDefinition** assets, grouped into **SoundBank**s that you load into the registry
> (`AudioManager.startupBanks` or a `SceneAudioBank` component). Run **BMS AudioManager → Generate
> Sound Definitions** to (re)build the definitions, banks, and the typed **`SoundId`** enum.
>
> You address audio two string-free ways:
> - **`SoundId`** — a generated typed key (inspector dropdown), resolved from the loaded registry.
> - **`SoundDefinition`** — a direct asset reference that carries its own default params.
>
> The old string/index overloads (`PlayTrack(type, "name")`, `PlaySFX("name")`, `PlayTrack(type, 0)`)
> have been **removed**. Stop/Pause/Adjust still take an `AudioTrackType` because they act on a
> channel, not a specific clip.

---

## AudioEvent - Quick Helper Methods

The easiest way to call audio. Import nothing - just call `AudioEvent.*` from any script.

### Load and Unload Banks

A sound only plays by `SoundId` while a bank containing it is loaded. **Startup Banks** on the AudioManager and the `SceneAudioBank`
component cover most projects. To do it from code:

```csharp
[SerializeField] private SoundBank caveBank;

AudioManager.Instance.LoadBank(caveBank);
AudioManager.Instance.UnloadBank(caveBank);
```

Loads are counted, so unload once for each load. Playing a `SoundDefinition` directly doesn't need its bank loaded.

---

### Play Track

A track's channel and default params come from its SoundDefinition, so calls are short. Reference a
sound by `SoundId` (typed key) or by a `SoundDefinition` field.

```csharp
[SerializeField] private SoundId mainTheme;          // dropdown of generated ids
[SerializeField] private SoundDefinition forestDef;  // or a direct asset reference

// Minimal - routes to the definition's own channel, uses its default volume/pitch/loop/fade
AudioEvent.PlayTrack(mainTheme);

// Volume override (rest from the definition)
AudioEvent.PlayTrack(mainTheme, 0.8f);

// Attached to a transform (auto-spatialised 3D)
AudioEvent.PlayTrack(mainTheme, someTransform);
AudioEvent.PlayTrack(mainTheme, someTransform, new Vector3(0f, 2f, 0f));   // 2m above it, moving and turning with it

// At a world position (3D). It stays there, loops and all
AudioEvent.PlayTrack(mainTheme, new Vector3(10f, 0f, 5f));

// Smart dispatch - plays as a track or SFX depending on the definition's category
AudioEvent.Play(mainTheme);
AudioEvent.Play(mainTheme, someTransform);   // attached
AudioEvent.Play(mainTheme, Vector3.zero);    // at a world position

// SoundDefinition reference instead of a SoundId
AudioEvent.PlayTrack(forestDef);
AudioEvent.PlayTrack(forestDef, 0.6f, 2f);   // volume + fade-duration overrides
AudioEvent.PlayTrack(AudioTrackType.Aux1, forestDef);   // on a different channel

// Crossfade vs fade-in-out and the fade duration are set ON the SoundDefinition asset.
// For a full ad-hoc override use the SoundDefinition passthrough:
AudioEvent.PlayTrackFull(forestDef, 0.8f, 1f, 0f, FadeType.Crossfade, 2f, FadeTarget.FadeBoth, true, 0f, null, "MyEvent");
```

> If a track definition has **variations**, one is picked at random per `PlayTrack` call (e.g. a
> random intro stinger or ambient bed). Single-clip defs always play the primary clip. The choice is
> made once per play - a looping track repeats the chosen clip, it doesn't reshuffle each loop.

> **Loop cue (BGM, Ambient, Aux1, Aux2):** set `loopCue` / `loopCueFade` on the SoundDefinition and every `AudioEvent`
> call uses them. When raising `AudioEventManager.PlayTrack` yourself, pass them after
> `minDistance` and `maxDistance`, followed by `filterFade` / `filterFadeCutoff`. While a cue is in use `AudioSource.loop` is off - use
> `AudioTrack.IsSourceLooping(source)` to ask whether a track source loops.

### Stop Track

```csharp
// Instant stop
AudioEvent.StopTrack(AudioTrackType.BGM);

// With fade out
AudioEvent.StopTrack(AudioTrackType.BGM, 2f);

// With fade out and specific target
AudioEvent.StopTrack(AudioTrackType.BGM, 2f, FadeTarget.FadeVolume);

// The channel a sound uses, with that sound's own fade settings
AudioEvent.StopTrack(mainTheme);
```

### Pause / Resume Track

Pause is a **toggle** - call it again to resume.

```csharp
// Instant pause/resume
AudioEvent.PauseTrack(AudioTrackType.BGM);

// With fade
AudioEvent.PauseTrack(AudioTrackType.BGM, 1f);
```

### Adjust Track Parameters

Use these to duck, swell, or pitch-shift a playing track without restarting it.

```csharp
// Volume only - instant
AudioEvent.AdjustTrackVolume(AudioTrackType.BGM, 0.3f);

// Volume only - with fade
AudioEvent.AdjustTrackVolume(AudioTrackType.BGM, 0.3f, 1.5f);

// Volume + pitch - instant
AudioEvent.AdjustTrack(AudioTrackType.BGM, 0.5f, 1.2f);

// Volume + pitch - with fade
AudioEvent.AdjustTrack(AudioTrackType.BGM, 0.5f, 1.2f, 2f);
```

These also work part way through a crossfade: both sounds change together. On a paused track they apply when it resumes.

Track fades run in real time, so they still work with `Time.timeScale = 0` (e.g. ducking music in a pause menu).
Delays use game time, so a delayed sound waits until the game resumes.

---

### Filter a Track

Low pass is muffled, high pass is thin. Cutoffs are in Hz.

```csharp
// Muffled over 1.5 seconds (underwater, behind a door, pause menu)
AudioEvent.FilterTrack(AudioTrackType.BGM, lowPass: 600f, highPass: 10f, fadeDuration: 1.5f);

// Open again
AudioEvent.ClearFilter(AudioTrackType.BGM, 1f);

// Move one and leave the other
AudioEvent.LowPassTrack(AudioTrackType.BGM, 600f, 1.5f);
AudioEvent.HighPassTrack(AudioTrackType.BGM, 800f, 1.5f);

// Where they are right now, part way through any sweep
float low = AudioManager.Instance.GetLowPass(AudioTrackType.BGM);
float high = AudioManager.Instance.GetHighPass(AudioTrackType.BGM);
```

- The filter belongs to the channel. It carries on through fades, ducking, loops, level changes and stops, and filters
  anything played there later, until you change or clear it.
- `22000` (low pass) and `10` (high pass) are fully open. Once open, the audio isn't changed at all.
- Sweeps move evenly in octaves and run in real time, like track fades.

**Filter fades** sweep the filter as part of a transition. Set **Filter Fade** on the SoundDefinition (see
[Filter Fades](Usage-Editor-Inspector.md#filter-fades---muffled-or-thin-transitions)) and every play uses it, or ask for one in the call:

```csharp
AudioEvent.PlayTrackFull(forestDef, 0.8f, 1f, 0f, FadeType.Crossfade, 3f, FadeTarget.FadeVolume, true, 0f, null, "",
    filterFade: FilterFade.LowPass);
```

---

### Track Delay

Adds echoes to a channel. The music itself isn't changed. (This isn't the `delay` before a sound starts.)

```csharp
// Bring echoes in over a second
AudioEvent.TrackDelay(AudioTrackType.BGM, mix: 0.4f, time: 0.375f, feedback: 0.45f, fadeDuration: 1f);

// Change the mix, and leave the time and feedback as they are
AudioEvent.TrackDelay(AudioTrackType.BGM, 0.2f);

// Stop adding echoes. The ones already playing ring out
AudioEvent.ClearDelay(AudioTrackType.BGM);

// Or fade those out too
AudioEvent.ClearDelay(AudioTrackType.BGM, 0.5f, cutEchoes: true);

// The mix right now, part way through any fade. 0 is off
float mix = AudioManager.Instance.GetDelayMix(AudioTrackType.BGM);
```

| | Range | |
|---|---|---|
| `mix` | 0 to 1 | How loud the first echo is. `1` is as loud as the sound itself |
| `time` | 0.05 to 2 | Seconds between echoes. `60 / BPM` is one beat, and `45 / BPM` a dotted eighth. Changes at once |
| `feedback` | 0 to 0.9 | How much of each echo comes back in the next. `0` is a single echo. High settings build up loudness on busy music |

- It belongs to the channel, like the filter. It carries on through fades, loops, level changes and new sounds until you clear it.
- Echoes ring on after the sound that made them stops, pauses or crossfades. They wait while `AudioListener.pause` is on, then carry on.
- Echoes copy what was heard, so they follow the filter, fades, volume and 3D position of the moment they were made.
- A stem set costs little more than a single track, as each channel has just one delay. It uses one voice while it's in use.

**Echo out:** the music stops dead and its last moment echoes away.

```csharp
IEnumerator EchoOut()
{
    AudioEvent.TrackDelay(AudioTrackType.BGM, mix: 0.8f, time: 0.375f, feedback: 0.6f);
    yield return new WaitForSecondsRealtime(0.375f);   // how much of the music to catch
    AudioEvent.ClearDelay(AudioTrackType.BGM);
    AudioEvent.StopTrack(AudioTrackType.BGM);          // leave this out to echo one moment over the music
}
```

---

### Track Reverb

Puts a channel in a space. Like the delay, it's added on top of the sound, which isn't changed.

```csharp
// Bring reverb in over a second
AudioEvent.TrackReverb(AudioTrackType.BGM, mix: 0.4f, decay: 2.5f, fadeDuration: 1f);

// Change the mix, and leave the decay as it is
AudioEvent.TrackReverb(AudioTrackType.BGM, 0.2f);

// Stop adding reverb. The tail already playing dies away by itself
AudioEvent.ClearReverb(AudioTrackType.BGM);

// Or fade that out too
AudioEvent.ClearReverb(AudioTrackType.BGM, 0.5f, cutTail: true);

// Distortion, filter, delay and reverb all off together
AudioEvent.ClearEffects(AudioTrackType.BGM, 1f);

// The mix right now, part way through any fade. 0 is off
float mix = AudioManager.Instance.GetReverbMix(AudioTrackType.BGM);
```

| | Range | |
|---|---|---|
| `mix` | 0 to 1 | How loud the reverb is. `1` is about as loud as the sound itself |
| `decay` | 0.5 to 10 | Seconds the tail takes to die away. About `0.5` is a room, `2.5` a hall and `6` a cathedral |

- It belongs to the channel and rings on after a stop, pause or crossfade, in the same way as the delay.
- Echoes go through the reverb too when both are on.
- For distance, turn the reverb up and the track's volume down. The reverb follows the volume, so raise the mix to keep it.
- Long decays make held notes build up, so use a lower mix for drones and pads.
- It's the heaviest of the track effects, at about 2% of one processor core for each channel using it (measured in the editor). It uses one voice.

---

### Track Distortion

Makes a channel crunchier, from gentle warmth to fuzz. Unlike the delay and reverb it changes the sound itself, and `mix` blends the
two.

```csharp
// Bring distortion in over a second
AudioEvent.TrackDistortion(AudioTrackType.BGM, mix: 1f, drive: 0.6f, fadeDuration: 1f);

// Change the mix, and leave the drive as it is
AudioEvent.TrackDistortion(AudioTrackType.BGM, 0.5f);

// Take it off
AudioEvent.ClearDistortion(AudioTrackType.BGM, 1f);

// The mix right now, part way through any fade. 0 is off
float mix = AudioManager.Instance.GetDistortionMix(AudioTrackType.BGM);

// A broken radio: distortion, then a thin filter
AudioEvent.TrackDistortion(AudioTrackType.BGM, mix: 1f, drive: 0.8f);
AudioEvent.FilterTrack(AudioTrackType.BGM, lowPass: 3000f, highPass: 500f);
```

| | Range | |
|---|---|---|
| `mix` | 0 to 1 | How much of the sound is replaced by the distorted one. `1` is all of it |
| `drive` | 0 to 1 | How hard it's distorted. `0` can barely be heard, `0.5` is crunchy and `1` is fuzz |

- It belongs to the channel, like the other effects, and comes first: distortion, then filter, delay and reverb.
- Drive doesn't work as a volume control. Loudness usually stays within a few dB, though quiet sounds come up a little at high drive.
- A sound stays just as distorted while it fades or is ducked. 3D sounds clean up as they get further away.
- How crunchy it sounds depends on how loud the clip itself is, so quiet recordings need more drive.
- Each stem is distorted by itself, which stays clearer than distorting the whole mix.
- It costs about 0.35% of one processor core for each sound playing (measured in the editor), and no voices.

---

### Intensity Sets

An **IntensitySet** asset holds versions of the same piece, calmest first. Changing level crossfades to the
other version at the same position in the music. Your game decides *when* to change.

```csharp
[SerializeField] private IntensitySet explorationMusic;

// Start at level 0, on the channel level 0's definition belongs to
AudioEvent.PlayIntensity(explorationMusic);

// Start at a level / attached to a transform / at a world position / on an explicit channel
AudioEvent.PlayIntensity(explorationMusic, 1);
AudioEvent.PlayIntensity(explorationMusic, 0, transform);
AudioEvent.PlayIntensity(explorationMusic, 0, new Vector3(10f, 0f, 5f));
AudioEvent.PlayIntensity(AudioTrackType.Aux1, explorationMusic);

// Change level, using the set's fade - or your own (seconds)
AudioEvent.SetIntensity(AudioTrackType.Ambient, 2);
AudioEvent.SetIntensity(AudioTrackType.Ambient, 0, 5f);

// The level playing or being switched to, -1 when no set is playing
int level = AudioManager.Instance.GetIntensity(AudioTrackType.Ambient);

// True while a change is waiting to start, e.g. for the next bar
bool waiting = AudioManager.Instance.IsIntensityWaiting(AudioTrackType.Ambient);
```

- The set's **Switch On** decides whether a change starts immediately or lands on the next beat or bar. The code is the same - see
  [Switching on the beat or bar](Usage-Editor-Inspector.md#switching-on-the-beat-or-bar).
- Asking for the current level does nothing, so `SetIntensity` is safe to call every frame.
- If the track is fading, crossfading or paused, the switch happens once that finishes. The latest request wins.
- Stop, pause and adjust the channel as usual. Playing anything else on it ends the set.
- A level switch keeps the current pitch, and any volume change made with `AdjustTrack`.
- Levels should have the same length, tempo and loop cue.

---

### Stem Sets

A **StemSet** asset holds the layers of one arrangement. They all play together and stay in time; changing the mix
fades layers in and out. Levels use the same calls as Intensity Sets.

```csharp
[SerializeField] private StemSet battleMusic;

// Start at level 0 / at a level / attached to a transform / at a world position. The channel is set on the asset.
AudioEvent.PlayStems(battleMusic);
AudioEvent.PlayStems(battleMusic, 2);
AudioEvent.PlayStems(battleMusic, 0, transform);
AudioEvent.PlayStems(battleMusic, 0, new Vector3(10f, 0f, 5f));

// Change level, using the set's fade - or your own (seconds)
AudioEvent.SetIntensity(AudioTrackType.BGM, 3);
AudioEvent.SetIntensity(AudioTrackType.BGM, 0, 5f);

// Fade one stem by name, 0 to 1
AudioEvent.SetStem(AudioTrackType.BGM, "Drums", 0f);
AudioEvent.SetStem(AudioTrackType.BGM, "Drums", 1f, 0.5f);

// The volume a stem is at or fading to (-1 when it isn't playing), and where it is right now
float target = AudioManager.Instance.GetStem(AudioTrackType.BGM, "Drums");
float now = AudioManager.Instance.GetStemNow(AudioTrackType.BGM, "Drums");
```

- A stem you set stays there until the level *changes*, which puts every stem at that level's volume. Asking for
  the current level again leaves it alone.
- `GetIntensity` and `IsIntensityWaiting` work as they do for Intensity Sets.
- The set is one sound to its channel: fade, stop, pause, duck, attach and crossfade it as usual. Playing anything else on
  the channel ends it.
- Stems start and resume 0.2 seconds after being asked, so they can all start on the same sample.
- Change speed with `AdjustTrack` rather than on an AudioSource. A loop that comes round during a speed change can be up to
  about 30 ms out. A speed change can now and then leave the stems a few milliseconds apart; they glide back together by
  themselves, usually within a second or two (longer if a set mixes streamed clips with loaded ones).
- Every stem uses a voice, even when silent: 4 stems use 4, and 8 while the set loops with a cue or crossfades to another set.

---

### Play SFX

A SoundDefinition carries the variation parameters itself, so a single `PlaySFX(def)` is usually all
you need. On the asset (under **SFX Variation & 3D**) you set: `clip` + `variations` (random pool),
`randomizePitch` + `pitchRange`, `volumeRange`, `percentChanceToPlay`, `randomizeDelay` + `delay`, and
`minDistance` / `maxDistance`, and the [position offset and random position](#offset-and-random-position). A gun, footstep set, or impact then plays with full variety from one call —
no per-call parameters. (Override args like `PlaySFX(def, volume)` still take precedence where given.)

```csharp
[SerializeField] private SoundId explosion;     // SFX-category id
[SerializeField] private SoundDefinition footsteps; // a def with variations for random selection

// Minimal (2D, definition defaults)
AudioEvent.PlaySFX(explosion);

// Volume override
AudioEvent.PlaySFX(explosion, 0.8f);

// 3D - attached to a transform (follows the object)
AudioEvent.PlaySFX(explosion, playerTransform);

// 3D - at a world position
AudioEvent.PlaySFX(explosion, new Vector3(10f, 0f, 5f));

// 3D - moved from a transform: metres right, up and forward, turning with it
AudioEvent.PlaySFX(explosion, playerTransform, new Vector3(0f, 0f, -2f));   // 2m behind the player

// 3D - somewhere random around a transform or a position, different each time. It stays where it lands
AudioEvent.PlaySFXAround(explosion, playerTransform, 15f);                  // up to 15m away
AudioEvent.PlaySFXAround(explosion, playerTransform, 15f, 5f, flat: true);  // 5 to 15m away, at the same height

// 3D - explicit min/max distances
AudioEvent.PlaySFX3D(explosion, thunderTransform, 5f, 100f);

// Looped (stop via AudioManager.StopAllLoopedSFX / StopAllSFX)
AudioEvent.PlayLoopedSFX(explosion, carTransform);
AudioEvent.PlayLoopedSFX(explosion, new Vector3(10f, 0f, 5f));   // at a world position

// SoundDefinition reference - random variation picked automatically from the def's pool
AudioEvent.PlaySFX(footsteps, playerTransform);

// Smart dispatch also works for SFX-category sounds
AudioEvent.Play(explosion);
```

If the object a sound is attached to is destroyed or deactivated, a one-shot finishes where the object was and a
looped sound stops. The same goes for tracks.

#### Offset and random position

Set these once on the definition and every 3D play uses them, for tracks and SFX, from code and senders:

- `positionOffset` moves the sound from where it is played: metres right, up and forward, turning with the object it is attached to.
  The object's scale doesn't matter. At a world position the directions are the world's.
- `randomRadius` makes each play land somewhere random within that many metres. `randomMinRadius` keeps it at least that far away, and
  `randomFlat` keeps it level. An attached sound keeps its random position as it follows. To leave it behind instead, use `PlaySFXAround`.

An offset in the call replaces the definition's, and the distances in `PlaySFXAround` replace its random position. Levels of an
Intensity Set all play from where it started. A Stem Set has its own **Position Offset**. 2D sounds aren't moved, and neither are
`AudioEventManager` calls, which only do what you pass them.

**How 3D sounds fade with distance:** full volume up to `minDistance`, then half the level (-6 dB) each time the distance doubles,
easing to silence at `maxDistance`. Tracks, stems and SFX all do this. To hear a sound from further away, raise `minDistance`.

**A 3D sound that isn't attached or given a position** plays from wherever the AudioManager is. If that is further from the listener
than `maxDistance` you won't hear it, and a warning in the console says so.

---

## AudioEventManager - Full Parameter Control

Use this when you need parameters that `AudioEvent` doesn't expose (spatial blend, loop toggle, delay,
event name). The clip is supplied via the trailing **`directClip` / `directClips`** argument (from a
SoundDefinition). The `trackName` / `trackNumber` / `soundNames` parameters are **vestigial - ignored**
at runtime; pass `-1` / `""` / `null`.

### Play Track

```csharp
[SerializeField] private SoundDefinition combatDef;

AudioEventManager.PlayTrack(
    combatDef.TrackType,       // track type (channel)
    -1,                        // track index - ignored
    "",                        // track name - ignored
    0.9f,                      // volume (0–1)
    1f,                        // pitch (0.5–2 typical)
    0f,                        // spatial blend (0 = 2D, 1 = full 3D)
    FadeType.Crossfade,        // FadeInOut | Crossfade
    3f,                        // fade duration (seconds)
    FadeTarget.FadeBoth,       // FadeVolume | FadePitch | FadeBoth | Ignore
    true,                      // loop
    0f,                        // delay before playing (seconds)
    null,                      // attach to Transform (or null)
    "Combat Start",            // event name for debug (can be "")
    combatDef.GetClip()        // directClip - REQUIRED (the actual clip)
);
```

### Stop Track

```csharp
AudioEventManager.StopTrack(
    AudioTrackType.BGM,
    1f,                        // fade duration
    FadeTarget.FadeVolume,     // fade target
    0f,                        // delay
    ""                         // event name
);
```

### Pause Track

```csharp
AudioEventManager.PauseTrack(
    AudioTrackType.Ambient,
    0.5f,                      // fade duration
    FadeTarget.FadeVolume,
    0f,
    ""
);
```

### Adjust Track

```csharp
AudioEventManager.AdjustTrack(
    AudioTrackType.BGM,
    0.3f,                      // volume
    1f,                        // pitch
    0f,                        // spatial blend
    1f,                        // fade duration
    FadeTarget.FadeVolume,
    true,                      // loop
    0f,                        // delay
    null,                      // new transform (or null to keep current)
    ""
);
```

### Play SFX

```csharp
[SerializeField] private SoundDefinition hitDef; // clip + variations = random pool

AudioEventManager.PlaySFX(
    null,                             // soundNames - ignored
    0.8f,                             // volume
    1f,                               // pitch
    true,                             // randomise pitch
    0.2f,                             // pitch variation range
    1f,                               // spatial blend (0–1)
    false,                            // loop
    0f,                               // delay (seconds)
    100f,                             // % chance to play (0–100)
    someTransform,                    // attach to transform (or null)
    Vector3.zero,                     // world position if transform is null. Here (0, 0, 0) means none: see below
    1f,                               // min distance
    30f,                              // max distance
    "HitEffect",                      // event name
    hitDef.GetClipPool()              // directClips - REQUIRED (the clip pool)
);
```

In this call only, `Vector3.zero` means "no position". To play exactly at the world's origin use `AudioEvent.PlaySFX(def, Vector3.zero)`.

---

## AudioManager.Instance - Global SFX Controls

```csharp
// Stop everything
AudioManager.Instance.StopAllSFX();
AudioManager.Instance.StopAllLoopedSFX();

// Pause / resume all SFX
AudioManager.Instance.TogglePauseAllSFX();
AudioManager.Instance.PauseAllSFX(true);   // explicit pause
AudioManager.Instance.PauseAllSFX(false);  // explicit resume (delayed SFX wait too)

// Cancel queued (delayed) SFX
AudioManager.Instance.CancelAllDelayedSFX();

// Global volume multiplier - scales all SFX output (0–1)
AudioManager.Instance.GlobalSFXAttenuation = 0.5f;

// Query active SFX
int count      = AudioManager.Instance.GetActiveSFXCount();
string[] names = AudioManager.Instance.GetActiveSFXNames();
bool paused    = AudioManager.Instance.AllSFXPaused;

// Query a track's current state
AudioTrackParamters bgmState = AudioManager.Instance.GetTrackParameters(AudioTrackType.BGM);
```

---

## Enums Quick Reference

```csharp
// Which track to target
AudioTrackType.BGM
AudioTrackType.Ambient
AudioTrackType.Dialogue
AudioTrackType.Aux1     // general purpose auxiliary track
AudioTrackType.Aux2     // general purpose auxiliary track

// How to transition when playing a new track over an existing one
FadeType.FadeInOut    // fade out current first, then fade in new (sequential)
FadeType.Crossfade    // both overlap - old fades out while new fades in

// What an AudioEventSender zone does on enter or exit (Inspector only)
TriggerAction.Play
TriggerAction.Stop
TriggerAction.Pause
TriggerAction.AdjustParameters
TriggerAction.None

// Which parameter(s) to animate during a fade
FadeTarget.FadeVolume  // only volume transitions
FadeTarget.FadePitch   // only pitch transitions
FadeTarget.FadeBoth    // both volume and pitch transition
FadeTarget.Ignore      // instant change, no fading

// Filter to sweep along with a track's fade
FilterFade.None
FilterFade.LowPass     // new sound opens up from muffled, old one closes down
FilterFade.HighPass    // new sound fills in from thin, old one thins out
```

---

## Common Patterns

### Duck BGM for Dialogue

```csharp
[SerializeField] private SoundId dialogueLine;

void StartDialogue()
{
    AudioEvent.AdjustTrackVolume(AudioTrackType.BGM, 0.15f, 0.5f);
    AudioEvent.PlayTrack(dialogueLine);
}

void EndDialogue()
{
    AudioEvent.StopTrack(AudioTrackType.Dialogue, 0.3f);
    AudioEvent.AdjustTrackVolume(AudioTrackType.BGM, 0.8f, 1f);
}
```

### Combat Music Crossfade

```csharp
[SerializeField] private SoundId combatTheme;

// Set the combat definition's fadeType to Crossfade and its fadeDuration on the asset;
// then the transition style/timing is intrinsic to the sound.
void EnterCombat() => AudioEvent.PlayTrack(combatTheme);
```

### Intensity from Game State

```csharp
[SerializeField] private float calmDownDelay = 6f;
private float calmAt;

// Rise straight away, but wait before calming down so the music doesn't flicker
void Update()
{
    int wanted = enemiesNearby == 0 ? 0 : enemiesNearby < 4 ? 1 : 2;
    int current = AudioManager.Instance.GetIntensity(AudioTrackType.Ambient);

    if (wanted >= current) calmAt = Time.time + calmDownDelay;
    if (wanted > current || Time.time >= calmAt)
        AudioEvent.SetIntensity(AudioTrackType.Ambient, wanted);
}
```

### Randomised Footsteps

```csharp
// Put the step variations in ONE SoundDefinition (clip + variations); the pool is picked from automatically.
[SerializeField] private SoundId footsteps;

void OnStep() => AudioEvent.PlaySFX(footsteps, playerTransform);
```

### Zone Ambient (code version)

```csharp
[SerializeField] private SoundId caveAmbient;

void OnTriggerEnter(Collider other)
{
    if (other.CompareTag("Player"))
        AudioEvent.PlayTrack(caveAmbient, transform);
}

void OnTriggerExit(Collider other)
{
    if (other.CompareTag("Player"))
        AudioEvent.StopTrack(AudioTrackType.Ambient, 2f);
}
```
