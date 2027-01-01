using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace NPT.App;

public sealed class AppSettings
{
    public bool OverlayEnabled { get; set; } = true;

    /// <summary>
    /// 備援：同時用 Steam IPC 日誌偵測隊友（需在 Steam 主控台輸入 log_ipc）。
    /// 預設只用「最近一起玩的玩家」，不需要任何操作。開啟後才會提示輸入指令。
    /// </summary>
    public bool UseLogIpc { get; set; }

    /// <summary>
    /// 啟動時要求系統管理員權限（舊版 Steam API 的 ETW 量測需要）。
    /// 預設開啟，可在設定畫面關閉；關閉後只在偵測到舊版 API 連線時才提示。
    /// </summary>
    public bool RunElevated { get; set; } = true;

    // 隊友面板位置。單位是「遊戲畫面高度」：右上角 HUD 貼齊右緣並隨高度縮放，
    // 所以以「距離右緣」與「距離上緣」表示，16:9 與 21:9 都能對齊。
    // 預設值來自 1080p 截圖：金錢顯示左側的空白處，面板右緣約在 x=1560、上緣約在 y=30。

    /// <summary>面板右緣到遊戲畫面右緣的距離（遊戲高度的倍數）。</summary>
    public double PanelRight { get; set; } = DefaultPanelRight;

    /// <summary>面板上緣到遊戲畫面上緣的距離（遊戲高度的倍數）。</summary>
    public double PanelTop { get; set; } = DefaultPanelTop;

    public const double DefaultPanelRight = (1920 - 1560) / 1080d;
    public const double DefaultPanelTop = 30 / 1080d;

    /// <summary>1080p 時的字型大小（像素），會隨遊戲高度等比縮放。</summary>
    public double FontSize { get; set; } = 20;
    public bool ShowName { get; set; } = true;
    public bool ShowQuality { get; set; } = true;

    public double GoodBelowMs { get; set; } = 80;
    public double PlayableBelowMs { get; set; } = 120;
    public double RiskyBelowMs { get; set; } = 250;

    public string ColorGood { get; set; } = "#FF7CFC00";
    public string ColorPlayable { get; set; } = "#FFFFE14D";
    public string ColorRisky { get; set; } = "#FFFF9F3D";
    public string ColorUnplayable { get; set; } = "#FFFF4D4D";
    public string ColorUnknown { get; set; } = "#FFBBBBBB";

    /// <summary>複製一份，供設定畫面編輯（按「取消」時不影響正在使用的設定）。</summary>
    public AppSettings Clone() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, JsonOptions), JsonOptions)!;

    /// <summary>把另一份設定的值複製進來（保留這個物件的參照，懸浮窗持有的是它）。</summary>
    public void CopyFrom(AppSettings other)
    {
        foreach (var p in typeof(AppSettings).GetProperties())
            if (p.CanWrite) p.SetValue(this, p.GetValue(other));
    }

    /// <returns>錯誤訊息；沒有錯誤時為 null。</returns>
    public string? Validate()
    {
        if (!(GoodBelowMs > 0 && GoodBelowMs < PlayableBelowMs && PlayableBelowMs < RiskyBelowMs && double.IsFinite(RiskyBelowMs)))
            return "門檻必須遞增：0 < 良好 < 可玩 < 有風險。";
        if (FontSize is < 8 or > 72) return "字型大小需介於 8 到 72。";
        return null;
    }

    // ---- 儲存 ----

    public static string Directory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NightreignPingTracker");

    private static string FilePath => Path.Combine(Directory, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                // 舊版的 Slots / SwapSlots / CoplayVerified 欄位會被忽略，面板位置使用新的預設值。
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions);
                if (s is not null) return s;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return new AppSettings();
    }

    public void Save()
    {
        System.IO.Directory.CreateDirectory(Directory);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
    }
}
