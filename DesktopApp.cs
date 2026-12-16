using System.Globalization;
using System.Text.Json;
using Photino.NET;

sealed class DesktopApp : DesktopAppBase
{
    protected override string AppId => "CopilotTokenReport";
    protected override string Title => "Copilot Token Report";
    protected override void ConfigureWindow(PhotinoWindow window)
    {
        Directory.CreateDirectory(AppDataPath);
        var iconPath = Path.Combine(AppDataPath, "app-icon.ico");
        using (var resource = typeof(DesktopApp).Assembly.GetManifestResourceStream("app-icon.ico")
            ?? throw new InvalidOperationException("The embedded application icon is missing."))
        using (var file = File.Create(iconPath))
            resource.CopyTo(file);
        window.SetIconFile(iconPath).SetSize(1280, 850).SetMinSize(680, 450);
    }

    protected override async Task<object?> HandleAsync(string action, JsonElement payload, CancellationToken token) => action switch
    {
        "scan" => await UsageReport.ScanAsync(token, ReadArgs<ScanArgs>(payload).ForceRefresh),
        "template" => await ReadTemplate("report", token),
        "viewer" => await ReadTemplate("viewer", token),
        "session" => await ReadSession(ReadArgs<SessionArgs>(payload), token),
        "appearance" => await SaveAppearance(ReadArgs<AppearanceArgs>(payload), token),
        "language" => await SaveLanguage(ReadArgs<LanguageArgs>(payload), token),
        _ => throw new ArgumentException("Unknown command")
    };

    record ScanArgs(bool ForceRefresh = false);

    // Preferences are small text files beside the WebView2 data, because page storage is not
    // reliable for a page loaded from a string. Each is a known value, or "system" to follow Windows.
    static readonly string[] Appearances = ["light", "dark", "system"];
    static readonly string[] Languages = ["en", "zh-TW", "system"];

    string ReadPreference(string name, string[] allowed)
    {
        try
        {
            var value = File.ReadAllText(Path.Combine(AppDataPath, name + ".txt")).Trim();
            return allowed.Contains(value) ? value : "system";
        }
        catch (IOException) { return "system"; }
        catch (UnauthorizedAccessException) { return "system"; }
    }

    async Task SavePreference(string name, string value, CancellationToken token)
    {
        if (ReadPreference(name, [value]) == value) return;
        Directory.CreateDirectory(AppDataPath);
        await File.WriteAllTextAsync(Path.Combine(AppDataPath, name + ".txt"), value, token);
    }

    string ReadAppearance() => ReadPreference("appearance", Appearances);

    protected override string PrepareIndexHtml(string html) => html
        .Replace("data-appearance=\"system\"", $"data-appearance=\"{ReadAppearance()}\"", StringComparison.Ordinal)
        .Replace("data-language=\"system\"",
            $"data-language=\"{ReadPreference("language", Languages)}\" data-system-language=\"{CultureInfo.CurrentUICulture.Name}\"",
            StringComparison.Ordinal);

    protected override void OnWindowCreated() => SetDarkTitleBar(ReadAppearance() switch
    {
        "dark" => true,
        "light" => false,
        _ => SystemUsesDarkApps()
    });

    static bool SystemUsesDarkApps() => OperatingSystem.IsWindows()
        && Microsoft.Win32.Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is 0;

    record AppearanceArgs(string Mode, bool Dark);
    async Task<object?> SaveAppearance(AppearanceArgs args, CancellationToken token)
    {
        if (!Appearances.Contains(args.Mode)) throw new ArgumentException("Unknown appearance.");
        SetDarkTitleBar(args.Dark);
        await SavePreference("appearance", args.Mode, token);
        return null;
    }

    record LanguageArgs(string Mode, string Title);
    async Task<object?> SaveLanguage(LanguageArgs args, CancellationToken token)
    {
        if (!Languages.Contains(args.Mode)) throw new ArgumentException("Unknown language.");
        if (!string.IsNullOrWhiteSpace(args.Title)) SetWindowTitle(args.Title.Length > 100 ? args.Title[..100] : args.Title);
        await SavePreference("language", args.Mode, token);
        return null;
    }

    static async Task<string> ReadTemplate(string name, CancellationToken token)
    {
        using var reader = new StreamReader(typeof(DesktopApp).Assembly.GetManifestResourceStream($"ui/{name}.html")!);
        var html = await reader.ReadToEndAsync(token);
        if (name != "viewer") return html;
        using var font = typeof(DesktopApp).Assembly.GetManifestResourceStream("ui/codicon.ttf")
            ?? throw new InvalidOperationException("The embedded Codicon font is missing.");
        var bytes = new byte[checked((int)font.Length)];
        await font.ReadExactlyAsync(bytes, token);
        return html.Replace("@@CODICON_TTF@@", Convert.ToBase64String(bytes), StringComparison.Ordinal);
    }

    record SessionArgs(string Id);
    static async Task<string> ReadSession(SessionArgs args, CancellationToken token)
    {
        if (!Guid.TryParseExact(args.Id, "D", out _)) throw new ArgumentException("Invalid session ID.");
        var path = Path.Combine(UsageReport.Home, "session-state", args.Id, "events.jsonl");
        if (!File.Exists(path)) throw new FileNotFoundException("No events.jsonl found for this session.");
        return await File.ReadAllTextAsync(path, token);
    }
}