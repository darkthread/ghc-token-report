# GitHub Copilot Token Report

**[Traditional Chinese](README.md) | English**

<img src="assets/app-icon.png" alt="Copilot Token Report project icon: a speech bubble with a usage bar chart" width="96" height="96">

This project is a port of [microsoft/ghc-cli-dashboard](https://github.com/microsoft/ghc-cli-dashboard), adapting the GitHub Copilot CLI usage dashboard into a .NET desktop tool for viewing local usage data on Windows. In addition to usage reports, it lets you open session conversations from the **Task detail** tab.

The application reads data stored locally by Copilot CLI. No web server or data upload is required.

## Features

- Filter by date, project, model, and provider to view token usage and estimated costs.
- Explore the **Overview**, **Trends**, **Pricing efficiency**, **Work patterns**, **Composition**, and **Task detail** report tabs.
- Open the Session Viewer from **Task detail** to inspect conversation events and raw content.
- Switch between Traditional Chinese and English, with light, dark, or system appearance settings.
- Publish as a single Windows x64 executable.

Costs are shown in US dollars, converted from the `total_nano_aiu` field in the usage data. They are estimates for reference only, not actual invoice amounts. Calls without cost data are excluded from the estimate, so a zero value does not necessarily mean the usage was free. Providers are inferred from model names, not billing data.

## Usage

1. Install [GitHub Copilot CLI](https://github.com/github/copilot-cli) and have a conversation to generate usage records.
2. Launch `ghc-token-report.exe`. The application loads the report from the cache if it has not expired. The default cache lifetime is 30 minutes; when it expires, the application automatically reads the database again and updates the report. To get the latest data immediately, click **Refresh** to bypass the cache.
3. Use the date range and token/cost options above the report, or adjust the project, model, and provider selections in the **Filters** panel.
4. Go to **Task detail** and click a task to open the Session Viewer. Conversation content can only be loaded if the corresponding session event file exists and is readable.

Date options such as **Last 7 days** count backward from the most recent date in the data, which is not necessarily today.

Default data locations:

- Usage database: `%USERPROFILE%\.copilot\session-store.db`
- Session conversation events: `%USERPROFILE%\.copilot\session-state\<session-id>\events.jsonl`
- Report data cache: `%LOCALAPPDATA%\CopilotTokenReport\cache-data.json`
- Appearance and language preferences: `%LOCALAPPDATA%\CopilotTokenReport\`

If your Copilot data is stored elsewhere, set the `COPILOT_HOME` environment variable before launching the application. Point it to the directory containing `session-store.db` and `session-state`. For example, in PowerShell:

```powershell
$env:COPILOT_HOME = 'D:\CopilotData'
.\ghc-token-report.exe
```

## Project Structure

| File / Directory | Description |
| --- | --- |
| `Program.cs` | Desktop application entry point. |
| `DesktopAppBase.cs` | Photino window management, embedded resource loading, and messaging between the frontend and backend. |
| `DesktopApp.cs` | Application command handling, session event loading, and preference persistence. |
| `UsageReport.cs` | Read-only queries against the Copilot SQLite usage database, report data preparation, and cache management. |
| `ui/` | HTML, JavaScript, styles, and frontend viewers; embedded in the application at build time. |
| `ghc-token-report.csproj` | .NET 10 project settings and package references for Photino.NET and SQLite. |

Photino.NET provides the desktop window, using a WebView to display the embedded frontend. The frontend invokes C# commands through a messaging bridge. Report data comes from the Copilot CLI usage database, while the Session Viewer loads the corresponding session's `events.jsonl` file.

## Development and Build

Development and builds require the .NET 10 SDK. Running the application on Windows requires the WebView2 Runtime. It is preinstalled on Windows 11 and already available on most Windows 10 devices, so a separate installation is usually unnecessary.

Run from the project directory:

```powershell
dotnet run --project .\ghc-token-report.csproj
```

Build:

```powershell
dotnet build .\ghc-token-report.csproj
```

Publish as a self-contained, single-file Windows x64 executable:

```powershell
dotnet publish .\ghc-token-report.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o .\publish\win-x64
```

The executable is written to `publish\win-x64\ghc-token-report.exe`.

To update this executable, close any running instance and run the publish command above again. This rebuilds and overwrites the output with the latest code, embedded UI, and icon. Running `dotnet publish` on its own does not use the output directory specified above.

A self-contained deployment includes the .NET runtime, so users do not need to install .NET separately. The application still depends on the WebView2 Runtime, which is preinstalled on Windows 11 and available on most Windows 10 devices. If it is missing, download and install it from the [official Microsoft website](https://developer.microsoft.com/microsoft-edge/webview2/consumer/).

### Recommended Publish Configuration

To share publish settings with developers who clone the project, use a .NET publish profile (`.pubxml`) and commit it to version control. **The project does not currently include this profile**, so use the full publish command above for now.

You can create `Properties/PublishProfiles/Windows-x64.pubxml` to centralize these settings: set `RuntimeIdentifier` to `win-x64`; set `SelfContained`, `PublishSingleFile`, and `EnableCompressionInSingleFile` to `true`; and set `PublishDir` to `$(MSBuildProjectDirectory)/publish/win-x64/`. Once the profile is in place, run the following from the project directory:

```powershell
dotnet publish -c Release -p:PublishProfile=Windows-x64
```

The VS Code publish task can use the same command to avoid maintaining duplicate arguments. Running `dotnet publish` on its own does not automatically select this profile.

Keep project-wide settings, such as the application icon and embedded resources, in `.csproj`, and group Windows-specific publish options in `.pubxml`. If you later need steps such as archive creation, hash calculation, or copying additional files, add a `.ps1` or `.bat` script that invokes the same publish profile.