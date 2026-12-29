# OVR Deck

[Open the illustrated manual](https://rycia.github.io/OVR-Deck/) · [Download the Windows build](https://github.com/Rycia/OVR-Deck/releases/latest)

OVR Deck is a Windows x64 SteamVR controller overlay. The default layout is Deck A, a two-channel mixer and Deck B. It stays in your physical room when you move around VRChat with the joystick. New assignments default to **None** for both players and the mixer master. Select a profile per module to enable MIDI or use **Set None** to disable it. Saved assignments persist and ports start disconnected. Both decks start in Internal mode. Select **Library → A or B** and toggle the deck to MIDI to hide its player and use its saved external assignment.

## Build your layout in Modules

Pause every deck and wait for loads to finish. Choose **Modules** in the SteamVR dashboard. Beginner puts Main between A and B. Intermediate adds C. Advanced has A and B on the left, C and D on the right. Expert routes A–C into Mix 2 and D–F into Mix 3, then both into Main.

- Read the list from top to bottom for left to right. Select a row and use **Move up** or **Move down**. A paused track stays on its deck. **+ Deck** and **+ Mixer** insert after your selection. **Remove** unloads a deck. Removing a mixer connects its inputs to its parent if space allows.
- Choose **Output** on the source row. Check **Inputs** on its destination. Main stays connected to Stream. Allow one to six decks, one to three mixers including Main, six direct inputs per mixer and at most three mixer levels. When Main is full, adding a mixer moves the selected direct input or the last direct deck into it.
- Each pair of inputs adds one mixer section. Read the strip IDs in deck-letter order followed by mixer number, independent of rack position. The crossfader acts on each pair together. An unpaired input bypasses it. A dash marks an unused strip. Main gain and crossfader copies are linked within a mixer. CUE / MIX and PHONES are shared across the booth.
- Choose **Finish** to skin the selected module. Use **Library** on a deck to choose its source and Windows output. C–F and expanded mixer masters are internal. A and B retain MIDI control. Use Beginner for the external MIDI master. An audio device override changes where a deck plays while internal gain still follows its route.
- Layout and routing save in Library.xml. Presets replace the layout and unload omitted decks. Use **Stats** to compare setups. Expert spans about 3.2 m of modules. Reduce deck detail first if you need GPU headroom.

## Play a local track on either deck

1. Open **Library** in the SteamVR dashboard. Choose **+ Add folder**, open a drive, navigate into a folder and choose **Select this folder**. Repeat for additional folders. **PC browser** opens a Windows folder dialog. Remove only changes the scan list. The app rescans at launch or on **Rescan**.
2. Choose a file using the dashboard arrows, **VR search** or **PC search**. Search matches words in the path, title, artist credits, album and genres. Browse → Filters lets you switch between five compact or four taller rows per deck, and combine genre, BPM range and Camelot key filters. Clear resets the filters and search. Load A or Load B opens a track paused. Files stay read-only. The folder list, deck modes, playback outputs, cue points and tempo overrides persist in `OVR Deck Data/Library.xml`.
3. Alternatively close the dashboard, point at the attached screen and pull the trigger. Choose **Browse**, select a row and hold **Hold Load** for 0.65 s. Select the search box for a QWERTY keyboard. With both decks internal, mixer Up / Down follows the selected browser. The physical Load button uses the same selection. A playing track is protected against replacement.
4. Use the physical PLAY button. Its label switches to PAUSE while the internal deck is running. Click the waveform while paused to seek. Turn the jog to scrub while paused or bend playback speed while playing. Controls → Jog sensitivity spans 0.25× to 8× and starts at 2×. Cue saves the paused position or stops playback and returns to the saved cue. Hot cues are separate from the main CUE. The tempo slider changes speed by up to 8%. Each channel level fader sets output level.
5. Audio uses the Windows default playback endpoint and continues through dashboard and focus changes. Start with low listening volume. Pause before switching mode or using the **Output** arrows in Library. To feed a DAW, select the playback side of an installed virtual cable or interface loopback here and its recording side on a DAW track. Set up the MIDI deck separately on the MIDI tab. No driver is installed.
6. Choose **Tap BPM** on the player and tap the large pad along to the beat. **Save BPM** stores the original BPM for the file path after compensating for playback speed. Pause every deck playing this file before saving. Half and Double correct a tempo detected at the wrong multiple. Clear saved restores the tag or estimate. Live BPM appears beside the track title. The base tempo appears below the waveform.
7. The mixer shows four seconds around the white playhead. Teal A and orange B share a time scale. White ticks mark beats on each detected grid. Gold marks each bar start, every fourth beat by default. The app does not infer musical bar downbeats. The signed difference is B minus A. MIDI-only tracks have no local waveform. With both decks internal, MAIN and the crossfader adjust local audio.

Selecting an untagged track for 400 ms starts a background tempo estimate using up to the first minute. The remaining visible browser rows are analyzed one at a time after selection settles. A tilde marks estimates. Weak beats, changing tempos and half-time rhythms can need manual correction. The BPM filter uses a snapshot of the other player's live BPM, then this player's BPM, then the selected file. It includes known values within ±2, 4, 6, 8, 10, 15 or 20 percent. Clear the filter to select tracks with unknown tempo.

## Search tags

Tap the search bar in **Browse**. Type words or press **123** for numbers, decimal point and tag shortcuts. Use **ABC** for letters and **Enter** to apply. The same syntax works in VR search and PC search. Clear on Browse removes the query and all filters.

Plain words can match different fields in any order. Search ignores capitalization and straight or curly apostrophes, so `tristam til its over` matches Tristam’s “Til’ It’s Over”. Without a colon, commas are ordinary characters.

With tags, separate conditions with commas. Every condition must match. For example, `genre:alternative, artist:noisestorm, crab rave, bpm:5` requires all four conditions. Plain words can appear between tagged conditions.

- `title:crab rave`, `artist:noisestorm`, `album:reallycoolalbumnamehere` and `path:sets` accept partial words. Artist checks credited performers, including those after the displayed name.
- `genre:alt` matches Alternative. Commas in genre metadata separate styles. `genre:progressive, genre:metal` requires both terms in one or multiple genres. `genre:progressive metal` requires both in the same genre.
- `bpm:120` matches the original 120 BPM. `bpm:3` and `bpmr:3` mean ±3%. Values below 10 on bpm are percentages. Use bpmr for larger percentages and a decimal point for fractions.
- The REF value is captured when you submit, using the other internal deck’s live BPM, this deck’s live BPM, then the selected file. At 104 BPM, ±3% includes 100.88 through 107.12 BPM. Resubmit for a new reference. Tracks without known tempo are excluded until analyzed.
- `key:8A` or `key:Am` matches a key. `mix:8A` includes compatible keys. `ext:flac` selects a file extension.

## Shared queue and play history

On an internal deck, open **Browse**, select a row and choose **+ Queue**. The queue opens with that track selected. Use **Browse** to add another or **Queue** on either deck to see the shared order. **Up**, **Down** and **First** move a track. **Remove** only removes the entry from this list.

Select a queued track and hold **Load** for 0.65 seconds on the receiving deck while paused. The deck never advances automatically. Loading, listening privately with the channel faded out and reordering leave the track queued. A list edit cancels an in-progress hold. Offline entries keep their positions. Reconnect the drive and rescan the original folder to make them available.

After 10 cumulative playback seconds above −40 dB of internal program gain, the queued track moves to **History**. This estimates routing and cannot confirm what anyone heard. Use **Mark played** for a separate output or external mixer. **History → Undo to queue** moves a selection to the front. Library.xml saves the queue and up to 500 recent distinct history entries. Partial playback time resets on restart.

## Module skins

In the SteamVR dashboard open **Graphics → Skins**, choose **Deck A**, **Mixer**, **Deck B** or **All modules**, then choose a finish. Each module saves independently. The table and handles are shared. Existing settings start with Studio and changing a graphics preset preserves the selected finishes.

| Skin | Finish |
| --- | --- |
| Studio | Original dark graphite and brushed metal |
| Clean | White panels, black legends and silver trim |
| Noir | High-contrast monochrome with fine grain |
| Catscratch | Kraft buttons, paw stamps and a platter of wound cardboard with exposed flutes |
| Cyber | Worn paint, neon circuits and an eye on the platter |
| Luxury | Gold, laurel and filigree on satin black |
| Sunset | Amber-to-coral faceplate with black controls |
| Marine | Seafoam-to-teal faceplate with black controls |
| Edge | Distressed monochrome, barbed wire and a horned skull |
| Furality Somna | Gold sigils and constellations on indigo |
| Furality Ultra | Arcade sprays, halftones and multicolor pads |
| Preset | Editable Painter example with teal panels and copper trim |

Noir and Edge also convert the module's display and album art to monochrome. All skins retain numbered hot cues. Album artwork replaces the center label when available. Catscratch takes inspiration from [SUCK UK's Cat Scratch Turntable](https://www.suck.uk.com/products/catscratch/?category=music). The decal masks are adapted from [Game-icons.net](https://game-icons.net/) by Lorc, Delapouite and Sbed under [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/). See Credits.txt for individual authors and modifications.

Choose **Refresh** in Graphics → Skins after adding, editing or removing a folder. OVR Deck reloads the active maps and thumbnails. Each entry in `textures` defines a supported module. Keep only Deck for Deck A and B, only Mixer for the mixer, or both to include All modules. Omit unused entries entirely. Missing assignments revert to Studio.

### Paint a skin

1. Open Presets/Skins beside OVR Deck.exe. Copy Preset to a folder named Midnight. Rename Preset.json to Midnight.json, set name to Midnight and edit description. Keep the Textures folder. Studio is built in and ignores file edits.
2. Open **Presets/Skins/OVR Deck.spp** and use Save As to make your working copy. If Painter asks for the mesh or you prefer a fresh project, select **Presets/Skins/OVR Deck Substance.fbx**. Keep the original UVs and the Deck and Mixer texture sets. The exploded and assembled copies share UVs. To bake ambient occlusion, export only Deck Body, Deck Screen, Mixer Body and Mixer Screen from the FBX to a temporary mesh. Keep the raised screens and bake on that mesh in a separate project. See the [illustrated skin tutorial](https://rycia.github.io/OVR-Deck/#paint).
3. Export 8-bit PNGs to Midnight/Textures. Use Deck_BaseColor.png and Mixer_BaseColor.png for sRGB color. Pack ambient occlusion, roughness and metallic into red, green and blue respectively in Deck_ORM.png and Mixer_ORM.png as linear data. Keep the example maps or remove the orm entries if unused. Use white for full occlusion visibility. The loader fits oversized textures inside 2048 × 2048 without stretching or rewriting the originals.
4. Edit colors in #RRGGBB. White panel, trim, controls and jog leave the base color unchanged. Set led, labels and the four pads independently. Keep live screens, meter lights and control lettering clear. Replace Preview.png with a square thumbnail up to 1024 pixels.
5. Open Graphics → Skins → Refresh and try Midnight on Deck A. Compare with Studio on Deck B. Share only the Midnight folder. Missing or invalid skins fall back to Studio. Check Logs for the file and reason. See the manual chapter Make a skin for the full JSON example.


## Studio hardware

Translucent pads and buttons use a frosted diffuser effect. Lit caps have a bright center, darker edges and dark printed legends. The effect remains visible with glow and reflections off.

**Graphics → Rendering → Emissive glow** lets the rings, pads, faders, meter segments and other LEDs cast colored light onto nearby surfaces and hands. Off leaves the indicators visible. Balanced and Ultra enable glow with its own Dynamic switch. Potato, Performance and Low graphics turn it off. With Dynamic enabled, the reduced mode keeps local light at quality tiers 2 through 4. It pauses beyond 1.65 m and returns within 1.35 m. Full glow adds a directional reflection on metal when reflections are active. To keep that effect under load, select Studio or Club in Reflections, set glow to On and disable Dynamic on both rows.

Both eyes share a 480 × 224 light map fixed to the deck (420 KiB). A changed emitter state refreshes it in a single draw. Head movement alone reuses the map. This approximation uses height falloff and does not trace individual light shadows, capture other apps or illuminate the game.

The two internal players use teal and amber highlights. The four pad colors match the numbered cue flags. Two vertical peak meters on the mixer show internal channel levels after gain, EQ and filtering, before the faders. The top red segment means the signal reached full scale. MIDI-only channels have no internal level reading. The light waveform core shows RMS level inside the peak envelope. Keep an eye on both when matching tracks.

The platter has a recessed grip ring, a brushed playing surface and a rotating center label for album artwork. Circular CUE and PLAY buttons have round contact areas. The white position stripe follows the knob even when dial text rotation is off.

**Graphics → Rendering → Reflections** offers Studio for neutral lighting and Club for pink and blue light strips. Off skips the reflected lights, coated glass glints and fine normal detail. Dynamic can temporarily disable those effects under load. A small mipmapped studio cubemap provides reflected light. Reflections follow the viewing direction. Scene tint is optional. Low deck detail simplifies wheel grips, omits the molded knob ribs and front grille, and keeps all controls, labels and meters. The player, library browser and mixer displays use [JetBrains Mono Bold](https://www.jetbrains.com/lp/mono/). Printed hardware legends use [IBM Plex Mono Bold](https://fonts.google.com/specimen/IBM+Plex+Mono). Both fonts are bundled with their SIL Open Font License 1.1 texts and need no installation.

The base [CC0 materials from ambientCG](https://docs.ambientcg.com/license/) supply [brushed steel](https://ambientcg.com/a/Metal009), [smooth metal](https://ambientcg.com/a/Metal032) and [black plastic](https://ambientcg.com/a/Plastic001). Assets/Materials stores shared 512 × 512 BGRA8 maps. The shader reads DirectX normal XY from red and green, roughness from blue and metalness from alpha (height on the kraft map). Catscratch, Luxury, Cyber and Edge also use [cardboard](https://ambientcg.com/a/Cardboard001), [gold](https://ambientcg.com/a/Metal048A) and [scratched paint](https://ambientcg.com/a/PaintedMetal001).

## Graphics → Lighting

Start with Studio and 0 EV. Warm, Night and Hall tint the lighting. Exposure adjusts it in quarter stops from −1 to +1 EV. For a custom environment, put a square power-of-two DX10 DDS cubemap (BC6H unsigned float, full prefiltered mip chain, up to 2048 per face) at `Presets/Studio.dds` beside the Skins folder. Enable reflections and select Custom. Use Graphics → Skins → Refresh after replacing the file. Missing or invalid files fall back to Studio.

Hand shadows follow the palm and fingertips near the panel with Medium or High shadows. High also follows the inner fingers. The shared light map adds soft surface halos and screen spill. A PNG hand emission map can tint nearby surfaces at full glow.

Music response brightens lit pads and spill. Level follows the louder internal channel before the fader, including cueing. Beat follows the strongest pulse from playing decks with a beat grid. Both modes leave audio unchanged. Scene tint (beta) samples the upper and side regions of the SteamVR left mirror up to five times per second on the GPU. Only a smoothed color is retained. It can include other overlays. Disabled or reduced reflections pause sampling. Both options default to Off.

Material layers enables optional highlights. On a hand preset or inside each module texture set, use `packedExtra` (linear RGBA for AO, clearcoat, sheen and anisotropy), `detailNormal` (tiled +Y normal at 8×), `matcap` (additive view-aligned color) and `emissive` (RGB glow). A separate ao overrides packedExtra red, which overrides ORM red. Material maps can also use single-image DX10 BC7 DDS with a complete mip chain. Keep decals and thumbnails as PNG. Dynamic reflections can suspend extra highlights.

Run `"OVR Deck.exe" --offline --lighting-bench` for four stereo scenes with 80 warm-up frames and 121 samples per scene. Compare GPU medians and p95 across repeated runs. SteamVR composition and scene tint are excluded.

## Internal transport and EQ

- **Beat grid** analyzes transients in the first minute on load, including tracks with BPM tags. The grid uses saved BPM first, then a tag, then an estimate. AUTO indicates a detected beat offset. GRID ? means no reliable offset was found, so the grid starts at zero when a BPM is available. For a correction, pause both copies of the track, jog to a downbeat and choose **Tap BPM → Beat grid → Bar 1 here**. Disable Snap to beat before a precise waveform seek. Shift the anchor by ±1 or ±10 ms. Tap **beats / bar** to cycle from 4 through 5, 6, 7, 2 and 3. The deck and mixer show bar.beat for manual grids with known BPM. PRE means before bar one. **4 LOOP** always spans four beats.
- **Grid edits** save immediately in Library.xml. **Back to BPM → Cancel** discards only the tempo draft. **Undo last save** restores one prior grid or tempo revision per track during this session and resets the draft. **Auto grid** restores automatic alignment and four beats per bar. Cues keep their original positions. Changing BPM or the grid clears active loops on that track.
- Press **SYNC** on the deck you want to follow the other internal deck. It matches speed and aligns the nearest beat when starting against a playing track, then corrects drift while both run. Press again to keep the matched speed without following. Moving the follower's tempo slider returns to manual speed. Both tracks need BPM. Sync supports 0.5× to 2× speed, beyond the manual slider range. Variable-tempo recordings can drift.
- **Key Lock** sits below the waveform on each internal deck. Tap it to keep the original pitch during tempo changes, SYNC and playing jog bends. The mint check mark means enabled. Each deck starts with it off and remembers your choice in Library.xml. It affects both the program and headphones. With it off, pitch follows speed. The real-time processing uses short overlapping segments, so large speed changes can soften transients or produce audible artifacts.
- **4 LOOP** repeats four beats starting on the current grid beat. The orange region shows the loop. Pause preserves it. Press again to resume normal playback, or jump outside it to cancel. Both outputs loop independently of the display refresh rate.
- **GAIN** adjusts the whole channel. **LOW**, **MID** and **HI** shape the bass, middle and treble with crossovers around 240 Hz and 2.8 kHz. Turn **FILTER** left for low-pass or right for high-pass. Center is neutral on all five knobs. The same processing reaches the master and private cue. Leave headroom when boosting several bands.

## Harmonic mixing

Look beside the live BPM for the source key in Camelot and musical notation. The browser has a KEY column and the dashboard Library page shows the selected key. A tilde marks an estimate. A dash means pending or uncertain. The original key stays on screen when changing speed. Use **Key Lock** to keep playback in that key.

Tap **Filters → All keys** on the deck browser or **All keys** on the dashboard to cycle through compatible keys (**Mix**), exact key (**Only**) and all tracks. The filter takes a snapshot of the other internal deck's key when available, falling back to this deck and then the selected track. Cycle back through All keys to take a new snapshot. As an example, **Mix 8A** includes 7A, 8A, 9A and 8B. The numbers wrap between 12 and 1. See [Mixed In Key's Camelot guide](https://mixedinkey.com/workflows/how-to-use-the-camelot-wheel/).

Recognized key tags take priority. Otherwise a background worker samples up to the first minute, prioritizing selections and visible rows before processing the rest of the library one file at a time. Matches appear as keys become available. Large collections can take multiple sessions. Analysis stays local and never changes your files. Drums, long intros, tuning differences and key changes can produce unreliable results.

## Library and bundled music

If the desktop shows a library error, read the DLL names and check the daily log in OVR Deck Data/Logs. A missing or blocked TagLibSharp.dll limits metadata, but MP3 and WAV have a built-in reader. Other tracks can appear by filename. DeckRenderer.dll and openvr_api.dll are required to start.

Check the [official ZIP](https://github.com/Rycia/OVR-Deck/releases/latest) against its published SHA-256. If Windows offers Unblock in the verified ZIP’s Properties, apply it before extracting to a fresh folder. Check antivirus protection history for a detection. Only consider an exception for a specific DLL after confirming a false positive. Restart and choose Library → Rescan. The scan summary separates folder errors, filename-only entries, skipped items and unsupported extensions.

Results become searchable in batches and sort by filename at completion. Offline or unreadable tracks appear in gray when their filenames are visible. A failed audio decode also grays out the row. Click the gray row or Details to see why. After restoring the file at its original path, choose **Retry track** to check only that file. A successful check restores normal loading on both decks without interrupting playback. Use Back to dismiss the details. Rescan if you moved or renamed the file. A missing tag alone does not disable loading. The scanner skips inaccessible folders and directory links. It caches tags by path, size and write time in OVR Deck Data/Library.tags-v3 and audio analysis in Library.keys-v1. Close the app and remove these disposable caches to force a full metadata refresh.

Select **Library → Exclusions**. Use **+ Exclude** for the VR picker or **PC browser** for Windows. Exclusions cover every descendant even under overlapping roots. **Restore** removes a rule. Select **Exclusions** again to return to included folders.

The scanner compares tagged titles, albums and complete artist sets case-insensitively. Versions within three seconds are grouped when durations are known. Lossless wins, followed by PCM precision for lossless recordings, then bitrate. A newly discovered better copy replaces the listing. A track already loaded keeps playing. No originals are removed. Cue data and manual BPM remain specific to the chosen path.

The default Music entry contains the six distinct tracks from [We Drove All Night by HoliznaCC0](https://freemusicarchive.org/music/holiznacc0/we-drove-all-night), released under [CC0](https://creativecommons.org/publicdomain/zero/1.0/). The included MP3s carry BPM tags of 82, 104, 107, 70, 110 and 75 in track order. Saved BPM overrides take priority. **Remove** disables the default folder for future versions. To free space you can also delete its files. To restore the entry, add the build's Music folder again.

## Numbered cues

Press an empty physical pad 1–4 to store a cue for that file in Library.xml. A lit pad jumps to the saved position while retaining the current playback state. Prev cue and Next cue follow timeline order. To replace a point, select **Edit hot cues** once, then press the pad. Select it twice to clear the next pad. A third press cancels. Edit mode expires after six seconds.

**Snap to beat** rounds new cue positions and paused waveform seeks to the nearest beat. Moving the main cue leaves the beat grid unchanged.

## Stream and headphones

Open **Library → Audio**. Select the Stream / master playback device and a separate DJ headphones device. Both decks follow Stream by default. Selecting a specific deck output in Library redirects that deck away from the common stream. Pause both decks to change devices. Headphones default to Off on a fresh installation.

- **All stereo** monitors the internal mix with independent headphone volume.
- For private cueing, lower the channel fader fully before starting the track. Press its **PFL** button and turn **CUE / MIX** left to hear the pre-fader signal. Turn right to hear the master. **PHONES** adjusts just the headphone level. PFL leaves stream routing and levels untouched. Both PFL buttons can be active.
- Tap **S** (stereo), **L** (left) or **R** (right) on the player screen. The highlighted button shows your selection. Only choosing an occupied ear moves its previous deck back to stereo. The Audio page also offers presets. With no PFL selected, **Split** folds A to mono on the left and B to mono on the right before the channel faders, crossfader and MAIN. Lower headphone level before switching. This mode affects only the headphone voices. Each device has its own clock and latency.
- Capture only the stream bus in your broadcast software. Capturing desktop audio or routing headphones back into that bus externally can include the private mix. External MIDI audio stays in its host.

The scanner recognizes common formats including MP3, WAV, FLAC, AIFF, AAC, M4A, Ogg, Opus, WMA, WavPack and media containers such as MP4, WebM and MKV. Playback tries Windows Media Foundation first. For other local codecs, place an installed ffmpeg.exe alongside the executable or on PATH. FFmpeg is optional and decodes to stereo PCM at 48 kHz. Codec availability, audio streams and DRM affect playback. The 192 MiB decoded limit applies per track. It loads the entire track on a worker and requires Windows media features and XAudio2. The display shows a peak overview and reads common ID3v2 title, first artist, genre, BPM and front cover tags plus WAV INFO metadata where present. Artwork must be at least 100 × 100. The jog switches back to its stock face without eligible art.

## Try the booth

1. Start SteamVR, launch VRChat through SteamVR, then open `Build/YYYY.MM.DD.N/OVR Deck.exe`. Keep its files together. It starts manually without registering for startup.
2. Close the SteamVR dashboard. By default the booth center is 54 cm forward and 33 cm below the headset. Point your index finger downward and touch the top of a control with the gold marker. Sideways, upward and underside touches do not start presses. Lift before touching another. Opening the dashboard releases holds.
3. Press a button at least 3 mm, then lift more than 13 mm above its face to rearm. Hold Load for 0.65 seconds. A received Play light blocks loading, but the host should also lock playing decks because feedback can be missing or stale.
4. Aim at a fader cap and hold grip to slide along its rail. Grip a knob and roll the controller. Grip a jog and move sideways for temporary nudging. Release grip to let go. The jog does not scratch.
5. Open OVR Deck in the SteamVR dashboard. The MIDI tab shows the last control packet even when disconnected. Use Exit at the top right of any page to quit. Launching the same build again recenters the running booth.

## MIDI profiles

Select **Deck A**, **Deck B** or **Mixer master** in the MIDI tab. Use the profile arrows to change that destination. Players sharing a profile use the same output and count from 1 in physical order. With two Ableton players, A is track 1 and B is track 2. With A on Ableton and B on djay, each is number 1 in its own application. The channel strips (including PFL) travel with the players. In MIDI mode, master, headphone mix/level, library navigation and crossfader use the separate master assignment. A crossfader sends MIDI to one app and cannot mix the audio of two apps.

Choose one distinct virtual output per active profile. Configure each host to listen to its own endpoint. Host MIDI Learn is required outside Mixxx. **View map** and the build's **MIDI guide.txt** list the recommended targets. These are proposed bindings and require host testing. Live maps to Session slots and track parameters. Resolume maps hot cues to clips and volume to layer opacity. In rekordbox confirm MIDI access first. Jog is disabled in this preset. djay uses the Pro MIDI mapping editor. Only the original Mixxx profile reads LED feedback.

Choose **Custom**, **Custom 2** or **Custom 3** and select **Edit custom**. Each starts with the Mixxx outgoing layout. Cycle Choose source and press Replace to copy a factory layout over that slot. Select a control with the arrows or operate it in the booth before opening the editor. Adjust channel (1–16), number (0–127) and message type. Buttons can send Note, CC or Off. Other controls use CC or Off. Shared addresses are flagged. Host deck numbers in the editor refer to the profile, not physical player letters. Settings save to `OVR Deck Data/Profiles.xml`. Back up that file with the app closed to transfer custom layouts. Changes affect all players assigned to the same slot. Ports need reconnecting after launch.

## Write a MIDI preset

The five built-ins are editable files in `Presets/Midi`. Keep the original filenames and `Base = Off`. Omitted controls are disabled. Builds and startup create missing files only. Move a file out of the folder and reload to restore its factory defaults. User presets inherit the edited base on reload. The bundled MIDI guide and Mixxx import XML describe the original defaults. Keep host assignments in sync if you change them. Mixxx LED return addresses stay fixed.

Open **MIDI → Preset folder**. The shared folder is `Presets/Midi` beside `Build`. Copy `Template.ini.txt` to a new UTF-8 file named e.g. `My Show.ini`, or use **Export .ini** on an existing preset. Avoid factory or Custom slot names. Control names are listed in the template. The first non-comment line selects a base. Omitted bindings inherit it. Use `Base = Off` to start blank.

```ini
Base = Ableton Live
Deck1.PLAY = Note, 1, 60
Deck2.PLAY = Note, 2, 60
Deck1.LEVEL = CC, 1, 7
Master.Crossfader = CC, 16, 21
Deck2.NUDGE = Off
```

Choose **Reload + close ports** between sets, select the filename on the desired players and reconnect your ports. The same file on two players supplies host decks 1 and 2. A file has its own MIDI output assignment even if it inherits a factory layout. Invalid lines reject the file. Check Logs for details. Missing assignments remain silent until restored or replaced. Filenames identify presets, so reselect after renaming. File presets are send-only. Back up the .ini files along with Profiles.xml.

## Test with Mixxx

The bundled mapping is experimental. Use a private rehearsal and low monitor levels. Start with two local tracks selected in the host and verify audio routing there.

1. Provide a virtual MIDI loopback pair visible to both applications. No ports or drivers are installed by OVR Deck. For a duplex pair, use one endpoint for OVR Deck and the peer for Mixxx. Avoid sending MIDI back through the command route via MIDI Thru.
2. In **MIDI**, assign Mixxx to each player and the master. Use the arrows for **Send to host**, then Connect. For optional button lights connect **LED return** to the OVR end of the return path. Ports require explicit selection each launch. Connect the return before enabling the mapping to receive startup changes.
3. In [Mixxx controller preferences](https://manual.mixxx.org/2.5/en/chapters/controlling_mixxx), choose Open User Mapping Folder. Copy both files from Config/Mixxx into that folder. Restart Mixxx, select the mapping on the peer controller, enable it and apply. Verify the selected track and decks on the desktop. Other apps can learn the same notes and CCs.
4. Test Play on A, then B. Amber indicates local contact. Lit button faces require feedback. Move absolute controls through the matching host position for soft takeover. Knobs and faders display local position only. Check jog sensitivity, EQ, crossfader assignments, headphone output and filter selection in the host.
5. Route Main and Headphones separately in the host. PFL selects the private cue. Test with the second channel down before sharing Main. Windows media play/pause is a separate dashboard action.

| Route | MIDI assignments |
| --- | --- |
| Channels 1 and 2 | Notes 36 Play, 37 PFL, 38 Load, 39 Sync, 40 four-beat loop, 41 Cue, 48–51 hot cues |
| Channels 1 and 2 | CC 20 volume, 23 jog (signed 7-bit relative), 24 tempo, 25 gain, 26–28 high/mid/low, 29 quick effect |
| Channel 5 | Notes 42/43 library up/down. CC 21 crossfader, 30 main, 31 headphone blend, 32 headphone gain |
| Return channels 9 and 10 | Same note numbers for Play, PFL, loop and hot cue status. Note On with velocity zero releases. |

A newer numbered build replaces a running older build in the same `Build` directory. Launching the same version twice keeps the first instance. Older builds without a shutdown signal may be terminated after a short grace period.

## Dashboard

Changes save automatically. Settings and the last seven calendar days of logs live in `OVR Deck Data` beside `Build`.

| Tab | Controls |
| --- | --- |
| **Stats** | Review the last minute of active rendering. Export half-second samples to CSV in the logs folder. |
| **Graphics** | Select 25%, 50%, 75%, 100%, 125%, 150% or 200% per eye, choose Off, 2x, 4x or 8x MSAA and set shadows to Off, Low, Medium or High. Active resolution shows the actual texture size per eye. |
| **Hands** | Use Size & angles for rotation, size and tracking. Position shifts the rendered hands and touch points together in 5 mm increments. Reset hands clears position, size and angle adjustments. |
| **Deck** | Set forward distance and height relative to the headset in 1 cm steps. Select **Recenter deck** to bring it back within reach. **Reset all settings** restores graphics, hand and position defaults together. |
| **Logs** | Review recent events, hand tracking sources and media commands, or open the logs folder. |
| **Controls** | Choose independent methods for buttons, sliders, knobs and jog wheels. Toggle adaptive smoothing. |
| **MIDI** | Select output and LED return separately, review the last control, or toggle Windows media. |

## Frame rate and recovery

**Low Graphics.cmd** in the numbered build folder launches with a 50% per-eye ceiling, 30 FPS, reduced geometry, fixed quality, shadows and AA off. Run it again while this version is open to request the same settings without using the dashboard. The equivalent command-line flag is `--safe`. A running instance saves the new settings. A fresh safe launch starts with a session override until you change settings. **Graphics → Presets → Low graphics** saves those settings directly.

**Pause on tab out** is on by default. Launching from Explorer can show the booth immediately. Pausing on desktop focus loss arms when the SteamVR scene first owns the foreground. Reopening the executable or using Deck → Recenter deck re-arms this behavior after the scene regains focus. If a launcher or companion app owns the foreground, turn this option off in the SteamVR dashboard. The booth always pauses while the SteamVR dashboard is visible or headset tracking is lost. On either page of **Hands**, the dashboard shows only your live tracked hands alongside the controls. If SteamVR suspends skeletal updates, the preview uses an open calibration pose attached to the tracked device until live bones return. This preview ignores the near-deck restriction and desktop focus, disables booth input, and ends when you leave Hands or switch dashboard apps. The separate settings panel stays available. This does not detect the desktop Steam Shift+Tab overlay if it leaves the game's foreground process unchanged.

**Graphics → Performance → VRAM budget** defaults to 512 MiB on a fresh install and with Balanced. Saved selections, including Auto, persist. The four presets select 128, 256, 512 and 1024 MiB respectively. Selecting a budget alone leaves the other settings in place.

**Graphics → Rendering → Resolution per eye** scales both dimensions. The row shows the 100% reference and Next frame shows the effective width and height. A Quest 3 at 100% is 2064×2208 per eye. At 50% it is 1032×1104 and at 200% it is 4128×4416. Twice the dimensions means four times as many pixels. A 100% ceiling stays at or below 100%. Select a higher percentage with Dynamic to allow supersampling when there is headroom. It starts at up to 100%, then permits 25 more percentage points after each six healthy seconds. Fixed percentages still respect memory limits.

Panel uses the reported model to identify Quest 1, 2, 3, 3S, Pro, Valve Index and Vive Pro 2. Drivers can mask a model. SteamVR indicates the recommended render target, which can include supersampling and lens correction. Fallback uses 2048×2048 until a valid reading arrives. A headset change or reconnect within the same SteamVR session refreshes the dimensions, eye transforms and tracking. If SteamVR itself exits, relaunch OVR Deck when it is running again.

**Dynamic resolution** starts at the highest size allowed by the selected ceiling and memory curve. The estimate includes active materials and eye buffers. At 50% use or less the full selected resolution fits, at 75% the target is midway between 25% and your ceiling, and at 90% it reaches 25%. Each candidate is checked against its own cost to avoid repeated jumps. At 128 MiB the curve uses the 34 MiB left after the fixed reserve. Enable Dynamic for textures and MSAA with small budgets. Fixed high-resolution materials can exceed a small budget even at the 25% floor.

**Dynamic** is independent for resolution, MSAA, post AA, shadows, reflections, emissive glow, deck geometry, textures and hand detail. Click Dynamic beside a setting to let it drop under load and recover up to the selected value. The selected percentage is a ceiling. Leave Dynamic off beside 4x MSAA to keep that sample count while resolution adjusts. VRAM limits and the lighter dashboard preview still apply. The first two one-second windows after startup or resume are ignored. Two consecutive slow windows below 86% of the effective target or sustained GPU pressure can reduce quality. Timing alone can remove up to 20% of the resolution range above 25%. Severe slowdowns trigger a faster drop. After a drop, wait eight stable seconds before counting six healthy seconds per upgrade. At full quality the selected settings apply. These signals are estimates, not direct VRChat FPS measurements. Headset detection runs every 1.5 seconds and on device events. The `--eco` flag limits the eye scale to 75%.

The app checks foreground ownership about eight times a second and caps event draining to 64 events per queue per tick. Pausing stops booth rendering, drops eye targets, cancels held controls and slows polling. A GPU completion query prevents stacking unfinished draws. Quality transitions reuse the graphics device, shaders and meshes.

### Quality options

**Graphics → Performance → Max texture size** sets a 256, 512, 1024 or 2048 pixel ceiling on the longest side of deck and hand materials, table maps and custom environment faces. The dashboard, text atlas, track art and player screens retain independent resolutions. The Performance preset selects 1024, Potato selects 256, and Balanced and Ultra select 2048. Older settings keep the previous 2048 ceiling with texture Dynamic off. New installations enable it.

At 128 MiB Dynamic limits materials to 256. At larger budgets **Dynamic** checks DXGI local memory headroom and the selected budget about every 2.5 seconds of active use. It drops one step under pressure and waits for six healthy samples before restoring a step. Higher levels reload one image at a time. Files remain unchanged. The active skin figure shows material payload including mips, excluding driver alignment. It updates after the booth renders. Inactive skins keep only catalog information and dashboard thumbnails. Selecting Deck A loads only its deck maps. Deck B can share the same maps while Mixer loads its own set. Switching the last user away releases those maps.

Run `"OVR Deck.exe" --offline --texture-bench` to compare all four sizes using the bundled Preset on both decks and mixer. The test includes simulated budget pressure, recovery and eviction. It uses 1K per eye with no MSAA. Check Stats in your headset for actual results.

Open **Graphics → Presets**. Rendering groups resolution, antialiasing, reflections, emissive glow and shadows. Skins changes each module’s appearance. Performance groups memory, FPS, deck detail and pause behavior. Hand detail lives in Hands → Size & angles. Try Performance for a busy world or Balanced for normal use. Potato selects 50% with a 30 FPS target. Ultra raises the ceilings to 200% and 4x MSAA. Each preset updates the individual controls. Post AA can run independently or after MSAA. The hybrid shortcut under Presets selects 2x MSAA followed by SMAA.

Native follows the headset. The overlay limits rendering and submission to the latest reported display frequency, including timer fallback. Higher saved caps clamp automatically. The display rate is polled every second and on resume. The fallback is 30 Hz if the driver reports no valid rate. Lower caps pace draws independently of tracking and MIDI. The optional nearby hand setting hides a hand beyond 1.1 m from the booth center.

Auto chooses a memory allowance from the DXGI local process budget. The estimate includes a 94 MiB fixed reserve, unique active material mip chains and the stereo color, scratch, depth, resolve and post buffers. Driver and compositor allocations can exceed it. Distance and dynamic adjustments can lower effective settings further. The two indexed mesh levels share one immutable geometry buffer. The renderer culls invisible modules and hands, rejects backfaces on closed booth geometry, clips work to projected rectangles, and keeps open hand surfaces two-sided. Static shadows and contact darkening are baked once. Looking away from everything stops stereo draws while input continues.

Stats retains the last active samples during dashboard pause. CPU measures elapsed input, render and submission work excluding explicit pacing waits. GPU timestamps cover D3D11 work for the overlay, excluding SteamVR composition. SteamVR GPU and dropped frames are sampled every fifth eligible frame. The graph clips costs above 3 ms. CSV preserves full values. Exported CSV files are user reports and remain separate from automatic seven-day log cleanup.

## Controls

Aim your index finger at a control. Controls → Pointer selects Off, Dot only or Beam + dot. Controls → Laser anchor defaults to Palm, aligning from the index knuckle to the fingertip when you point, then holding both the origin and direction relative to the hand as your finger curls. Physical contact still follows the moving fingertip. Index follows the first index segment. Both rays start at the extended index fingertip and steer the dot and click target together. Squeezing preserves the previous straight ray relative to the controller. A point or peace sign shows a thin beam when it intersects the booth. The white dot turns mint over usable controls. Hiding the pointer keeps click and grip input available. Start each click or grip on the target. Holding an input before moving onto a target will not pick it up. Each hand controls only its own selection until release. Dashboard changes save automatically.

* Buttons use a physical stroke by default. Aim + click uses the trigger. Both permits either. You can hold grip while pointing. A brief flash confirms a press even without a MIDI connection. Load still requires a hold.
* Sliders start only on the cap. Touch cap uses the gold fingertip. Click + drag follows the trigger pointer along the rail. Grab + slide follows controller translation while gripping. The initial grab offset is preserved.
* For knobs and jog wheels, click means trigger and grab means grip. Roll twists the controller about its aiming axis. Grab + slide uses lateral movement. Direct touch uses sideways finger motion on knobs or a circular rim motion on jog wheels.
* With **Experimental overlay input overrides** enabled in SteamVR Developer settings, OVR Deck requests priority for controller sources bound to the grabbing hand. The other hand keeps its normal controls. Release the grab and X/A to restore normal priority. This affects the current SteamVR scene application and does not block system shortcuts.
* While holding a fader, dial or jog, press X on the left Touch controller or A on the right (A on either Index controller). Only that hand’s control resets. Levels return to zero, tempo, dials and crossfader to center. Jog markers return to their start without nudging playback. Dials, tempo sliders, level faders and the crossfader ignore movement for 0.25 seconds after reset. **Controls → Reset delay** adjusts this from Off to 1.00 second in 0.05-second steps. Release and regrab to adjust immediately. Jogs resume immediately. Buttons ignore this shortcut.
* **Deck → Dial text** defaults to **Rotate**. Choose **Fixed** to keep knob labels upright. The panel markings stay fixed in either mode.
* Smoothing reduces small variations while moving continuous controls slowly. Quick changes bypass the filter. Buttons are never filtered. Turning smoothing off retains the center detent.

## Move the deck

Bring both palms to the straight sections of the handles on the outside edges of the slab. Use both hands on one bar or one hand per bar. Cyan means the bar is within reach, amber indicates one grip and green indicates a two-handed hold. Squeeze both controller grips and move your hands together to adjust height and depth. Release either grip to leave the slab in place. The slab stays level and sideways movement is locked. Repositioning requires controller grip input.

SteamVR seated and standing reset events, universe changes and completed room setup restore the default placement. Returning the raw tracking origin to its launch position and orientation after a space drag also triggers a reset. If your runtime keeps a reset private, use **Deck → Recenter deck**.

## Materials for modules and hands

Use `packed` for linear RGBA material data. Red is metallic, green is roughness, blue masks environmental reflections and alpha masks specular highlights. White in either mask allows full strength. Preserve RGB at zero alpha. Alternatively use `orm` with AO in red, roughness in green and metallic in blue. Choose one layout per material.

Use `normal` for an OpenGL (+Y) tangent-space normal and `ao` for grayscale ambient occlusion. AO reads red, white is unoccluded and a separate map overrides ORM red. Place each map reference inside its Deck or Mixer object with a Textures/ prefix, or at the top level of a hand JSON next to its mesh. All maps are PNG. Larger inputs scale to 2K on load.

## Hand skins and calibration

Open **Hands → Skins** to switch both hands. Skeleton is the default. Facet remains available if the Skeleton assets are missing or broken. Each pair uses the same tracking and calibration. A long nail or glove can hide the gold contact point without moving the touch target.

### Make a pair in Blender

1. Open `Presets/Hands` beside the executable. Use **Hand Rig.fbx** for a bare rig or **Skeleton/Skeleton.fbx** for a weighted example. Import one file with automatic bone orientation off and keep leaf bones.
2. Fit your own geometry to the identical 54-node rig. Keep both hands, bone names, parents, scale and joint positions intact. Bind every vertex to its own hand, using up to four influences. Leave the end markers unweighted. Use one active UV layout within 0–1 and one shared color map. Stay below 24,000 split vertices and 17,000 triangles per hand.
3. Export the armature and your meshes to `Cloud/Cloud.fbx` with **Add Leaf Bones**, **Only Deform Bones** and animation disabled. From Presets/Hands, run the following in PowerShell with Blender 4.3 on PATH.

```powershell
blender -b --factory-startup --python-exit-code 1 -P ExportHands.py -- Cloud/Cloud.fbx
```

4. The exporter validates the rig and writes Cloud.ovrh with full and reduced geometry. Copy Skeleton/Skeleton.json into Cloud as Cloud.json. Set name to Cloud, mesh to Cloud.ovrh and edit description and color. Optionally add `"texture": "Cloud.png"` with an opaque PNG up to 2048 × 2048 beside the JSON. White (#FFFFFF) preserves the texture colors.
5. Choose **Hands → Skins → Refresh** after adding, changing or removing a pair. Select Cloud. Check both hands open and curled. For sharing, distribute the folder with JSON, OVRH and all referenced PNGs. Blender is only needed for authoring. For use across builds place the folder in Presets/Hands alongside Build. The copy beside the executable wins on duplicate folder names. Check Logs for rejected files.

Use `emissive` for a hand RGB light map. Black stays dark. Set `emissionStrength` from 0 to 4, `pulseHz` from 0 to 2 cycles per second and `pulseDepth` from 0 to 1. For example, 0.25 Hz and depth 0.6 fade from full to 40% and back every four seconds. Set pulseHz to 0 for steady light. Use `normalStrength` from 0 to 2 to adjust surface detail.

The [illustrated tutorial](https://rycia.github.io/OVR-Deck/#hand-skins) includes a JSON example. Adapted Skeleton anatomy is from BodyParts3D © 2008 The Database Center for Life Science, CC BY-SA 2.1 Japan. Include Presets/Hands/Skeleton/License.txt and credit changes when sharing derivatives under that license.

### Facet and tracking

The Facet model follows the tracked wrist and knuckles. The palm has beveled charcoal plates and emissive cyan seams. Slim, tapered blue finger segments articulate around individual joint sockets. Metal and roughness shading give the plates, trim and finger shells distinct reflections. The gold index marker remains the contact point.

**Hands** scales from 75% to 125% in 5% steps. Pitch, yaw and roll adjust in 1° steps up to 90° in either direction. The hands pivot at the wrists using controller-local axes, with mirrored yaw and roll. Calibration applies to both rendering and contact detection, independently of VRChat. **Reset hands** restores 100% and zero angles.

Partial or full SteamVR skeleton tracking takes priority by default. For **Gesture priority**, enable OSC in VRChat. OVR Deck listens for `GestureLeft` and `GestureRight` integers on local UDP port 9001. It leaves an occupied port alone. Custom routing may require forwarding to that port. Gesture values persist until changed or reset by an avatar change.

The eight gesture IDs select neutral, fist, open hand, point, victory, rock, finger gun and thumbs up. OVR Deck uses SteamVR reference poses when available and can estimate gestures from Touch controls. Missing skeletons use approximate wrist geometry. Custom bindings and avatar animations can cause differences from your in-game hands.

## Rendering and tracking

The Direct3D 11 renderer draws both players, mixer, slab and hands into a shared depth buffer for each eye. Generated normals smooth within a material and preserve creases over 32°. Shadows under the deck, knobs and jog wheels are approximate. Hands cast soft contact shadows near the booth on Medium and High when enabled. The wood color and roughness maps are [Wood Table 001 from Poly Haven](https://polyhaven.com/a/wood_table_001) (CC0).

To reduce jitter during head turns, the overlay keeps its projection surface stationary while the headset rotates and updates the view from each eye. It checks both eyes against the slab and rail bounds, widening coverage as you approach an edge. When you lean over the booth, the plane can follow the headset to cover visible corners. The renderer uses SteamVR's overlay frame timing and predicts poses when the runtime supplies valid display timing. If SteamVR repeatedly misses frame sync, a high-resolution timer paces the overlay at the headset refresh rate. Without reliable vsync timing, it uses a bounded prediction from display properties or falls back to the current pose.

To check stability in your headset, stand still and turn your head slowly left and right, then try a faster turn. Watch the rails and button relative to a fixed point in the room. Repeat at a lower resolution if you see jitter. Offline tests cannot establish perceived stability in a headset. The overlay has a finite field of view and no access to VRChat scene depth, so it can remain visible through walls.

## Build and verify

Run `& .\Source\build.ps1` in PowerShell from the repository root. The build uses Visual Studio x64 C++ tools, the Windows SDK, the .NET Framework x64 compiler, the included Valve C# bindings and your installed SteamVR DLL. Each successful build creates a dated folder beside the repository. Numbering starts at 1 each local day and persists in `.build-work`. Use `-CheckOnly` to build and test without consuming a release number. The build restores the pinned TagLibSharp NuGet package and the verified public-domain album on first use. Use -NoMusic to omit the album. The build exports the two model detail levels to Assets alongside the table textures and shared label atlas. The tracked hands are generated dynamically. DLLs live in Library, bindings in Config and Mixxx files in Config/Mixxx. Documentation contains Guides, Licensing and Credits. The build generates a Mixxx XML preset from the same control definitions.

* `--offline` checks head-turn projection for both eyes, stereo rendering, contact, grips, calibration, reset logic, gesture mapping and OSC parsing with simulated inputs.
* `--offline --booth` renders the three modules to Booth.png. `--offline --ports` lists Windows MIDI endpoints without opening them.
* `--offline --hands` renders open and curled synthetic hand poses to `Skeleton.png`, `Facet.png` and installed build-local skin previews beside the executable.
* `--offline --render-test` compares culling against a two-sided reference at both detail levels, checks module ranges and benchmarks AA at 1024 pixels per eye. The SMAA shader and lookup tables are from [iryoku/smaa](https://github.com/iryoku/smaa/tree/71c806a838bdd7d517df19192a20f0c61b3ca29d). The build uses the Windows SDK FXC compiler.
* `--offline --materials` compares shadow levels. Add `--bench --large` to time 100 stereo frames at 3072 pixels per eye plus a final readback with synthetic hands. The measurement excludes SteamVR and VRChat.
* `--panel-test` checks dashboard navigation, controls, autosave and log retention.
* `--test` adds SteamVR installation detection to the offline checks.
* `--probe` briefly runs the overlay with media commands disabled, tests a temporary graphics change and logs the scene PID.
