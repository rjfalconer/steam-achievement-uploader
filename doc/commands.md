# SAU command reference

Run these examples from `AchievementUploader` with the .NET 10 SDK. Replace `123456` in live commands and filenames with your AppID. Run `dotnet run -- --help` for the command list or `dotnet run -- sync --help` for one command’s options.

[Authentication](#authentication) · [Sync inputs](#sync-inputs) · [Snapshots and backups](#snapshots-and-backups) · [Rename](#rename-achievements) · [Prepare](#prepare-an-import) · [Direct upload](#direct-upload)

## Authentication

| Command | Credentials |
| --- | --- |
| `prepare`, `sync --current` | None. Use your browser to sign in when importing prepared files. |
| Live `sync`, `rename` | Pass `--use-login` on Windows or supply both environment variables below. |
| Direct upload | Pass `--use-login` on Windows or both `--session-id` and `--steam-login-secure`. Arguments can appear in shell history and process listings. |

### Saved sessions on Windows

With the [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) installed, run `dotnet run -- login --app-id 123456`. Sign in to Steamworks in the private window, complete Steam Guard if prompted, then select **Use this session**. Close the window to cancel.

SAU verifies access to the AppID and saves the AppID and two session values under `%LOCALAPPDATA%\SteamAchievementUploader\Sessions`. Windows protects the file for your user account. SAU checks the AppID locally. The session still carries your account’s Steamworks permissions.

Run `login` again to renew an expired session. `dotnet run -- logout --app-id 123456` forgets only that app’s local copy. It leaves your browser signed in.

### Build agents and other platforms

For an offline build, compare a saved snapshot or package imports as build artefacts. For live comparisons, omit `--use-login` and supply the Steamworks cookies through a secret manager.

| Environment variable | Cookie on `partner.steamgames.com` |
| --- | --- |
| `SAU_SESSION_ID` | `sessionid` |
| `SAU_STEAM_LOGIN_SECURE` | `steamLoginSecure` |

Keep both values out of files, command histories, and logs. The [draft editor requests](../CONTRIBUTING.md#steamworks-requests) use a portal session. [Steam OpenID](https://partner.steamgames.com/doc/features/auth) identifies users, and [Valve’s OAuth services](https://partner.steamgames.com/doc/webapi_overview/oauth) cover other APIs.

## Sync inputs

Give `--input` a folder containing only the files below for one app. Supply the stats file, the achievement pair, or both. See the [working example](../data/demo).

| File | Contents |
| --- | --- |
| [`123456-stats.csv`](../data/demo/123456-stats.csv) | INT stats. Leave `max` blank for no upper limit. **Max Change** stays unset and **Aggregated** stays off. |
| [`123456-achievements-definitions.csv`](../data/demo/123456-achievements-definitions.csv) | API names, set IDs, permissions, visibility, and progress links. |
| [`123456-achievements-localisation.csv`](../data/demo/123456-achievements-localisation.csv) | English name and description rows for each achievement. Use `prepare` for other languages and artwork. |

A linked progress stat must exist or be in the same batch. Its permission must match the achievement’s. Leave `setid` blank for the base game or use an existing [Achievement Set](achievement-sets/README.md) from the destination app.

### Review and apply

```sh
dotnet run -- sync --app-id 123456 --use-login --input definitions
```

SAU matches API names, skips identical definitions, and preserves omitted rows. A conflicting definition or a batch over the app’s limit blocks all additions. Resolve differences in the source or Steamworks.

To save additions, append `--apply` followed by the exact hash printed by the live dry run. SAU checks the plan again, verifies new stats before adding achievements, and reads back the final draft. Each save is separate. After an interruption, check for unfinished rows and run a fresh comparison.

### Snapshots and backups

Choose new files outside the input folder. The examples use an existing `artifacts` directory, which Git ignores here. Keep unpublished data private.

| Option on a live `sync` dry run | Result | Read it with |
| --- | --- | --- |
| `--snapshot artifacts/draft.json` | Fields used for comparison | `sync --current` |
| `--backup artifacts/editor.json` | Editor schema including Steam record IDs, translations, and icon references | `rename --backup` |

```sh
dotnet run -- sync --app-id 123456 --use-login --input definitions --snapshot artifacts/draft.json
dotnet run -- sync --app-id 123456 --input definitions --current artifacts/draft.json
```

Offline comparisons cannot apply changes. Omit `--snapshot` and `--backup` when applying a `sync` plan. Keep artwork files separately.

## Rename achievements

Steamworks matches imported rows by API name. [Rename an existing achievement before importing a changed name](https://partner.steamgames.com/doc/features/achievements/ach_guide#20) to avoid creating a duplicate.

1. Back up the current draft with `sync --backup` using the [rename example](../README.md#rename-achievements-in-place).
2. Map existing names to unused names in `names.json`. Use ASCII letters, digits, and underscores for new names. Keep numeric names in quotes.

   ```json
   { "FIRST_WIN": "RACE_WIN", "TEN_LAPS": "1010" }
   ```

3. Run `rename` and check the AppID, names, and Steam stat and bit IDs. These IDs identify the existing achievement independently of its name.

   ```sh
   dotnet run -- rename --app-id 123456 --use-login --backup artifacts/editor.json --map names.json
   ```

4. Repeat with `--apply` and the reviewed hash. SAU verifies the draft after each save. After an interruption, run a new preview with the same backup and map. SAU recognises completed changes on the same records and stops on unexpected differences.
5. Update the game, CSVs, localisation keys, and artwork filenames. Run `sync` to check the result.

## Prepare an import

If Steamworks holds your only copy, export it from **Bulk Import/Export** in the achievements editor. Keep the CSVs in source control and preserve the column headers.

![Steamworks export buttons for definitions, achievement localisation, and set localisation](steamworks-bulk-export.jpg)

To package the [single-file CSV](#single-file-csv-format) and icons included in the repository, choose a new output directory.

```sh
dotnet run -- prepare --app-id 123456 --csv ../data/achievements.csv --images ../data --output artifacts/icons
```

For [native Steamworks files](../data/steamworks), save the exported achievement definitions as `definitions.csv`.

```sh
dotnet run -- prepare --app-id 123456 --definitions definitions.csv --output artifacts/native
```

| Option | Use |
| --- | --- |
| `--definitions` | Validate and copy Steamworks CSVs byte for byte. Add `--localisation` and `--set-localisation` with their respective file paths to include translations. |
| `--csv` | Generate definitions and English localisation. Set `--permission` to `Client` (default), `GameServer`, or `OfficialGameServer`. |
| `--images` | Supply a folder of PNG or JPEG files. Use `<api_name>` or `<api_name>_achieved` for achieved icons and `<api_name>_unachieved` for locked icons. SAU fits each into a 256 × 256 PNG. |
| `--open-steamworks` | Open the destination editor in your default browser after preparing the files. |

Import the files under **Bulk Import/Export**. Include the matching definition rows for translations and icons. Create linked stats and sets first. For greyscale locked icons, supply the achieved artwork and select **Automatically generate unachieved icons**. Review **Pending Changes** before saving. [Valve’s import guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20)

## Single-file CSV format

```csv
ID,Display Name,Description,Hidden
FIRST_WIN,First across the line,Win a race.,false
```

`ID` is the API name used by the game. `Hidden` accepts `true` or `1`, and `false` or `0`. For progress, append the stat name, integer minimum, and integer maximum. For `prepare --csv`, an optional `setid` column can follow the four required columns.

## Direct upload

**This command writes immediately.** It creates or updates achievements, including their permissions and English text. It has no subcommand or dry run.

```sh
dotnet run -- --app-id 123456 --use-login --csv achievements.csv --images icons --permission 1
```

Both `--images` and `--permission` are optional. Name JPEGs `{ID}.jpg` and `{ID}_unachieved.jpg`. Permissions are `0` for Client (default), `1` for GameServer, and `2` for OfficialGameServer. Use `prepare` for set assignments and multilingual imports. Publish separately in Steamworks.
