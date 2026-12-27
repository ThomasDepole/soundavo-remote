using MudBlazor;
using SoundavoRemote.Models;
using SoundavoRemote.Utils;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;

namespace SoundavoRemote.Services
{
    public class GenericAmplifierControlService : IAmplifierControlService
    {
        private const int PollIntervalMs = 1000;
        private const int ConnectTimeoutMs = 2000;
        private const int ConfirmIntervalMs = 300;
        private const int MaxSends = 6;

        //owned by the worker loop; nothing else should touch the sockets
        private TcpPortConnection[]? _conns;
        private string IpAddress { get; set; }
        private int[] TcpPorts { get; set; }
        private readonly ZoneStatusCache ZoneStatusCache;
        private readonly object _lock = new object();
        private readonly SemaphoreSlim _wake = new SemaphoreSlim(0, 1);
        private CancellationTokenSource? _cts;
        private Task _worker = Task.CompletedTask;
        private int _revision; //bumped on every request so an older poll result can't undo it
        //sent, but not yet seen in a status reply; only the worker loop uses it
        private readonly List<SentCommand> _unconfirmed = new();
        private volatile bool _publishAll;
        private bool _seeded;
        private readonly StorageService _storage;
        private readonly AppContextService _context;

        public GenericAmplifierControlService(ZoneStatusCache zoneStatusCache, StorageService storage, AppContextService context)
        {
            _context = context;
            ZoneStatusCache = zoneStatusCache;
            _storage = storage;
        }

        #region IAmplifierControlService Logic

        public event EventHandler<ZoneStatus> ZoneUpdated;
        public void RaiseZoneUpdated(object sender, ZoneStatus zoneStatus)
        {
            ZoneUpdated?.Invoke(sender, zoneStatus);
        }

        public ConnectionState ConnectionState { get; private set; } = ConnectionState.Connecting;
        public event EventHandler<ConnectionState>? ConnectionStateChanged;

        private List<AmpCommand> QueuedCommands { get; } = new List<AmpCommand>();

        public void Request(int ZoneNumber, AmpCommandAction action, int value = 0)
        {
            Request(new List<AmpCommand>(){
                new AmpCommand
                {
                    ZoneNumber = ZoneNumber,
                    Action = action,
                    Value = value
                }
            });
        }

        public void Request(List<AmpCommand> commands)
        {
            //Don't hold commands while offline: replaying them later would change the amp unexpectedly.
            //Push the cached values back so the controls snap back.
            if (ConnectionState != ConnectionState.Connected)
            {
                //Dispatch (not BeginInvokeOnMainThread) so this runs after the control has rendered
                //the new value; otherwise Blazor sees no change and the switch stays flipped.
                Application.Current?.Dispatcher.Dispatch(() =>
                {
                    foreach (var zone in ZoneStatusCache.ZoneStatuses.Where(z => commands.Any(c => c.ZoneNumber == z.ZoneNumber)))
                        ZoneUpdated?.Invoke(this, zone);
                });
                return;
            }

            //first let's fire off change events for the UI to react to right away
            foreach (var cmd in commands)
            {
                var zone = ZoneStatusCache.ZoneStatuses.First(z => z.ZoneNumber == cmd.ZoneNumber);
                switch (cmd.Action)
                {
                    case AmpCommandAction.PowerOn:
                        zone.PowerOn = true;
                        break;
                    case AmpCommandAction.PowerOff:
                        zone.PowerOn = false;
                        break;
                    case AmpCommandAction.Volumn:
                        zone.SetVolume = VolumeUtils.PercentToVolume(cmd.Value);
                        zone.Volume = VolumeUtils.ApplyGain(zone.SetVolume.Value, _context.GetZoneGain(zone.ZoneNumber));
                        break;
                    case AmpCommandAction.OutputVolume:
                        zone.SetVolume = VolumeUtils.RemoveGain(cmd.Value, _context.GetZoneGain(zone.ZoneNumber));
                        zone.Volume = cmd.Value;
                        break;
                    case AmpCommandAction.Source:
                        zone.SelectedSource = cmd.Value;
                        break;
                    case AmpCommandAction.Bass:
                        zone.Bass = cmd.Value;
                        break;
                    case AmpCommandAction.Treble:
                        zone.Treble = cmd.Value;
                        break;
                    case AmpCommandAction.Balance:
                        zone.Balance = cmd.Value;
                        break;
                    default: throw new NotImplementedException($"{cmd.Action} is not supported.");
                }
                ZoneUpdated?.Invoke(this, zone);
            }

            _ = _storage.SetStatus(ZoneStatusCache.ZoneStatuses);

            lock (_lock)
            {
                _revision++;
                foreach (var command in commands)
                {
                    //remove existing commands matching this
                    QueuedCommands.RemoveAll(c => SameSetting(c, command));
                    QueuedCommands.Add(command);
                }
                if (_wake.CurrentCount == 0)
                    _wake.Release();
            }
        }

