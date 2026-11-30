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

- `AchievementUploader.Core` owns the achievement model, CSV parsing and icon generation.
- `AchievementUploader` hosts the CLI and the Steamworks portal client.
- `ImageProcessor` runs the shared icon generator as a standalone CLI.
- `AchievementUploader.Test` covers CSV parsing, image generation, serialisation and the upload request contract. The HTTP tests use fixtures and require no Steam credentials.

## Steamworks requests

The uploader uses the supplied Steamworks session cookies to call `/apps/fetchachievements/{appid}`, `/apps/newachievement/{appid}` and `/apps/saveachievement/{appid}` on `partner.steamgames.com`. It uploads icons to `/images/uploadachievement`.

## Achievement Sets

The `prepare` command produces the documented definition and English localisation CSVs. The definition CSV can point at an existing set via `setid`. Set creation, visibility and DLC restrictions are managed in Steamworks. Review imports on an app you have permission to edit before publishing its draft. [Valve's achievement editor guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20)
