using SoundavoRemote.Services;

namespace SoundavoRemote;

public partial class App : Application
{
    private readonly IAmplifierControlService _amp;
    private readonly StorageService _storage;
    private readonly ZoneStatusCache _zoneCache;
    public App(IAmplifierControlService amp, StorageService storage, ZoneStatusCache zoneCache)
    {
        InitializeComponent();

        MainPage = new MainPage();
        _amp = amp;
        _storage = storage;
        _zoneCache = zoneCache;
    }

    protected override void OnSleep()
    {
        _amp.Dispose();
        _ = _storage.SetStatus(_zoneCache.ZoneStatuses);
        base.OnSleep();
    }


    protected override void OnResume()
    {
        _amp.OpenConnection();
        base.OnResume();
    }
}
