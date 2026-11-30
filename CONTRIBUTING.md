# Development

Install the .NET 10 SDK. Run the same checks as [CI](.github/workflows/ci.yml) from the repository root.

```sh
dotnet restore AchievementUploader.sln
dotnet format whitespace AchievementUploader.sln --verify-no-changes --no-restore
dotnet build AchievementUploader.sln --configuration Release --no-restore
dotnet test AchievementUploader.sln --configuration Release --no-build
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
