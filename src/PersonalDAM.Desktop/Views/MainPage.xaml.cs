using PersonalDAM.Desktop.ViewModels;
using Windows.System;

namespace PersonalDAM.Desktop.Views;

public partial class MainPage : ContentPage, IDisposable
{
    private bool _keyboardAttached;
    private bool _resizeQueued;
    public MainPage(MainViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
        HandlerChanged += AttachKeyboard;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await ((MainViewModel)BindingContext).InitializeAsync();
    }

    private void OnSeekCompleted(object? sender, EventArgs e) => ((MainViewModel)BindingContext).SeekToSlider();
    private void OnGallerySizeChanged(object? sender, EventArgs e)
    {
        if (_resizeQueued || sender is not CollectionView gallery) return;
        _resizeQueued = true;
        Dispatcher.Dispatch(() =>
        {
            _resizeQueued = false;
            ((MainViewModel)BindingContext).SetGalleryWidth(gallery.Width);
        });
    }

    private void AttachKeyboard(object? sender, EventArgs e)
    {
        if (_keyboardAttached || Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement element) return;
        _keyboardAttached = true;
        element.KeyDown += (_, args) =>
        {
            if (args.OriginalSource is Microsoft.UI.Xaml.Controls.TextBox or Microsoft.UI.Xaml.Controls.Slider) return;
            var viewModel = (MainViewModel)BindingContext;
            if (args.Key == VirtualKey.Space && viewModel.TogglePlayPauseCommand.CanExecute(null)) { viewModel.TogglePlayPauseCommand.Execute(null); args.Handled = true; }
        };
    }

    public void Dispose()
    {
        ((MainViewModel)BindingContext).Dispose();
        GC.SuppressFinalize(this);
    }
}
