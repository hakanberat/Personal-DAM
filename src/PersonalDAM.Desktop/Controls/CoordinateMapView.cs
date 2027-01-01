using System.Collections;
using System.Collections.Specialized;
using PersonalDAM.Desktop.Models;

namespace PersonalDAM.Desktop.Controls;

public sealed class CoordinateMapView : GraphicsView
{
    public static readonly BindableProperty ItemsProperty = BindableProperty.Create(nameof(Items), typeof(IEnumerable), typeof(CoordinateMapView), propertyChanged: OnItemsChanged);
    public IEnumerable? Items { get => (IEnumerable?)GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }

    public CoordinateMapView()
    {
        Drawable = new CoordinateDrawable([]);
        HeightRequest = 500;
    }

    private static void OnItemsChanged(BindableObject bindable, object oldValue, object newValue)
    {
        var view = (CoordinateMapView)bindable;
        if (oldValue is INotifyCollectionChanged oldItems) oldItems.CollectionChanged -= view.RefreshItems;
        if (newValue is INotifyCollectionChanged newItems) newItems.CollectionChanged += view.RefreshItems;
        view.Drawable = new CoordinateDrawable(view.Items?.OfType<MapPointViewModel>() ?? []);
        view.Invalidate();
    }

    private void RefreshItems(object? sender, NotifyCollectionChangedEventArgs e) => Invalidate();

    private sealed class CoordinateDrawable(IEnumerable<MapPointViewModel> items) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            canvas.FillColor = Color.FromArgb("#14181D");
            canvas.FillRoundedRectangle(dirtyRect, 12);
            canvas.StrokeColor = Color.FromArgb("#292E36");
            canvas.StrokeSize = 1;
            for (var lon = -180; lon <= 180; lon += 30)
            {
                var x = dirtyRect.Left + (float)((lon + 180) / 360d * dirtyRect.Width);
                canvas.DrawLine(x, dirtyRect.Top, x, dirtyRect.Bottom);
            }
            for (var lat = -90; lat <= 90; lat += 30)
            {
                var y = dirtyRect.Top + (float)((90 - lat) / 180d * dirtyRect.Height);
                canvas.DrawLine(dirtyRect.Left, y, dirtyRect.Right, y);
            }
            canvas.FontColor = Color.FromArgb("#929CAA");
            canvas.FontSize = 11;
            canvas.DrawString("180°W", dirtyRect.Left + 8, dirtyRect.Bottom - 20, HorizontalAlignment.Left);
            canvas.DrawString("0°", dirtyRect.Center.X, dirtyRect.Bottom - 20, HorizontalAlignment.Center);
            canvas.DrawString("180°E", dirtyRect.Right - 8, dirtyRect.Bottom - 20, HorizontalAlignment.Right);
            foreach (var item in items)
            {
                var x = dirtyRect.Left + (float)((item.Longitude + 180) / 360d * dirtyRect.Width);
                var y = dirtyRect.Top + (float)((90 - item.Latitude) / 180d * dirtyRect.Height);
                canvas.FillColor = Color.FromArgb("#48E5CB");
                canvas.FillCircle(x, y, 5);
                canvas.StrokeColor = Colors.White;
                canvas.StrokeSize = 2;
                canvas.DrawCircle(x, y, 7);
            }
        }
    }
}
