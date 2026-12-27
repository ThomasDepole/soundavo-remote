using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SoundavoRemote.Services
{
    public class ZoneNameService
    {
        public List<string> ZoneNames { get; private set;} 
        private readonly StorageService _storage;

        public ZoneNameService(StorageService storage) 
        {
            _storage = storage;
            
            // Default zone names
            ZoneNames = new List<string>
            {
                "No Zone", // intentionally adding this to it's easier to grab by zone number
                "Zone 1",
                "Zone 2", 
                "Zone 3",
                "Zone 4",
                "Zone 5",
                "Zone 6"
            };

            // Load custom names from storage
            Task.Run(async () => await LoadZoneNames());
        }

        private async Task LoadZoneNames()
        {
            try
            {
                var customNames = await _storage.Get<List<string>>("zone_names");
                if (customNames != null && customNames.Count == 7) // Should have 7 items (including "No Zone")
                {
                    ZoneNames = customNames;
                    Debug.WriteLine("Loaded custom zone names from storage");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to load zone names: {ex.Message}");
            }
        }

        public async Task SaveZoneNames()
        {
            try
            {
                await _storage.Set("zone_names", ZoneNames);
                Debug.WriteLine("Zone names saved to storage");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to save zone names: {ex.Message}");
            }
        }

        /// <summary>A short label for several zones, e.g. "Patio + Garage" or "Patio + 2 more".</summary>
        public string Describe(IReadOnlyList<int> zones) => zones.Count switch
        {
            0 => "No zones",
            1 => ZoneNames[zones[0]],
            2 => $"{ZoneNames[zones[0]]} + {ZoneNames[zones[1]]}",
            _ => $"{ZoneNames[zones[0]]} + {zones.Count - 1} more"
        };

        public async Task UpdateZoneName(int zoneNumber, string name)
        {
            if (zoneNumber >= 1 && zoneNumber <= 6 && !string.IsNullOrWhiteSpace(name))
            {
                ZoneNames[zoneNumber] = name.Trim();
                await SaveZoneNames();
            }
        }

        public void ResetToDefaults()
        {
            ZoneNames = new List<string>
            {
                "No Zone",
                "Zone 1",
                "Zone 2", 
                "Zone 3",
                "Zone 4",
                "Zone 5",
                "Zone 6"
            };
        }
    }
}