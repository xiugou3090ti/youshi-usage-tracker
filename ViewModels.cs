using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using YouShi.Services;

namespace YouShi;

/// <summary>Row shown in the app manager. Toggling the switch writes straight through to settings.</summary>
public sealed class AppRow : INotifyPropertyChanged
{
    private readonly Action<AppRow> _onEnabledChanged;

    public AppRow(TrackedApp app, Action<AppRow> onEnabledChanged)
    {
        App = app;
        _onEnabledChanged = onEnabledChanged;
        AccentBrush = UiHelpers.BrushFromHex(app.Color);
        IconBg = UiHelpers.TintBrush(app.Color, 36);
        CategoryBrush = UiHelpers.BrushFromHex(app.Category == AppCategory.Game ? "#C8F36A" : "#63D7E6");
        CategoryTint = UiHelpers.TintBrush(app.Category == AppCategory.Game ? "#C8F36A" : "#63D7E6", 30);
        Icon = IconService.GetIcon(app);
        Initial = UiHelpers.Initial(app.Name);
    }

    public TrackedApp App { get; }
    public string IndexText { get; set; } = "";
    public string Name => App.Name;
    public string PathText => App.ExePath;
    public string CategoryLabel => App.CategoryLabel;
    public string ToggleCategoryHint => Loc.T("点击在游戏 / 日用之间切换");
    public string EnableHint => Loc.T("打开或关闭这款应用的时长记录");
    public string DeleteHint => Loc.T("从列表中移除");
    public ImageSource? Icon { get; }
    public string Initial { get; }
    public SolidColorBrush AccentBrush { get; }
    public SolidColorBrush IconBg { get; }
    public SolidColorBrush CategoryBrush { get; }
    public SolidColorBrush CategoryTint { get; }

    public bool Enabled
    {
        get => App.Enabled;
        set
        {
            if (App.Enabled == value) return;
            App.Enabled = value;
            OnPropertyChanged();
            _onEnabledChanged(this);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

/// <summary>One immutable row of the period ranking.</summary>
public sealed class RankingRow
{
    public string Id { get; init; } = "";
    public string RankText { get; init; } = "";
    public Brush RankBrush { get; init; } = Brushes.Gray;
    public string Name { get; init; } = "";
    public string TimeText { get; init; } = "";
    public string SubText { get; init; } = "";
    public string ShareText { get; init; } = "";
    public double BarWidth { get; init; }
    public string CategoryLabel { get; init; } = "";
    public Brush AccentBrush { get; init; } = Brushes.Gray;
    public Brush CategoryBrush { get; init; } = Brushes.Gray;
    public Brush CategoryTint { get; init; } = Brushes.Transparent;
    public Brush IconBg { get; init; } = Brushes.Transparent;
    public ImageSource? Icon { get; init; }
    public string Initial { get; init; } = "";
}
