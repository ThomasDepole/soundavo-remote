using SoundavoRemote.Models;
using SoundavoRemote.Utils;

namespace SoundavoRemote.Services
{
    public enum GainWizardStep
    {
        Closed,
        PickZone,
        SetLevel,
        Match
    }

    /// <summary>
    /// Sets the zone gains by ear: silences every zone, plays one at a chosen level, then lets the
    /// user match the others to it. What was playing before is stored first and put back afterwards.
    /// </summary>
    public class GainWizardService
    {
        /// <summary>Leaves room above the starting zone for the largest gain.</summary>
        public const int MaxTestVolume = VolumeUtils.MaxVolume - VolumeUtils.MaxGain;
        private const int MaxVolumeChange = 3;
        private const string StorageKey = "gainwizard_restore";

        private readonly IAmplifierControlService _amp;
        private readonly AppContextService _context;
        private readonly StorageService _storage;

        private List<ZoneSnapshot>? _snapshot;
        private bool _loaded;

        //relative to the starting zone, so they can be negative until they are saved
        private readonly Dictionary<int, int> _gains = new();
        private readonly HashSet<int> _playing = new();

        public GainWizardStep Step { get; private set; }
        public int StartZone { get; private set; }
        public int Source { get; private set; } = 1;
        public int Volume { get; private set; }
        /// <summary>The zones are still silenced from a wizard that couldn't put them back.</summary>
        public bool NeedsRestore => Step == GainWizardStep.Closed && _snapshot != null;

        public GainWizardService(IAmplifierControlService amp, AppContextService context, StorageService storage)
        {
            _amp = amp;
            _context = context;
            _storage = storage;

            //commands are dropped while offline, so bring the amp back in line on reconnect
            _amp.ConnectionStateChanged += (_, state) =>
            {
                if (state == ConnectionState.Connected && Step != GainWizardStep.Closed)
                    SendAll();
            };
        }

        public async Task LoadInterrupted()
        {
            if (_loaded)
                return;

            _loaded = true;
            _snapshot ??= await _storage.Get<List<ZoneSnapshot>>(StorageKey);
        }

        public async Task Begin()
        {
            if (Step != GainWizardStep.Closed)
                return;

            Step = GainWizardStep.PickZone;
            _playing.Clear();
            Volume = 0;

            //an interrupted run left the zones silent, so its snapshot is the one worth keeping
            await LoadInterrupted();
            if (_snapshot == null)
            {
                _snapshot = _amp.GetStatus().Select(z => new ZoneSnapshot
                {
                    ZoneNumber = z.ZoneNumber,
                    PowerOn = z.PowerOn,
                    Source = z.SelectedSource,
                    SetPercent = z.VolumnPercent,
                    Output = z.Volume,
                    MatchesGain = z.Volume == VolumeUtils.ApplyGain(z.SetVolume ?? z.Volume, _context.GetZoneGain(z.ZoneNumber))
                }).ToList();
                await _storage.Set(StorageKey, _snapshot);
            }

            SendAll();
        }

        public void PickStartZone(int zone)
        {
            StartZone = zone;
            Source = _snapshot!.First(z => z.ZoneNumber == zone).Source;
            foreach (var z in _snapshot!)
                _gains[z.ZoneNumber] = _context.GetSavedZoneGain(z.ZoneNumber) - _context.GetSavedZoneGain(zone);

            _playing.Add(zone);
            Step = GainWizardStep.SetLevel;
            SendZone(zone);
        }

        public void SetSource(int source)
        {
            Source = source;
            _amp.Request(StartZone, AmpCommandAction.Source, source);
        }

        public void SetVolume(int volume)
        {
            //limits the jump when the slider is tapped, as on the zone controls
            volume = Math.Clamp(volume, Volume - MaxVolumeChange, Volume + MaxVolumeChange);
            volume = Math.Clamp(volume, 0, MaxTestVolume);
            if (volume == Volume)
                return;

            Volume = volume;
            _amp.Request(StartZone, AmpCommandAction.OutputVolume, Volume);
        }

        public void StartMatching()
        {
            if (Volume == 0)
                return;

            foreach (var zone in _gains.Keys.ToList())
                _gains[zone] = Math.Max(1 - Volume, _gains[zone]);
            Step = GainWizardStep.Match;
        }

