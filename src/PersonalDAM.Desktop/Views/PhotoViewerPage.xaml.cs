using PersonalDAM.Core.Entities;
using PersonalDAM.Desktop.ViewModels;
using Windows.System;

namespace PersonalDAM.Desktop.Views;

public partial class PhotoViewerPage : ContentPage
{
    private double _startScale = 1;
    private double _x, _y;
    private bool _fullScreen;
    public PhotoViewerPage(PhotoViewerViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
        var pinch = new PinchGestureRecognizer();
        pinch.PinchUpdated += OnPinchUpdated;
        Photo.GestureRecognizers.Add(pinch);
        var pan = new PanGestureRecognizer();
        pan.PanUpdated += OnPanUpdated;
        Photo.GestureRecognizers.Add(pan);
        HandlerChanged += AttachPlatformEvents;
        Photo.HandlerChanged += (_, _) =>
        {
            if (Photo.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement image)
                image.PointerWheelChanged += (_, args) =>
                {
                    var delta = args.GetCurrentPoint(image).Properties.MouseWheelDelta;
                    Photo.Scale = Math.Clamp(Photo.Scale + Math.Sign(delta) * .2, 1, 8);
                    args.Handled = true;
                };
        };
        viewModel.PropertyChanged += (_, args) => { if (args.PropertyName == nameof(PhotoViewerViewModel.Asset)) OnFit(null, EventArgs.Empty); };
    }
    public PhotoViewerPage Initialize(MediaAsset asset) { _ = ((PhotoViewerViewModel)BindingContext).InitializeAsync(asset); return this; }

    private async void OnClose(object? sender, EventArgs e) => await Navigation.PopModalAsync();
    protected override void OnDisappearing()
    {
        ((PhotoViewerViewModel)BindingContext).Stop();
        if (_fullScreen) OnFullscreen(null, EventArgs.Empty);
        base.OnDisappearing();
    }

    private void OnFit(object? sender, EventArgs e)
    {
        Photo.Scale = 1;
        Photo.TranslationX = Photo.TranslationY = 0;
    }

    private void OnActualSize(object? sender, EventArgs e)
    {
        if (((PhotoViewerViewModel)BindingContext).Asset is not { Width: > 0, Height: > 0 } asset || Photo.Width <= 0 || Photo.Height <= 0) return;
        var density = DeviceDisplay.Current.MainDisplayInfo.Density;
        var displayedRatio = Math.Min(Photo.Width / asset.Width.Value, Photo.Height / asset.Height.Value);
        Photo.Scale = 1 / (displayedRatio * density);
        Photo.TranslationX = Photo.TranslationY = 0;
    }
    private void OnPinchUpdated(object? sender, PinchGestureUpdatedEventArgs e)
    {
        if (e.Status == GestureStatus.Started) _startScale = Photo.Scale;
        else if (e.Status == GestureStatus.Running) Photo.Scale = Math.Clamp(_startScale * e.Scale, 1, 8);
        else if (e.Status == GestureStatus.Completed && Photo.Scale <= 1) { Photo.TranslationX = 0; Photo.TranslationY = 0; }
    }
    private void OnPanUpdated(object? sender, PanUpdatedEventArgs e)
    {
        if (Photo.Scale <= 1) return;
        if (e.StatusType == GestureStatus.Started) { _x = Photo.TranslationX; _y = Photo.TranslationY; }
        else if (e.StatusType == GestureStatus.Running) { Photo.TranslationX = _x + e.TotalX; Photo.TranslationY = _y + e.TotalY; }
    }
    private void OnFullscreen(object? sender, EventArgs e)
    {
        var window = Application.Current is { Windows.Count: > 0 } app ? app.Windows[0].Handler?.PlatformView as Microsoft.UI.Xaml.Window : null;
        if (window?.AppWindow is not { } appWindow) return;
        _fullScreen = !_fullScreen;
        appWindow.SetPresenter(_fullScreen ? Microsoft.UI.Windowing.AppWindowPresenterKind.FullScreen : Microsoft.UI.Windowing.AppWindowPresenterKind.Overlapped);
    }
    private void AttachPlatformEvents(object? sender, EventArgs e)
    {
        if (Handler?.PlatformView is not Microsoft.UI.Xaml.UIElement element) return;
        element.KeyDown += async (_, args) =>
        {
            var vm = (PhotoViewerViewModel)BindingContext;
            if (args.Key == VirtualKey.Escape) { await Navigation.PopModalAsync(); args.Handled = true; }
            else if (args.Key == VirtualKey.Left) { vm.PreviousCommand.Execute(null); args.Handled = true; }
            else if (args.Key == VirtualKey.Right) { vm.NextCommand.Execute(null); args.Handled = true; }
        };
    }
}
