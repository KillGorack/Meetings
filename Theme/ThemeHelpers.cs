using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Meetings.Theme;

/// <summary>Icon names (Lucide PNGs in Icons/, ISC license). Same set on every platform; no system icon font needed.
/// To add one: export the Lucide SVG as a 96x96 white PNG with stroke-width 1.25 into Icons/.</summary>
public static class Icons
{
    private static readonly Dictionary<string, Bitmap> Cache = new();
    private static readonly string Assembly = typeof(Icons).Assembly.GetName().Name!;

    public static Bitmap Load(string name)
    {
        if (!Cache.TryGetValue(name, out var bmp))
            Cache[name] = bmp = new Bitmap(AssetLoader.Open(new Uri($"avares://{Assembly}/Icons/{name}.png")));
        return bmp;
    }
}

/// <summary>An icon drawn in its Foreground color: &lt;ui:Icon Kind="info" Size="16" Foreground="..." /&gt;.
/// Icon buttons use it in their template with Kind = the button's Tag.</summary>
public class Icon : Control
{
    public static readonly StyledProperty<string?> KindProperty = AvaloniaProperty.Register<Icon, string?>(nameof(Kind));
    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<Icon, double>(nameof(Size), 18);
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Icon>();

    public string? Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    static Icon()
    {
        AffectsRender<Icon>(KindProperty, ForegroundProperty);
        AffectsMeasure<Icon>(SizeProperty);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    public override void Render(DrawingContext context)
    {
        if (string.IsNullOrEmpty(Kind) || Foreground is null) return;
        var rect = new Rect(0, 0, Size, Size);
        using (context.PushOpacityMask(new ImageBrush(Icons.Load(Kind)) { Stretch = Stretch.Uniform }, rect))
            context.FillRectangle(Foreground, rect);
    }
}

/// <summary>Height -> CornerRadius(height / 2). Makes any button a pill at any height.</summary>
public sealed class PillCornerConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is double h && h > 0 ? new CornerRadius(h / 2) : new CornerRadius(18);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Picks a tag's color from data: &lt;Label Classes="tag" ui:TagKind.Kind="{Binding StatusTag}" /&gt;.
/// Kind = neutral | primary | success | warning | danger | info (sets that class on the Label).</summary>
public static class TagKind
{
    private static readonly string[] Kinds = ["neutral", "primary", "success", "warning", "danger", "info"];

    public static readonly AttachedProperty<string?> KindProperty =
        AvaloniaProperty.RegisterAttached<StyledElement, string?>("Kind", typeof(TagKind));

    static TagKind()
    {
        KindProperty.Changed.AddClassHandler<StyledElement>((el, e) =>
        {
            foreach (var k in Kinds) el.Classes.Set(k, Equals(e.NewValue, k));
        });
    }

    public static string? GetKind(StyledElement el) => el.GetValue(KindProperty);
    public static void SetKind(StyledElement el, string? value) => el.SetValue(KindProperty, value);
}

/// <summary>Light/dark switch: Light and Dark dictionaries in Styles/Colors.axaml.</summary>
public static class ThemeManager
{
    public static bool IsDark => Application.Current!.ActualThemeVariant == ThemeVariant.Dark;

    public static void Apply(bool dark) =>
        Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;

    public static void Toggle() => Apply(!IsDark);
}
