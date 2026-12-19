using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Path = Microsoft.UI.Xaml.Shapes.Path;
using Windows.Foundation;

namespace StreakUp.App.Controls;

/// <summary>A thin ring gauge with a centred percentage, drawn with a single arc path.</summary>
public sealed partial class RingGauge : Grid
{
    private readonly Ellipse _track = new();
    private readonly Path _arc = new() { StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    private readonly TextBlock _label = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 18, FontWeight = FontWeights.SemiBold };

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(RingGauge), new PropertyMetadata(0.0, OnChanged));

    public static readonly DependencyProperty BrushKeyProperty = DependencyProperty.Register(
        nameof(BrushKey), typeof(string), typeof(RingGauge), new PropertyMetadata("SuAccentBrush", OnChanged));

    /// <summary>0 to 1.</summary>
    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Design-token key for the arc colour, so the ring follows the theme.</summary>
    public string BrushKey
    {
        get => (string)GetValue(BrushKeyProperty);
        set => SetValue(BrushKeyProperty, value);
    }

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(RingGauge), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>What the ring measures, read out with its value, e.g. "Completed 86%".</summary>
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    protected override Microsoft.UI.Xaml.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
        new DrawnElementPeer(this, Microsoft.UI.Xaml.Automation.Peers.AutomationControlType.Text);

    public double Size { get; set; } = 88;

    public double Thickness { get; set; } = 8;

    public RingGauge()
    {
        _label.FontFamily = ThemeTokens.Font("SuFontSemiBold");
        Children.Add(_track);
        Children.Add(_arc);
        Children.Add(_label);
        ActualThemeChanged += (_, _) => Update();
        Loaded += (_, _) => Update();
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((RingGauge)d).Update();

    private void Update()
    {
        Width = Height = Size;
        _track.StrokeThickness = _arc.StrokeThickness = Thickness;
        _track.Stroke = ThemeTokens.Brush(this, "SuTrackBrush");
        _arc.Stroke = ThemeTokens.Brush(this, BrushKey);
        _label.Foreground = ThemeTokens.Brush(this, "SuTextBrush");

        var value = Math.Clamp(Value, 0, 1);
        _label.Text = $"{Math.Round(value * 100)}%";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, $"{Label} {_label.Text}".Trim());
        _arc.Data = BuildArc(value);
        _arc.Visibility = value > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Geometry BuildArc(double value)
    {
        var radius = (Size - Thickness) / 2;
        var centre = new Point(Size / 2, Size / 2);
        Point At(double fraction)
        {
            var angle = (fraction * 360 - 90) * Math.PI / 180;
            return new Point(centre.X + radius * Math.Cos(angle), centre.Y + radius * Math.Sin(angle));
        }

        // A single arc cannot close a full circle, so stop just short of 100%.
        var end = Math.Min(value, 0.9999);
        var figure = new PathFigure { StartPoint = At(0), IsClosed = false };
        figure.Segments.Add(new ArcSegment
        {
            Point = At(end),
            Size = new Size(radius, radius),
            IsLargeArc = end > 0.5,
            SweepDirection = SweepDirection.Clockwise,
        });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }
}