        public bool IsPlaying(int zone) => _playing.Contains(zone);

        public int GetGain(int zone) => _gains[zone];

        public void TogglePlaying(int zone)
        {
            if (_playing.Remove(zone))
                _amp.Request(zone, AmpCommandAction.OutputVolume, 0);
            else
            {
                _playing.Add(zone);
                SendZone(zone);
            }
        }

        public bool CanAdjust(int zone, int change)
        {
            var gain = _gains[zone] + change;
            var others = _gains.Where(g => g.Key != zone).Select(g => g.Value).ToList();
            var spread = Math.Max(gain, others.Max()) - Math.Min(gain, others.Min());
            return spread <= VolumeUtils.MaxGain && Volume + gain >= 1 && Volume + gain <= VolumeUtils.MaxVolume;
        }

        public void Adjust(int zone, int change)
        {
            if (!CanAdjust(zone, change))
                return;

            _gains[zone] += change;
            if (IsPlaying(zone))
                _amp.Request(zone, AmpCommandAction.OutputVolume, OutputFor(zone));
        }

        /// <summary>Saves the gains, turns gain on and returns the zone that now sits at 0, if it isn't the starting zone.</summary>
        public int? Save()
        {
            //gains only go up, so the loudest zone becomes 0 and the rest move up with it
            var lowest = _gains.Values.Min();
            _context.SetZoneGains(_gains.OrderBy(g => g.Key).Select(g => g.Value - lowest));
            _context.SetGainEnabled(true);
            Close();
            return lowest < 0 ? _gains.First(g => g.Value == lowest).Key : null;
        }

        public void Cancel() => Close();

        public void Restore()
        {
            if (_snapshot == null || _amp.ConnectionState != ConnectionState.Connected)
                return;

            var commands = new List<AmpCommand>();
            var status = _amp.GetStatus();
            foreach (var zone in _snapshot)
            {
                var isOn = status.First(z => z.ZoneNumber == zone.ZoneNumber).PowerOn;
                if (!zone.PowerOn && !isOn)
                    continue;

                if (!isOn)
                    commands.Add(new AmpCommand(zone.ZoneNumber, AmpCommandAction.PowerOn));
                commands.Add(new AmpCommand(zone.ZoneNumber, AmpCommandAction.Source, zone.Source));
                commands.Add(zone.MatchesGain
                    ? new AmpCommand(zone.ZoneNumber, AmpCommandAction.Volumn, zone.SetPercent)
                    : new AmpCommand(zone.ZoneNumber, AmpCommandAction.OutputVolume, zone.Output));
                if (!zone.PowerOn)
                    commands.Add(new AmpCommand(zone.ZoneNumber, AmpCommandAction.PowerOff));
            }

            _amp.Request(commands);
            ForgetSnapshot();
        }

        public void ForgetSnapshot()
        {
            _snapshot = null;
            _storage.Remove(StorageKey);
        }

        //when offline the snapshot stays, and the home page offers to restore it later
        private void Close()
        {
            Step = GainWizardStep.Closed;
            Restore();
        }

        private int OutputFor(int zone) => Volume == 0 ? 0 : Volume + _gains[zone];

        private void SendZone(int zone)
        {
            _amp.Request(new List<AmpCommand>
            {
                new(zone, AmpCommandAction.PowerOn),
                new(zone, AmpCommandAction.OutputVolume, OutputFor(zone)),
                new(zone, AmpCommandAction.Source, Source)
            });
        }

        private void SendAll()
        {
            foreach (var zone in _amp.GetStatus().ToList())
            {
                if (IsPlaying(zone.ZoneNumber))
                    SendZone(zone.ZoneNumber);
                else if (zone.PowerOn)
                    _amp.Request(zone.ZoneNumber, AmpCommandAction.OutputVolume, 0);
            }
        }

        public class ZoneSnapshot
        {
            public int ZoneNumber { get; set; }
            public bool PowerOn { get; set; }
            public int Source { get; set; }
            public int SetPercent { get; set; }
            public int Output { get; set; }
            /// <summary>False when a keypad set a level the slider can't express.</summary>
            public bool MatchesGain { get; set; }
        }
    }
}
