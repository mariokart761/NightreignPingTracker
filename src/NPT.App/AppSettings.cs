using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace NPT.App;

/// <summary>
/// 懸浮標記的位置。單位是「遊戲畫面高度」：遊戲 HUD 靠左上並隨高度縮放，
/// 所以用高度當單位，16:9 與 21:9 都能對齊。
/// </summary>
public sealed class SlotPosition
{
    public double X { get; set; }
    public double Y { get; set; }
}

public sealed class AppSettings
{
    public bool OverlayEnabled { get; set; } = true;

    /// <summary>
    /// 隊友 1、2 的位置。預設值來自 1080p 截圖：名稱/血條右端約在 x=362，
    /// 兩列中心約在 y=187、y=281，所以放在血條右邊一點。
    /// </summary>
    public List<SlotPosition> Slots { get; set; } =
    [
        new() { X = 375 / 1080d, Y = 187 / 1080d },
        new() { X = 375 / 1080d, Y = 281 / 1080d },
    ];

    /// <summary>交換隊友在畫面上的順序（加入順序不一定等於遊戲 HUD 順序）。</summary>
    public bool SwapSlots { get; set; }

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
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions);
                if (s is not null)
                {
                    while (s.Slots.Count < 2) s.Slots.Add(new SlotPosition { X = 0.35, Y = 0.17 + 0.09 * s.Slots.Count });
                    return s;
                }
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
