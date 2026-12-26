using Newtonsoft.Json;
using System.Diagnostics;

namespace SoundavoRemote.Services
{
    public class StorageService
    {
        private List<ZoneStatus>? cachedStatus;
        public async Task<List<ZoneStatus>> GetStatus()
        {
            if (cachedStatus != null)
                return cachedStatus;

            return cachedStatus = await Get<List<ZoneStatus>>("zoneStatuses");
        }

        public async Task SetStatus(List<ZoneStatus> status)
        {
            cachedStatus = status;
            await Set("zoneStatuses", status);
        }

        public async Task Set(string key, object value)
        {
            await SecureStorage.Default.SetAsync(key, JsonConvert.SerializeObject(value));
        }

        public void Remove(string key) => SecureStorage.Default.Remove(key);

        public async Task<T> Get<T>(string key)
        {
            try
            {
                var value = await SecureStorage.Default.GetAsync(key);
                return JsonConvert.DeserializeObject<T>(value);
            }
            catch(Exception ex)
            {
                Debug.WriteLine($"StorageService: Failed to get {key}. {ex.Message}");
                return default;
            }
        }
    }
}
