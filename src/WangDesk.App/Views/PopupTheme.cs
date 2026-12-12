using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;

namespace WangDesk.App.Views;

internal static class PopupTheme
{
    public static readonly SolidColorBrush Text = Brush(0xF6F8FF);
    public static readonly SolidColorBrush Secondary = Brush(0xB8C1D3);
    public static readonly SolidColorBrush Blue = Brush(0x1267DA);
    public static readonly SolidColorBrush Cyan = Brush(0x67CCFF);
    public static readonly SolidColorBrush Mint = Brush(0x64E5BE);
    public static readonly SolidColorBrush Surface = new(Color.FromArgb(20, 255, 255, 255));
    public static readonly SolidColorBrush Track = new(Color.FromArgb(36, 255, 255, 255));

    public static SolidColorBrush Brush(int rgb) =>
        new(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));

    public static Border Panel()
    {
        var panel = new Border
        {
            Width = 324,
            CornerRadius = new CornerRadius(24),
            Padding = new Thickness(20, 18, 20, 18),
            BorderBrush = new LinearGradientBrush(
                Color.FromArgb(100, 255, 255, 255), Color.FromArgb(32, 255, 255, 255), 65),
            BorderThickness = new Thickness(1),
            Background = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(0.75, 1),
                GradientStops =
                {
                    new(Color.FromArgb(250, 47, 57, 77), 0),
                    new(Color.FromArgb(248, 29, 34, 47), 0.52),
                    new(Color.FromArgb(250, 23, 26, 36), 1)
                }
            }
        };
        TextBlock.SetFontFamily(panel, new System.Windows.Media.FontFamily("Segoe UI, Microsoft YaHei UI"));
        return panel;
    }

    public static Image AppIcon(double size)
    {
        var icon = new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/WangDesk.App;component/assets/app.png")),
            Width = size, Height = size
        };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        return icon;
    }

    private static readonly ControlTemplate ButtonTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
            <Grid>
                <Border Background="{TemplateBinding Background}" CornerRadius="21"/>
                <Border x:Name="Highlight" CornerRadius="21"/>
                <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Grid>
            <ControlTemplate.Triggers>
                <Trigger Property="IsMouseOver" Value="True">
                    <Setter TargetName="Highlight" Property="Background" Value="#1CFFFFFF"/>
                </Trigger>
                <Trigger Property="IsPressed" Value="True">
                    <Setter TargetName="Highlight" Property="Background" Value="#30000000"/>
                </Trigger>
                <Trigger Property="IsEnabled" Value="False">
                    <Setter Property="Opacity" Value="0.45"/>
                </Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    public static Button ActionButton(string label, double width, bool primary = false) => new()
    {
        Content = label, Width = width, Height = 42,
        Background = primary ? Blue : Surface, Foreground = Text,
        FontSize = 14, FontWeight = FontWeights.SemiBold,
        Cursor = System.Windows.Input.Cursors.Hand, Template = ButtonTemplate
    };
}
