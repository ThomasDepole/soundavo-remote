using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace SoundavoRemote.Services
{
    public class AppContext
    {
        public string? AmpIP { get; set; }
        public List<string> ZoneNames { get; set; } = new();
        public List<int> ZoneGains { get; set; } = new();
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

        public void SetZoneGain(int zoneNumber, int gain)
        {
            Current.ZoneGains[zoneNumber - 1] = gain;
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