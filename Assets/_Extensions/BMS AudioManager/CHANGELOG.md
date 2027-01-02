# Changelog

All notable changes to **BMS Audio Manager** are documented here.
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- **Track delay.** `AudioEvent.TrackDelay(track, mix, time, feedback, fadeDuration)` adds echoes to a channel, and `ClearDelay` lets
  them ring out or fades them. Each channel has one delay that all its sounds feed, so echoes carry on after a stop, loop or crossfade.
- **Track reverb.** `AudioEvent.TrackReverb(track, mix, decay, fadeDuration)` puts a channel in a space, and `ClearReverb` lets the tail
  die away or fades it. It works like the delay, and echoes go through it when both are on.
- **Track distortion.** `AudioEvent.TrackDistortion(track, mix, drive, fadeDuration)` makes a channel crunchier without making it much
  louder, and `ClearDistortion` takes it off. It comes before the filter, and fades and ducking don't change how distorted it sounds.
- `AudioEvent.ClearEffects` clears a channel's distortion, filter, delay and reverb together.
- The AudioTrack inspector has sliders for all three, and `AudioManagerUsageExample` has examples of each, including echoing out to a
  stop, music in the distance and a broken radio.
- **Tracks at a world position.** `AudioEvent.PlayTrack(def, position)`, and the same for `Play`, `PlayIntensity`, `PlayStems` and
  `PlayLoopedSFX`. Loops, crossfades, stems and levels all stay there. The track sender has a **Custom Position** like the SFX one.
- **Position offset.** `SoundDefinition.positionOffset` moves a 3D sound from its object, turning with it, e.g. to head height or
  behind the player. Or give one in the call: `AudioEvent.PlaySFX(def, transform, offset)`, also for `PlayTrack`.
- **Random position.** With `SoundDefinition.randomRadius` each play lands somewhere else, with an optional minimum distance and a flat
  option for sounds on the ground. `AudioEvent.PlaySFXAround(def, transform, radius)` does it from code, and leaves the sound there.
- A console warning when a 3D sound can't be heard because it has nothing to play from and the AudioManager is out of its range.

### Changed
- **3D sounds are silent from their Max Distance on.** They used to stop getting quieter there, so a short range was still heard
  everywhere. They sound the same as before up close, and ease out over the last part of the range. This covers tracks, stems and SFX.

### Fixed
- **3D tracks were heard slightly on the wrong side.** The track prefab's Spread was 200, and above 180 Unity swaps left and right. It is
  now 60, so they have a clear direction and stereo clips keep some width.
- **Senders played attached sounds in 2D** when the definition's Spatial Blend was 0. They now play in 3D, like the same call in code.
  If you liked one in 2D, untick its attach setting.
- **Custom Position on the SFX sender** was only 10% 3D when Spatial Blend was 0. It is now fully 3D.
- **`PlaySFX(def, position)` at exactly (0, 0, 0)** played from the AudioManager. So did a Custom Position of (0, 0, 0).
- **Sounds played at a position moved with the AudioManager** if it moved. They now stay put.

## [4.0.0] - 2026-12-30

Adaptive music: loop cues, synced intensity levels, stems and filters. Plus fixes to pausing, fading and attached sounds.
Major version because of the `PlayTrack` delegate change (see API) and how attached sounds and fades behave (see Changed).

### Added
- **Loop Cue (BGM, Ambient, Aux1, Aux2).** `SoundDefinition.loopCue` starts the looped copy that many seconds
  before the end of the clip, so the ending overlaps the new beginning. `0` loops as before. `loopCueFade`
  crossfades the overlap, for audio that ends abruptly. Copies are scheduled on the audio clock.
- The AudioTrack inspector shows the loop tail and the cue position, with a **Skip to Loop Cue** button.
- **Intensity Sets.** An `IntensitySet` asset lists versions of the same piece, calmest first.
  `AudioEvent.PlayIntensity(set)` starts it and `AudioEvent.SetIntensity(track, level)` crossfades to another
  level at the same position in the music. The AudioTrack inspector has a button per level while a set plays.
- **Beat and bar-aligned switching.** An Intensity Set's **Switch On** can be Next Beat or Next Bar, using its tempo
  and beats per bar. The crossfade is timed to finish on the line. Its inspector checks the loop is whole bars.
