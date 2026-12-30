using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using Forms = System.Windows.Forms;

namespace NPT.App;

public enum TrayState
{
    /// <summary>沒有偵測到遊戲：不加點。</summary>
    Idle,
    /// <summary>監控中但沒有隊友。</summary>
    Monitoring,
    Good,
    Playable,
    Risky,
    Unplayable,
    /// <summary>需要使用者處理（log_ipc、權限、錯誤）。</summary>
    Attention,
}

/// <summary>以 Assets/app.ico 為底，在右下角畫上狀態圓點，產生系統匣圖示。</summary>
internal sealed class TrayIconRenderer : IDisposable
{
    private readonly Icon _baseIcon;
    private readonly Dictionary<TrayState, Icon> _cache = new();

    public TrayIconRenderer()
    {
        var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))
                   ?? throw new InvalidOperationException("找不到 Assets/app.ico 資源");
        using var stream = info.Stream;
        // 依目前 DPI 取最接近系統匣尺寸的圖框。
        _baseIcon = new Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    public Icon AppIcon => _baseIcon;

    public Icon Get(TrayState state)
    {
        if (state == TrayState.Idle) return _baseIcon;
        if (_cache.TryGetValue(state, out var cached)) return cached;

        int size = _baseIcon.Width;
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.DrawIcon(_baseIcon, new Rectangle(0, 0, size, size));

            float d = size * 0.5f;
            var rect = new RectangleF(size - d, size - d, d - 0.5f, d - 0.5f);
            using var outline = new Pen(Color.FromArgb(255, 12, 14, 24), Math.Max(1f, size / 16f));
            using var fill = new SolidBrush(ColorFor(state));
            g.FillEllipse(fill, rect);
            g.DrawEllipse(outline, rect);
        }

        // GetHicon 建立的 HICON 需要自行釋放：複製成受管 Icon 後立刻 DestroyIcon。
        IntPtr h = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(h);
            var icon = (Icon)temp.Clone();
            _cache[state] = icon;
            return icon;
        }
        finally
        {
            DestroyIcon(h);
        }
    }

    private static Color ColorFor(TrayState s) => s switch
    {
        TrayState.Monitoring => Color.FromArgb(255, 90, 160, 255),
        TrayState.Good => Color.FromArgb(255, 124, 252, 0),
        TrayState.Playable => Color.FromArgb(255, 255, 225, 77),
        TrayState.Risky => Color.FromArgb(255, 255, 159, 61),
        TrayState.Unplayable => Color.FromArgb(255, 255, 77, 77),
        TrayState.Attention => Color.FromArgb(255, 200, 120, 255),
        _ => Color.Gray,
    };

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        foreach (var icon in _cache.Values) icon.Dispose();
        _cache.Clear();
        _baseIcon.Dispose();
    }
}
