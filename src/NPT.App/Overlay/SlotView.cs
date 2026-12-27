using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using NPT.Core;

namespace NPT.App.Overlay;

/// <summary>畫面上的一個隊友標記：「● 85 ms  名稱  RELAY」。</summary>
internal sealed class SlotView : Border
{
    private readonly TextBlock _dot = new() { Text = "●", Margin = new Thickness(0, 0, 4, 0) };
    private readonly TextBlock _ping = new() { FontWeight = FontWeights.Bold };
    private readonly TextBlock _name = new() { Margin = new Thickness(8, 0, 0, 0), Opacity = 0.85 };
    private readonly TextBlock _tag = new() { Margin = new Thickness(6, 0, 0, 0), Opacity = 0.7 };

    public int Index { get; }

    public SlotView(int index)
    {
        Index = index;
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var tb in new[] { _dot, _ping, _name, _tag })
        {
            tb.Foreground = Brushes.White;
            tb.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(tb);
        }
        Child = panel;
        Padding = new Thickness(4, 1, 6, 1);
        CornerRadius = new CornerRadius(3);
        // 文字陰影，讓雪地等亮背景上也看得清楚。
        Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 4, Opacity = 1, Color = Colors.Black };
    }

    public void SetFontSize(double size)
    {
        _ping.FontSize = size;
        _dot.FontSize = size * 0.7;
        _name.FontSize = size * 0.75;
        _tag.FontSize = size * 0.6;
    }

    public void ShowPeer(PeerSnapshot? peer, AppSettings s, bool calibrating)
    {
        Background = calibrating ? new SolidColorBrush(Color.FromArgb(0xAA, 0x20, 0x40, 0x80)) : Brushes.Transparent;

        if (peer is null)
        {
            Visibility = calibrating ? Visibility.Visible : Visibility.Collapsed;
            _dot.Visibility = Visibility.Collapsed;
            _ping.Text = $"隊友 {Index + 1}";
            _ping.Foreground = Brushes.White;
            _name.Text = "";
            _tag.Text = "";
            return;
        }

        Visibility = Visibility.Visible;
        var grade = PingGrading.Grade(peer.PingMs, s.GoodBelowMs, s.PlayableBelowMs, s.RiskyBelowMs);
        var brush = BrushFor(grade, s);

        _ping.Text = peer.PingMs is { } p ? $"{p:0} ms" : (peer.Connected ? "… ms" : "連線中");
        _ping.Foreground = brush;

        _dot.Visibility = s.ShowQuality && peer.Quality is not null ? Visibility.Visible : Visibility.Collapsed;
        _dot.Foreground = QualityBrush(peer.Quality);

        _name.Text = s.ShowName ? peer.Name : "";
        _tag.Text = peer.Relayed == true ? "RELAY" : "";
    }

    private static Brush BrushFor(PingGrade g, AppSettings s) => Parse(g switch
    {
        PingGrade.Good => s.ColorGood,
        PingGrade.Playable => s.ColorPlayable,
        PingGrade.Risky => s.ColorRisky,
        PingGrade.Unplayable => s.ColorUnplayable,
        _ => s.ColorUnknown,
    });

    /// <summary>品質 ≈ 1 − 封包遺失率。</summary>
    private static Brush QualityBrush(double? q) => q switch
    {
        >= 0.98 => Brushes.LimeGreen,
        >= 0.90 => Brushes.Gold,
        not null => Brushes.OrangeRed,
        _ => Brushes.Gray,
    };

    private static Brush Parse(string hex)
    {
        try { return (Brush)new BrushConverter().ConvertFromString(hex)!; }
        catch (System.FormatException) { return Brushes.White; }
    }
}
