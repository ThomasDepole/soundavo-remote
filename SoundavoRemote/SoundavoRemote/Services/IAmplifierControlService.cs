using SoundavoRemote.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SoundavoRemote.Services
{
    public interface IAmplifierControlService : IDisposable
    {
        void Request(List<AmpCommand> commands);
        void Request(int ZoneNumber, AmpCommandAction action, int value = 0);
        List<ZoneStatus> GetStatus();
        void SetAddress(string ipAddress, params int[] tcpPorts);
        void Start();
        void Stop();
        ConnectionState ConnectionState { get; }
        event EventHandler<ConnectionState> ConnectionStateChanged;
        event EventHandler<ZoneStatus> ZoneUpdated;
        void RaiseZoneUpdated(object sender, ZoneStatus zoneStatus);
    }
}