using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Photino.NET;

abstract class DesktopAppBase
{
    static readonly JsonSerializerOptions JsonOpt = new(JsonSerializerDefaults.Web);

    PhotinoWindow? window;
    volatile bool closing;

    protected abstract string AppId { get; }
    protected abstract string Title { get; }
    protected abstract Task<object?> HandleAsync(
        string action, JsonElement payload, CancellationToken cancellationToken);

    protected virtual void ConfigureWindow(PhotinoWindow window) { }

    /// <summary>Lets the app adjust index.html before it is loaded, e.g. to seed saved preferences.</summary>
    protected virtual string PrepareIndexHtml(string html) => html;

    /// <summary>Called on the UI thread once the native window exists.</summary>
    protected virtual void OnWindowCreated() { }

    protected string AppDataPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppId);

    public void Run()
    {
        if (window is not null)
            throw new InvalidOperationException("An application instance can only be run once.");
        if (string.IsNullOrWhiteSpace(AppId) || AppId is "." or ".."
            || AppId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("AppId must be a valid directory name.");
        if (string.IsNullOrWhiteSpace(Title))
            throw new InvalidOperationException("Title is required.");

        using var shutdown = new CancellationTokenSource();
        var cancellationToken = shutdown.Token;
        window = new PhotinoWindow()
            .SetTitle(Title)
            .SetUseOsDefaultSize(false)
            .SetSize(800, 600)
            .SetMinSize(400, 300)
            .Center()
            .SetResizable(true);

        ConfigureWindow(window);

        // Infrastructure settings are applied after project-specific appearance settings.
        window
#if DEBUG
            .SetDevToolsEnabled(true)
            .SetContextMenuEnabled(true)
#else
            .SetDevToolsEnabled(false)
            .SetContextMenuEnabled(false)
#endif
            .SetTemporaryFilesPath(AppDataPath)
            .RegisterWindowCreatedHandler((_, _) => OnWindowCreated())
            .RegisterCustomSchemeHandler("app", (object sender, string scheme, string url, out string contentType) =>
                LoadEmbeddedFile(url, out contentType))
            .RegisterWebMessageReceivedHandler((_, message) => OnMessage(message, cancellationToken))
            .RegisterWindowClosingHandler((_, _) =>
            {
                closing = true;
                shutdown.Cancel();
                return false;
            })
            .LoadRawString(PrepareIndexHtml(ReadEmbeddedText("index.html")));

        try
        {
            window.WaitForClose();
        }
        finally
        {
            closing = true;
            shutdown.Cancel();
        }
    }

    protected static T ReadArgs<T>(JsonElement payload)
    {
        if (payload.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            throw new ArgumentException("payload missing");
        return payload.Deserialize<T>(JsonOpt) ?? throw new ArgumentException("invalid payload");
    }

    protected void Publish(string eventName, object? data)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        Send(new IpcEvent(eventName, data));
    }

    protected string[] OpenFile(string title = "Choose file", string? defaultPath = null,
        bool multiSelect = false, (string Name, string[] Extensions)[]? filters = null) =>
        Window.ShowOpenFile(title, defaultPath, multiSelect, filters);

    protected string? SaveFile(string title = "Save file", string? defaultPath = null,
        (string Name, string[] Extensions)[]? filters = null) =>
        Window.ShowSaveFile(title, defaultPath, filters);

    protected string[] OpenFolder(string title = "Choose folder", string? defaultPath = null,
        bool multiSelect = false) =>
        Window.ShowOpenFolder(title, defaultPath, multiSelect);

    protected PhotinoDialogResult ShowMessage(string title, string text,
        PhotinoDialogButtons buttons = PhotinoDialogButtons.Ok,
        PhotinoDialogIcon icon = PhotinoDialogIcon.Info) =>
        Window.ShowMessage(title, text, buttons, icon);

    /// <summary>Switches the Windows title bar between light and dark (Windows 10 20H1 and later).</summary>
    protected void SetDarkTitleBar(bool dark)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985)) return;
        Window.Invoke(() =>
        {
            var value = dark ? 1 : 0;
            const int DwmwaUseImmersiveDarkMode = 20;
            DwmSetWindowAttribute(Window.WindowHandle, DwmwaUseImmersiveDarkMode, ref value, sizeof(int));
        });
    }

    protected void SetWindowTitle(string title) => Window.Invoke(() => Window.SetTitle(title));

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    PhotinoWindow Window => window ?? throw new InvalidOperationException("Run must be called first.");

    // async void is confined to the native event boundary; handlers return Tasks.
    async void OnMessage(string json, CancellationToken cancellationToken)
    {
        IpcRequest? request = null;
        try
        {
            try
            {
                request = JsonSerializer.Deserialize<IpcRequest>(json, JsonOpt)
                    ?? throw new ArgumentException("empty request");
                if (request.Id <= 0 || string.IsNullOrWhiteSpace(request.Action))
                    throw new ArgumentException("A positive id and an action are required.");
                var data = await HandleAsync(request.Action, request.Payload, cancellationToken);
                Send(new IpcResponse(request.Id, true, data, null));
            }
            catch (OperationCanceledException) when (closing)
            {
                // Closing cancels outstanding work; the receiving page no longer exists.
            }
            catch (Exception ex)
            {
                Trace.TraceError($"IPC action '{request?.Action}' failed: {ex}");
                Send(new IpcResponse(request?.Id ?? 0, false, null, ex.Message));
            }
        }
        catch (Exception ex)
        {
            Trace.TraceError($"IPC response delivery failed: {ex}");
            if (!closing)
                ShowMessage(Title, $"IPC response delivery failed: {ex.Message}",
                    icon: PhotinoDialogIcon.Error);
        }
    }

    void Send(object message)
    {
        if (closing)
            return;
        var json = JsonSerializer.Serialize(message, JsonOpt);
        Window.Invoke(() =>
        {
            if (!closing)
                Window.SendWebMessage(json);
        });
    }

    Stream? OpenEmbedded(string name) =>
        GetType().Assembly.GetManifestResourceStream($"ui/{name}");

    string ReadEmbeddedText(string name)
    {
        using var reader = new StreamReader(OpenEmbedded(name)
            ?? throw new FileNotFoundException($"Embedded resource ui/{name} not found"));
        return reader.ReadToEnd();
    }

    Stream? LoadEmbeddedFile(string url, out string contentType)
    {
        var path = Uri.UnescapeDataString(new Uri(url).AbsolutePath.TrimStart('/'));
        contentType = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".html" => "text/html",
            ".js" or ".mjs" => "text/javascript",
            ".css" => "text/css",
            ".json" => "application/json",
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".ico" => "image/x-icon",
            ".woff2" => "font/woff2",
            _ => "application/octet-stream"
        };
        return OpenEmbedded(path);
    }

    record IpcRequest(int Id, string Action, JsonElement Payload);
    record IpcResponse(int Id, bool Ok, object? Data, string? Error);
    record IpcEvent(string Event, object? Data);
}
