using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SoundavoRemote.Services
{
    public class SourceNamesService
    {
        public List<string> SourceNames { get; private set; }
        private readonly StorageService _storage;

        public SourceNamesService(StorageService storage) 
        {
            _storage = storage;
            
            // Default source names
            SourceNames = new List<string>
            {
                "Source 1",
                "Source 2",
                "Source 3",
                "Source 4",
                "Source 5",
                "Source 6"
            };

            // Load custom names from storage
            Task.Run(async () => await LoadSourceNames());
        }

        private async Task LoadSourceNames()
        {
            try
            {
                var customNames = await _storage.Get<List<string>>("source_names");
                if (customNames != null && customNames.Count == 6)
                {
                    SourceNames = customNames;
                    Debug.WriteLine("Loaded custom source names from storage");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to load source names: {ex.Message}");
            }
        }

        public async Task SaveSourceNames()
        {
            try
            {
                await _storage.Set("source_names", SourceNames);
                Debug.WriteLine("Source names saved to storage");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to save source names: {ex.Message}");
            }
        }

        /// <summary>The source every zone is on, or null when they differ.</summary>
        public static int? CommonSource(IReadOnlyCollection<ZoneStatus> zones)
        {
            var sources = zones.Select(z => z.SelectedSource).Distinct().ToList();
            return sources.Count == 1 ? sources[0] : null;
        }

        public string Describe(int? source) => source is int number ? SourceNames[number - 1] : "Mixed sources";

        /// <summary>What a zone is doing, e.g. "Radio · 40%" or "Off".</summary>
        public string Describe(ZoneStatus zone) =>
            zone.PowerOn ? $"{Describe(zone.SelectedSource)} · {zone.VolumnPercent}%" : "Off";

        public async Task UpdateSourceName(int sourceNumber, string name)
        {
            if (sourceNumber >= 1 && sourceNumber <= 6 && !string.IsNullOrWhiteSpace(name))
            {
                SourceNames[sourceNumber - 1] = name.Trim(); // 0-based index
                await SaveSourceNames();
            }
        }

        public void ResetToDefaults()
        {
            SourceNames = new List<string>
            {
                "Source 1",
                "Source 2",
                "Source 3",
                "Source 4",
                "Source 5",
                "Source 6"
            };
        }
    }
}
