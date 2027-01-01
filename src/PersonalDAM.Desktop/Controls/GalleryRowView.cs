using PersonalDAM.Desktop.Localization;
using PersonalDAM.Desktop.Models;

namespace PersonalDAM.Desktop.Controls;

public sealed class GalleryRowView : ContentView
{
    public static readonly BindableProperty RowProperty = BindableProperty.Create(nameof(Row), typeof(GalleryRowViewModel), typeof(GalleryRowView), propertyChanged: OnRowChanged);
    public GalleryRowViewModel? Row { get => (GalleryRowViewModel?)GetValue(RowProperty); set => SetValue(RowProperty, value); }

    private static void OnRowChanged(BindableObject bindable, object oldValue, object newValue) => ((GalleryRowView)bindable).Build();

    private void Build()
    {
        if (Row is null) { Content = null; return; }
        var grid = new Grid { ColumnSpacing = 6, HeightRequest = Row.Height };
        for (var index = 0; index < Row.Items.Count; index++)
        {
            var item = Row.Items[index];
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(item.AspectRatio, GridUnitType.Star)));
            var card = Row.IsList ? CreateListItem(item) : CreateCard(item);
            grid.Add(card, index);
        }
        Content = grid;
    }

    private static Border CreateCard(MediaCardViewModel item, bool showTrackDetails = true)
    {
        var card = new Border
        {
            BindingContext = item,
            StrokeThickness = item.IsSelected ? 3 : 0,
            Stroke = Color.FromArgb("#48E5CB"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 7 },
            BackgroundColor = Color.FromArgb("#1B2027"),
            Padding = 0,
            Opacity = item.IsUnavailable ? .55 : 1
        };
        card.SetBinding(Border.StrokeThicknessProperty, new Binding(nameof(MediaCardViewModel.IsSelected),
            converter: new SelectionStrokeConverter()));
        SemanticProperties.SetDescription(card, item.DisplayTitle);
        var content = new Grid();
        var image = new Image { Aspect = Aspect.AspectFill };
        image.SetBinding(Image.SourceProperty, nameof(MediaCardViewModel.ThumbnailPath));
        content.Add(image);

        var fallback = new Label
        {
            Text = item.IsAudio ? "♫" : (item.IsVideo ? "▶  " : "▧  ") + item.FileName,
            FontSize = 34, TextColor = Color.FromArgb("#929CAA"), HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };
        fallback.SetBinding(IsVisibleProperty, nameof(MediaCardViewModel.ThumbnailPath), converter: new NullOrEmptyToBoolConverter());
        content.Add(fallback);

        if (item.IsAudio && showTrackDetails)
        {
            var footer = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 8,
                Padding = new Thickness(10, 5),
                VerticalOptions = LayoutOptions.End,
                BackgroundColor = Color.FromRgba(0, 0, 0, .74)
            };
            footer.Add(CreateTrackLabels(item, Colors.White));
            footer.Add(CreatePlayButton(item), 1);
            content.Add(footer);
        }

        if (item.IsVideo)
        {
            var duration = new Border
            {
                BackgroundColor = Color.FromRgba(0, 0, 0, .72), StrokeThickness = 0, Padding = new Thickness(8, 4),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 5 }, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.End,
                Margin = 8, Content = new Label { Text = $"▶  {item.DurationText}", FontSize = 12, TextColor = Colors.White }
            };
            content.Add(duration);
        }

        var select = new CheckBox { IsChecked = item.IsSelected, Color = Color.FromArgb("#48E5CB"), HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Start, Margin = 8 };
        select.SetBinding(CheckBox.IsCheckedProperty, nameof(MediaCardViewModel.IsSelected), BindingMode.TwoWay);
        content.Add(select);

        var tap = new TapGestureRecognizer { Command = item.OpenCommand };
        card.GestureRecognizers.Add(tap);
        var pointer = new PointerGestureRecognizer();
        pointer.PointerEntered += (_, _) => card.Opacity = item.IsUnavailable ? .65 : .9;
        pointer.PointerExited += (_, _) => card.Opacity = item.IsUnavailable ? .55 : 1;
        card.GestureRecognizers.Add(pointer);
        card.Content = content;
        if (item.LoadThumbnail is { } load) card.Loaded += async (_, _) => await load();
        return card;
    }

    private static Border CreateListItem(MediaCardViewModel item)
    {
        var card = CreateCard(item, showTrackDetails: false);
        if (item.IsAudio)
        {
            var track = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(new GridLength(110)), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
                ColumnSpacing = 12,
                Padding = new Thickness(0, 0, 10, 0)
            };
            track.Add(card);
            track.Add(CreateTrackLabels(item), 1);
            track.Add(CreatePlayButton(item), 2);
            track.GestureRecognizers.Add(new TapGestureRecognizer { Command = item.OpenCommand });
            return new Border { StrokeThickness = 0, Content = track };
        }

        var open = new Button
        {
            Text = item.DisplayTitle,
            Command = item.OpenCommand,
            HorizontalOptions = LayoutOptions.Start,
            BorderWidth = 0
        };
        var details = new Label
        {
            Text = item.DurationText,
            FontSize = 12,
            TextColor = Color.FromArgb("#929CAA"),
            Margin = new Thickness(14, 0)
        };
        var text = new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { open, details } };
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(new GridLength(110)), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 8 };
        grid.Add(card);
        grid.Add(text, 1);
        return new Border { StrokeThickness = 0, Content = grid };
    }

    private static VerticalStackLayout CreateTrackLabels(MediaCardViewModel item, Color? titleColor = null)
    {
        var title = new Label
        {
            Text = item.DisplayTitle,
            FontAttributes = FontAttributes.Bold,
            FontSize = 14,
            LineBreakMode = LineBreakMode.TailTruncation
        };
        if (titleColor is not null) title.TextColor = titleColor;
        var subtitle = new Label
        {
            Text = item.TrackSubtitle,
            IsVisible = !string.IsNullOrWhiteSpace(item.TrackSubtitle),
            FontSize = 12,
            TextColor = Color.FromArgb("#929CAA"),
            LineBreakMode = LineBreakMode.TailTruncation
        };
        return new VerticalStackLayout { VerticalOptions = LayoutOptions.Center, Children = { title, subtitle } };
    }

    private static ImageButton CreatePlayButton(MediaCardViewModel item)
    {
        var label = AppResources.Get("PlayTrack");
        var button = new ImageButton
        {
            Source = "icon_play.png",
            BackgroundColor = Color.FromArgb("#48E5CB"),
            CornerRadius = 16,
            Padding = 5,
            WidthRequest = 32,
            HeightRequest = 32,
            VerticalOptions = LayoutOptions.Center,
            Command = item.OpenCommand
        };
        ToolTipProperties.SetText(button, label);
        SemanticProperties.SetDescription(button, $"{label}: {item.DisplayTitle}");
        return button;
    }
}

public sealed class SelectionStrokeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value is true ? 3d : 0d;
    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}

public sealed class NullOrEmptyToBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => string.IsNullOrWhiteSpace(value as string);
    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}

