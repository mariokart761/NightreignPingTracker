using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using NPT.Core;

namespace NPT.App.Overlay;

/// <summary>
/// 右上角的隊友 ping 清單。每列：「[RELAY] 名稱　85 ms ●」，向右對齊，
/// 欄位對齊讓多位隊友的數字上下排整齊。
/// </summary>
internal sealed class PeerPanel : Border
{
    private readonly Grid _grid = new();

    public PeerPanel()
    {
        // 欄位：標籤 | 名稱 | ping | 品質點
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Child = _grid;
        Padding = new Thickness(6, 2, 6, 2);
        CornerRadius = new CornerRadius(3);
        // 文字陰影，雪地等亮背景上也看得清楚。
        Effect = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 4, Opacity = 1, Color = Colors.Black };
    }

    /// <param name="peers">已連線的隊友，依加入順序。</param>
    /// <param name="fontSize">已依遊戲高度縮放的字型大小。</param>
    public void Show(IReadOnlyList<PeerSnapshot> peers, AppSettings s, bool calibrating, double fontSize)
    {
        Background = calibrating ? new SolidColorBrush(Color.FromArgb(0xAA, 0x20, 0x40, 0x80)) : Brushes.Transparent;
        _grid.Children.Clear();
        _grid.RowDefinitions.Clear();

        if (peers.Count == 0)
        {
            if (!calibrating)
            {
                Visibility = Visibility.Collapsed;
                return;
            }
            // 校準時顯示範例，讓使用者看到面板大小。
            AddRow(0, "隊友 1", "-- ms", Brushes.White, null, false, s, fontSize);
            AddRow(1, "隊友 2", "-- ms", Brushes.White, null, false, s, fontSize);
            Visibility = Visibility.Visible;
            return;
        }

        for (int i = 0; i < peers.Count; i++)
        {
            var p = peers[i];
            var grade = PingGrading.Grade(p.PingMs, s.GoodBelowMs, s.PlayableBelowMs, s.RiskyBelowMs);
            string ping = p.PingMs is { } ms ? $"{ms:0} ms" : "… ms";
            AddRow(i, p.Name, ping, BrushFor(grade, s), p.Quality, p.Relayed == true, s, fontSize);
        }
        Visibility = Visibility.Visible;
    }

    private void AddRow(int row, string name, string ping, Brush pingBrush, double? quality, bool relayed,
                        AppSettings s, double fontSize)
    {
        _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        if (relayed)
            Place(Text("RELAY", fontSize * 0.55, Brushes.White, 0.7, new Thickness(0, 0, 6, 0)), row, 0);

        if (s.ShowName)
            Place(Text(name, fontSize * 0.8, Brushes.White, 0.9, new Thickness(0, 0, 10, 0)), row, 1);

        var pingText = Text(ping, fontSize, pingBrush, 1, new Thickness(0));
        pingText.FontWeight = FontWeights.Bold;
        pingText.TextAlignment = TextAlignment.Right;
        pingText.MinWidth = fontSize * 3.6; // 「999 ms」寬度，讓各列數字對齊
        Place(pingText, row, 2);

        if (s.ShowQuality && quality is not null)
            Place(Text("●", fontSize * 0.7, QualityBrush(quality), 1, new Thickness(5, 0, 0, 0)), row, 3);
    }

    private void Place(UIElement e, int row, int col)
    {
        Grid.SetRow(e, row);
        Grid.SetColumn(e, col);
        _grid.Children.Add(e);
    }

    private static TextBlock Text(string text, double size, Brush brush, double opacity, Thickness margin) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = brush,
        Opacity = opacity,
        Margin = margin,
        VerticalAlignment = VerticalAlignment.Center,
    };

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
