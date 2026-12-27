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
  - `GenericAmplifierControlService.cs` - the real amp client. Also defines `ZoneStatus` (parses the status line). One worker loop owns the sockets: sends queued commands, polls `?10` every second, reconnects, and reports `ConnectionState`. `Start()`/`Stop()` follow the app lifecycle.
  - `IAmplifierControlService.cs` - interface used by pages.
  - `MockedAmpControlService.cs` - offline mock (not registered).
  - `NetworkDiscoveryService.cs` - subnet ping + TCP scan for amps on port 8080.
  - `AppContextService.cs` - persisted app state (`AmpIP`, zone names, gains, groups).
  - `ZoneNameService.cs`, `SourceNamesService.cs` - custom labels.
  - `GainWizardService.cs` - "Set up by ear" on the gain page. Stores what was playing (`gainwizard_restore`), silences the zones, then restores on save or cancel. If it can't (app killed, amp offline), `Pages/Index.razor` offers to restore.
  - `ListeningSessionService.cs` - the one active listening session (`listening_session` in storage). Compares what its zones report with the session's volume and source, and ends it when they are all off.
  - `BackButtonService.cs` - lets an open `ControlSheet`, `Popup` or `GainWizard` take the Android back button; `Platforms/Android/MainActivity.cs` asks it before the web view.
  - `StorageService.cs` - wraps MAUI `SecureStorage` + Newtonsoft JSON.
  - `ZoneStatusCache.cs` - in-memory status. **Contains hard-coded fake zones**, see Known issues.