- `Rhythm Test Set` and the `IntensityTest` example component for trying it out, set up in the Demo5 scene.
- **Stem Sets.** A `StemSet` asset holds the layers of one arrangement, which play in time with each other. Each level is a
  mix of stem volumes. `AudioEvent.PlayStems(set)` starts it, `SetIntensity` changes level, and
  `AudioEvent.SetStem(track, "Drums", volume)` fades one stem, all optionally on the next beat or bar. The AudioTrack inspector has
  level buttons and a slider per stem while one plays.
- `Stem Test Set` and the `StemTest` example component for trying it out, also in Demo5.
- **`AudioManagerUsageExample` covers the whole API.** New examples for intensity levels, stems, music that follows the game,
  a pause menu, bank loading, full-control calls and queries, in a tabbed panel that shows what each track is doing.
- **Track filters.** `AudioEvent.FilterTrack(track, lowPass, highPass, fadeDuration)` sweeps a channel's low pass and high
  pass filters, and `ClearFilter` opens them again. `LowPassTrack` and `HighPassTrack` move one by itself. They stay on the
  channel through fades, loops, levels, stems and new sounds. 12 dB per octave, no resonance.
- **Filter fades.** Set `filterFade` to Low Pass or High Pass on a SoundDefinition (or `startFilterFade` on a Stem Set) to sweep a
  filter over its fade: the new sound opens up as the old one closes down. Off by default.
  `AudioEventSender` has its own, used when **Use Definition Defaults** is off.
- The `AudioEventSender` and `AudioEventSenderSFX` inspectors grey out the settings their Sound Definition overrides.
- The AudioTrack inspector has low pass and high pass sliders.
- `SplineFollower` can **find its target by tag** (`findTargetByTag`, `targetTag`, default `"Player"`). It keeps
  looking until an object with the tag exists, so a player spawned after the scene starts is picked up, and
  finds it again after a respawn.

### Changed
- Attached sounds follow their target through a new `AudioFollow` component instead of being its child. If the
  target is destroyed or deactivated, one-shots finish where it was and looping sounds end with it.
- Track fades run in real time, so `Time.timeScale` no longer slows or stops them. They hold while
  `AudioListener.pause` is on. Event and SFX delays still use game time.
- Music track sources have the highest voice priority (0, was 128).
- **`SimplifiedSplineFollower` is merged into `SplineFollower`**, so the prefab and the demo scenes use the same
  component. `SplineFollower` now uses `SplineUtilities` and `SplineSleepManager` (sleep settings live under
  **Sleep Manager**), keeps its inside-closed-spline modes and entering transition, and has the extra gizmo
  toggles. See Upgrading.

### API
- The `AudioEventManager.PlayTrack` delegate and `AudioTrack.Play` have four new trailing parameters, `loopCue`,
  `loopCueFade`, `filterFade` and `filterFadeCutoff`. Calls are unaffected; your own methods *subscribed* to `PlayTrack` need them added.

### Fixed
- **Volume and pitch changes made during a crossfade or FadeInOut were ignored.** They now apply straight away to
  both sounds, and to a queued track. Changes made while a track is paused apply when it resumes.
- **Fades froze when the game was paused with `Time.timeScale = 0`.**
- **SFX could disappear when paused more than once.**
- **Delayed SFX played while SFX were paused.** The delay now waits, except for one requested during the pause
  (such as a menu sound).
- **Sounds attached to an object were cut off when it was destroyed**, and a track could be left reporting Playing
  with nothing playing. Playing on an already destroyed object now logs a warning instead of throwing.
- **Music could drop out when many SFX were playing**, because it had the same voice priority as they did.
- `AudioListener.pause` no longer removes playing SFX or ends one-shot tracks.
- Playing another track while a FadeInOut was still fading in marked the crossfade as finished too early,
  so the next request could cut it off.
- Adjusting volume while a FadeInOut was still fading in no longer gets overridden by the fade in.
- Pausing during a FadeInOut's fade out no longer leaves the track silent after resuming.
- **Compiles on Unity 6.3.** `FindObjectsByType<T>()` with no arguments only exists from Unity 6.4, so on 6.3
  the spline followers and `AudioManager` failed with CS1501. Older versions now pass
  `FindObjectsSortMode.None`.

### Upgrading from 3.x
- **If your project has its own sounds, untick these in the import dialog.** The package includes the demo's sound library, which would overwrite yours:
  `SoundDefinitions`, `SoundDefinitions-User`, `SoundBanks`, `Scripts/Generated` and `SoundGeneratorSettings`.
  The example sets are in `SoundDefinitions-User`; to try them, import the package into an empty project.
