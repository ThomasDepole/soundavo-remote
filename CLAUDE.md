# CLAUDE.md

Context for Claude Code working in this repo. Read this first, then `README.md`.

## What this is

SoundavoRemote is a .NET 10 MAUI Blazor Hybrid app that controls a 6-zone whole-home amplifier over TCP/IP (raw socket, port 8080). It replaces the manufacturer's app for amplifiers that share one serial protocol:

- Soundavo WS66i (primary target)
- Monoprice 6-Zone Home Audio Multizone Controller
- McLelland MAP-800HD

The app is a single MAUI project. UI is Razor components rendered in a `BlazorWebView`, styled with MudBlazor 6.10 and some custom CSS. The owner is developing this for their own amp, so there is no multi-tenant or store-release concern yet.

## Layout

The solution is `SoundavoRemote/SoundavoRemote.sln`. The project folder is `SoundavoRemote/SoundavoRemote/`; paths below are relative to it.

- `MauiProgram.cs` - DI registration. **Only** `GenericAmplifierControlService` is registered for `IAmplifierControlService`. The mock is commented out.
- `Services/`
  - `GenericAmplifierControlService.cs` - the real amp client. Also defines `ZoneStatus` (parses the status line). Command queue + background send.
  - `IAmplifierControlService.cs` - interface used by pages.
  - `MockedAmpControlService.cs` - offline mock (not registered).
  - `NetworkDiscoveryService.cs` - subnet ping + TCP scan for amps on port 8080.
  - `AppContextService.cs` - persisted app state (`AmpIP`, zone names, gains).
  - `ZoneNameService.cs`, `SourceNamesService.cs` - custom labels.
  - `StorageService.cs` - wraps MAUI `SecureStorage` + Newtonsoft JSON.
  - `ZoneStatusCache.cs` - in-memory status. **Contains hard-coded fake zones**, see Known issues.
- `Utils/TcpPortConnection.cs` - socket wrapper (send `data + "\r"`, read until expected line count, strip `#`).
- `Utils/VolumeUtils.cs` - percent (0-100) <-> amp volume (0-38).
- `Models/` - `AmpCommand` (+ `AmpCommandAction` enum), `DiscoveredAmplifier`.
- `Pages/` - routes: `/` (Index, zone control), `/changeampconnection` (discovery + manual IP), `/Presets` (stub), `/GainSettings` (stub-ish), `/settings`, `/settings/zonenames`, `/settings/sourcenames`.
- `Components/` - `ZoneControl`, `GroupedControl` (master controls), `ZoneGainControl`, `ConnectionStatus`, `NavItem`.
- `Shared/` - `MainLayout`, `BottomNav`, `SurveyPrompt` (template leftover).
- `Platforms/` - per-OS entry points and manifests (Android, iOS, MacCatalyst, Windows, Tizen).
- `Data/` - template leftovers (`WeatherForecastService`). Safe to delete if unused.
- `wwwroot/` - Bootstrap, open-iconic, app CSS. Vendored; do not hand-edit the minified/vendor files.
- `*.md` in the project folder - design docs. `SERIAL_PROTOCOL_REFERENCE.md` is the protocol source of truth; `TECHNICAL_DOCUMENTATION.md` and `NETWORK_DISCOVERY_IMPLEMENTATION.md` are partly aspirational (see Known issues).

Styles: several components have `.razor.css` plus `.razor.scss` and `.razor.min.css`. Edit the `.scss` (Web Compiler source) and the matching `.min.css` if it is compiled by hand. Check `compilerconfig.json` before assuming which one is generated.

## Build and run

- Requires the .NET 10 SDK and the MAUI workload (`dotnet workload install maui`).
- Targets: `net10.0-android`, `net10.0-ios`, `net10.0-maccatalyst`, plus `net10.0-windows10.0.19041.0` on Windows hosts.
- Android: `dotnet build SoundavoRemote/SoundavoRemote/SoundavoRemote.csproj -f net10.0-android`; add `-t:Run` to deploy to a running emulator or device. Android is the current priority.
- Tizen is commented out in the csproj.
- `bin/` and `obj/` are stale. The `obj/` folder contains `net6.0-windows` outputs even though the csproj targets net10.0. Treat them as build junk; don't read from them.
- No test project exists. Verify protocol changes by reasoning against `SERIAL_PROTOCOL_REFERENCE.md`, or by running the app against a real amp.

## Amplifier protocol essentials

Full detail is in `SERIAL_PROTOCOL_REFERENCE.md`. The rules that matter most:

- Control: `<1{zone}{CMD}{value}\r`. Zone digit: `1`-`6` for a single controller, `0` = all zones on that controller. Commands: `PR` (power 00/01), `MU` (mute 00/01), `VO` (volume 00-38), `CH` (source 01-06), `BS` (bass 00-14), `TR` (treble 00-14), `BL` (balance 00-20).
- Status: send `?10\r`. Response is `>` + zone lines. Index positions (0-based in code): zone `[2]`, power `[6]`, mute `[8]`, volume `[11..12]`, treble `[13..14]`, bass `[15..16]`, source `[19..20]`, keypad `[22]`. Bass and treble are stored as `value - 7` for display (-7..+7 dB).
- Volume: the amp uses 0-38 raw. The UI uses 0-100%. Convert with `VolumeUtils` (`PercentToVolume`, `VolumeToPercent`). Do not hand-roll the math.
- Expanded systems: controller = `(zone - 1) / 6`, local zone = `(zone - 1) % 6 + 1`. The code supports this in `GenericAmplifierControlService`, but the UI only connects to one port (8080) today.
- Responses end with `\r\n`. A `#` can appear in responses and is stripped in `TcpPortConnection`.
- Commands are sent with a 50 ms sleep when no response is expected. Don't remove it casually; the amp drops commands sent too fast.

## Conventions

- Keep the amp protocol in the service layer. Pages and components call `IAmplifierControlService` and never touch sockets.
- Queue, dedupe and send through `GenericAmplifierControlService.Request(...)`. Don't add parallel send paths.
- Persisted state goes through `StorageService` / `AppContextService`. Don't write files directly.
- Use `Debug.WriteLine` for diagnostics, matching the existing code.
- Use `async`/`await` for storage and discovery work. Don't block the UI thread (`TcpPortConnection.WriteData` is blocking, so run it off the UI thread).
- Keep the MudBlazor component style used in `Pages/ChangeAmpConnection.razor` and `Components/` for new UI.

- Keep `SafeAreaEdges="Container"` on `MainPage.xaml`. Without it, .NET 10 draws the page behind the Android status and navigation bars.
- Emulator: with 1.5 GB of RAM the Pixel 5 AVD stayed on the splash screen for minutes. It started normally with `-memory 4096`.

## Known issues (verified by reading the code)

These are current behaviour, not design. Check before assuming a feature works.

1. **Fake data shown before connection.** `ZoneStatusCache.GetStatuses()` returns six hard-coded zones (for example Zone 1 at volume 10, Zone 3 powered off). `GenericAmplifierControlService.GetStatus()` returns this cache when there's no connection, so the UI can show invented state.
2. **`Request()` throws for unsupported actions.** `HandleCommands` has no branch for `Mute`, `Bass` or `Treble`. It hits `default: throw new NotImplementedException` synchronously on the caller's thread. Only `PowerOn`, `PowerOff`, `Volumn` (sic) and `Source` are wired.
3. **`_conns` is null until `OpenConnection()` runs.** `SetPowerOn`, `SetVolume` and similar will throw `NullReferenceException` if called earlier.
4. **Custom zone names are overwritten.** `GetStatus()` renames every zone to `Zone{n}`, so names from `ZoneNameService` don't reach the status model.
5. **Gain feature is a stub.** `AppContext.ZoneGains` is stored, but `ZoneGainControl` displays `Status.Volume`. Gains are not applied to any command.
6. **Socket reuse after failure.** `TcpPortConnection` has no reconnect. `IsConnected` only reads `Socket.Connected`, which can stay true after the peer drops. A failed `Connect` leaves the same `Socket` object in place. Expect "stuck" connections after network hiccups.
7. **Discovery is /24-only and broad.** `IsPrivateNetwork` matches every `172.*` address, not only 172.16-31. Any non-/24 mask is treated as /24. It pings then TCP-probes 254 hosts per subnet.
8. **Port is hard-coded.** `Pages/Index.razor` calls `SetAddress(ip, 8080)`. Discovery and manual connection also assume 8080.
9. **Docs overstate some features.** `TECHNICAL_DOCUMENTATION.md` mentions rate-limiting volume changes, "secure local storage" as a guarantee, and fallback cache behaviour. Only the 50 ms sleep and `SecureStorage` exist in code.
10. **Template leftovers.** `Data/WeatherForecastService.cs`, `Shared/SurveyPrompt.razor` and the Weather page are unused scaffolding.
11. **Zone-to-controller routing is untested.** The multi-controller code path has not been exercised against hardware.

## Working agreements for this repo

- Don't commit `bin/`, `obj/`, `.vs/`, `*.user`, or anything with credentials. The repo is under git, on `main`.
- Fix protocol bugs in `GenericAmplifierControlService` / `ZoneStatus` / `TcpPortConnection`, and update `SERIAL_PROTOCOL_REFERENCE.md` in the same change.
- When you change a documented behaviour, update the matching design doc, or note in the doc that it is aspirational.
- The owner is working with the amp on their home network. Be careful with commands that change amp state (power, source, volume) in any test code: use a single zone and restore it afterward.
