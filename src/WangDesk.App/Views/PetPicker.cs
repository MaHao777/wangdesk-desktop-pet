using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using WangDesk.App.Animations;
using WangDesk.App.Models;

using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace WangDesk.App.Views;

public partial class PomodoroPopupWindow
{
    private FrameworkElement BuildPetPicker()
    {
        var settings = _settingsService.CurrentSettings;
        var panel = new DockPanel();
        var filters = new UniformGrid { Columns = 5 };
        DockPanel.SetDock(filters, Dock.Top);
        panel.Children.Add(filters);
        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Children.Add(footer);
        var caption = new TextBlock { Foreground = PopupTheme.Text, FontSize = 13, Margin = new Thickness(0, 4, 0, 6) };
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        caption.TextTrimming = TextTrimming.CharacterEllipsis;
        footer.Children.Add(caption);
        var edit = PopupTheme.ActionButton("打开宠物工坊", 282, true);
        edit.Click += (_, _) =>
        {
            Close();
            PetWorkshop.Open(_settingsService);
        };
        footer.Children.Add(edit);
        var grid = new UniformGrid { Columns = 3, VerticalAlignment = VerticalAlignment.Top };
        var scroll = new ScrollViewer
        {
            Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Margin = new Thickness(0, 8, 0, 8)
        };
        scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = (Style)System.Windows.Markup.XamlReader.Parse("""
            <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                   xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="ScrollBar">
                <Setter Property="Width" Value="9"/>
                <Setter Property="Template">
                    <Setter.Value>
                        <ControlTemplate TargetType="ScrollBar">
                            <Track x:Name="PART_Track" Orientation="Vertical" IsDirectionReversed="True">
                                <Track.DecreaseRepeatButton>
                                    <RepeatButton Opacity="0" Command="ScrollBar.PageUpCommand"/>
                                </Track.DecreaseRepeatButton>
                                <Track.Thumb>
                                    <Thumb>
                                        <Thumb.Template>
                                            <ControlTemplate TargetType="Thumb">
                                                <Border CornerRadius="3" Margin="2,0" Background="#55B8C1D3"/>
                                            </ControlTemplate>
                                        </Thumb.Template>
                                    </Thumb>
                                </Track.Thumb>
                                <Track.IncreaseRepeatButton>
                                    <RepeatButton Opacity="0" Command="ScrollBar.PageDownCommand"/>
                                </Track.IncreaseRepeatButton>
                            </Track>
                        </ControlTemplate>
                    </Setter.Value>
                </Setter>
            </Style>
            """);
        panel.Children.Add(scroll);
        var preview = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        System.Windows.Controls.Image? hovered = null;
        PetLook? look = null;
        int frame = 16;
        preview.Tick += (_, _) =>
        {
            if (hovered == null || !hovered.IsVisible || !PopupMotion.Enabled)
            {
                preview.Stop();
                return;
            }
            frame = (frame + 4) % PetAnimationGenerator.FrameCount;
            hovered.Source = PetAnimationGenerator.Render(look!, frame);
        };
        panel.Unloaded += (_, _) => preview.Stop();
        int filter = settings.CustomPet == null ? 0 : 4;
        void Populate()
        {
            preview.Stop();
            hovered = null;
            grid.Children.Clear();
            scroll.ScrollToTop();
            for (int i = 0; i < filters.Children.Count; i++)
                ((System.Windows.Controls.Button)filters.Children[i]).Background =
                    i == filter ? PopupTheme.Blue : PopupTheme.Surface;
            caption.Text = "当前桌宠 · " + settings.CurrentPet.Name;
            if (filter == 4 && settings.SavedPets.Count == 0)
                caption.Text = "在工坊保存后，桌宠会出现在这里";
            var source = filter == 4 ? settings.SavedPets.AsEnumerable() : PetProfile.Catalog;
            foreach (var pet in source)
            {
                int category = pet.Look.Species switch { Species.Dog => 1, Species.Cat => 2, _ => 3 };
                if (filter is > 0 and < 4 && category != filter) continue;
                var button = PopupTheme.ActionButton(pet.Name, 82, pet == settings.CurrentPet);
                button.Height = 82;
                button.Margin = new Thickness(2);
                button.ToolTip = pet.Name;
                System.Windows.Automation.AutomationProperties.SetName(button, pet.Name);
                var content = new StackPanel();
                var image = new System.Windows.Controls.Image
                {
                    Width = 50, Height = 50, Source = PetAnimationGenerator.Render(pet.Look, 16)
                };
                content.Children.Add(image);
                content.Children.Add(new TextBlock
                {
                    Text = pet.Name, MaxWidth = 76, TextTrimming = TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Center
                });
                button.Content = content;
                button.MouseEnter += (_, _) =>
                {
                    if (!PopupMotion.Enabled) return;
                    hovered = image;
                    look = pet.Look;
                    preview.Start();
                };
                button.MouseLeave += (_, _) =>
                {
                    if (hovered != image) return;
                    preview.Stop();
                    hovered = null;
                    image.Source = PetAnimationGenerator.Render(pet.Look, 16);
                };
                button.Click += (_, _) =>
                {
                    if (filter == 4) settings.CustomPet = pet;
                    else
                    {
                        settings.CustomPet = null;
                        settings.Pet = (PetKind)Array.IndexOf(PetProfile.Catalog, pet);
                    }
                    _settingsService.SaveSettings();
                    foreach (System.Windows.Controls.Button item in grid.Children)
                        item.Background = item == button ? PopupTheme.Blue : PopupTheme.Surface;
                    caption.Text = "当前桌宠 · " + pet.Name;
                };
                grid.Children.Add(button);
            }
        }
        foreach (string label in new[] { "全部", "狗狗", "猫咪", "其他", "收藏" })
        {
            int index = filters.Children.Count;
            var button = PopupTheme.ActionButton(label, 53);
            button.Height = 32;
            button.Click += (_, _) => { filter = index; Populate(); };
            filters.Children.Add(button);
        }
        Populate();
        return panel;
    }
}