- `Utils/TcpPortConnection.cs` - socket wrapper (send `data + "\r"`, read the expected number of lines after the command's echo, strip `#`).
- `Utils/VolumeUtils.cs` - percent (0-100) <-> amp volume (0-38), and `ApplyGain`/`RemoveGain`.
- `Models/` - `AmpCommand` (+ `AmpCommandAction` enum), `DiscoveredAmplifier`, `ZoneGroup`, `ListeningSession`.
- `Pages/` - routes: `/` (Index, zone control), `/changeampconnection` (discovery + manual IP), `/Presets` (stub), `/GainSettings` (zone gains and the wizard), `/settings`, `/settings/zonenames`, `/settings/sourcenames`.
- `Components/` - `ZoneControl`, `TopControl` (shows `SessionControl` while a session is active, otherwise `AllControl`), `GroupControl`, `ControlCard` (the card those three share), `ZoneRow` (a zone to tick in their sheets), `Popup`, `ControlSheet` (fullscreen controls opened by tapping a card; sits at the top when it has a `Body`, otherwise at the bottom; shows the source cards while the source slider is held and raises `SourceSelected` once, on release), `SheetSlider`, `GainBar` (real volume under the slider), `ZoneGainControl`, `GainStepper`, `GainWizard`, `ConnectionStatus`, `NavItem`.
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
- Status: send `?10\r`. Response is `>` + zone lines. Index positions (0-based in code): zone `[2]`, power `[6]`, mute `[8]`, volume `[11..12]`, treble `[13..14]`, bass `[15..16]`, balance `[17..18]`, source `[19..20]`, keypad `[22]`. Bass and treble are stored as `value - 7` for display (-7..+7 dB), and balance as `value - 10` (-10 left..+10 right).
- Volume: the amp uses 0-38 raw. The UI uses 0-100%. Convert with `VolumeUtils` (`PercentToVolume`, `VolumeToPercent`). Do not hand-roll the math.
- Gain: each zone has a gain of 0 to +10 amp steps, stored in `AppContext.ZoneGains`. Output is `min(38, set + gain)`, and 0 stays 0. It only goes up, so the loudest zone stays at 0 and quiet levels stay matched. Only `GenericAmplifierControlService` applies it. `ZoneStatus.Volume` is the amp's real volume; `SetVolume`/`VolumnPercent` is what the user set, which the amp doesn't know. A poll changes `SetVolume` only when the amp's volume moved on its own (keypad or another app). `AppContext.GainEnabled` is the on/off toggle on the gain page: use `GetZoneGain` for the gain in effect and `GetSavedZoneGain` for the setting. `AmpCommandAction.OutputVolume` bypasses gain, for the wizard.
- All, groups and sessions: All only controls zones that are on and can't turn zones on, so it never starts one nobody asked for (zone 4 is outside). A group is a saved set of zones with no state of its own. There is one listening session at a time; its zones are locked on the home page and groups skip them. A session is out of sync when its zones that are on differ in set volume or source. Zones turned off, and bass, treble and balance, don't count.
- Expanded systems: controller = `(zone - 1) / 6`, local zone = `(zone - 1) % 6 + 1`. The code supports this in `GenericAmplifierControlService`, but the UI only connects to one port (8080) today.
- Responses end with `\r\n`. A `#` can appear in responses and is stripped in `TcpPortConnection`.
- There is a 50 ms sleep after every command and status query. Don't remove it casually; the amp drops commands sent too fast.
- A command isn't trusted until a status reply shows it. The worker loop keeps the requested value on screen and sends the command again, up to 6 times over about 4 seconds (`ConfirmCommands`), then the amp's own value wins. Balance is not checked.

## Conventions

- Keep the amp protocol in the service layer. Pages and components call `IAmplifierControlService` and never touch sockets.
- Queue, dedupe and send through `GenericAmplifierControlService.Request(...)`. Don't add parallel send paths.
- Persisted state goes through `StorageService` / `AppContextService`. Don't write files directly.
- Use `Debug.WriteLine` for diagnostics, matching the existing code.
- Use `async`/`await` for storage and discovery work. Don't block the UI thread. Only the service's worker loop touches sockets; `GetStatus()` returns the cache.
- Keep the MudBlazor component style used in `Pages/ChangeAmpConnection.razor` and `Components/` for new UI.

- Keep `SafeAreaEdges="Container"` on `MainPage.xaml`. Without it, .NET 10 draws the page behind the Android status and navigation bars.
- Emulator: with 1.5 GB of RAM the Pixel 5 AVD stayed on the splash screen for minutes. It started normally with `-memory 4096`.

## Known issues (verified by reading the code)

These are current behaviour, not design. Check before assuming a feature works.

1. **Placeholder data.** `ZoneStatusCache` still has six hard-coded zones. The service replaces them with the last stored status on `Start()`, so they only show on a first run before the first poll.
2. **`Request()` throws for unsupported actions.** `Mute` is not wired and hits `default: throw new NotImplementedException` synchronously on the caller's thread.
3. **Commands are dropped while disconnected.** `Request()` does not queue them, so they are not replayed on reconnect; the controls snap back.
4. **Custom zone names are overwritten.** `GetStatus()` renames every zone to `Zone{n}`, so names from `ZoneNameService` don't reach the status model.
5. **Gain is untested on hardware.** It was checked against a fake amp only. Gains are stored per phone. Changing the gain of a zone that is off takes effect when the app next sets its volume, not when a keypad turns it on.
6. **`TcpPortConnection.IsConnected` is unreliable.** It can stay true after the peer drops. The service ignores it and treats a short status reply as a lost connection.
7. **Discovery is /24-only and broad.** `IsPrivateNetwork` matches every `172.*` address, not only 172.16-31. Any non-/24 mask is treated as /24. It pings then TCP-probes 254 hosts per subnet.
8. **Port is hard-coded.** `Pages/Index.razor` calls `SetAddress(ip, 8080)`. Discovery and manual connection also assume 8080.
9. **Docs overstate some features.** `TECHNICAL_DOCUMENTATION.md` mentions rate-limiting volume changes, "secure local storage" as a guarantee, and fallback cache behaviour. Only the 50 ms sleep, the command resend and `SecureStorage` exist in code.
10. **Template leftovers.** `Data/WeatherForecastService.cs`, `Shared/SurveyPrompt.razor` and the Weather page are unused scaffolding.
11. **Balance status is unconfirmed on hardware.** Positions `[17..18]` are inferred from the sample replies (all `10`, center). If a real amp doesn't report balance there, the slider will jump back after the next poll.
12. **Zone-to-controller routing is untested.** The multi-controller code path has not been exercised against hardware.
13. **Sessions and groups are per phone.** Sessions have been used on the owner's amp; how well resending works was only measured on a fake one. The amp doesn't know about sessions, so another phone doesn't show its zones as locked, and its changes look like keypad changes.

## Working agreements for this repo

- Don't commit `bin/`, `obj/`, `.vs/`, `*.user`, or anything with credentials. The repo is under git, on `main`.
- Fix protocol bugs in `GenericAmplifierControlService` / `ZoneStatus` / `TcpPortConnection`, and update `SERIAL_PROTOCOL_REFERENCE.md` in the same change.
- When you change a documented behaviour, update the matching design doc, or note in the doc that it is aspirational.
- The owner is working with the amp on their home network. Be careful with commands that change amp state (power, source, volume) in any test code: use a single zone and restore it afterward.
