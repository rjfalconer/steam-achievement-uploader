# Development

Install the .NET 10 SDK. Run the checks from a clean checkout at the repository root. [CI workflow](.github/workflows/ci.yml)

```sh
git add --renormalize .
git diff --cached --exit-code
dotnet restore AchievementUploader.sln
dotnet format whitespace AchievementUploader.sln --verify-no-changes --no-restore
dotnet build AchievementUploader.sln --configuration Release --no-restore
dotnet test AchievementUploader.sln --configuration Release --no-build
```

Check resolved packages for known vulnerabilities separately.

```sh
dotnet package list --project AchievementUploader.sln --vulnerable --include-transitive --no-restore
```

Git stores LF for tracked text files. The checkout attributes and EditorConfig give C# files CRLF in the working tree. If Git reports a change immediately after cloning, inspect `git ls-files --eol`. Use `git add --renormalize -- path/to/file` to stage an intentional line-ending repair and review the staged diff.

## Project layout

- `AchievementUploader.Core` owns the definition model, CSV parsing, comparison, and icon preparation.
- `AchievementUploader` hosts the CLI, Windows sign-in window, and Steamworks portal client.
- `AchievementUploader.Test` covers CSV parsing, artwork preparation, session handling, comparison, and the HTTP request contract. Tests use fixtures and require no Steam credentials.

CI runs on Linux and Windows. Windows builds use Windows Forms and WebView2. Keep the executable entry point synchronous and marked `[STAThread]` so WebView2 starts on a single-threaded apartment. To smoke-test a Windows build, run `login` for an authorised test app, verify the Steamworks page loads, and close the window to cancel. A full login requires the account owner. Never commit session files or private editor exports.

## Steamworks requests

These are internal editor endpoints on `partner.steamgames.com`. Keep redirects disabled. Test changes to request and response handling with [sync fixtures](AchievementUploader.Test/DefinitionSyncTests.cs) and [rename fixtures](AchievementUploader.Test/RenameTests.cs).

- `login` opens a private WebView2 window. [WebView2’s cookie manager](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2cookiemanager.getcookiesasync) supplies the two portal cookies for this window. SAU checks the AppID before storing the session with [Windows data protection](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata) for the current user.
- `sync` and `rename` verify the target via `/achievements/ajaxgetappinfo/{appid}` and read the draft via `/achievements/ajaxgetstatsschema/{appid}`. The editor schema contains localised text, stat IDs, bit IDs, and icon references. The comparison snapshot is a smaller projection.
- `sync` passes the Stats editor’s allocation cursor to `/apps/newstat/{appid}`. It saves only the new ID via `/apps/savestat/{appid}`, then verifies the draft. New achievements go to `/achievements/ajaxcreateorupdateachievement/{appid}` without record IDs.
- `rename` supplies both IDs to the same endpoint. Steam uses array indices for consecutive bit IDs and object keys for sparse IDs. Each read-back must match the expected schema, allowing for the version counter, the requested API name, and its derived localisation keys.

`prepare` prints the editor URL and optionally opens it in the default browser. The browser handles sign-in and import using its Steamworks session.

The direct uploader uses the supplied Steamworks session cookies to call `/apps/fetchachievements/{appid}`, `/apps/newachievement/{appid}`, and `/apps/saveachievement/{appid}` on `partner.steamgames.com`. It uploads icons to `/images/uploadachievement`.

## Achievement Sets

The `prepare` command preserves Steamworks exports, including annotated headers and extra language columns. The [sample exports](data/steamworks) show Steam's native format and a custom `setid`. [Achievement Sets guide](doc/achievement-sets/README.md)
