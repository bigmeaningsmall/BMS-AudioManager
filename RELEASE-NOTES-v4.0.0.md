Adaptive music comes to BMS Audio Manager: tracks that loop through their own endings, music that changes intensity in time, layered stems and channel filters. Plus a round of fixes to pausing, fading and attached sounds.

Requires **Unity 6000.3 or newer**.

> **Upgrading a project that has its own sounds?** Read **Upgrading from 3.x** below before you import.

## What's new

- **Loop Cue** - start the looped copy a set time before the end, so tracks with fades or reverb tails loop without a gap (BGM, Ambient, Aux1, Aux2).
- **Intensity Sets** - several versions of a piece, calm to intense. Switch at the same position in the music, straight away or on the next beat or bar.
- **Stem Sets** - play drums, bass, harmony and so on as layers that stay in time. Change the mix by level, or fade one stem by name.
- **Track Filters** - sweep a low pass or high pass over a whole channel for underwater, behind a door or a pause menu.
- **Filter Fades** - have a new track open up from muffled or thin as the old one closes down.
- **Clearer inspectors** - level buttons, stem sliders and filter sliders while a track plays, and event senders grey out settings their Sound Definition overrides.
- **Bigger usage example** - `AudioManagerUsageExample` now covers the whole API. Open the Demo6 scene to try it, and Demo5 for stems and intensity.

```csharp
AudioEvent.PlayStems(battleMusic);
AudioEvent.SetIntensity(AudioTrackType.BGM, 2);
AudioEvent.SetStem(AudioTrackType.BGM, "Drums", 0f, 1f);
AudioEvent.FilterTrack(AudioTrackType.BGM, lowPass: 600f, highPass: 10f, fadeDuration: 1.5f);
```

## Main fixes

- Volume and pitch changes made during a crossfade are no longer ignored.
- Fades keep running when the game is paused with `Time.timeScale = 0`.
- SFX no longer disappear when paused more than once, and delayed SFX wait while SFX are paused.
- One-shot sounds attached to an object finish playing if it is destroyed.
- Music no longer drops out when lots of SFX are playing.
- Compiles on Unity 6.3.

## Upgrading from 3.x

1. **If your project has its own sounds, untick these in the import dialog**, or the demo's sound library will overwrite yours: `SoundDefinitions`, `SoundDefinitions-User`, `SoundBanks`, `Scripts/Generated` and `SoundGeneratorSettings`.
2. **Check the AudioManager prefab.** Mixer groups or startup banks set on the prefab itself are reset.
3. **Swap `SimplifiedSplineFollower` for `SplineFollower`** in your scenes, then delete the old script. The two are now one component.
4. **Breaking change:** methods you've subscribed to `AudioEventManager.PlayTrack` need four new parameters: `float loopCue, bool loopCueFade, FilterFade filterFade, float filterFadeCutoff`. Normal `AudioEvent` calls don't change.
5. Attached sounds now follow their target instead of being its child, and track fades ignore `Time.timeScale`.

## Good to know

Stems and filters have been tested in the Unity editor on Windows. Try them on your target device before relying on them on phones or consoles, and don't expect filters to work in Web builds.

Full details are in the [changelog](https://github.com/bigmeaningsmall/BMS-AudioManager/blob/main/Assets/_Extensions/BMS%20AudioManager/CHANGELOG.md).
