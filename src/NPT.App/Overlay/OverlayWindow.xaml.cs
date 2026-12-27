using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using NPT.Core;

namespace NPT.App.Overlay;

/// <summary>
/// 覆蓋整個遊戲客戶區的透明、置頂、滑鼠穿透視窗。
/// 標記位置以「遊戲高度」為單位存放，視窗大小改變時重新排版。
/// 校準模式下取消穿透，可以拖曳標記。
/// </summary>
public partial class OverlayWindow : Window
{
    private const int SlotCount = 2;

    private readonly AppSettings _settings;
    private readonly List<SlotView> _slots = new();
    private readonly DispatcherTimer _followTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private IReadOnlyList<PeerSnapshot> _peers = Array.Empty<PeerSnapshot>();
    private IntPtr _gameHwnd;
    private IntPtr _selfHwnd;
    private Native.RECT _lastRect;

    private SlotView? _dragging;
    private Point _dragOffset;

    public bool Calibrating { get; private set; }

    public OverlayWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        for (int i = 0; i < SlotCount; i++)
        {
            var slot = new SlotView(i);
            slot.MouseLeftButtonDown += Slot_MouseDown;
            slot.MouseMove += Slot_MouseMove;
            slot.MouseLeftButtonUp += Slot_MouseUp;
            slot.SizeChanged += (_, _) => LayoutSlots();
            _slots.Add(slot);
            SlotCanvas.Children.Add(slot);
        }

        SourceInitialized += (_, _) =>
        {
            _selfHwnd = new WindowInteropHelper(this).Handle;
            ApplyClickThrough(true);
        };
        SizeChanged += (_, _) => LayoutSlots();
        _followTimer.Tick += (_, _) => Follow();
    }

    public void AttachTo(IntPtr gameHwnd)
    {
        _gameHwnd = gameHwnd;
        _lastRect = default;
        _followTimer.Start();
        Follow();
    }

    public void Detach()
    {
        _followTimer.Stop();
        _gameHwnd = IntPtr.Zero;
        if (Calibrating) SetCalibrating(false);
        UpdatePeers(Array.Empty<PeerSnapshot>());
        Hide();
    }

    public void UpdatePeers(IReadOnlyList<PeerSnapshot> peers)
    {
        _peers = peers;
        Render();
    }

    public void SetCalibrating(bool on)
    {
        Calibrating = on;
        CalibrationShade.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ApplyClickThrough(!on);
        if (!on) _settings.Save();
        Render();
        Follow();
    }

    /// <summary>設定改變後重新繪製（例如交換順序、切換顯示）。</summary>
    public void Refresh()
    {
        Render();
        Follow();
    }

    private void Render()
    {
        // 依加入順序分配槽位；SwapSlots 讓使用者對齊遊戲 HUD 的實際順序。
        var ordered = _peers.Take(SlotCount).ToList();
        if (_settings.SwapSlots && ordered.Count == 2) ordered.Reverse();

        for (int i = 0; i < SlotCount; i++)
            _slots[i].ShowPeer(i < ordered.Count ? ordered[i] : null, _settings, Calibrating);
        LayoutSlots();
    }

    private void LayoutSlots()
    {
        double h = ActualHeight;
        if (h <= 0) return;

        foreach (var slot in _slots)
        {
            slot.SetFontSize(_settings.FontSize * h / 1080d);
            if (slot == _dragging) continue;
            var pos = _settings.Slots[slot.Index];
            Canvas.SetLeft(slot, pos.X * h);
            Canvas.SetTop(slot, pos.Y * h - slot.ActualHeight / 2);
        }
    }

    /// <summary>跟隨遊戲視窗的位置與大小，並決定是否顯示。</summary>
    private void Follow()
    {
        bool gameOk = _gameHwnd != IntPtr.Zero && Native.IsWindow(_gameHwnd) && !Native.IsIconic(_gameHwnd);
        IntPtr fg = Native.GetForegroundWindow();
        bool focused = fg == _gameHwnd || (fg == _selfHwnd && _selfHwnd != IntPtr.Zero);
        bool shouldShow = gameOk && (Calibrating || (_settings.OverlayEnabled && focused));

        if (!shouldShow)
        {
            if (IsVisible) Hide();
            return;
        }

        if (!Native.TryGetClientScreenRect(_gameHwnd, out var r)) return;
        if (!IsVisible)
        {
            Show();
            _lastRect = default;
        }

        bool moved = r.Left != _lastRect.Left || r.Top != _lastRect.Top
                     || r.Right != _lastRect.Right || r.Bottom != _lastRect.Bottom;
        // 每次都重設 TOPMOST：遊戲取得焦點時可能把自己放到最上層。
        Native.SetWindowPos(_selfHwnd, Native.HWND_TOPMOST, r.Left, r.Top,
            r.Right - r.Left, r.Bottom - r.Top, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
        if (moved)
        {
            _lastRect = r;
            LayoutSlots();
        }
    }

    private void ApplyClickThrough(bool clickThrough)
    {
        if (_selfHwnd == IntPtr.Zero) return;
        long ex = Native.GetWindowLongPtr(_selfHwnd, Native.GWL_EXSTYLE).ToInt64();
        ex |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW;
        if (clickThrough) ex |= Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE;
        else ex &= ~(long)(Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE);
        Native.SetWindowLongPtr(_selfHwnd, Native.GWL_EXSTYLE, new IntPtr(ex));
    }

    // ---- 校準模式拖曳 ----

    private void Slot_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!Calibrating || sender is not SlotView slot) return;
        _dragging = slot;
        _dragOffset = e.GetPosition(slot);
        slot.CaptureMouse();
        e.Handled = true;
    }

    private void Slot_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragging is null || sender != _dragging) return;
        var p = e.GetPosition(SlotCanvas);
        Canvas.SetLeft(_dragging, p.X - _dragOffset.X);
        Canvas.SetTop(_dragging, p.Y - _dragOffset.Y);
    }

    private void Slot_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragging is null) return;
        double h = ActualHeight;
        var pos = _settings.Slots[_dragging.Index];
        pos.X = Canvas.GetLeft(_dragging) / h;
        pos.Y = (Canvas.GetTop(_dragging) + _dragging.ActualHeight / 2) / h;
        _dragging.ReleaseMouseCapture();
        _dragging = null;
        LayoutSlots();
    }

    protected override void OnClosed(EventArgs e)
    {
        _followTimer.Stop();
        base.OnClosed(e);
    }
}
