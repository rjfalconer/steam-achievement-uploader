#if WINDOWS
using AchievementUploader.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace AchievementUploader;

internal sealed class SteamworksSignIn : Form
{
    private const string Partner = "partner.steamgames.com";
    private readonly uint _appId;
    private readonly WindowsSessionStore _store;
    private readonly Uri _editor;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly WebView2 _view = new() { Dock = DockStyle.Fill, AllowExternalDrop = false };
    private readonly Label _status = new() { AutoSize = true, Padding = new Padding(10), Text = "Opening Steamworks…" };
    private readonly Button _save = new() { Text = "Use this session", Enabled = false, AutoSize = true };

    internal SteamworksSignIn(uint appId, WindowsSessionStore store)
    {
        _appId = appId;
        _store = store;
        _editor = SteamworksPortal.AchievementsEditor(appId);
        Text = $"SAU  •  Steamworks sign-in  •  AppID {appId}";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1040, 780);
        MinimumSize = new Size(760, 480);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        bar.Controls.AddRange([_save, _status]);
        Controls.AddRange([_view, bar]);
        _save.Click += async (_, _) => await SaveAsync();
        Shown += async (_, _) => await OpenAsync();
        FormClosing += (_, _) => _lifetime.Cancel();
    }

    internal static bool Allowed(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        uri.IdnHost is Partner or "login.steampowered.com" or "store.steampowered.com" or "steamcommunity.com";

    private async Task OpenAsync()
    {
        var phase = "configuring the sign-in window";
        try
        {
            _view.CreationProperties = new CoreWebView2CreationProperties
            {
                UserDataFolder = Path.Combine(WindowsSessionStore.DataDirectory, "WebView2"),
                ProfileName = "Steamworks",
                IsInPrivateModeEnabled = true
            };
            phase = "starting WebView2";
            await _view.EnsureCoreWebView2Async();
            if (_lifetime.IsCancellationRequested) return;
            phase = "enabling private browsing";
            var browser = _view.CoreWebView2;
            if (!browser.Profile.IsInPrivateModeEnabled)
            {
                throw new InvalidOperationException();
            }

            browser.Settings.IsPasswordAutosaveEnabled = false;
            browser.Settings.IsGeneralAutofillEnabled = false;
            browser.Settings.IsWebMessageEnabled = false;
            browser.Settings.AreHostObjectsAllowed = false;
            browser.Settings.AreDevToolsEnabled = false;
            browser.Settings.AreDefaultContextMenusEnabled = false;
            browser.NewWindowRequested += (_, args) => args.Handled = true;
            browser.DownloadStarting += (_, args) => args.Cancel = true;
            browser.NavigationStarting += (_, args) =>
            {
                args.Cancel = !Allowed(args.Uri);
                _save.Enabled = false;
                _status.Text = args.Cancel ? "Blocked navigation outside Steam." : $"Connecting to {new Uri(args.Uri).IdnHost}…";
            };
            browser.NavigationCompleted += (_, args) =>
            {
                if (args.HttpStatusCode >= 400)
                {
                    _save.Enabled = false;
                    _status.Text = SteamworksPortal.HttpError(args.HttpStatusCode, _appId);
                    Console.Error.WriteLine(_status.Text);
                    return;
                }

                _save.Enabled = args.IsSuccess && Allowed(browser.Source) && new Uri(browser.Source).IdnHost == Partner;
                if (_save.Enabled) Console.WriteLine("Steamworks page ready. Sign in, then select Use this session.");
                _status.Text = args.IsSuccess
                    ? $"{new Uri(browser.Source).IdnHost}   •   Sign in, then select Use this session to save it for AppID {_appId}."
                    : "Steamworks did not load. Close the window and retry.";
            };
            phase = "opening Steamworks";
            browser.Navigate(_editor.AbsoluteUri);
        }
        catch (Exception ex)
        {
            _status.Text = $"Failed while {phase} ({ex.GetType().Name}, 0x{ex.HResult:X8}).";
            Console.Error.WriteLine(_status.Text);
            if (ex is WebView2RuntimeNotFoundException)
            {
                Console.Error.WriteLine("Install the Microsoft Edge WebView2 Runtime and retry.");
            }
            DialogResult = DialogResult.Abort;
        }
    }

    private async Task SaveAsync()
    {
        _save.Enabled = false;
        _status.Text = $"Checking access to AppID {_appId}…";
        try
        {
            var browser = _view.CoreWebView2;
            if (!Allowed(browser.Source) || new Uri(browser.Source).IdnHost != Partner)
            {
                throw new InvalidOperationException();
            }

            var cookies = await browser.CookieManager.GetCookiesAsync(_editor.AbsoluteUri);
            var id = cookies.SingleOrDefault(c => c.Name == "sessionid")?.Value;
            var secure = cookies.SingleOrDefault(c => c.Name == "steamLoginSecure" && c.IsSecure)?.Value;
            if (id is null || secure is null)
            {
                _status.Text = "Complete Steam sign-in, then select Use this session.";
                _save.Enabled = true;
                return;
            }

            var session = PortalSession.Create(_appId, id, secure, "Sign in to Steamworks first.");
            using var client = new SteamApiClient(session);
            await client.VerifyAppAsync(_lifetime.Token);
            if (_lifetime.IsCancellationRequested) return;
            _store.Save(_appId, session);
            DialogResult = DialogResult.OK;
        }
        catch (Exception) when (_lifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            _status.Text = VerificationError(ex, _appId);
            Console.Error.WriteLine(_status.Text);
            _save.Enabled = true;
        }
    }

    internal static string VerificationError(Exception error, uint appId) => error switch
    {
        HttpRequestException { HttpRequestError: HttpRequestError.UserAuthenticationError } =>
            "Steamworks requires sign-in before you can save this session.",
        HttpRequestException { StatusCode: { } status } => SteamworksPortal.HttpError((int)status, appId),
        HttpRequestException => "Could not reach Steamworks. Check your connection and try again later.",
        OperationCanceledException => "The Steamworks request timed out. Try again later.",
        IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException =>
            "Could not save the session. Check access to local app data.",
        _ => $"Could not verify access to AppID {appId}. Check the Steamworks portal."
    };

    protected override void Dispose(bool disposing)
    {
        if (disposing) _lifetime.Dispose();
        base.Dispose(disposing);
    }
}
#endif