- **Check the AudioManager prefab afterwards.** Mixer groups or startup banks you set on the prefab itself (rather than in a scene) are reset.
- **Replace `SimplifiedSplineFollower` with `SplineFollower`** in your scenes, then delete `Scripts/Spline/SimplifiedSplineFollower.cs`.
  Importing over 3.x leaves that file behind. If you remove the old package first, the component becomes a missing script.
- **Subscribed your own method to `AudioEventManager.PlayTrack`?** Add the four new parameters (see API).
- **Code that looks for an attached sound among the target's children** won't find it any more (see Changed).

## [3.2.0] - 2026-10-16

Readiness fixes for dropping the package into new projects. No API changes.

### Fixed
- **Projects without `com.unity.splines` no longer fail to compile.** The spline scripts are in their own
  assembly (`BMS.AudioManager.Splines`) that only builds when the Splines package is installed.
- **Spline followers no longer go the long way round closed splines.** When the target crossed the first
  knot (where position wraps from 1 back to 0) the follower travelled the whole loop the wrong way. Both
  followers now always take the shortest route, and stay on their current part of the spline when two parts
  are about equally close instead of flip-flopping.
- **Leaving the inside of a closed spline no longer snaps the follower back to where the target entered.** It
  now rejoins the spline at the exit point, easing there at a capped speed (new **Rejoin Max Speed** and
  **Rejoin Smooth Time** settings on both followers) instead of rushing across - the old exit reached ~30 m/s
  and caused an audible loudness bump. `SplineFollower` also no longer restarts its "entering" transition every
  frame while the target is inside.
- A track stopped instantly (e.g. `AudioEvent.StopTrack(AudioTrackType.BGM)`) no longer stays silent the
  next time it plays with a fade.
- `PlayTrack` now works while a track is paused, fading to/from pause, or mid volume-adjust (previously ignored).
- `AdjustTrackVolume` / `AdjustTrack` keep the track's current spatial blend, loop and pitch (previously reset
  3D tracks to 2D and made one-shot dialogue loop).
- SFX pitch randomisation is correct when pitch isn't 1 (pitch was applied twice).
- Percent chance: 0% now never plays (previously 1%).
- A duplicate AudioManager (prefab in every scene) no longer receives events before it destroys itself.
- The generator never reuses a `SoundId` value, even after a definition is deleted, and warns about
  unrecognised category folders or finding no clips.
- No obsolete-API warnings in Unity 6; zone test keys and the demo controller no longer throw in projects
  using only the new Input System.

### Changed
- Zone prefabs ship with **test mode off** (test keys could fire during gameplay, e.g. S stopped all SFX).
- The AudioManager prefab loads **MasterBank** at startup so `AudioEvent.Play(SoundId)` works out of the box,
  and ships with debug logging off.
- Setup mistakes (bank not loaded, missing Sound Definition, no AudioManager in the scene) always log a
  warning, regardless of the debug-logging toggle.
- `AudioEventSender.useDefinitionDefaults` now defaults to on, matching `AudioEventSenderSFX`; zone Stop/Pause
  use the definition's fade settings when it's on.
- A track zone that is disabled or unloaded only stops its channel if it started the playback.
- `SplineFollower`: removed `directionBias` (part of the old workaround) and `exitTransitionSpeedMultiplier`
  (replaced by the rejoin settings); `equidistantThreshold` now sets how much closer another part of the
  spline must be before the follower switches to it.

## [3.1.0] - 2026-06-17

Major, breaking release (vs 2.2.0). Clip loading moves off `Resources` + magic strings onto
**asset-based SoundDefinitions**, grouped into loadable **SoundBanks**, and addressed by a generated,
compile-safe **`SoundId`** enum. The runtime no longer references `Resources` at all.

### Added
- **`SoundDefinition`** ScriptableObject — wraps an `AudioClip` (+ optional `variations`) with its
  default playback parameters (volume, pitch, loop, spatial blend, fade type/duration/target).
- **SFX Variation & 3D** fields on `SoundDefinition` — `randomizePitch`/`pitchRange`,
  `volumeRange`, `percentChanceToPlay`, `randomizeDelay`/`delay`, `minDistance`/`maxDistance`, plus
  `NextSfxVolume()` / `NextSfxDelay()` helpers. A fully-configured definition plays with full variety
  from a single call.
- **`SoundBank`** ScriptableObject — a named list of definitions and the unit of loading.
- **`AudioRegistry`** — runtime catalogue of loaded definitions with **ref-counted** bank load/unload
  (a definition shared by two loaded banks survives until the last unloads).
