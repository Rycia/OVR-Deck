# OVR Deck local tempo feed v1

Install both OVR Deck.midi.xml and OVRDeckTiming.js together in Mixxx's controller folder. Restart Mixxx, select the OVR Deck mapping on the virtual MIDI pair and enable it. In OVR Deck choose the Mixxx profile and connect LED return to that pair. Start a beat-gridded track on deck A or B. In Beat Link select DJ → BPM source → OVR Deck on this PC. Audio still comes from your chosen Windows endpoint.

The script follows whichever of A or B is playing. When both play, channel volume and crossfader position decide, with ties retaining the previous deck. This is a mixer estimate. It does not measure external hardware mixers, track metadata, reverse playback or musical downbeats. The first forward beat starts a relative four-count. Tempo and alignment update on each beat. A stop or 1.6 missing beat intervals clears the clock.

## Reading from any Windows app

Open the same-user, read-only Windows named pipe `\\.\pipe\Rycia.OVRDeck.Tempo.v1`. Read one UTF-8 JSON line, then close and reconnect for the next sample. Retry a busy or absent pipe. The pipe exists while the SteamVR overlay runs, with no network listener. Multiple applications can take turns reading it. The server runs off the VR render thread.

Python on Windows

```python
import json
with open(r"\\.\pipe\Rycia.OVRDeck.Tempo.v1", "rb", buffering=0) as pipe:
    sample = json.loads(pipe.readline())
print(sample["bpm"] if sample["playing"] else "No clock")
```

PowerShell

```powershell
$pipe = [IO.Pipes.NamedPipeClientStream]::new('.', 'Rycia.OVRDeck.Tempo.v1', [IO.Pipes.PipeDirection]::In)
try {
    $pipe.Connect(500)
    $reader = [IO.StreamReader]::new($pipe)
    $reader.ReadLine() | ConvertFrom-Json
} finally { $pipe.Dispose() }
```

When playing, version is 1, deck is 1 or 2, bpm is the effective track tempo to hundredths, beat counts fractional beats, beatPhase and barPhase run from 0 to less than 1. ticks, lastBeatTicks and frequency use Windows QueryPerformanceCounter units. For smooth animation extrapolate beat + (currentTicks - ticks) / frequency * bpm / 60. Discard stale data on disconnect. When idle only version, playing=false and bpm=0 are returned.

For custom MIDI hosts, send channel 14 CC 102,103,104 in order with three big-endian 7-bit parts of rounded BPM × 100, then CC 105 with deck 1 or 2 at each beat. CC 105 value 0 stops timing. Valid range 20–500 BPM. Use a dedicated return port.
