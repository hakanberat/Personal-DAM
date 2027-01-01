using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml.Controls;
using PersonalDAM.Core.Interfaces;
using PersonalDAM.Desktop.Controls;
using PersonalDAM.Infrastructure.Media;

namespace PersonalDAM.Desktop.Platforms.Windows;

public sealed class NativeVideoViewHandler : ViewHandler<NativeVideoView, MediaPlayerElement>
{
    public static readonly IPropertyMapper<NativeVideoView, NativeVideoViewHandler> Mapper = new PropertyMapper<NativeVideoView, NativeVideoViewHandler>(ViewMapper);
    public NativeVideoViewHandler() : base(Mapper) { }

    protected override MediaPlayerElement CreatePlatformView()
    {
        var service = MauiContext?.Services.GetRequiredService<IMediaPlaybackService>() as WindowsMediaPlaybackService
            ?? throw new InvalidOperationException("Windows medya oynatıcısı kullanılamıyor.");
        var element = new MediaPlayerElement
        {
            AreTransportControlsEnabled = true,
            AutoPlay = false,
            Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform
        };
        element.SetMediaPlayer(service.NativePlayer);
        return element;
    }

    protected override void DisconnectHandler(MediaPlayerElement platformView)
    {
        platformView.SetMediaPlayer(null);
        base.DisconnectHandler(platformView);
    }
}
