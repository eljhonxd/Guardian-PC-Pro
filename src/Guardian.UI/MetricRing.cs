using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Guardian.UI;

public sealed class MetricRing : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double?),
        typeof(MetricRing), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush),
        typeof(MetricRing), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Brush),
        typeof(MetricRing), new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(nameof(TextBrush), typeof(Brush),
        typeof(MetricRing), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public double? Value { get => (double?)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Brush TextBrush { get => (Brush)GetValue(TextBrushProperty); set => SetValue(TextBrushProperty, value); }

    protected override void OnRender(DrawingContext drawing)
    {
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        double radius = Math.Max(1, Math.Min(ActualWidth, ActualHeight) / 2 - 5);
        drawing.DrawEllipse(null, new Pen(Track, 4), center, radius, radius);
        if (Value is double value && value > 0)
        {
            double radians = Math.Clamp(value, 0, 99.99) * Math.PI / 50;
            var figure = new PathFigure(new Point(center.X, center.Y - radius), [
                new ArcSegment(new Point(center.X + Math.Sin(radians) * radius, center.Y - Math.Cos(radians) * radius),
                    new Size(radius, radius), 0, radians > Math.PI, SweepDirection.Clockwise, true)], false);
            drawing.DrawGeometry(null, new Pen(Accent, 4), new PathGeometry([figure]));
        }
        string label = Value is double current ? $"{current:N0} %" : "—";
        var text = new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 14, TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawing.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }
}
