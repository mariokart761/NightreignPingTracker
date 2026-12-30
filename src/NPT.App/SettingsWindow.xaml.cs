using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace NPT.App;

/// <summary>
/// 設定畫面。編輯的是設定的複本，按「套用 / 確定」才寫回正在使用的設定並存檔。
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly AppSettings _live;
    private readonly AppSettings _edit;
    private readonly Action _applied;
    private readonly Action _calibrate;

    public SettingsWindow(AppSettings live, Action applied, Action calibrate)
    {
        _live = live;
        _edit = live.Clone();
        _applied = applied;
        _calibrate = calibrate;

        InitializeComponent();
        DataContext = _edit;
        AutoStartBox.IsChecked = AutoStart.IsEnabled;
        VersionText.Text = "v" + (Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "?");
        Loaded += (_, _) => RefreshSwatches();
    }

    private void RefreshSwatches()
    {
        foreach (var border in FindSwatches(this))
        {
            if (border.Tag is string prop && ColorProperty(prop) is { } p
                && p.GetValue(_edit) is string hex
                && ColorConverter.ConvertFromString(hex) is Color c)
            {
                border.Background = new SolidColorBrush(c);
            }
        }
    }

    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Border { Tag: string prop } || ColorProperty(prop) is not { } p) return;

        var current = ColorConverter.ConvertFromString((string)p.GetValue(_edit)!) is Color c ? c : Colors.White;
        using var dialog = new Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.Color.FromArgb(current.A, current.R, current.G, current.B),
        };
        if (dialog.ShowDialog() != Forms.DialogResult.OK) return;

        var picked = dialog.Color;
        p.SetValue(_edit, $"#FF{picked.R:X2}{picked.G:X2}{picked.B:X2}");
        RefreshSwatches();
    }

    private void ResetPanel_Click(object sender, RoutedEventArgs e)
    {
        _edit.PanelRight = AppSettings.DefaultPanelRight;
        _edit.PanelTop = AppSettings.DefaultPanelTop;
    }

    private void Calibrate_Click(object sender, RoutedEventArgs e)
    {
        if (!TryApply()) return;
        Close();
        _calibrate();
    }

    private void Apply_Click(object sender, RoutedEventArgs e) => TryApply();

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (TryApply()) Close();
    }

    // 視窗以 Show() 開啟（非對話方塊），IsCancel 不會自動關閉視窗，必須自己呼叫 Close()。
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>顯示開關在視窗外（熱鍵 / 系統匣）被切換：同步到複本，避免套用時蓋回舊值。</summary>
    public void SyncOverlayEnabled()
    {
        _edit.OverlayEnabled = _live.OverlayEnabled;
        OverlayEnabledBox.GetBindingExpression(CheckBox.IsCheckedProperty)?.UpdateTarget();
    }

    /// <summary>面板在校準模式被拖曳：同步到複本，避免套用時蓋回舊位置。</summary>
    public void SyncPanelPosition()
    {
        _edit.PanelRight = _live.PanelRight;
        _edit.PanelTop = _live.PanelTop;
    }

    /// <summary>無法轉成數字的輸入不會寫進 <see cref="_edit"/>（仍是上一個有效值），所以要直接檢查輸入框。</summary>
    private string? ValidateInput()
    {
        foreach (var (box, name) in new[] { (GoodBelowBox, "良好"), (PlayableBelowBox, "可玩"), (RiskyBelowBox, "有風險") })
        {
            if (!Validation.GetHasError(box)) continue;
            box.Focus();
            box.SelectAll();
            return $"「{name}」門檻必須是數字。";
        }
        return _edit.Validate();
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }

    /// <returns>全部成功才回傳 true；false 時錯誤已顯示，視窗應保持開啟。</returns>
    private bool TryApply()
    {
        if (ValidateInput() is { } error)
        {
            ShowError(error);
            return false;
        }
        ErrorText.Visibility = Visibility.Collapsed;

        _live.CopyFrom(_edit);
        _live.Save();
        _applied();
        try
        {
            AutoStart.Set(AutoStartBox.IsChecked == true);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            ShowError("其他設定已儲存，但無法寫入開機啟動設定：" + ex.Message);
            return false;
        }
        return true;
    }

    private static PropertyInfo? ColorProperty(string name)
    {
        var p = typeof(AppSettings).GetProperty(name);
        return p?.PropertyType == typeof(string) && name.StartsWith("Color", StringComparison.Ordinal) ? p : null;
    }

    private static System.Collections.Generic.IEnumerable<Border> FindSwatches(DependencyObject root)
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Border { Tag: string } b) yield return b;
            foreach (var nested in FindSwatches(child)) yield return nested;
        }
    }
}
