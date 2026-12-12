using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using WangDesk.App.Animations;
using WangDesk.App.Models;
using WangDesk.App.Services;
using Button = System.Windows.Controls.Button;
using Image = System.Windows.Controls.Image;
using TextBox = System.Windows.Controls.TextBox;
using Clipboard = System.Windows.Clipboard;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace WangDesk.App.Views;

internal sealed class PetWorkshop : Window
{
    private readonly ISettingsService _service;
    private readonly PetProfile _original;
    private PetLook _look;
    private readonly Image _large = new() { Width = 112, Height = 112 };
    private readonly Image _small = new() { Width = 16, Height = 16 };
    private readonly TextBox _name = new()
    {
        MaxLength = 16, Width = 136, Height = 32, FontSize = 15,
        VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 0, 6, 0),
        Background = PopupTheme.Surface, Foreground = PopupTheme.Text, BorderBrush = PopupTheme.Track,
        CaretBrush = PopupTheme.Text, ToolTip = "宠物名字，最多 16 个字符"
    };
    private readonly StackPanel _options = new() { Height = 160 };
    private readonly UniformGrid _tabs = new() { Columns = 3 };
    private readonly TextBlock _message = Label("可从剪贴板导入 WD1 分享码");
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private int _frame = 16;
    private int _tab;

    internal static void Open(ISettingsService service)
    {
        var existing = System.Windows.Application.Current.Windows.OfType<PetWorkshop>().FirstOrDefault();
        if (existing != null) { existing.Activate(); return; }
        new PetWorkshop(service).Show();
    }

    internal PetWorkshop(ISettingsService service)
    {
        _service = service;
        _original = service.CurrentSettings.CurrentPet;
        _look = _original.Look;
        _name.Text = _original.Name;
        Title = "WangDesk · 宠物工坊";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = PopupTheme.Panel();
        Content = panel;
        var stack = new StackPanel();
        panel.Child = new ScrollViewer
        {
            MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height - 64),
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = stack
        };
        var header = new DockPanel();
        var close = ActionButton("×", 32, Close);
        close.ToolTip = "关闭";
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(PopupTheme.AppIcon(32));
        var title = Label("  宠物工坊");
        title.FontSize = 18;
        title.Foreground = PopupTheme.Text;
        title.MouseLeftButtonDown += (_, _) => DragMove();
        header.Children.Add(title);
        stack.Children.Add(header);
        var preview = new Grid { Margin = new Thickness(0, 8, 0, 8) };
        _large.HorizontalAlignment = HorizontalAlignment.Left;
        preview.Children.Add(_large);
        var details = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
        };
        details.Children.Add(_name);
        details.Children.Add(Row(Label("托盘预览"), _small));
        details.Children.Add(Row(ActionButton("随机", 64, Randomize),
            ActionButton("重置", 64, () => Load(_original))));
        preview.Children.Add(details);
        stack.Children.Add(new Border
        {
            Background = PopupTheme.Surface, CornerRadius = new CornerRadius(16),
            Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 12, 0, 12), Child = preview
        });
        foreach (var text in new[] { "外形", "毛色", "神态与配饰" })
        {
            int index = _tabs.Children.Count;
            _tabs.Children.Add(ActionButton(text, 90, () => { _tab = index; RefreshOptions(); }));
        }
        stack.Children.Add(_tabs);
        stack.Children.Add(_options);
        stack.Children.Add(Row(ActionButton("复制分享码", 136, Copy), ActionButton("粘贴导入", 136, Paste)));
        _message.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(_message);
        var save = PopupTheme.ActionButton("保存到收藏并使用", 282, true);
        save.Click += (_, _) => Save(false);
        stack.Children.Add(save);
        if (service.CurrentSettings.CustomPet != null)
        {
            var delete = ActionButton("删除原收藏", 136, Delete);
            delete.Foreground = PopupTheme.Brush(0xFF8986);
            stack.Children.Add(Row(ActionButton("更新原收藏", 136, () => Save(true)), delete));
        }
        RefreshOptions();
        _timer.Tick += (_, _) =>
        {
            if (!PopupMotion.Enabled) { _timer.Stop(); _frame = 16; }
            else _frame = (_frame + 4) % PetAnimationGenerator.FrameCount;
            Draw();
        };
        Loaded += (_, _) => { PopupMotion.Open(panel); if (PopupMotion.Enabled) _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
    }

    private static TextBlock Label(string text) => new()
    {
        Text = text, Foreground = PopupTheme.Secondary, FontSize = 13,
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 6)
    };

    private static Button ActionButton(string text, int width, Action action)
    {
        var button = PopupTheme.ActionButton(text, width);
        button.Height = 32;
        button.FontSize = 13;
        button.Click += (_, _) => action();
        return button;
    }

    private static UniformGrid Row(params UIElement[] items)
    {
        var row = new UniformGrid { Rows = 1, Height = 40 };
        foreach (var item in items) row.Children.Add(item);
        return row;
    }

    private void Draw()
    {
        _large.Source = PetAnimationGenerator.Render(_look, _frame);
        _small.Source = PetAnimationGenerator.Render(_look, _frame, true);
    }

    private void Load(PetProfile pet)
    {
        _look = pet.Look;
        _name.Text = pet.Name;
        _message.Text = "预览中，保存后生效";
        RefreshOptions();
    }

    private void RefreshOptions()
    {
        Draw();
        _options.Children.Clear();
        for (int i = 0; i < _tabs.Children.Count; i++)
            ((Button)_tabs.Children[i]).Background = i == _tab ? PopupTheme.Blue : PopupTheme.Surface;
        switch (_tab)
        {
            case 0:
                Choice("物种", _look.Species, "狗 猫 兔子 狐狸 仓鼠 熊猫", v => _look with { Species = v });
                Choice("体型", _look.Body, "标准 圆润 短腿 修长", v => _look with { Body = v });
                Choice("耳朵", _look.Ears, "卷毛 立耳 垂耳 圆耳 长耳 折耳", v => _look with { Ears = v });
                Choice("尾巴", _look.Tail, "绒球 卷尾 白尾尖 长尾 短尾 蓬松", v => _look with { Tail = v });
                break;
            case 1:
                Choice("花纹", _look.Coat, "纯色 鞍斑 三花 虎斑 面罩 斑点 双色", v => _look with { Coat = v });
                ColorRow("主毛色", _look.Fur, v => _look with { Fur = v });
                ColorRow("副毛色", _look.Shade, v => _look with { Shade = v });
                ColorRow("配饰色", _look.Accent, v => _look with { Accent = v });
                break;
            default:
                Choice("眼睛", _look.Eyes, "亮眼 豆豆眼 开心 困倦", v => _look with { Eyes = v });
                Choice("配饰", _look.Accessory, "项圈 无 围巾 蝴蝶结 铃铛 帽子", v => _look with { Accessory = v });
                Choice("动作", _look.Gait, "奔跑 走路 蹦跳", v => _look with { Gait = v });
                break;
        }
    }

    private void Choice<T>(string title, T current, string names, Func<T, PetLook> change) where T : struct, Enum
    {
        var labels = names.Split(' ');
        var values = Enum.GetValues<T>();
        int index = Array.IndexOf(values, current);
        var value = Label(labels[index]);
        value.HorizontalAlignment = HorizontalAlignment.Center;
        value.Foreground = PopupTheme.Text;
        void Step(int delta)
        {
            index = (index + delta + values.Length) % values.Length;
            value.Text = labels[index];
            _look = change(values[index]);
            Draw();
        }
        _options.Children.Add(Row(Label(title), ActionButton("‹", 40, () => Step(-1)),
            value, ActionButton("›", 40, () => Step(1))));
    }

    private void ColorRow(string title, int rgb, Func<int, PetLook> change)
    {
        var swatch = new Border { Background = PopupTheme.Brush(rgb), Width = 46, Height = 24, CornerRadius = new(12) };
        var choose = ActionButton("取色", 62, () =>
        {
            using var dialog = new System.Windows.Forms.ColorDialog
            {
                FullOpen = true, Color = System.Drawing.Color.FromArgb(rgb | unchecked((int)0xff000000))
            };
            if (dialog.ShowDialog(new WindowOwner(this)) != System.Windows.Forms.DialogResult.OK) return;
            _look = change(dialog.Color.ToArgb() & 0xffffff);
            RefreshOptions();
        });
        _options.Children.Add(Row(Label(title), swatch, Label($"#{rgb:X6}"), choose));
    }

    private sealed class WindowOwner(Window window) : System.Windows.Forms.IWin32Window
    {
        public IntPtr Handle => new System.Windows.Interop.WindowInteropHelper(window).Handle;
    }

    private void Randomize()
    {
        T Pick<T>() where T : struct, Enum => Random.Shared.GetItems(Enum.GetValues<T>(), 1)[0];
        var palette = PetProfile.Catalog[Random.Shared.Next(PetProfile.Catalog.Length)].Look;
        _look = _look with
        {
            Body = Pick<Build>(), Ears = Pick<Ears>(), Tail = Pick<TailStyle>(), Coat = Pick<Coat>(),
            Eyes = Pick<Eyes>(), Accessory = Pick<Accessory>(), Gait = Pick<Gait>(),
            Fur = palette.Fur, Shade = palette.Shade, Accent = Random.Shared.Next(0x1000000)
        };
        RefreshOptions();
    }

    private PetProfile? Draft()
    {
        var pet = new PetProfile(_name.Text.Trim(), _look);
        if (pet.Valid()) return pet;
        _message.Text = "请填写 1 至 16 个字符的名字";
        return null;
    }

    private void Copy()
    {
        if (Draft() is not { } pet) return;
        try
        {
            Clipboard.SetText(PetCode.Encode(pet));
            _message.Text = "分享码已复制，包含名字和外观";
        }
        catch (System.Runtime.InteropServices.ExternalException) { _message.Text = "剪贴板忙，请重试"; }
    }

    private void Paste()
    {
        try
        {
            if (PetCode.Decode(Clipboard.GetText().Trim()) is { } pet) Load(pet);
            else _message.Text = "剪贴板中没有有效的 WD1 分享码";
        }
        catch (System.Runtime.InteropServices.ExternalException) { _message.Text = "剪贴板忙，请重试"; }
    }

    private void Save(bool replace)
    {
        if (Draft() is not { } pet) return;
        var settings = _service.CurrentSettings;
        if (replace) settings.SavedPets.Remove(_original);
        if (!settings.SavedPets.Contains(pet)) settings.SavedPets.Add(pet);
        settings.CustomPet = pet;
        _service.SaveSettings();
        Close();
    }

    private void Delete()
    {
        if (System.Windows.MessageBox.Show(this, $"删除收藏「{_original.Name}」？", Title,
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var settings = _service.CurrentSettings;
        settings.SavedPets.Remove(_original);
        if (settings.CustomPet == _original) settings.CustomPet = null;
        _service.SaveSettings();
        Close();
    }
}