- **`SceneAudioBank`** component — loads banks on enable, unloads on disable (per-scene availability).
- **`AudioManager.startupBanks`** — banks loaded into the registry on `Awake`.
- **`SoundId`** generated enum — typed, string-free keys (stable id values) for every definition;
  resolved through the registry.
- **`SoundGeneratorSettings`** asset — configurable source/output folders for the generator
  (auto-created with defaults on first run).
- **Generator** (`BMS AudioManager → Generate Sound Definitions`) — mirrors a configurable audio
  folder into definitions, one bank per category + a `MasterBank`, and emits `SoundId.cs`. Idempotent
  and **rename/move-safe** (definitions matched to clips by GUID; stable ids preserved).
- **Hand-authored (user) definitions** — definitions you create in `SoundGeneratorSettings.userDefinitionsRoot`
  (default `SoundDefinitions-User/`) for grouping specific clips are picked up by the generator: each gets a
  `SoundId`, and they're added to the `MasterBank` plus a dedicated `UserBank`. The generator never
  creates, moves, or deletes them.
- **`AudioEvent` SoundDefinition & SoundId overloads** — `Play(SoundId)` smart-dispatch (routes to
  track vs SFX by category), plus `PlayTrack` / `PlaySFX` / `PlaySFX3D` / `PlayLoopedSFX` / `StopTrack`
  taking a `SoundId` or `SoundDefinition`.
- **3D rolloff for spatialised tracks** — `minDistance`/`maxDistance` now apply to 3D-attached tracks,
  not just SFX.
- **Variation support for tracks** — track playback picks a random clip from `clip + variations`
  per play (single-clip definitions are unaffected).
- **`AudioManagerUsageExample`** — a single click-to-test reference component (on-screen buttons +
  right-click `[ContextMenu]` entries) that exercises the whole API and doubles as an annotated
  copy-paste cheat sheet.

### Changed
- **Sender components require a `SoundDefinition`.** `AudioEventSender` and `AudioEventSenderSFX` gained
  a `useDefinitionDefaults` toggle; with it on, all playback params come from the definition.
- **SFX parameters live on the definition.** Pitch/volume jitter, percent-chance, delay, and 3D
  distances are read from the `SoundDefinition` instead of being passed per call.
- **Build size:** audio is now reference-driven (definitions/banks), so unused clips are stripped from
  builds; source clips no longer need to live under `Resources`.

### Removed
- **Runtime `Resources` loading** — `LoadAudioResources`, the per-type clip dictionaries, the
  `GetBGMClip`/`GetAmbientClip`/… accessors, and the inspector name lists.
- **String/index playback API** — `AudioEvent.PlayTrack(type, "name")`, `PlayTrack(type, index)`,
  `PlaySFX("name")`, `PlaySFX(string[])`, `PlaySFX3D(string,…)`, `PlayLoopedSFX(string,…)`,
  `PlayRandomSFX(…)`. Replaced by the `SoundId` / `SoundDefinition` overloads.
- `trackName` / `trackNumber` fields from `AudioEventSender` and `sfxName` from `AudioEventSenderSFX`.

### Fixed
- Scripted track stop is now symmetric with play via `AudioEvent.StopTrack(SoundDefinition)` (uses the
  definition's fade duration/target instead of a volume-only default).
- Generator no longer creates duplicate definitions when a source clip is renamed or moved
  (GUID-based identity; the matching definition updates in place and its `SoundId` value stays stable).

### Migration
1. Run **BMS AudioManager → Generate Sound Definitions** to create the definitions, banks, and
   `SoundId` enum (auto-creates `SoundGeneratorSettings`; point `audioSourceRoot` at your clips).
2. Assign **MasterBank** to `AudioManager.startupBanks` for parity with the old "everything available"
   behaviour, or use `SceneAudioBank` for per-scene loading.
3. Replace string/index calls with `SoundId` (e.g. `AudioEvent.Play(SoundId.MainTheme)`); assign the
   `Sound Definition` slot on existing sender components.
4. Move source clips out of `Resources` (optional but recommended) and update `audioSourceRoot`.

### Deferred (not in this release)
- **Addressables provider** — `SoundDefinition.GetClip()`/`GetClipPool()` is the seam. Until added,
  `AudioRegistry.UnloadBank` controls *availability*, not memory (clips stay resident).

## [2.2.0]

Previous release: Resources-based clip loading with the string/index `AudioEvent` API, 3-source
crossfading, 5 tracks, SFX system, spline audio, and inspector audio zones.
