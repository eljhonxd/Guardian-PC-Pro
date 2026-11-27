using System.Windows;
using System.Windows.Media;

namespace Guardian.UI;

public sealed class TrendChart : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double?>), typeof(TrendChart),
        new FrameworkPropertyMetadata(Array.Empty<double?>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LineBrushProperty = DependencyProperty.Register(
        nameof(LineBrush), typeof(Brush), typeof(TrendChart),
        new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GridBrushProperty = DependencyProperty.Register(
        nameof(GridBrush), typeof(Brush), typeof(TrendChart),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(TrendChart),
        new FrameworkPropertyMetadata(100d, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    public IReadOnlyList<double?> Values { get => (IReadOnlyList<double?>)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }
    public Brush GridBrush { get => (Brush)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }

    protected override void OnRender(DrawingContext drawing)
    {
        var gridPen = new Pen(GridBrush, 1);
        var linePen = new Pen(LineBrush, 2);
        const double inset = 4;
        double height = Math.Max(0, ActualHeight - inset * 2);
        double width = Math.Max(0, ActualWidth - inset * 2);
        for (int row = 0; row <= 4; row++)
        {
            var y = inset + height * row / 4;
            drawing.DrawLine(gridPen, new(inset, y), new(inset + width, y));
        }
        double maximum = Math.Max(1, Maximum);
        Point? previous = null;
        for (int index = 0; index < Values.Count; index++)
        {
            if (Values[index] is not double value)
            {
                previous = null;
                continue;
            }
            var point = new Point(inset + width * index / Math.Max(1, Values.Count - 1),
                inset + height * (1 - Math.Clamp(value, 0, maximum) / maximum));
            if (previous is Point start) drawing.DrawLine(linePen, start, point);
            else drawing.DrawEllipse(LineBrush, null, point, 2, 2);
            previous = point;
        }
    }
}
