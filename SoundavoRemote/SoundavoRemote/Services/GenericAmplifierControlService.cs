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
        private TcpPortConnection[] _conns { get; set; }
        private string IpAddress { get; set; }
        private int[] TcpPorts { get; set; }
        private bool HasOpenConnection => (_conns != null && _conns.Length > 0 && _conns[0].IsConnected);
        private readonly ZoneStatusCache ZoneStatusCache;
        private readonly object _lock = new object();
        private readonly StorageService _storage;

        public GenericAmplifierControlService(ZoneStatusCache zoneStatusCache, StorageService storage)
        {
            ZoneStatusCache = zoneStatusCache;
            _storage = storage;
        }

        #region IAmplifierControlService Logic

        public event EventHandler<ZoneStatus> ZoneUpdated;
        public void RaiseZoneUpdated(object sender, ZoneStatus zoneStatus)
        {
            ZoneUpdated?.Invoke(sender, zoneStatus);
        }

        private List<AmpCommand> QueuedCommands { get; set; } = new List<AmpCommand>();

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
            foreach (var command in commands)
            {
                //remove existing commands matching this
                foreach (var cmd in QueuedCommands.ToList())
                {
                    if (cmd.Action == command.Action && cmd.ZoneNumber == command.ZoneNumber)
                        QueuedCommands.Remove(cmd);
                }
                //add command
                QueuedCommands.Add(command);
            }

            //kick off command handle
            HandleCommands();
        }

        private void HandleCommands()
        {
            //first let's fire off change events for the UI to react to right away
            foreach (var cmd in QueuedCommands.ToList())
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
                        zone.Volume = VolumeUtils.PercentToVolume(cmd.Value);
                        break;
                    case AmpCommandAction.Source:
                        zone.SelectedSource = cmd.Value;
                        break;
                    default: throw new NotImplementedException($"{cmd.Action} is not supported."); break;
                }
                ZoneUpdated?.Invoke(this, zone);
            }

            //set storage with zone status
            Task.Run(async () =>
            {
                //todo refactor this to not use the cache anymore
                await _storage.SetStatus(ZoneStatusCache.ZoneStatuses);
            });

            //run commands on a different thread to prevent lagging the UI
            Task.Run(() =>
            {
                lock (_lock)
                {
                    if (HasOpenConnection == false || QueuedCommands.Any() == false) return;
                    foreach (var cmd in QueuedCommands.ToList())
                    {
                        var zone = ZoneStatusCache.ZoneStatuses.First(z => z.ZoneNumber == cmd.ZoneNumber);
                        switch (cmd.Action)
                        {
                            case AmpCommandAction.PowerOn:
                                SetPowerOn(cmd.ZoneNumber);
                                break;
                            case AmpCommandAction.PowerOff:
                                SetPowerOff(cmd.ZoneNumber);
                                break;
                            case AmpCommandAction.Volumn:
                                SetVolume(VolumeUtils.PercentToVolume(cmd.Value), cmd.ZoneNumber);
                                break;
                            case AmpCommandAction.Source:
                                SetSource(cmd.Value, cmd.ZoneNumber);
                                break;
                            default: throw new NotImplementedException($"{cmd.Action} is not supported."); break;
                        }
                        QueuedCommands.Remove(cmd);
                    }
                }
            });
        }

        #endregion

        public async Task OpenConnection()
        {
            var stats = await Task.Run<List<ZoneStatus>>(() => {
                _conns = new TcpPortConnection[TcpPorts.Length];
                for (var i = 0; i < TcpPorts.Length; i++)
                {
                    _conns[i] = new TcpPortConnection(IpAddress, TcpPorts[i]);
                    _conns[i].OpenConnection();
                }

                HandleCommands();

                return GetStatus();
            });

            //let all the zones know they have been updated
            foreach (var status in stats)
                RaiseZoneUpdated(this, status);

            //
            await _storage.SetStatus(stats);

            Debug.WriteLine("Amp Connection Opened");
        }

        public void SetAddress(string ipAddress, params int[] tcpPorts)
        {
            IpAddress= ipAddress;
            TcpPorts= tcpPorts;
        }

        public List<ZoneStatus> GetStatus()
        {
            if (HasOpenConnection == false)
                return ZoneStatusCache.ZoneStatuses;

            var result = new List<ZoneStatus>();

            foreach (var conn in _conns)
            {
                var res = conn.WriteData("?10", 6);
                var lines = res.Split(new[] { "\r\n" }, StringSplitOptions.None);
                result.AddRange(lines.Skip(1).Take(6).Select(line => new ZoneStatus(line)));
            }

            //TODO: Clean this up later, but some quick-and-dirty to clean-up zone names...
            for (var i = 0; i < result.Count; i++)
                result[i].Name = $"Zone{i + 1}";

            ZoneStatusCache.SetStatuses(result);
            _ = _storage.SetStatus(result);
            return result;
        }

        public virtual void Dispose()
        {
            foreach (var tcpPortConnection in _conns)
                tcpPortConnection.Dispose();
        }

        public void SetPowerOn(string zone)
        {
            SetPowerOn(ParseZone(zone));
        }

        public void SetPowerOn(params int[] zones)
        {
            foreach (var zone in zones)
                _conns[GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}PR01");
        }

        public void SetPowerOff(string zone)
        {
            SetPowerOff(ParseZone(zone));
        }

        public void SetPowerOff(params int[] zones)
        {
            foreach (var zone in zones)
                _conns[GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}PR00");
        }

        public void SetMute(bool mute, string zone)
        {
            SetMute(mute, ParseZone(zone));
        }

        public void SetMute(bool mute, params int[] zones)
        {
            foreach (var zone in zones)
                _conns[GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}MU0" + (mute ? "1" : "0"));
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
                _conns[GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}VO{volumeStr}");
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
                _conns[GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}CH{sourceStr}");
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
                _conns[GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}BL{balanceStr}");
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
                _conns[GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}BS{balanceStr}");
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
                _conns[GetControllerByZone(zone)].WriteData($"<1{GetZoneForController(zone)}TR{balanceStr}");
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
        public string Name { get; set; }
        public int ZoneNumber { get; set; }
        public bool PowerOn { get; set; }
        public bool Muted { get; set; }
        public bool KeypadConnected { get; set; }
        public int SelectedSource { get; set; }
        public int Volume { get; set; }
        public int VolumnPercent => VolumeUtils.VolumeToPercent(Volume);
        public int Bass { get; set; }
        public int Treble { get; set; }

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
            Bass = int.Parse(data.Substring(15, 2)) - 7;
            Treble = int.Parse(data.Substring(13, 2)) - 7;
        }

		public override string ToString()
		{
            return $"Zone: #{ZoneNumber}, Power {PowerOn} Vol {Volume} Source {SelectedSource}";
		}
	}

}
