using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Shapes;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace StreakUp.App.Controls;

/// <summary>Shield-shaped badge with the streak length it rewards.</summary>
public sealed partial class ShieldBadge : Grid
{
    private readonly Path _shield = new();
    private readonly TextBlock _number = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        FontWeight = FontWeights.ExtraBold,
        FontSize = 14,
        Margin = new Thickness(0, 0, 0, 6),
    };

    public static readonly DependencyProperty NumberProperty = DependencyProperty.Register(
        nameof(Number), typeof(string), typeof(ShieldBadge), new PropertyMetadata(string.Empty, OnChanged));

    public static readonly DependencyProperty EarnedProperty = DependencyProperty.Register(
        nameof(Earned), typeof(bool), typeof(ShieldBadge), new PropertyMetadata(false, OnChanged));

    public static readonly DependencyProperty BrushKeyProperty = DependencyProperty.Register(
        nameof(BrushKey), typeof(string), typeof(ShieldBadge), new PropertyMetadata("SuAccentBrush", OnChanged));

    public string Number { get => (string)GetValue(NumberProperty); set => SetValue(NumberProperty, value); }
    public bool Earned { get => (bool)GetValue(EarnedProperty); set => SetValue(EarnedProperty, value); }
    public string BrushKey { get => (string)GetValue(BrushKeyProperty); set => SetValue(BrushKeyProperty, value); }

    public ShieldBadge()
    {
        Width = 46;
        Height = 52;
        _shield.Data = ThemeTokens.Geometry(ThemeTokens.Shield);
        var box = new Viewbox { Child = new Grid { Width = 24, Height = 28, Children = { _shield } } };
        Children.Add(box);
        Children.Add(_number);
        ActualThemeChanged += (_, _) => Update();
        Update();
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((ShieldBadge)d).Update();

    private void Update()
    {
        _shield.Fill = ThemeTokens.Brush(this, Earned ? BrushKey : "SuBadgeLockedBrush");
        _number.Foreground = ThemeTokens.Brush(this, "SuBadgeTextBrush");
        _number.FontFamily = ThemeTokens.Font("SuFontExtraBold");
        _number.Text = Number;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(this, Earned ? "Earned" : "Locked");
    }

    protected override Microsoft.UI.Xaml.Automation.Peers.AutomationPeer OnCreateAutomationPeer() =>
        new DrawnElementPeer(this, Microsoft.UI.Xaml.Automation.Peers.AutomationControlType.Image);
}
