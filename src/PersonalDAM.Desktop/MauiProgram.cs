using Microsoft.Extensions.Logging;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Desktop.Controls;
using PersonalDAM.Desktop.Platforms.Windows;
using PersonalDAM.Desktop.Services;
using PersonalDAM.Desktop.ViewModels;
using PersonalDAM.Desktop.Views;
using PersonalDAM.Infrastructure;
using PersonalDAM.Infrastructure.Storage;

namespace PersonalDAM.Desktop;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>()
            .ConfigureMauiHandlers(handlers => handlers.AddHandler<NativeVideoView, NativeVideoViewHandler>());
        var profile = Environment.GetEnvironmentVariable("PERSONALDAM_PROFILE_DIRECTORY");
        builder.Services.AddPersonalDamInfrastructure(string.IsNullOrWhiteSpace(profile) ? null : Path.GetFullPath(profile));
        builder.Services.AddSingleton<ILoggerProvider, LocalErrorLoggerProvider>();
        builder.Services.AddSingleton<IFolderPickerService, WindowsFolderPickerService>();
        builder.Services.AddSingleton<IUserInteractionService, UserInteractionService>();
        builder.Services.AddTransient<MainViewModel>();
        builder.Services.AddTransient<MainPage>();
        builder.Services.AddTransient<PhotoViewerViewModel>();
        builder.Services.AddTransient<PhotoViewerPage>();
        builder.Services.AddTransient<VideoPlayerViewModel>();
        builder.Services.AddTransient<VideoPlayerPage>();
#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}
