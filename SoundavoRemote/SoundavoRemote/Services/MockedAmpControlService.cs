using SoundavoRemote.Models;
using SoundavoRemote.Utils;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SoundavoRemote.Services
{
    public class MockedAmpControlService : IAmplifierControlService
    {
        private List<ZoneStatus> ZoneStatuses = new List<ZoneStatus>();
        private List<AmpCommand> QueuedCommands { get; set; } = new List<AmpCommand>();
        private bool HasOpenConnection { get; set; }

        public event EventHandler<ZoneStatus> ZoneUpdated;
        public void RaiseZoneUpdated(object sender, ZoneStatus zoneStatus)
        {
            ZoneUpdated?.Invoke(sender, zoneStatus);
        }

        #region Mock Zones

        public MockedAmpControlService() 
        {
            ZoneStatuses = new List<ZoneStatus> {
                new ZoneStatus
                {
                    ZoneNumber = 1,
                    Name = "Zone1",
                    PowerOn = true,
                    KeypadConnected = true,
                    Volume = 10,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 1,
                },
                new ZoneStatus
                {
                    ZoneNumber = 2,
                    Name = "Zone2",
                    PowerOn = true,
                    KeypadConnected = true,
                    Volume = 5,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 1,
                },
                new ZoneStatus
                {
                    ZoneNumber = 3,
                    Name = "Zone3",
                    PowerOn = false,
                    KeypadConnected = true,
                    Volume = 30,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 1,
                },
                new ZoneStatus
                {
                    ZoneNumber = 4,
                    Name = "Zone4",
                    PowerOn = true,
                    KeypadConnected = true,
                    Volume = 15,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 1,
                },
                new ZoneStatus
                {
                    ZoneNumber = 5,
                    Name = "Zone5",
                    PowerOn = true,
                    KeypadConnected = true,
                    Volume = 5,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 1,
                },
                new ZoneStatus
                {
                    ZoneNumber = 6,
                    Name = "Zone6",
                    PowerOn = false,
                    KeypadConnected = true,
                    Volume = 1,
                    Bass = 1,
                    Treble = 1,
                    SelectedSource = 3,
                }
            };
        }

        #endregion

        public List<ZoneStatus> GetStatus()
        {
            return ZoneStatuses;
        }

        public ConnectionState ConnectionState { get; private set; } = ConnectionState.Connecting;
        public event EventHandler<ConnectionState>? ConnectionStateChanged;

        public void Start()
        {
            HasOpenConnection = true;
            ConnectionState = ConnectionState.Connected;
            ConnectionStateChanged?.Invoke(this, ConnectionState);
            HandleCommands();
        }

        public void Stop()
        {
            HasOpenConnection = false;
        }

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
            foreach(var command in commands)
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
            if (HasOpenConnection == false || QueuedCommands.Any() == false) return;
            foreach (var cmd in QueuedCommands.ToList())
            {
                switch (cmd.Action)
                {
                    case AmpCommandAction.PowerOn:
                        GetZone(cmd.ZoneNumber).PowerOn = true;
                        break;
                    case AmpCommandAction.PowerOff:
                        GetZone(cmd.ZoneNumber).PowerOn = false;
                        break;
                    case AmpCommandAction.Volumn:
                        GetZone(cmd.ZoneNumber).Volume = VolumeUtils.PercentToVolume(cmd.Value);
                        break;
                    case AmpCommandAction.OutputVolume:
                        GetZone(cmd.ZoneNumber).Volume = cmd.Value;
                        break;
                    case AmpCommandAction.Source:
                        GetZone(cmd.ZoneNumber).SelectedSource = cmd.Value;
                        break;
                    case AmpCommandAction.Bass:
                        GetZone(cmd.ZoneNumber).Bass = cmd.Value;
                        break;
                    case AmpCommandAction.Treble:
                        GetZone(cmd.ZoneNumber).Treble = cmd.Value;
                        break;
                    case AmpCommandAction.Balance:
                        GetZone(cmd.ZoneNumber).Balance = cmd.Value;
                        break;
                    default: throw new NotImplementedException($"{cmd.Action} is not supported."); break;
                }

                QueuedCommands.Remove(cmd);
            }

            var debugString = "";
            /*
            foreach(var zone in ZoneStatuses)
            {
                debugString += $"-----------{zone.Name}------------ \n";
                debugString += $"  Power: {zone.PowerOn} \n";
                debugString += $"  Volumn: {zone.Volume} \n";
                debugString += $"  Source: {zone.SelectedSource} \n";
                debugString += "\n";
            }
            */
            foreach (var zone in ZoneStatuses)
            {
                debugString += $"-{zone.Name}--Source: {zone.SelectedSource}--Volumn: {zone.Volume}--Power:{zone.PowerOn} \n";
            }
            //Debug.WriteLine(debugString);
        }

        private ZoneStatus GetZone(int zoneNumber)
        {
            return ZoneStatuses[zoneNumber - 1];
        }

        public void SetAddress(string ipAddress, params int[] tcpPorts)
        {
            Debug.WriteLine($"Amp Address Set {ipAddress}");
        }
        public void Dispose()
        {
            Debug.WriteLine("Amp Service Dispose");
        }
    }
}
