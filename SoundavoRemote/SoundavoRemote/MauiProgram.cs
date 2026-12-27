using Microsoft.AspNetCore.Components.WebView.Maui;
using MudBlazor.Services;
using SoundavoRemote.Data;
using SoundavoRemote.Services;

namespace SoundavoRemote;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});

        builder.Services.AddMudServices(config => config.SnackbarConfiguration.PositionClass = MudBlazor.Defaults.Classes.Position.BottomCenter);
		builder.Services.AddSingleton<SourceNamesService>();
        builder.Services.AddSingleton<IAmplifierControlService, GenericAmplifierControlService>();
        //builder.Services.AddSingleton<IAmplifierControlService, MockedAmpControlService>();
        builder.Services.AddSingleton<INetworkDiscoveryService, NetworkDiscoveryService>();
        builder.Services.AddSingleton<ZoneStatusCache>();
		builder.Services.AddSingleton<ZoneNameService>();
		builder.Services.AddSingleton<StorageService>();
		builder.Services.AddSingleton<BackButtonService>();
		builder.Services.AddSingleton<AppContextService>();
		builder.Services.AddSingleton<GainWizardService>();
		builder.Services.AddSingleton<ListeningSessionService>();

        builder.Services.AddMauiBlazorWebView();
		#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
#endif
		
		builder.Services.AddSingleton<WeatherForecastService>();

		return builder.Build();
	}
}
