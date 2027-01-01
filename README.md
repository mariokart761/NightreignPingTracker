# Nightreign Ping Tracker

《艾爾登法環：黑夜君臨》組隊 P2P ping 懸浮監控。在遊戲畫面右上角顯示每位隊友的名稱與 ping。

不注入遊戲、不讀遊戲記憶體。機制參考 [tremwil/SteamP2PInfo](https://github.com/tremwil/SteamP2PInfo)（MIT）。

## 下載版本

| 檔案 | 大小 | 說明 |
|---|---|---|
| `NightreignPingTracker-v0.2.0-self-contained.zip` | 約 78 MB | 免安裝，直接執行。適合分享給其他玩家 |
| `NightreignPingTracker-v0.2.0-portable.zip` | 約 8 MB | 需要先安裝 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)（x64） |

檔案放在 [Releases](https://github.com/mariokart761/NightreignPingTracker/releases)，解壓縮後兩者都是單一執行檔（大小為解壓縮後）。第一次啟動時會把內容解壓到 `%TEMP%\.net\NightreignPingTracker\`。

## 使用方式

1. 遊戲設為**無邊框視窗**或**視窗模式**。全螢幕獨佔模式下看不到懸浮窗。
2. 執行 `NightreignPingTracker.exe`，在 UAC 提示按「是」，它會常駐在系統匣。雙擊圖示可以開啟設定。
3. 啟動遊戲後會自動開始監控，不需要任何操作。程式透過 Steam「最近一起玩的玩家」偵測隊友。
4. 隊友的 ping 會列在畫面右上角、金錢顯示的左邊。想換位置時按 `Ctrl+Shift+O`，拖曳面板，再按一次 `Ctrl+Shift+O` 儲存。

| 熱鍵 | 功能 |
| --- | --- |
| `Ctrl+Shift+P` | 顯示或隱藏懸浮 ping |
| `Ctrl+Shift+O` | 調整面板位置 |

**設定畫面**（雙擊系統匣圖示，或在選單選「設定…」）可以調整：

* 懸浮顯示：開關、名稱、品質圓點、字型大小
* Ping 門檻（預設 80 / 120 / 250 ms）與各級顏色
* 調整面板位置、重設預設位置
* 啟動時要求系統管理員權限（預設開啟；舊版 Steam API 量測用）
* 備援偵測：偵測不到隊友時，可以開啟「同時用 Steam log_ipc 偵測」。開啟後，若本次 Steam 工作階段還沒輸入指令，程式會開啟 Steam 主控台並把指令複製到剪貼簿，只要按 `Ctrl+V`、`Enter`。

**系統匣圖示**右下角的圓點表示目前狀態：

| 圓點 | 意思 |
|---|---|
| 無 | 沒有偵測到遊戲 |
| 藍 | 監控中，還沒有隊友 |
| 綠／黃／橘／紅 | 隊友中最差的 ping 落在哪一級 |
| 紫 | 需要處理：需要系統管理員權限、開了 log_ipc 備援但還沒輸入指令，或發生錯誤（滑鼠移到圖示上可以看說明） |

設定檔與記錄位於 `%LocalAppData%\NightreignPingTracker\`（系統匣選單 →「開啟設定與記錄資料夾」）。

## 運作原理

```
NightreignPingTracker.exe（常駐，預設以系統管理員權限執行）
 ├─ GameWatcher     偵測 nightreign.exe 的啟動與結束
 ├─ WorkerHost      遊戲啟動時，以 --worker 參數再啟動自己一次，透過 Named Pipe 接收報告
 ├─ OverlayWindow   透明、置頂、滑鼠穿透；跟隨遊戲視窗；右上角隊友面板可拖曳
 └─ 系統匣、設定畫面、熱鍵

NightreignPingTracker.exe --worker（Worker 模式，遊戲執行期間才存在）
 ├─ 以 AppId 2622380 初始化 Steam API
 ├─ 偵測隊友 SteamID：
 │   ├─ 主要：SteamFriends.GetCoplayFriend（遊戲呼叫 SetPlayedWith 時更新），不需要 log_ipc
 │   └─ 備援：Steam\logs\ipc_SteamClient.log 裡的 BeginAuthSession（需要 log_ipc；有啟用就會一起讀）
 ├─ 新版 API：SteamNetworkingMessages.GetSessionConnectionInfo → ping、品質、是否走中繼
 ├─ 舊版 API：SteamNetworking.GetP2PSessionState 加上 ETW 量 STUN 往返時間（需系統管理員）
 └─ 遊戲結束時自行結束，所以不必重開 Steam
```

* **log_ipc 自我檢測**：Worker 每 5 秒呼叫一次 `SendClanChatMessage`。日誌裡出現這筆呼叫就代表 log_ipc 已啟用。只有在設定裡開了 log_ipc 備援、而且指令還沒生效時，才會提示使用者。
* **偵測時機診斷**：`logs\worker-*.log` 會記錄 `[detect] coplay`、`[detect] ipc`、`[connected] ... via=...`，用來比較兩個來源偵測到隊友的時間點。
* **權限**：預設在啟動時要求系統管理員權限，才能量測舊版 API 的連線。在 UAC 按「否」仍會以一般權限執行。也可以在設定關閉「啟動時要求系統管理員權限」，改為偵測到舊版 API 的連線時才提示以系統管理員重新啟動 Worker。

## 開發

需要 .NET 10 SDK。

```powershell
dotnet build
dotnet build -p:EnableProjectDataOnBuild=false # 建置錯誤使用
dotnet test

# 打包兩種單一執行檔，輸出到 artifacts\publish\
powershell -ExecutionPolicy Bypass -File tools\publish.ps1

# 修改圖示設計後重新產生 src\NPT.App\Assets\app.ico
powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
```

| 專案                    | 內容                                                |
| ----------------------- | --------------------------------------------------- |
| `src/NPT.Core`        | 日誌解析、隊友追蹤、通訊格式（含單元測試）          |
| `src/NPT.SteamWorker` | Worker 模式的類別庫：Steamworks.NET 2024.8.0（SDK 1.60）、TraceEvent ETW |
| `src/NPT.App`         | 進入點、WPF 懸浮窗、系統匣、設定畫面                |

`src/NPT.SteamWorker/native/steam_api64.dll` 取自 Steamworks.NET 2024.8.0，帶有 Valve 簽章。

**除錯**：在遊戲執行中執行 `NightreignPingTracker.exe --worker`（不帶其他參數）。每 5 秒的報告會寫進 `logs\worker-*.log`。

**建置失敗、提示檔案被鎖定**：先從系統匣結束正在執行的 NightreignPingTracker。

## 注意

* 這個工具只讀取 Steam 日誌與 Steam API 回報的連線資訊。EAC 的規則沒有公開，請自行承擔使用風險。
* 不要與 SteamP2PInfo 同時執行，兩者會搶用同一個核心 ETW session。
