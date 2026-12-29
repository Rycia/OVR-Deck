# OVR Deck

A room-scale DJ booth for **SteamVR on Windows x64**. Mix local music, control external software over MIDI, or use one deck for each. The booth stays in your physical play space while you move through VRChat.

**[Download for Windows](https://github.com/Rycia/OVR-Deck/releases/latest)** · **[Illustrated manual](https://rycia.github.io/OVR-Deck/)** · [Explore the controls](https://rycia.github.io/OVR-Deck/#tour)

![OVR Deck with both internal players, track alignment and the mixer](docs/images/Studio.webp)

## Start mixing

1. Download the **OVR-Deck-Windows-x64** ZIP from the release assets. Extract the whole archive to a writable folder. Keep the numbered folder inside `Build`.
2. Start SteamVR and your VR game, then launch `Build\YYYY.MM.DD.N\OVR Deck.exe`. Open OVR Deck from the SteamVR dashboard for settings. Close the dashboard to use the booth.
3. Pick a lesson. [Mix the bundled practice tracks](https://rycia.github.io/OVR-Deck/#first) or [connect a MIDI host](https://rycia.github.io/OVR-Deck/#midi). For private cueing, [set up two audio outputs](https://rycia.github.io/OVR-Deck/#audio).

Open [**Modules**](https://rycia.github.io/OVR-Deck/#modules) to arrange up to six decks and three mixers. Start with two decks and Main or try Expert to feed two three-deck groups into Main. Pause before changing the layout. Decks C–F and expanded mixer masters use the internal player.

The app starts manually. Both players default to Internal. For a fresh install, MIDI profiles and headphone monitoring are off. Extract future releases to the same parent folder so your library, presets and calibration carry over.

## Find your way around

| I want to… | Open |
| --- | --- |
| Learn the hardware and fit the booth | [Controls](https://rycia.github.io/OVR-Deck/#controls) · [Hands and placement](https://rycia.github.io/OVR-Deck/#hands) |
| Play my own music | [Library](https://rycia.github.io/OVR-Deck/#library) · [Cue points and beat grids](https://rycia.github.io/OVR-Deck/#cues) |
| Control another app | [Mixxx](https://rycia.github.io/OVR-Deck/#mixxx) · [Ableton Live](https://rycia.github.io/OVR-Deck/#live) · [rekordbox](https://rycia.github.io/OVR-Deck/#rekordbox) · [djay Pro](https://rycia.github.io/OVR-Deck/#djay) · [Resolume](https://rycia.github.io/OVR-Deck/#resolume) |
| Make hand skins | [Hand rig and export guide](https://rycia.github.io/OVR-Deck/#hand-skins) · [Skeleton example](Source/HandPresets/Skeleton) |
| Paint a skin | [Painter template and JSON tutorial](https://rycia.github.io/OVR-Deck/#paint) |
| Tune my setup | [Skins](https://rycia.github.io/OVR-Deck/#skins) · [Graphics](https://rycia.github.io/OVR-Deck/#graphics) · [Performance](https://rycia.github.io/OVR-Deck/#performance) |
| Recover or move settings | [Troubleshooting](https://rycia.github.io/OVR-Deck/#help) · [Files and backups](https://rycia.github.io/OVR-Deck/#files) |

Mixxx includes an importable mapping. The other profiles need MIDI Learn in the host. See the [factory addresses](https://rycia.github.io/OVR-Deck/#map). The [offline guide](Source/Guide.md) is also included under Documentation/Guides.

## Build from source

Install SteamVR, Visual Studio x64 C++ build tools, a Windows SDK with FXC, and the .NET Framework x64 compiler. Run PowerShell from this repository with write access to its parent folder.

```powershell
.\Source\build.ps1 -CheckOnly
.\Source\build.ps1
```

The build produces a numbered folder under `../Build`. Use `-NoMusic` to skip the optional album. Source includes the C# overlay, OpenVR bindings, Direct3D 11 renderer and playback code. The manual runs directly from [docs](docs) with no site dependencies. See [publishing instructions](AGENTS.md).

[MIT license](LICENSE) · [Third-party credits](Source/Credits.txt) · [Practice track sources](Source/Album.manifest)

Skeleton anatomy and previews are adapted from BodyParts3D © 2008 The Database Center for Life Science under [CC BY-SA 2.1 Japan](Source/HandPresets/Skeleton/License.txt).
