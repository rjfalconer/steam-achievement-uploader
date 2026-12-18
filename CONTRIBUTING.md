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

- `AchievementUploader.Core` owns CSV parsing, the editor schema, change plans, verification, and icon preparation.
- `AchievementUploader` hosts the CLI, Windows sign-in window, and Steamworks portal client.
- `AchievementUploader.Test` covers CSV parsing, artwork preparation, session handling, comparison, and the HTTP request contract. Tests use fixtures and require no Steam credentials.

CI runs on Linux and Windows. Windows builds use Windows Forms and WebView2. Keep the executable entry point synchronous and marked `[STAThread]` so WebView2 starts on a single-threaded apartment. To smoke-test a Windows build, run `login` for an authorised test app, verify the Steamworks page loads, and close the window to cancel. A full login requires the account owner. Never commit session files or private editor exports.

## Steamworks requests

These are internal editor endpoints on `partner.steamgames.com`. Keep redirects disabled. Test changes to request and response handling with [addition](AchievementUploader.Test/DefinitionSyncTests.cs), [update](AchievementUploader.Test/AchievementUpdateTests.cs), and [rename](AchievementUploader.Test/RenameTests.cs) fixtures.

- `login` opens a private WebView2 window. [WebView2’s cookie manager](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2cookiemanager.getcookiesasync) supplies the two portal cookies for this window. SAU checks the AppID before storing the session with [Windows data protection](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata) for the current user.
- `sync` and `rename` verify the target via `/achievements/ajaxgetappinfo/{appid}` and read the draft via `/achievements/ajaxgetstatsschema/{appid}`. The editor schema contains localised text, stat IDs, bit IDs, and icon references. The comparison snapshot is a smaller projection.
- `sync` checks the Stats editor’s allocation cursor against the occupied IDs. It requests a new ID via `/apps/newstat/{appid}`, checks the reservation, and saves that ID via `/apps/savestat/{appid}`.
- Both commands use `/achievements/ajaxcreateorupdateachievement/{appid}`. Omit record IDs for additions. For updates and renames, supply both the stat and bit IDs and retain the complete localisation objects. Steam uses array indices for consecutive bit IDs and object keys for sparse IDs.
- `sync --images` sends the reviewed bytes to `/images/uploadachievement` with the AppID, stat ID, and bit ID. The draft must confirm a change to the intended icon reference.

Keep HTTP in `SteamApiClient`, sequencing in `DraftWriter`, and approval in the CLI. Read the draft immediately before each write and verify the entire schema afterwards. Allow only the reviewed change and the editor’s version counter. A read followed by a write cannot exclude concurrent edits.

`prepare` prints the editor URL and optionally opens it in the default browser. The browser handles sign-in and import using its Steamworks session.

## Achievement Sets

The `prepare` command preserves Steamworks exports, including annotated headers and extra language columns. The [sample exports](data/steamworks) show Steam's native format and a custom `setid`. [Achievement Sets guide](doc/achievement-sets/README.md)
