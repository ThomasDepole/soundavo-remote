using SoundavoRemote.Models;
using SoundavoRemote.Utils;

namespace SoundavoRemote.Services
{
    /// <summary>
    /// Runs the one listening session. The amp doesn't know about sessions, so this compares what the
    /// zones report with the session's own volume and source. Only this phone knows a session is active.
    /// </summary>
    public class ListeningSessionService
    {
        private const string StorageKey = "listening_session";

        private readonly IAmplifierControlService _amp;
        private readonly StorageService _storage;
        private readonly GainWizardService _wizard;

        private bool _loaded;
        private bool _checkQueued;
        private Task _saving = Task.CompletedTask;

        public ListeningSession? Current { get; private set; }

        public event Action? Changed;
        /// <summary>The session ended on its own, with a message that says why.</summary>
        public event Action<string>? Ended;

        public ListeningSessionService(IAmplifierControlService amp, StorageService storage, GainWizardService wizard)
        {
            _amp = amp;
            _storage = storage;
            _wizard = wizard;
            _amp.ZoneUpdated += (_, _) => QueueCheck();
        }

        /// <summary>Picks up a session that was active when the app was closed. Call before the amp connects.</summary>
        public async Task Load()
        {
            if (_loaded)
                return;

            _loaded = true;
            Current ??= await _storage.Get<ListeningSession>(StorageKey);
            if (Current != null)
                Changed?.Invoke();
        }

        public bool Contains(int zone) => Current?.Zones.Contains(zone) == true;

        public bool Matches(ZoneStatus zone) =>
            Current != null && SetVolumeOf(zone) == Current.Volume && zone.SelectedSource == Current.Source;

        public void Start(IEnumerable<int> zones, int volumePercent, int source)
        {
            if (_amp.ConnectionState != ConnectionState.Connected)
                return;

            Current = new ListeningSession
            {
                Zones = zones.Order().ToList(),
                Volume = VolumeUtils.PercentToVolume(volumePercent),
                Source = source
            };
            _amp.Request(Current.Zones.SelectMany(TurnOnCommands).ToList());
            SaveAndNotify();
        }

        public void SetVolume(int percent)
        {
            if (Current == null || _amp.ConnectionState != ConnectionState.Connected)
                return;

            Current.Volume = VolumeUtils.PercentToVolume(percent);
            _amp.Request(ZonesOn().Select(z => new AmpCommand(z.ZoneNumber, AmpCommandAction.Volumn, percent)).ToList());
            SaveAndNotify();
        }

        public void SetSource(int source)
        {
            if (Current == null || _amp.ConnectionState != ConnectionState.Connected)
                return;

            Current.Source = source;
            _amp.Request(ZonesOn().Select(z => new AmpCommand(z.ZoneNumber, AmpCommandAction.Source, source)).ToList());
            SaveAndNotify();
        }

        /// <summary>Adds the zone if needed, turns it on and gives it the session's settings.</summary>
        public void Add(int zone)
        {
            if (Current == null || _amp.ConnectionState != ConnectionState.Connected)
                return;

            if (!Contains(zone))
                Current.Zones = Current.Zones.Append(zone).Order().ToList();
            _amp.Request(TurnOnCommands(zone).ToList());
            SaveAndNotify();
        }

        /// <summary>Takes the zone out of the session without changing what it plays.</summary>
        public void Release(int zone)
        {
            if (!Contains(zone))
                return;

            Current!.Zones = Current.Zones.Where(z => z != zone).ToList();
            SaveAndNotify();
            if (Current.Zones.Count == 0)
                Close("Listening session ended.");
            else
                QueueCheck();
        }

        /// <summary>Puts every zone that is on back to the session's volume and source.</summary>
        public void Match()
        {
            if (Current == null)
                return;

            var percent = VolumeUtils.VolumeToPercent(Current.Volume);
            _amp.Request(ZonesOn().Where(z => !Matches(z)).SelectMany(z => new[]
            {
                new AmpCommand(z.ZoneNumber, AmpCommandAction.Volumn, percent),
                new AmpCommand(z.ZoneNumber, AmpCommandAction.Source, Current.Source)
            }).ToList());
        }

        public void End(bool turnZonesOff)
        {
            if (Current == null)
                return;

            var zones = Current.Zones;
            Close(null);
            if (turnZonesOff)
                _amp.Request(zones.Select(z => new AmpCommand(z, AmpCommandAction.PowerOff)).ToList());
        }

        private IEnumerable<AmpCommand> TurnOnCommands(int zone) => new[]
        {
            new AmpCommand(zone, AmpCommandAction.PowerOn),
            new AmpCommand(zone, AmpCommandAction.Volumn, VolumeUtils.VolumeToPercent(Current!.Volume)),
            new AmpCommand(zone, AmpCommandAction.Source, Current.Source)
        };

        private static int SetVolumeOf(ZoneStatus zone) => zone.SetVolume ?? zone.Volume;

        private List<ZoneStatus> ZonesOn() => _amp.GetStatus().Where(z => z.PowerOn && Contains(z.ZoneNumber)).ToList();

        //A request or a poll reports its zones one at a time. Checking after the last one keeps a
        //half-applied change from looking out of sync.
        private void QueueCheck()
        {
            if (Current == null || _checkQueued || Application.Current == null)
                return;

            _checkQueued = true;
            Application.Current.Dispatcher.Dispatch(() =>
            {
                _checkQueued = false;
                Check();
            });
        }

        private void Check()
        {
            //the cache isn't the amp's real state while offline, and the gain wizard silences every zone
            if (Current == null || _amp.ConnectionState != ConnectionState.Connected
                || _wizard.Step != GainWizardStep.Closed || _wizard.NeedsRestore)
                return;

            var on = ZonesOn();
            if (on.Count == 0)
            {
                Close("All its zones are off, so the listening session ended.");
                return;
            }

            var first = on[0];
            var outOfSync = on.Any(z => SetVolumeOf(z) != SetVolumeOf(first) || z.SelectedSource != first.SelectedSource);
            if (outOfSync == Current.OutOfSync && (outOfSync || Matches(first)))
                return;

            Current.OutOfSync = outOfSync;
            //zones that agree are in sync, even when keypads set them all to something new
            if (!outOfSync)
            {
                Current.Volume = SetVolumeOf(first);
                Current.Source = first.SelectedSource;
            }
            SaveAndNotify();
        }

        private void Close(string? message)
        {
            Current = null;
            SaveAndNotify();
            if (message != null)
                Ended?.Invoke(message);
        }

        private void SaveAndNotify()
        {
            //one write at a time, so an older one can't bring back a session that has ended
            var copy = Current == null ? null : new ListeningSession
            {
                Zones = Current.Zones,
                Volume = Current.Volume,
                Source = Current.Source,
                OutOfSync = Current.OutOfSync
            };
            _saving = SaveAfter(_saving, copy);
            Changed?.Invoke();
        }

        private async Task SaveAfter(Task previous, ListeningSession? session)
        {
            try
            {
                await previous;
                if (session == null)
                    _storage.Remove(StorageKey);
                else
                    await _storage.Set(StorageKey, session);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to save the listening session: {ex.Message}");
            }
        }
    }
}
