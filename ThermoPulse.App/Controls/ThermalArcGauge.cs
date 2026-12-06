using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace ThermoPulse.App.Controls;

/// <summary>
/// Precision 240-degree vector radial thermal gauge with smooth sweep animation.
/// </summary>
public sealed class ThermalArcGauge : Grid
{
    private const double StartAngleDeg = 150.0;
    private const double MaxSweepDeg = 240.0;

    private readonly Path _trackPath;
    private readonly Path _valuePath;
    private readonly DropShadowEffect _glowEffect;
    private double _currentFraction;

    public static readonly DependencyProperty AnimatedFractionProperty =
        DependencyProperty.Register(
            nameof(AnimatedFraction),
            typeof(double),
            typeof(ThermalArcGauge),
            new PropertyMetadata(0.0, OnAnimatedFractionChanged));

    public double AnimatedFraction
    {
        get => (double)GetValue(AnimatedFractionProperty);
        set => SetValue(AnimatedFractionProperty, value);
    }

    public ThermalArcGauge()
    {
        Width = 136;
        Height = 120;

        _trackPath = new Path
        {
            Stroke = new SolidColorBrush(WpfColor.FromArgb(45, 148, 163, 184)),
            StrokeThickness = 8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Fill = WpfBrushes.Transparent
        };

        _glowEffect = new DropShadowEffect
        {
            BlurRadius = 12,
            ShadowDepth = 0,
            Opacity = 0.45,
            Color = WpfColor.FromRgb(16, 185, 129)
        };

        _valuePath = new Path
        {
            Stroke = new SolidColorBrush(WpfColor.FromRgb(16, 185, 129)),
            StrokeThickness = 8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Fill = WpfBrushes.Transparent,
            Effect = _glowEffect
        };

        Children.Add(_trackPath);
        Children.Add(_valuePath);

        Loaded += (_, _) => RebuildGeometry();
    }

    public void UpdateValue(float? tempC, WpfColor accentColor)
    {
        double targetFraction = tempC.HasValue
            ? Math.Clamp((tempC.Value - 30.0) / 70.0, 0.04, 1.0)
            : 0.0;

        if (_valuePath.Stroke is SolidColorBrush brush)
        {
            if (brush.Color != accentColor)
            {
                _valuePath.Stroke = new SolidColorBrush(accentColor);
            }
        }
        _glowEffect.Color = accentColor;

        if (Math.Abs(targetFraction - _currentFraction) > 0.002)
        {
            _currentFraction = targetFraction;
            var anim = new DoubleAnimation(targetFraction, TimeSpan.FromMilliseconds(320))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            BeginAnimation(AnimatedFractionProperty, anim);
        }
        else
        {
            RebuildGeometry();
        }
    }

    public void SetImmediateValue(float? tempC, WpfColor accentColor)
    {
        double targetFraction = tempC.HasValue
            ? Math.Clamp((tempC.Value - 30.0) / 70.0, 0.04, 1.0)
            : 0.0;

        BeginAnimation(AnimatedFractionProperty, null);
        AnimatedFraction = targetFraction;
        _currentFraction = targetFraction;
        _valuePath.Stroke = new SolidColorBrush(accentColor);
        _glowEffect.Color = accentColor;
        RebuildGeometry();
    }

    /// <summary>
    /// Computes start/end points and large-arc flag for a circular arc.
    /// </summary>
    public static (WpfPoint Start, WpfPoint End, bool IsLargeArc) ComputeArcGeometry(
        double centerX,
        double centerY,
        double radius,
        double startAngleDeg,
        double sweepAngleDeg)
    {
        double clampedSweep = Math.Clamp(sweepAngleDeg, 0.1, 359.9);
        double startRad = startAngleDeg * Math.PI / 180.0;
        double endRad = (startAngleDeg + clampedSweep) * Math.PI / 180.0;

        var start = new WpfPoint(
            centerX + radius * Math.Cos(startRad),
            centerY + radius * Math.Sin(startRad));
        var end = new WpfPoint(
            centerX + radius * Math.Cos(endRad),
            centerY + radius * Math.Sin(endRad));

        return (start, end, clampedSweep > 180.0);
    }

    private static void OnAnimatedFractionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ThermalArcGauge gauge)
        {
            gauge.RebuildGeometry();
        }
    }

    private void RebuildGeometry()
    {
        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = ActualHeight > 0 ? ActualHeight : Height;
        double cx = w / 2.0;
        double cy = h / 2.0 + 6.0;
        double radius = Math.Max(20.0, Math.Min(w, h) / 2.0 - 10.0);

        _trackPath.Data = BuildArcPath(cx, cy, radius, StartAngleDeg, MaxSweepDeg);

        double activeSweep = MaxSweepDeg * Math.Clamp(AnimatedFraction, 0.0, 1.0);
        _valuePath.Data = activeSweep >= 1.0
            ? BuildArcPath(cx, cy, radius, StartAngleDeg, activeSweep)
            : Geometry.Empty;
    }

    private static Geometry BuildArcPath(double cx, double cy, double radius, double startDeg, double sweepDeg)
    {
        var (start, end, isLargeArc) = ComputeArcGeometry(cx, cy, radius, startDeg, sweepDeg);
        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(start, isFilled: false, isClosed: false);
            ctx.ArcTo(end, new WpfSize(radius, radius), 0, isLargeArc, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }
        geometry.Freeze();
        return geometry;
    }
}
