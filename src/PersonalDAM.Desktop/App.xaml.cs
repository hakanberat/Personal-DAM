using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Desktop.Views;

namespace PersonalDAM.Desktop;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        SetCulture("tr-TR");
        InitializeComponent();
        _services = services;
        UserAppTheme = AppTheme.Dark;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(_services.GetRequiredService<MainPage>())
        {
            Title = "Arşivim",
            MinimumWidth = 1040,
            MinimumHeight = 680,
            Width = 1520,
            Height = 940
        };
        window.Destroying += async (_, _) =>
        {
            if (window.Page is MainPage page) page.Dispose();
            await _services.GetRequiredService<IMediaWatcherService>().DisposeAsync();
            await _services.GetRequiredService<IMediaPlaybackService>().DisposeAsync();
        };
        return window;
    }

    public void ReloadForCulture(string cultureName)
    {
        SetCulture(cultureName);
        if (Windows.Count > 0)
        {
            var window = Windows[0];
            if (window.Page is MainPage oldPage) oldPage.Dispose();
            window.Page = _services.GetRequiredService<MainPage>();
        }
    }

    private static void SetCulture(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }
}
