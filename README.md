# Nightreign Ping Tracker

《艾爾登法環：黑夜君臨》組隊 P2P ping 懸浮監控。把每位隊友的 ping 直接疊在遊戲左側的隊友血條旁邊。

不注入遊戲、不讀遊戲記憶體。機制參考 [tremwil/SteamP2PInfo](https://github.com/tremwil/SteamP2PInfo)（MIT）。

## 使用方式

1. 遊戲設為**無邊框視窗**或**視窗模式**。全螢幕獨佔模式下看不到懸浮窗。
2. 執行 `NightreignPingTracker.exe`，它會常駐在系統匣。
3. 啟動遊戲後會自動開始監控。如果本次 Steam 工作階段還沒啟用 `log_ipc`，程式會自動開啟 Steam 主控台並把指令複製到剪貼簿，只要在主控台按 `Ctrl+V`、`Enter`。
4. 第一次使用時按 `Ctrl+Shift+O` 進入校準模式，把「隊友 1 / 隊友 2」拖到血條右側，再按一次 `Ctrl+Shift+O` 儲存。

| 熱鍵             | 功能                                    |
| ---------------- | --------------------------------------- |
| `Ctrl+Shift+P` | 顯示或隱藏懸浮 ping                     |
| `Ctrl+Shift+O` | 校準標記位置                            |
| `Ctrl+Shift+S` | 交換隊友順序，在名稱與 HUD 對不上時使用 |

設定檔與記錄位於 `%LocalAppData%\NightreignPingTracker\`（系統匣選單 →「開啟設定與記錄資料夾」）。

## 運作原理

```
NightreignPingTracker.exe（常駐、一般權限）
 ├─ GameWatcher     偵測 nightreign.exe 的啟動與結束
 ├─ WorkerHost      遊戲啟動時建立 Worker 子程序，以 Named Pipe 接收報告
 ├─ OverlayWindow   透明、置頂、滑鼠穿透；跟隨遊戲視窗；可以校準
 └─ 系統匣與熱鍵

NPT.SteamWorker.exe（遊戲執行期間才存在）
 ├─ 以 AppId 2622380 初始化 Steam API
 ├─ 追蹤 Steam\logs\ipc_SteamClient.log 裡的 BeginAuthSession，取得隊友 SteamID
 ├─ 新版 API：SteamNetworkingMessages.GetSessionConnectionInfo → ping、品質、是否走中繼
 ├─ 舊版 API：SteamNetworking.GetP2PSessionState 加上 ETW 量 STUN 往返時間（需系統管理員）
 └─ 遊戲結束時自行結束，所以不必重開 Steam
```

* **log_ipc 自我檢測**：Worker 每 5 秒呼叫一次 `SendClanChatMessage`。日誌裡出現這筆呼叫就代表 log_ipc 已啟用；沒出現才提示使用者。
* **權限**：預設不需要系統管理員。只有偵測到舊版 API 的連線時，才會提示以系統管理員重新啟動 Worker。

## 開發

需要 .NET 8 SDK。

```powershell
dotnet build
dotnet build -p:EnableProjectDataOnBuild=false # 建置錯誤使用
dotnet test
```

| 專案                    | 內容                                                |
| ----------------------- | --------------------------------------------------- |
| `src/NPT.Core`        | 日誌解析、隊友追蹤、通訊格式（含單元測試）          |
| `src/NPT.SteamWorker` | Steamworks.NET 2024.8.0（SDK 1.60）、TraceEvent ETW |
| `src/NPT.App`         | WPF 懸浮窗與系統匣                                  |

`src/NPT.SteamWorker/native/steam_api64.dll` 取自 Steamworks.NET 2024.8.0，帶有 Valve 簽章。

**除錯**：在遊戲執行中直接執行 `NPT.SteamWorker.exe`（不帶參數）。每 5 秒的報告會寫進 `logs\worker-*.log`。

## 注意

* 這個工具只讀取 Steam 日誌與 Steam API 回報的連線資訊。EAC 的規則沒有公開，請自行承擔使用風險。
* 不要與 SteamP2PInfo 同時執行，兩者會搶用同一個核心 ETW session。
