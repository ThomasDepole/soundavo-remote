using SoundavoRemote.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SoundavoRemote.Models
{
    public class DiscoveredAmplifier
    {
        public string IpAddress { get; set; } = string.Empty;
        public int Port { get; set; } = 8080;
        public string DeviceName { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public int ZoneCount { get; set; } = 6;
        public DateTime LastSeen { get; set; } = DateTime.Now;
        public bool IsOnline { get; set; } = true;
        public TimeSpan ResponseTime { get; set; }
        public List<ZoneStatus> ZoneStatuses { get; set; } = new List<ZoneStatus>();

        public string DisplayName => !string.IsNullOrEmpty(DeviceName) ? DeviceName : $"Amplifier ({IpAddress})";
        public string ModelDescription => !string.IsNullOrEmpty(Model) ? Model : "6-Zone Amplifier";
        public string StatusDescription => IsOnline ? $"Online - {ZoneCount} zones" : "Offline";
    }

    public enum ConnectionState
    {
        Disconnected,
        Connecting,
        Connected
    }
}
