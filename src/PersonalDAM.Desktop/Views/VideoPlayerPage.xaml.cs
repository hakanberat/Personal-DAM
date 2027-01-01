using PersonalDAM.Core.Entities;
using PersonalDAM.Desktop.Localization;
using PersonalDAM.Desktop.ViewModels;
using Windows.System;

namespace PersonalDAM.Desktop.Views;

public partial class VideoPlayerPage : ContentPage
{
    private MediaAsset? _pendingAsset;
    public VideoPlayerPage(VideoPlayerViewModel viewModel) { InitializeComponent(); BindingContext = viewModel; HandlerChanged += AttachKeyboard; }
    public VideoPlayerPage Initialize(MediaAsset asset) { _pendingAsset = asset; return this; }
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_pendingAsset is not { } asset) return;
        _pendingAsset = null;
        try { await ((VideoPlayerViewModel)BindingContext).InitializeAsync(asset); }
        catch (Exception) { await DisplayAlertAsync(AppResources.Get("Error"), AppResources.Get("PlaybackFailed"), AppResources.Get("Close")); }
    }

    private async void OnClose(object? sender, EventArgs e) => await CloseAsync();

    private async Task CloseAsync()
    {
        try { await ((VideoPlayerViewModel)BindingContext).CloseAsync(); }
        catch (Exception ex) { await DisplayAlertAsync(AppResources.Get("Error"), ex.Message, AppResources.Get("Close")); }
        await Navigation.PopModalAsync();
    }
    private void AttachKeyboard(object? sender, EventArgs e)
    {
        if (Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement element) return;
        element.KeyDown += async (_, args) =>
        {
            var vm = (VideoPlayerViewModel)BindingContext;
            if (args.Key == VirtualKey.Escape) { args.Handled = true; await CloseAsync(); }
            else if (args.Key == VirtualKey.Left) { vm.RewindCommand.Execute(null); args.Handled = true; }
            else if (args.Key == VirtualKey.Right) { vm.ForwardCommand.Execute(null); args.Handled = true; }
        };
    }
}
