# SAU command reference

Run these examples from `AchievementUploader` with the .NET 10 SDK. Replace `123456` in live commands and filenames with your AppID. Run `dotnet run -- --help` for the command list or `dotnet run -- sync --help` for one command’s options.

[Authentication](#authentication) · [Sync inputs](#sync-inputs) · [Snapshots and backups](#snapshots-and-backups) · [Rename](#rename-achievements) · [Prepare](#prepare-an-import) · [Single-file CSV](#single-file-csv-format)

## Authentication

| Command | Credentials |
| --- | --- |
| `prepare`, `sync --current` | None. Use your browser to sign in when importing prepared files. |
| Live `sync`, `rename` | Pass `--use-login` on Windows or supply both environment variables below. |

### Saved sessions on Windows

With the [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) installed, run `dotnet run -- login --app-id 123456`. Sign in to Steamworks in the private window, complete Steam Guard if prompted, then select **Use this session**. Close the window to cancel.

SAU verifies access to the AppID and saves the AppID and two session values under `%LOCALAPPDATA%\SteamAchievementUploader\Sessions`. Windows protects the file for your user account. SAU checks the AppID locally. The session still carries your account’s Steamworks permissions.

Run `login` again if Steamworks requires sign-in. For HTTP 403, check the account’s permissions for the AppID. After a timeout, rate limit, or server error such as HTTP 504, keep the saved session and try a fresh preview later. If a save was interrupted, inspect the draft first.

`dotnet run -- logout --app-id 123456` forgets only that app’s local copy. It leaves your browser signed in.

### Build agents and other platforms

For an offline build, compare a saved snapshot or package imports as build artefacts. For live comparisons, omit `--use-login` and supply the Steamworks cookies through a secret manager.

| Environment variable | Cookie on `partner.steamgames.com` |
| --- | --- |
| `SAU_SESSION_ID` | `sessionid` |
| `SAU_STEAM_LOGIN_SECURE` | `steamLoginSecure` |

Keep both values out of files, command histories, and logs. The [draft editor requests](../CONTRIBUTING.md#steamworks-requests) use a portal session. [Steam OpenID](https://partner.steamgames.com/doc/features/auth) identifies users, and [Valve’s OAuth services](https://partner.steamgames.com/doc/webapi_overview/oauth) cover other APIs.

## Sync inputs

Choose `--csv` for [one achievement CSV](#single-file-csv-format) or `--input` for a folder containing only the files below for one app. Supply the stats file, the achievement pair, or both. See the [working example](../data/demo).

| File | Contents |
| --- | --- |
| [`123456-stats.csv`](../data/demo/123456-stats.csv) | INT stats. Leave `max` blank for no upper limit. **Max Change** stays unset and **Aggregated** stays off. |
| [`123456-achievements-definitions.csv`](../data/demo/123456-achievements-definitions.csv) | API names, set IDs, permissions, visibility, and progress links. |
| [`123456-achievements-localisation.csv`](../data/demo/123456-achievements-localisation.csv) | English name and description rows for each achievement. Use `prepare` for other languages. |

A linked progress stat must exist or be in the same batch. Its permission must match the achievement’s. Leave `setid` blank for the base game or use an existing [Achievement Set](achievement-sets/README.md) from the destination app.

### Review and apply

```sh
dotnet run -- sync --app-id 123456 --use-login --input definitions
```

SAU matches API names, skips identical definitions, and preserves omitted rows. By default, a difference blocks the whole batch. Existing stats always require manual review in Steamworks. An unknown set, unsupported progress expression, or exceeded achievement limit stops the operation.

To include edits to existing achievements, add `--update` to either input format. Review the changes field by field. A new API name creates a new achievement, so use [rename](#rename-achievements) to change an existing name.

```sh
dotnet run -- sync --app-id 123456 --use-login --csv achievements.csv --update
```

| Input | What an approved update can change |
| --- | --- |
| `--csv` | English name, description, and visibility. Omitted permissions, set IDs, and progress links retain their current values. Archived status stays unchanged. |
| `--input` | All fields in the definitions and English localisation CSVs. **A blank set ID moves an achievement to the base game. A blank progress stat removes its link.** |

To save, repeat the live preview command with `--apply` followed by the printed hash. Keep `--update` if you used it. The hash covers the target app, current schema, planned definitions, update choice, and supplied icons. Offline comparisons cannot authorise changes.

**Use one editor at a time.** Both `sync` and `rename` check the draft before and after writes. Another editor can still change the draft between a read and a save. Each save is separate. If interrupted, inspect the draft for unfinished rows, check any artwork, and run a fresh preview.

### Icons

```sh
dotnet run -- sync --app-id 123456 --use-login --csv achievements.csv --images icons --update
```

Supply ready-to-upload JPEGs or PNGs in a separate folder. Use `<api_name>` or `<api_name>_achieved` for achieved icons and `<api_name>_unachieved` for locked icons. Each matching file is an explicit upload. Existing achievements require `--update`. Review the filenames and SHA-256 hashes. Omit `--images` to leave artwork alone.

SAU checks that the intended icon reference changed. If Steamworks keeps the same reference, SAU stops because it cannot confirm the upload. Use [prepare](#prepare-an-import) to resize artwork or generate locked icons in the editor.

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

Omit `--snapshot` and `--backup` when applying a `sync` plan. Keep artwork files separately.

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

For [native Steamworks files](../data/steamworks), pass the export path to `--definitions`. The example uses `definitions.csv`. SAU rejects recognised Steamworks filenames with a different AppID. When migrating files, check the destination app’s set IDs before changing the filenames.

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

`ID` is the API name used by the game. Names must be unique even when ignoring case. Use all four headers and supply a display name. `Hidden` accepts `true` or `1`, and `false` or `0`. Optionally append `setid`, the three progress columns, or both.

```csv
ID,Display Name,Description,Hidden,setid,Stat,Min,Max
TEN_LAPS,On track,Complete ten laps.,false,5,Laps,0,10
```

For `sync --csv` or `prepare --csv`, set `--permission` to `Client`, `GameServer`, or `OfficialGameServer`. It applies to every row. New achievements default to `Client`. Use `--input` to specify permissions per row.

### Migrating an upload script

Use `sync --csv` in place of a bare `--csv` command. Replace session arguments with `--use-login` or the [environment variables](#build-agents-and-other-platforms). Split preview and approval into separate steps. Add `--update` only when you intend to change existing achievements.
