using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using SoundavoRemote.Models;
using SoundavoRemote.Utils;

namespace SoundavoRemote.Services
{
    public class AppContext
    {
        public string? AmpIP { get; set; }
        public List<string> ZoneNames { get; set; } = new();
        public List<int> ZoneGains { get; set; } = new();
        public bool GainEnabled { get; set; } = true;
        public List<ZoneGroup> Groups { get; set; } = new();
    }

    public class AppContextService
    {
        public AppContext Current { get; set; } = new();

        public event EventHandler<AppContext> ContextUpdated;

        private readonly StorageService _storage;

        private bool ContextInitialized { get; set; }

        public AppContextService(StorageService storage)
        {
            _storage = storage;

            //prefill default data
            for(var i = 0; i < 6; i++)
            {
                Current.ZoneNames.Add($"Zone {i + 1}");
                Current.ZoneGains.Add(0);
            }

            //load data from storage
            Task.Run(async () =>
            {
                var context = await _storage.Get<AppContext>("appcontext");
                if(context != null)
                {
                    Current = context;
                    ContextUpdated?.Invoke(this, context);
                }
                ContextInitialized = true;
            });
        }

        public async Task WaitForInitialization()
        {
            if (ContextInitialized)
                return;

            //wait for the context 
            while(ContextInitialized == false)
            {
                await Task.Delay(10);
            }

            return;
        }

        public async Task Save()
        {
            await _storage.Set("appcontext", Current);
            Debug.WriteLine("AppContext Saved");
        }

        public void SetZoneName(int zoneNumber, string zoneName)
        {
            Current.ZoneNames[zoneNumber - 1] = zoneName;
            ContextUpdated?.Invoke(this, Current);
            _ = Save();
        }

        /// <summary>Amp steps to add to the zone's set volume right now: 0 while gain is turned off.</summary>
        public int GetZoneGain(int zoneNumber) => Current.GainEnabled ? GetSavedZoneGain(zoneNumber) : 0;

        /// <summary>The zone's gain setting (0 to VolumeUtils.MaxGain), kept while gain is turned off.</summary>
        public int GetSavedZoneGain(int zoneNumber)
        {
            var gains = Current.ZoneGains;
            return zoneNumber <= gains.Count ? Math.Clamp(gains[zoneNumber - 1], 0, VolumeUtils.MaxGain) : 0;
        }

        public void SetZoneGain(int zoneNumber, int gain)
        {
            var gains = Enumerable.Range(1, 6).Select(GetSavedZoneGain).ToList();
            gains[zoneNumber - 1] = gain;
            SetZoneGains(gains);
        }

        public void SetGainEnabled(bool enabled)
        {
            Current.GainEnabled = enabled;
            ContextUpdated?.Invoke(this, Current);
            _ = Save();
        }

        public void SetZoneGains(IEnumerable<int> gains)
        {
            //replaced rather than edited, because the amp worker reads it from another thread
            Current.ZoneGains = gains.Select(g => Math.Clamp(g, 0, VolumeUtils.MaxGain)).ToList();
            ContextUpdated?.Invoke(this, Current);
            _ = Save();
        }

        public void AddGroup(string name, IEnumerable<int> zones)
        {
            var id = Current.Groups.Select(g => g.Id).DefaultIfEmpty().Max() + 1;
            Current.Groups.Add(new ZoneGroup { Id = id, Name = name, Zones = zones.Order().ToList() });
            ContextUpdated?.Invoke(this, Current);
            _ = Save();
        }

        public void SetGroupZones(int groupId, IEnumerable<int> zones)
        {
            Current.Groups.First(g => g.Id == groupId).Zones = zones.Order().ToList();
            ContextUpdated?.Invoke(this, Current);
            _ = Save();
        }

        public void RemoveGroup(int groupId)
        {
            Current.Groups.RemoveAll(g => g.Id == groupId);
            ContextUpdated?.Invoke(this, Current);
            _ = Save();
        }

        public void SetAmpIp(string ip)
        {
            Current.AmpIP = ip;
            ContextUpdated?.Invoke(this, Current);
            _ = Save();
        }
    }
}