        #endregion

        #region Connection

        public void SetAddress(string ipAddress, params int[] tcpPorts)
        {
            if (ipAddress == IpAddress && TcpPorts != null && tcpPorts.SequenceEqual(TcpPorts))
                return;

            var wasRunning = _cts != null;
            Stop();
            IpAddress = ipAddress;
            TcpPorts = tcpPorts;
            if (wasRunning)
                Start();
        }

        /// <summary>Connects, then polls and reconnects until Stop is called. Safe to call repeatedly.</summary>
        public void Start()
        {
            if (_cts != null || IpAddress == null)
                return;

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            var previous = _worker;
            _worker = Task.Run(async () =>
            {
                await previous; //only one loop may own the sockets
                await SeedCacheAsync();
                await RunAsync(token);
            });
        }

        public void Stop()
        {
            _cts?.Cancel();
            _cts = null;
            lock (_lock)
                QueuedCommands.Clear();
            SetState(ConnectionState.Connecting);
        }

        //until the first poll answers, show the last known values rather than the placeholder ones
        private async Task SeedCacheAsync()
        {
            if (_seeded)
                return;

            _seeded = true;
            var stored = await _storage.GetStatus();
            if (stored?.Count >= 6)
            {
                ZoneStatusCache.SetStatuses(stored);
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    foreach (var zone in ZoneStatusCache.ZoneStatuses)
                        ZoneUpdated?.Invoke(this, zone);
                });
            }
        }

        private async Task RunAsync(CancellationToken token)
        {
            var failures = 0;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        if (_conns == null)
                            Connect();

                        //read first, so a request that arrives while sending discards this poll
                        var revision = Volatile.Read(ref _revision);
                        SendQueuedCommands(token);
                        var statuses = ReadStatus();
                        ConfirmCommands(statuses);
                        failures = 0;
                        Publish(statuses, revision, token);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"Amp connection error: {ex.Message}");
                        CloseConnections();

                        //one miss gets an immediate silent retry; after that report it
                        if (++failures == 1)
                            continue;

                        lock (_lock)
                            QueuedCommands.Clear();
                        _unconfirmed.Clear();
                        MainThread.BeginInvokeOnMainThread(() =>
                        {
                            if (!token.IsCancellationRequested)
                                SetState(ConnectionState.Disconnected);
                        });
                    }

                    await _wake.WaitAsync(_unconfirmed.Count > 0 ? ConfirmIntervalMs : PollIntervalMs, token);
                }
            }
            catch (OperationCanceledException)
            {
                //Stop was called
            }
            finally
            {
                //a command waiting to be sent again must not go out when the app is opened later
                lock (_lock)
                    QueuedCommands.Clear();
                _unconfirmed.Clear();
                CloseConnections();
            }
        }

        private void Connect()
        {
            _conns = new TcpPortConnection[TcpPorts.Length];
            for (var i = 0; i < TcpPorts.Length; i++)
            {
                _conns[i] = new TcpPortConnection(IpAddress, TcpPorts[i], ConnectTimeoutMs);
                _conns[i].OpenConnection();
            }
            _publishAll = true;
        }

        private void CloseConnections()
        {
            if (_conns == null)
                return;

            foreach (var conn in _conns)
                conn?.Dispose();
            _conns = null;
        }

        private void SendQueuedCommands(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                AmpCommand cmd;
                lock (_lock)
                {
                    if (QueuedCommands.Count == 0)
                        return;
                    cmd = QueuedCommands[0];
                    QueuedCommands.RemoveAt(0);
                }

                //noted before sending, so it is sent again if the connection drops here
                var sends = _unconfirmed.FirstOrDefault(s => s.Command == cmd)?.Sends ?? 0;
                _unconfirmed.RemoveAll(s => SameSetting(s.Command, cmd));
                _unconfirmed.Add(new SentCommand(cmd, sends + 1));

                switch (cmd.Action)
                {
                    case AmpCommandAction.PowerOn:
                        SetPowerOn(cmd.ZoneNumber);
                        break;
                    case AmpCommandAction.PowerOff:
                        SetPowerOff(cmd.ZoneNumber);
                        break;
                    case AmpCommandAction.Volumn:
                        SetVolume(VolumeUtils.ApplyGain(VolumeUtils.PercentToVolume(cmd.Value), _context.GetZoneGain(cmd.ZoneNumber)), cmd.ZoneNumber);
                        break;
                    case AmpCommandAction.OutputVolume:
                        SetVolume(cmd.Value, cmd.ZoneNumber);
                        break;
                    case AmpCommandAction.Source:
                        SetSource(cmd.Value, cmd.ZoneNumber);
                        break;
                    case AmpCommandAction.Bass:
                        SetBass(cmd.Value + ZoneStatus.ToneOffset, cmd.ZoneNumber);
                        break;
                    case AmpCommandAction.Treble:
                        SetTreble(cmd.Value + ZoneStatus.ToneOffset, cmd.ZoneNumber);
                        break;
                    case AmpCommandAction.Balance:
                        SetBalance(cmd.Value + ZoneStatus.BalanceOffset, cmd.ZoneNumber);
                        break;
                }
            }
        }

        private static bool SameSetting(AmpCommand a, AmpCommand b)
        {
            static AmpCommandAction Setting(AmpCommandAction action) => action switch
            {
                AmpCommandAction.PowerOff => AmpCommandAction.PowerOn,
                AmpCommandAction.OutputVolume => AmpCommandAction.Volumn,
                _ => action
            };
            return a.ZoneNumber == b.ZoneNumber && Setting(a.Action) == Setting(b.Action);
        }

        //The amp can miss a command, or take a moment to report it (turning a zone on above all). Until a
        //reply shows it, send it again and keep the requested value, so the old one doesn't flash back.
        //After MaxSends the amp's own value wins.
        private void ConfirmCommands(List<ZoneStatus> statuses)
        {
            foreach (var sent in _unconfirmed.ToList())
            {
                var zone = statuses.FirstOrDefault(z => z.ZoneNumber == sent.Command.ZoneNumber);
                if (zone == null || Applied(sent.Command, zone) || sent.Sends >= MaxSends)
                {
                    _unconfirmed.Remove(sent);
                    continue;
                }

                Debug.WriteLine($"Amp hasn't applied {sent.Command.Action} for zone {zone.ZoneNumber} (sent {sent.Sends}x)");
                lock (_lock)
                {
                    //a newer request for the same setting replaces this one
                    if (QueuedCommands.Any(c => SameSetting(c, sent.Command)))
                        _unconfirmed.Remove(sent);
                    else
                        QueuedCommands.Add(sent.Command);
                }
                ApplyTo(zone, sent.Command);
            }
        }

        private int OutputOf(AmpCommand cmd) => cmd.Action == AmpCommandAction.OutputVolume
            ? cmd.Value
            : VolumeUtils.ApplyGain(VolumeUtils.PercentToVolume(cmd.Value), _context.GetZoneGain(cmd.ZoneNumber));

        private bool Applied(AmpCommand cmd, ZoneStatus zone) => cmd.Action switch
        {
            AmpCommandAction.PowerOn => zone.PowerOn,
            AmpCommandAction.PowerOff => !zone.PowerOn,
            AmpCommandAction.Volumn or AmpCommandAction.OutputVolume => zone.Volume == OutputOf(cmd),
            AmpCommandAction.Source => zone.SelectedSource == cmd.Value,
            AmpCommandAction.Bass => zone.Bass == cmd.Value,
            AmpCommandAction.Treble => zone.Treble == cmd.Value,
            //not known to be reported by every amp, see SERIAL_PROTOCOL_REFERENCE.md
            _ => true
        };

        private void ApplyTo(ZoneStatus zone, AmpCommand cmd)
        {
            switch (cmd.Action)
            {
                case AmpCommandAction.PowerOn:
                    zone.PowerOn = true;
                    break;
                case AmpCommandAction.PowerOff:
                    zone.PowerOn = false;
                    break;
                case AmpCommandAction.Volumn:
                case AmpCommandAction.OutputVolume:
                    zone.Volume = OutputOf(cmd);
                    break;
                case AmpCommandAction.Source:
                    zone.SelectedSource = cmd.Value;
                    break;
                case AmpCommandAction.Bass:
                    zone.Bass = cmd.Value;
                    break;
                case AmpCommandAction.Treble:
                    zone.Treble = cmd.Value;
                    break;
            }
        }

        //lines from two replies can run together, so only accept a complete one
        private static readonly System.Text.RegularExpressions.Regex StatusLine = new(@"^>1[1-6]\d{20}$");

        private sealed record SentCommand(AmpCommand Command, int Sends);

        private List<ZoneStatus> ReadStatus()
        {
            var result = new List<ZoneStatus>();

            foreach (var conn in _conns!)
            {
                var lines = conn.WriteData("?10", 6)
                    .Split('\n')
                    .Select(line => line.Trim())
                    .Where(line => StatusLine.IsMatch(line))
                    .Select(line => new ZoneStatus(line))
                    .GroupBy(zone => zone.ZoneNumber)
                    .Select(zone => zone.Last())
                    .OrderBy(zone => zone.ZoneNumber)
                    .ToList();

                //a dead socket shows up here as a short or empty reply
                if (lines.Count < 6)
                    throw new IOException($"Incomplete status reply ({lines.Count} of 6 zones).");

                result.AddRange(lines);
            }

            //TODO: Clean this up later, but some quick-and-dirty to clean-up zone names...
            for (var i = 0; i < result.Count; i++)
                result[i].Name = $"Zone{i + 1}";

            return result;
        }

        private void Publish(List<ZoneStatus> statuses, int revision, CancellationToken token)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (token.IsCancellationRequested)
                    return;

                SetState(ConnectionState.Connected);

                //the user changed something while this poll was in flight; the next one will be current
                if (revision != _revision)
                    return;

                var publishAll = _publishAll;
                _publishAll = false;

                var current = ZoneStatusCache.ZoneStatuses;
                foreach (var status in statuses)
                    status.SetVolume = FindSetVolume(status, current.FirstOrDefault(c => c.ZoneNumber == status.ZoneNumber));

                var changed = statuses
                    .Where(s => publishAll || !s.SameAs(current.FirstOrDefault(c => c.ZoneNumber == s.ZoneNumber)))
                    .ToList();
                if (changed.Count == 0)
                    return;

                ZoneStatusCache.SetStatuses(statuses);
                _ = _storage.SetStatus(statuses);
                foreach (var status in changed)
                    ZoneUpdated?.Invoke(this, status);
            });
        }

        //The amp only reports its output, which includes the gain. Keep the volume the user set
        //unless the output moved on its own, which means a keypad or another app changed it.
        private int FindSetVolume(ZoneStatus polled, ZoneStatus? known)
        {
            var gain = _context.GetZoneGain(polled.ZoneNumber);
            if (known?.SetVolume is int setVolume
                && (polled.Volume == known.Volume || polled.Volume == VolumeUtils.ApplyGain(setVolume, gain)))
                return setVolume;

            return VolumeUtils.RemoveGain(polled.Volume, gain);
        }

        private void SetState(ConnectionState state)
        {
            if (ConnectionState == state)
                return;

            ConnectionState = state;
            ConnectionStateChanged?.Invoke(this, state);
        }

        #endregion

        public List<ZoneStatus> GetStatus()
        {
            //kept current by the polling loop, so callers never block on the network
            return ZoneStatusCache.ZoneStatuses;
        }

        public virtual void Dispose()
        {
            Stop();
        }

        public void SetPowerOn(string zone)
        {
            SetPowerOn(ParseZone(zone));
        }

        public void SetPowerOn(params int[] zones)
        {
            foreach (var zone in zones)
                _conns![GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}PR01");
        }

        public void SetPowerOff(string zone)
        {
            SetPowerOff(ParseZone(zone));
        }

        public void SetPowerOff(params int[] zones)
        {
            foreach (var zone in zones)
                _conns![GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}PR00");
        }

        public void SetMute(bool mute, string zone)
        {
            SetMute(mute, ParseZone(zone));
        }

        public void SetMute(bool mute, params int[] zones)
        {
            foreach (var zone in zones)
                _conns![GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}MU0" + (mute ? "1" : "0"));
        }

        public void SetVolume(int volume, string zone)
        {
            SetVolume(volume, ParseZone(zone));
        }

        public void SetVolume(int volume, params int[] zones)
        {
            if (volume < 0 || volume > 38)
                throw new ArgumentOutOfRangeException(nameof(volume), "The volume must be between 0 and 38.");

            var volumeStr = volume.ToString("D2");
            foreach (var zone in zones)
                _conns![GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}VO{volumeStr}");
        }

        public void SetSource(int source, string zone)
        {
            SetSource(source, ParseZone(zone));
        }

        public void SetSource(int source, params int[] zones)
        {
            if (source < 1 || source > 6)
                throw new ArgumentOutOfRangeException(nameof(source), "The source must be between 1 and 6.");

            var sourceStr = source.ToString("D2");
            foreach (var zone in zones)
                _conns![GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}CH{sourceStr}");
        }

        public void SetBalance(int balance, string zone)
        {
            SetBalance(balance, ParseZone(zone));
        }

        public void SetBalance(int balance, params int[] zones)
        {
            if (balance < 0 || balance > 20)
                throw new ArgumentOutOfRangeException(nameof(balance), "The balance must be between 0 and 20. (0-9 is Left, 10 is Center, and 11-20 is Right)");

            var balanceStr = balance.ToString("D2");
            foreach (var zone in zones)
                _conns![GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}BL{balanceStr}");
        }

        public void SetBass(int bass, string zone)
        {
            SetBass(bass, ParseZone(zone));
        }

        public void SetBass(int bass, params int[] zones)
        {
            if (bass < 0 || bass > 14)
                throw new ArgumentOutOfRangeException(nameof(bass), "The bass must be between 0 and 14. (0-6 is Decrease, 7 is Flat, and 8-14 is Increase)");

            var balanceStr = bass.ToString("D2");
            foreach (var zone in zones)
                _conns![GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}BS{balanceStr}");
        }

        public void SetTreble(int treble, string zone)
        {
            SetTreble(treble, ParseZone(zone));
        }

        public void SetTreble(int treble, params int[] zones)
        {
            if (treble < 0 || treble > 14)
                throw new ArgumentOutOfRangeException(nameof(treble), "The treble must be between 0 and 14. (0-6 is Decrease, 7 is Flat, and 8-14 is Increase)");

            var balanceStr = treble.ToString("D2");
            foreach (var zone in zones)
                _conns![GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}TR{balanceStr}");
        }

        private int ParseZone(string zone)
        {
            return int.Parse(zone.Substring(4));
        }

        private int GetControllerByZone(int zone)
        {
            return (zone - 1) / 6;
        }

        private int GetZoneForController(int zone)
        {
            return ((zone - 1) % 6) + 1;
        }
    }

    public class ZoneStatus
    {
        //the amp sends these unsigned; the app works with 0 as flat/center
        public const int ToneOffset = 7;
        public const int BalanceOffset = 10;

        public string Name { get; set; }
        public int ZoneNumber { get; set; }
        public bool PowerOn { get; set; }
        public bool Muted { get; set; }
        public bool KeypadConnected { get; set; }
        public int SelectedSource { get; set; }
        /// <summary>What the amp is really set to (0-38), including the zone's gain.</summary>
        public int Volume { get; set; }
        /// <summary>What the user set (0-38), before gain. The amp doesn't know this value.</summary>
        public int? SetVolume { get; set; }
        /// <summary>The set volume for the sliders, not the output.</summary>
        public int VolumnPercent => VolumeUtils.VolumeToPercent(SetVolume ?? Volume);
        public int Bass { get; set; }
        public int Treble { get; set; }
        /// <summary>-10 (left) to 10 (right)</summary>
        public int Balance { get; set; }

        public ZoneStatus() { }
        public ZoneStatus(string data)
        {
            Name = "Zone" + data.Substring(2, 1);
            ZoneNumber = int.Parse(data.Substring(2, 1));
            PowerOn = data.Substring(6, 1) == "1";
            Muted = data.Substring(8, 1) == "1";
            KeypadConnected = data.Substring(22, 1) == "1";
            SelectedSource = int.Parse(data.Substring(19, 2));
            Volume = int.Parse(data.Substring(11, 2));
            Bass = int.Parse(data.Substring(15, 2)) - ToneOffset;
            Treble = int.Parse(data.Substring(13, 2)) - ToneOffset;
            Balance = int.Parse(data.Substring(17, 2)) - BalanceOffset;
        }

        public bool SameAs(ZoneStatus? other) =>
            other != null
            && PowerOn == other.PowerOn
            && Muted == other.Muted
            && KeypadConnected == other.KeypadConnected
            && SelectedSource == other.SelectedSource
            && Volume == other.Volume
            && SetVolume == other.SetVolume
            && Bass == other.Bass
            && Treble == other.Treble
            && Balance == other.Balance;

		public override string ToString()
		{
            return $"Zone: #{ZoneNumber}, Power {PowerOn} Vol {Volume} Source {SelectedSource}";
		}
	}

}
