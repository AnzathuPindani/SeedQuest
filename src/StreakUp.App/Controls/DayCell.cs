using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace StreakUp.App.Controls;

public enum CellState
{
    Done,
    Frozen,
    Missed,
    Open,
    Future,
    Rest,
    /// <summary>A date from the neighbouring month in the calendar grid.</summary>
    Outside,
}

/// <summary>
/// One day in a streak: a lit Sprout, a frozen day, a missed day, today (still open) or a plain date.
/// Shows a Sprout when <see cref="Text"/> is empty (week strip) and the date number otherwise (calendar).
/// </summary>
public sealed partial class DayCell : Grid
{
    private readonly Ellipse _back = new();
    private readonly Viewbox _iconBox = new();
    private readonly Path _sprout = new();
    private readonly Path _seed = new();
    private readonly Path _rain = new() { StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
    private readonly TextBlock _text = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
    private readonly Ellipse _dot = new() { Width = 4, Height = 4, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 5) };

    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(CellState), typeof(DayCell), new PropertyMetadata(CellState.Future, OnChanged));

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(DayCell), new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(DayCell), new PropertyMetadata(string.Empty, OnChanged));

    /// <summary>What a screen reader says, e.g. "Tuesday 15 December, done".</summary>
    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public static readonly DependencyProperty DiameterProperty = DependencyProperty.Register(

        nameof(Diameter), typeof(double), typeof(DayCell), new PropertyMetadata(38.0, OnChanged));

    public CellState State
    {
        get => (CellState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public double Diameter
    {
        get => (double)GetValue(DiameterProperty);
        set => SetValue(DiameterProperty, value);
    }

    public DayCell()
    {
        _sprout.Data = ThemeTokens.Geometry(ThemeTokens.Sprout);
        _seed.Data = ThemeTokens.Geometry(ThemeTokens.SproutSeed);
        _rain.Data = ThemeTokens.Geometry(ThemeTokens.RainCloud);

        var canvas = new Grid { Width = 24, Height = 24 };
        canvas.Children.Add(_sprout);
        canvas.Children.Add(_seed);
        canvas.Children.Add(_rain);
        _iconBox.Child = canvas;

        Children.Add(_back);
        Children.Add(_iconBox);
        Children.Add(_text);
        Children.Add(_dot);

        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        ActualThemeChanged += (_, _) => Update();
        Update();
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((DayCell)d).Update();

    private Brush B(string key) => ThemeTokens.Brush(this, key);

    private void Update()
    {
        Width = Height = Diameter;
        _iconBox.Width = _iconBox.Height = Math.Round(Diameter * (State == CellState.Frozen ? 0.42 : 0.52));

        var showNumber = !string.IsNullOrEmpty(Text);
        _text.Text = Text;

        // Reset to a neutral baseline, then apply the state.
        _back.Fill = null;
        _back.Stroke = null;
        _back.StrokeDashArray = null;
        _back.StrokeThickness = 1;
        _sprout.Fill = null;
        _sprout.Stroke = null;
        _sprout.StrokeThickness = 0;
        _seed.Fill = null;
        _rain.Stroke = null;
        _rain.Fill = null;
        _dot.Fill = null;
        _iconBox.Visibility = Visibility.Visible;
        _text.Visibility = Visibility.Collapsed;
        _text.FontWeight = FontWeights.Normal;
        _text.FontFamily = ThemeTokens.Font("SuFontRegular");
        _text.Foreground = B("SuTextBrush");

        switch (State)
        {
            case CellState.Done:
                _back.Fill = B("SuGrowSoftBrush");
                _sprout.Fill = B("SuSuccessBrush");
                _seed.Fill = B("SuSoilBrush");
                break;

            case CellState.Frozen:
                _back.Fill = B("SuFrozenBackBrush");
                _rain.Stroke = B("SuFrozenForeBrush");
                _rain.Fill = B("SuFrozenForeBrush");
                break;

            case CellState.Open:
                _back.Stroke = B("SuBrandBrush");
                _back.StrokeThickness = 1.5;
                _back.StrokeDashArray = [3, 2];
                if (showNumber)
                {
                    _iconBox.Visibility = Visibility.Collapsed;
                    _text.Visibility = Visibility.Visible;
                    _text.FontWeight = FontWeights.SemiBold;
                    _text.FontFamily = ThemeTokens.Font("SuFontSemiBold");
                }
                else
                {
                    _sprout.Stroke = B("SuBrandBrush");
                    _sprout.StrokeThickness = 1.2;
                }
                break;

            case CellState.Missed:
                _dot.Fill = B("SuMissedBrush");
                if (showNumber)
                {
                    _iconBox.Visibility = Visibility.Collapsed;
                    _text.Visibility = Visibility.Visible;
                    _text.Foreground = B("SuMutedBrush");
                }
                else
                {
                    _back.Stroke = B("SuCardBorderBrush");
                    _sprout.Fill = B("SuCardBorderBrush");
                }
                break;

            default: // Future, Rest, Outside
                if (showNumber)
                {
                    _iconBox.Visibility = Visibility.Collapsed;
                    _text.Visibility = Visibility.Visible;
                    _text.Foreground = State switch
                    {
                        CellState.Outside => B("SuFaintBrush"),
                        CellState.Rest => B("SuMutedBrush"),
                        _ => B("SuTextBrush"),
                    };
                }
                else
                {
                    _back.Stroke = B("SuCardBorderBrush");
                    _sprout.Fill = B("SuCardBorderBrush");
                }
                break;
        }

        AutomationProperties.SetName(this, string.IsNullOrEmpty(Description) ? StateName(State) : Description);
    }

    protected override Microsoft.UI.Xaml.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
        new DrawnElementPeer(this, Microsoft.UI.Xaml.Automation.Peers.AutomationControlType.Image);

    private static string StateName(CellState state) => state switch
    {
        CellState.Done => "Done",
        CellState.Frozen => "Rain day",
        CellState.Missed => "Missed",
        CellState.Open => "Today",
        _ => "Not yet",
    };
}
