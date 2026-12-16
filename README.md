# GitHub Copilot Token Report

**繁體中文 | [English](README.en.md)**

<img src="assets/app-icon.png" alt="Copilot Token Report 專案圖示：對話框與用量長條圖" width="96" height="96">

本專案移植自 [microsoft/ghc-cli-dashboard](https://github.com/microsoft/ghc-cli-dashboard)，將 GitHub Copilot CLI 用量儀表板改製為 .NET 桌面工具，方便在 Windows 上直接檢視本機用量資料。除了用量報表，也可從「任務明細」開啟工作階段 (Session) 的對話內容。

程式直接讀取 Copilot CLI 儲存在本機的資料，無須啟動網頁伺服器或上傳資料。

## 功能

- 依日期、專案、模型及供應商篩選，檢視權杖 (Token) 用量與估算成本。
- 提供「總覽」、「趨勢」、「價格效益」、「工作型態」、「組成」及「任務明細」等報表分頁。
- 從「任務明細」開啟 Session 檢視器，檢視對話事件及原始內容。
- 支援繁體中文與英文介面；外觀可選擇淺色、深色或跟隨系統設定。
- 可發佈為 Windows x64 單一執行檔。

成本以美元表示，由用量資料中的 `total_nano_aiu` 換算，僅供參考，不代表實際帳單金額。缺少成本資料的呼叫不會計入估算，因此顯示為零不一定代表免費。供應商則依模型名稱推定，並非取自帳單資料。

## 使用方式

1. 安裝 [GitHub Copilot CLI](https://github.com/github/copilot-cli)，並進行對話以產生用量紀錄。
2. 啟動 `ghc-token-report.exe`，程式會優先使用尚未到期的快取載入報表。快取有效期限預設為 30 分鐘，到期後會自動重新讀取資料庫並更新報表。需要立即取得最新資料時，按 **Refresh／重新整理** 即可略過快取並更新。
3. 使用報表上方的日期範圍及 Token／成本選項，或在 **Filters／篩選** 面板調整專案、模型與供應商的篩選條件。
4. 前往 **Task detail／任務明細**，點選任務項目以開啟 Session 檢視器。僅在對應的工作階段事件檔存在且可讀取時，才能載入對話內容。

「最近 7 天」等日期選項，是以資料中的最新日期為基準往回計算，不一定是從今天起算。

預設資料位置：

- 用量資料庫：`%USERPROFILE%\.copilot\session-store.db`
- Session 對話事件：`%USERPROFILE%\.copilot\session-state\<session-id>\events.jsonl`
- 報表資料快取：`%LOCALAPPDATA%\CopilotTokenReport\cache-data.json`
- 外觀及語言偏好設定：`%LOCALAPPDATA%\CopilotTokenReport\`

若 Copilot 資料存放在其他位置，可在啟動程式前設定環境變數 `COPILOT_HOME`，指向包含 `session-store.db` 與 `session-state` 的資料目錄。例如，在 PowerShell 中執行：

```powershell
$env:COPILOT_HOME = 'D:\CopilotData'
.\ghc-token-report.exe
```

## 專案架構

| 檔案／目錄 | 說明 |
| --- | --- |
| `Program.cs` | 桌面程式進入點。 |
| `DesktopAppBase.cs` | Photino 視窗、內嵌資源載入，以及前後端訊息橋接。 |
| `DesktopApp.cs` | 應用程式命令處理、讀取 Session 事件及儲存偏好設定。 |
| `UsageReport.cs` | 以唯讀方式查詢 Copilot SQLite 用量資料庫，整理報表資料並管理快取。 |
| `ui/` | HTML、JavaScript、樣式及前端檢視器；建置時會嵌入應用程式。 |
| `ghc-token-report.csproj` | .NET 10 專案設定及 Photino.NET、SQLite 套件參考。 |

桌面視窗由 Photino.NET 提供，透過 WebView 顯示內嵌的前端介面。前端透過訊息橋接呼叫 C# 命令；報表資料取自 Copilot CLI 的用量資料庫，Session 檢視器則載入對應工作階段的 `events.jsonl`。

## 開發與建置

開發與建置需要 .NET 10 SDK；在 Windows 上執行程式時，需具備 WebView2 執行階段 (Runtime)。Windows 11 已預裝，多數 Windows 10 裝置也已具備，通常無須另行安裝。

在專案目錄執行：

```powershell
dotnet run --project .\ghc-token-report.csproj
```

建置：

```powershell
dotnet build .\ghc-token-report.csproj
```

發佈為 Windows x64 自封式單一執行檔：

```powershell
dotnet publish .\ghc-token-report.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o .\publish\win-x64
```

輸出位置為 `publish\win-x64\ghc-token-report.exe`。

更新此執行檔時，請先關閉正在執行的程式，再重新執行上述發佈命令。命令會重新建置並覆寫輸出檔案，包含最新程式碼、內嵌介面與圖示。單獨執行 `dotnet publish` 不會使用上述指定的輸出目錄。

自封式發佈會包含 .NET 執行階段，因此使用者無須另行安裝 .NET。程式仍依賴 WebView2 執行階段；Windows 11 已預裝，多數 Windows 10 裝置也已具備，僅在缺少時才需至 [Microsoft 官方網站](https://developer.microsoft.com/microsoft-edge/webview2/consumer/)下載並安裝。

### 發佈設定管理建議

若要讓 clone 專案的開發者共用發佈設定，建議使用 .NET 內建的發佈設定檔 (`.pubxml`)，並納入版本控制。目前專案尚未提供此設定檔，請先使用上方的完整發佈命令。

可新增 `Properties/PublishProfiles/Windows-x64.pubxml`，集中設定 `RuntimeIdentifier` 為 `win-x64`、`SelfContained`、`PublishSingleFile` 與 `EnableCompressionInSingleFile` 為 `true`，以及 `PublishDir` 為 `$(MSBuildProjectDirectory)/publish/win-x64/`。完成設定後，在專案目錄執行：

```powershell
dotnet publish -c Release -p:PublishProfile=Windows-x64
```

VS Code 的發佈工作也可改用同一條命令，避免重複維護參數。單獨執行 `dotnet publish` 不會自動選取此設定檔。

`.csproj` 適合保留圖示與內嵌資源等專案共用設定；Windows 專用的發佈選項則集中在 `.pubxml`。若日後需要壓縮封裝、計算雜湊或複製附件，再加入 `.ps1` 或 `.bat`，由腳本呼叫同一份發佈設定檔即可。
