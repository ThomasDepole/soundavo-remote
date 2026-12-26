using Android.App;
using Android.Content.PM;
using Android.OS;
using AndroidX.Activity;
using SoundavoRemote.Services;

namespace SoundavoRemote;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    private BackButtonService? _backButton;
    private BackCallback? _backCallback;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        _backButton = IPlatformApplication.Current!.Services.GetRequiredService<BackButtonService>();
        _backCallback = new BackCallback(_backButton);
        _backButton.HandlerChanged += UpdateBackCallback;
        UpdateBackCallback();
        OnBackPressedDispatcher.AddCallback(this, _backCallback);
    }

    protected override void OnDestroy()
    {
        if (_backButton != null)
            _backButton.HandlerChanged -= UpdateBackCallback;
        base.OnDestroy();
    }

    //Up to Android 15 back arrives here. BlazorWebView would use it to go back a page, so check first.
#pragma warning disable CS0672, CA1422
    public override void OnBackPressed()
    {
        if (_backButton?.TryHandle() != true)
            base.OnBackPressed();
    }
#pragma warning restore CS0672, CA1422

    private void UpdateBackCallback() => _backCallback!.Enabled = _backButton!.Handler != null;

    //Android 16 skips OnBackPressed and calls whichever callback was enabled last
    private sealed class BackCallback(BackButtonService backButton) : OnBackPressedCallback(false)
    {
        public override void HandleOnBackPressed() => backButton.TryHandle();
    }
}
