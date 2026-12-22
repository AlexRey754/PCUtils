using System.Windows;
using System.Windows.Media;

namespace PCUtils.App;

/// <summary>Кольцо, заполненное на Value процентов. Чем больше значение, тем краснее.</summary>
public sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Thickness = 8;

    private static readonly Brush TrackBrush = CreateBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80));

    // До половины диск спокойно зелёный, к 95 % цвет становится полностью красным.
    private static readonly (double Percent, Color Color)[] ColorStops =
    [
        (50, Color.FromRgb(0x3C, 0xC4, 0x7C)),
        (75, Color.FromRgb(0xF2, 0xB1, 0x34)),
        (95, Color.FromRgb(0xE5, 0x3E, 0x3E)),
    ];

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);

        var radius = (Math.Min(ActualWidth, ActualHeight) - Thickness) / 2;
        if (radius <= 0)
        {
            return;
        }

        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        drawingContext.DrawEllipse(null, new Pen(TrackBrush, Thickness), center, radius, radius);

        var percent = Math.Clamp(Value, 0, 100);
        var pen = new Pen(CreateBrush(GetColor(percent)), Thickness);
        if (percent >= 99.9)
        {
            // У дуги в полный круг совпадают начало и конец, и WPF её не рисует.
            drawingContext.DrawEllipse(null, pen, center, radius, radius);
        }
        else if (percent > 0)
        {
            drawingContext.DrawGeometry(null, pen, CreateArc(center, radius, percent));
        }
    }

    private static StreamGeometry CreateArc(Point center, double radius, double percent)
    {
        var angle = percent / 100 * 2 * Math.PI;
        var start = new Point(center.X, center.Y - radius);
        var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(start, isFilled: false, isClosed: false);
            context.ArcTo(end, new Size(radius, radius), 0, percent > 50, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static Color GetColor(double percent)
    {
        for (var i = 1; i < ColorStops.Length; i++)
        {
            var (from, fromColor) = ColorStops[i - 1];
            var (to, toColor) = ColorStops[i];
            if (percent <= to)
            {
                var share = Math.Max(0, (percent - from) / (to - from));
                return Color.FromRgb(
                    Mix(fromColor.R, toColor.R, share), Mix(fromColor.G, toColor.G, share), Mix(fromColor.B, toColor.B, share));
            }
        }

        return ColorStops[^1].Color;
    }

    private static byte Mix(byte from, byte to, double share) => (byte)Math.Round(from + (to - from) * share);

    private static SolidColorBrush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
