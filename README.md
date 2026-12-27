# SoundavoRemote

A .NET MAUI Blazor app for controlling a 6-zone whole-home amplifier over the network. It runs on Android, iOS, macOS (Catalyst) and Windows from one codebase.

Built to replace the manufacturer's app for amplifiers that share the same TCP command protocol:

- Soundavo WS66i (primary target)
- Monoprice 6-Zone Home Audio Multizone Controller
- McLelland MAP-800HD

## Features

- **Discovery** - scans the local subnet for amplifiers listening on port 8080, or connect with a manual IP address.
- **Zone control** - power, volume and source for each of the six zones.
- **Gain** - raises zones with quieter speakers by up to 10 amp steps so every zone sounds equally loud. "Set up by ear" walks through matching them, and a toggle turns gain off without losing the values.
- **Tone controls** - balance, treble and bass for each zone, in a fullscreen view.
- **All** - volume and source for every zone that is on, and one switch to turn them all off. It never turns zones on.
- **Listening sessions** - pick zones from All and control them together until you end the session. It shows when a keypad puts a zone out of sync and can match the zones again.
- **Groups** - save sets of zones, such as "Outside", to control together whenever you need them.
- **Custom names** - rename zones and sources.
- **Connection status** - polls the amplifier every second, shows the live state and reconnects automatically.

Still in progress: presets, and a mute control in the UI. See [CLAUDE.md](CLAUDE.md) for the current list of known gaps.

## Requirements

- Visual Studio 2026 with the **.NET MAUI** workload, or the .NET 10 SDK with `dotnet workload install maui`.
- A Windows, Android, iOS or macOS target to build for.
- The amplifier on the same network as the device, with its network control enabled.

## Build and run

Open `SoundavoRemote/SoundavoRemote.sln` in Visual Studio and choose a target, or from a terminal:

```powershell
dotnet build SoundavoRemote/SoundavoRemote/SoundavoRemote.csproj -f net10.0-android -t:Run
```

To run on Android, pick an emulator or device in Visual Studio and start the project. `-t:Run` above needs one already running.

On first launch the app opens the connection setup page. Pick a discovered amplifier, or enter its IP address and test the connection. The address is saved, so the next launch connects straight away.

## Project layout

| Path | Purpose |
| --- | --- |
| `SoundavoRemote/SoundavoRemote.sln` | Solution file |
| `SoundavoRemote/SoundavoRemote/` | The MAUI project |
| `SoundavoRemote/SoundavoRemote/Services/` | Amplifier client, discovery, storage, app state |
| `SoundavoRemote/SoundavoRemote/Utils/` | TCP socket wrapper and volume conversion |
| `SoundavoRemote/SoundavoRemote/Models/` | Command and discovery models |
| `SoundavoRemote/SoundavoRemote/Pages/` | Routed pages (home, connection setup, settings) |
| `SoundavoRemote/SoundavoRemote/Components/` | Reusable zone and group controls |
| `SoundavoRemote/SoundavoRemote/Platforms/` | Per-OS entry points and manifests |

## Documentation

- [CLAUDE.md](CLAUDE.md) - architecture, conventions and known issues for developers and AI assistants.
- [SERIAL_PROTOCOL_REFERENCE.md](SoundavoRemote/SoundavoRemote/SERIAL_PROTOCOL_REFERENCE.md) - the amplifier command protocol. The source of truth for command formats.
- [TECHNICAL_DOCUMENTATION.md](SoundavoRemote/SoundavoRemote/TECHNICAL_DOCUMENTATION.md) - application architecture. Some sections describe planned behaviour; CLAUDE.md lists where the code differs.
- [NETWORK_DISCOVERY_IMPLEMENTATION.md](SoundavoRemote/SoundavoRemote/NETWORK_DISCOVERY_IMPLEMENTATION.md) - how discovery works.

## Protocol at a glance

- Raw TCP to the amplifier on port 8080, ASCII, commands terminated with `\r`.
- Control: `<1{zone}{CMD}{value}\r`, for example `<11VO15\r` sets zone 1 to volume 15.
- Status: `?10\r` returns one line per zone.
- Volume is 0-38 on the amplifier and 0-100% in the UI.

## Troubleshooting

- **No amplifiers found** - check the amplifier is powered on and on the same subnet. Try the manual IP entry.
- **Test connection fails** - confirm the IP address and that port 8080 is reachable. Check the device firewall.
- **Status shows Disconnected** - the app retries every second. Check that the amplifier is powered and on the same network.
- **Debug output** - the app writes diagnostics with `Debug.WriteLine`. Use the debugger output window in Visual Studio.

## Status

Early-stage personal project. Not published to any app store.
