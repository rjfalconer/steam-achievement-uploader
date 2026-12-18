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

- `AchievementUploader.Core` owns the achievement model, CSV parsing, and icon preparation.
- `AchievementUploader` hosts the CLI and the Steamworks portal client.
- `AchievementUploader.Test` covers CSV parsing, artwork preparation, serialisation, and the upload request contract. The HTTP tests use fixtures and require no Steam credentials.

## Steamworks requests

`sync` uses the portal session to check the target via `/achievements/ajaxgetappinfo/{appid}` and read the draft via `/achievements/ajaxgetstatsschema/{appid}`. It uses the Stats editor's allocation cursor with `/apps/newstat/{appid}` and saves only the newly allocated ID via `/apps/savestat/{appid}`. It submits new achievements to `/achievements/ajaxcreateorupdateachievement/{appid}` without a stat or bit ID. These are internal editor requests. Keep the [request tests](AchievementUploader.Test/DefinitionSyncTests.cs) offline and verify a fresh read after saving.

`prepare` prints the editor URL and optionally opens it in the default browser. The browser handles sign-in and import using its Steamworks session.

The direct uploader uses the supplied Steamworks session cookies to call `/apps/fetchachievements/{appid}`, `/apps/newachievement/{appid}`, and `/apps/saveachievement/{appid}` on `partner.steamgames.com`. It uploads icons to `/images/uploadachievement`.

## Achievement Sets

The `prepare` command preserves Steamworks exports, including annotated headers and extra language columns. The [sample exports](data/steamworks) show Steam's native format and a custom `setid`. Keep native preparation local and use Steamworks to review imports, create sets, and configure visibility. [Valve's achievement editor guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20)
