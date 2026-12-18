# Steam Achievement Uploader

Steam Achievement Uploader is a command-line tool for uploading achievement and stat definitions to Steam. Keep definitions and translations in an Excel workbook, another spreadsheet, or CSV files alongside your game. Export spreadsheet data as CSV before using the CLI.

- [`sync`](#sync-a-steamworks-draft) compares INT stats and achievements by API name and can add missing definitions to a Steamworks draft.
- [`prepare`](#prepare-a-steamworks-import) packages CSVs and optional artwork for review and import in Steamworks.
- [Direct upload](#direct-upload) creates or updates achievements from a single CSV and uploads optional JPEGs.

## Requirements

- .NET 10 SDK
- A Steamworks account with **Edit App Metadata** permission for the app you want to update. [Steamworks account permissions](https://partner.steamgames.com/doc/gettingstarted/managing_users)

Build from the repository root with `dotnet build AchievementUploader.sln`.

## Sync a Steamworks draft

Start with a folder for one app. Replace `123456` with its AppID in the filenames and commands. Include either or both of the following.

- For achievements, use the pair `123456-achievements-definitions.csv` and `123456-achievements-localisation.csv` from `prepare`. Include the English name and description rows. Use Steamworks to import artwork, other languages, and set names separately.
- For integer stats, add `123456-stats.csv` in the format below. Leave `max` empty for no upper limit. Sync leaves **Max Change** unset and **Aggregated** off.

```csv
api_name,permission,increment_only,min,max,default,display_name
GamesPlayed,GameServer,true,0,,0,Games played
WinStreak,GameServer,false,0,,0,Current win streak
Ready,Client,true,0,1,0,Ready
```

Keep other files outside the folder. A progress stat must already exist or be part of this batch. Its permission must match the achievement's. Use only set IDs from the destination app. A blank `setid` selects the base game.

### Review before saving

For online commands, supply your Steamworks `sessionid` and `steamLoginSecure` cookies through the process environment as `SAU_SESSION_ID` and `SAU_STEAM_LOGIN_SECURE`. Use a secret manager and keep the values out of command lines, files, and logs. These cookies carry your account's portal permissions. Renew them through Steamworks when the session expires.

```sh
dotnet run --project AchievementUploader -- sync --app-id 123456 --input definitions
```

The default is a dry run. Check the AppID, additions, and any conflicts. Sync skips identical definitions, keeps omitted rows, and stops the entire batch if an existing definition differs or the achievement limit would be exceeded. Resolve differences in the source files or Steamworks.

To save additions, repeat the online command with `--apply` followed by the printed plan hash. The CLI reads the draft again and rejects a changed plan. It creates stats before achievements and checks the result against the draft. Each save is separate. After an interruption, inspect any unfinished stat in Steamworks and run a fresh comparison before retrying. Sync never publishes changes or writes player progress.

### Repeat the comparison offline

Add `--snapshot draft.json` to an online dry run to save the comparison data in a new file outside the input folder. Use it for an offline check without Steam credentials.

```sh
dotnet run --project AchievementUploader -- sync --app-id 123456 --input definitions --current draft.json
```

The snapshot covers the fields used for comparison. It excludes icons and other languages. Offline checks cannot apply changes. The [portal requests](CONTRIBUTING.md#steamworks-requests) depend on Steamworks' editor and may change.

## Prepare a Steamworks import

Start with the CSVs in your repository or export them from your spreadsheet. Keep Steamworks' native CSV headers, including any help text in parentheses. If you have a single CSV in the original project format, [convert it first](#convert-the-original-project-csv).

If Steamworks holds the only copy of your achievement data and you want to bring it into source control, export it first. Open your app's achievements editor in [Steamworks](https://partner.steamgames.com/apps/achievements/), choose **Bulk Import/Export**, and export the definitions, achievement localisation, and set localisation files you need. Add those CSVs to your repository.

1. Edit your source data, then run `prepare` with its CSVs from the repository root. The following command uses the demo files. Replace the paths, app ID, and output directory for your own import.

   ```sh
   dotnet run --project AchievementUploader -- prepare \
     --definitions data/steamworks/123456-achievements-definitions.csv \
     --localisation data/steamworks/123456-achievements-localisation.csv \
     --set-localisation data/steamworks/123456-achievement-sets-localisation.csv \
     --images data --app-id 123456 --output steamworks-import
   ```

2. Open the editor using the URL printed by `prepare`, or add `--open-steamworks` to open it automatically. Sign in if Steamworks prompts you. Drop the prepared files into **Bulk Import/Export**, review **Pending Changes**, and save the draft. Publish separately when ready.

![Steamworks Bulk Import/Export controls for definitions, achievement localisation, and set localisation](doc/steamworks-bulk-export.jpg)

`prepare` checks the CSVs and copies their contents byte for byte, including every language column and per-achievement setting. It accepts Valve's exported `-localization.csv` files and writes `-localisation.csv` filenames, which Steamworks accepted in the demo import preview. `--localisation`, `--set-localisation`, and `--images` are optional. Use a new output directory.

For PNG or JPEG source icons, use `<api_name>_ACHIEVED` and `<api_name>_UNACHIEVED` as the filenames before the extension. The command also accepts the original `<api_name>` and `<api_name>_unachieved` names. It fits the images into 256 × 256 PNGs for Steamworks. To generate a standard greyscale unachieved icon in the editor, supply the achieved artwork and select **Automatically generate unachieved icons** during import.

When you upload a definitions CSV alongside translations or icons, Steamworks applies the translations and icons only to achievements in that file. Referenced sets and linked stats must already exist in the app. Review **Pending Changes** even for a fresh export. In the demo, Steamworks accepted all three CSVs, listed the custom set and its achievement as unchanged, and flagged three base-game achievements for modification. [Valve's bulk import guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20)

### Browser sign-in

The `prepare` command runs offline. The browser reuses your existing Steamworks session or prompts you to sign in before importing. Valve documents OAuth for specific Steam Web API services. The achievements editor uses the Steamworks portal session. [Valve's OAuth documentation](https://partner.steamgames.com/doc/webapi_overview/oauth)

## Achievement Sets

Steamworks groups achievements into sets for the base game, DLC, or other content. Create each custom set in **Manage Achievements** before importing its achievements.

![Valve's guide showing where to create and name a set](doc/steamworks-creating-a-set.jpg)

Choose **Developer-only** for a test set. Look up its ID in **Export Set Localization** and use it in the definitions CSV's `setid` column. Leave the column blank for base-game achievements. Use the set localisation CSV to name an existing set in each language.

![Steamworks guide excerpt showing the setid column in Achievement Definitions CSV](doc/steamworks-set-id-csv.jpg)

In the example below, **First milestone** belongs to the developer-only set **Achievement Set Examples**. The [sample CSVs](data/steamworks) show its API name `SET_EXAMPLE_MILESTONE` assigned to set `1`. Substitute your own app's set ID before importing. [Valve's Achievement Sets guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20)

![First milestone in a demo achievement set](doc/steamworks-example-set.jpg)

## Convert the original project CSV

Use `prepare --csv` to convert a file in the original `ID,Display Name,Description,Hidden` format to a Steamworks import. Optional fields after `Hidden` specify the linked stat, its integer minimum, and its integer maximum. An optional `setid` column can appear anywhere after the four required columns. Use `--permission` to set who can grant the achievements (`0` for Client, `1` for GameServer, or `2` for OfficialGameServer). Start with a Steamworks export when you need to preserve archive status or existing translations.

```sh
dotnet run --project AchievementUploader -- prepare \
  --csv data/achievements.csv --images data --app-id 123456 --output steamworks-import
```

## Direct upload

Use the direct upload command with the [original project CSV format](#convert-the-original-project-csv). The command creates or updates achievements, uploads any supplied JPEG icons, and pauses for one second between updates. Use [`prepare`](#prepare-a-steamworks-import) for native Steamworks CSVs and set assignments.

### Session cookies

1. Sign in to Steamworks in your browser and open your app's achievements editor.
2. Open your browser's developer tools. Under **Application** or **Storage**, find the cookies for `partner.steamgames.com`.
3. Copy `sessionid` and `steamLoginSecure`. The command uses those values to make requests on your behalf.

### Command

Run from the repository root, replacing the app ID and cookie placeholders with your own values. `--images` and `--permission` are optional. The default permission is `0` for Client.

```sh
dotnet run --project AchievementUploader -- \
  --csv data/achievements.csv --images data --app-id 123456 \
  --session-id '<sessionid>' --steam-login-secure '<steamLoginSecure>'
```

In the CSV, use `true` or `1` for hidden achievements and `false` or `0` for visible achievements. Name direct upload icons `{ID}.jpg` for achieved and `{ID}_unachieved.jpg` for unachieved. You can generate a greyscale icon for an individual achievement using **Generate** in Steamworks. See the [original CSV example](data/achievements.csv) and [sample artwork](data).

## History

### The original problem

> Achievements need to be entered manually, one at a time, requiring several clicks per achievement. For games with a large number of achievements, this is a tedious process. Additionally, the "Unachieved" icon for a game is nearly always implemented as a desaturated version of the "Achieved" icon, and yet both must be uploaded.

![Original Steamworks achievement editor with a row per achievement and separate achieved and unachieved icons](doc/partner-screenshot.jpg)

The project started by taking that repetitive work out of the editor. The original CLI read a CSV, created or updated achievements, and uploaded each state's artwork. Its `--generate-images` option and the standalone `ImageProcessor` could desaturate a colour icon to produce the greyscale unachieved version.

Steamworks now lets developers import and export achievement CSVs, assign achievements to sets, review a batch before saving, and generate greyscale icons. [Valve's achievement editor guide](https://partner.steamgames.com/doc/features/achievements/ach_guide)

## Contributing

See the [development guide](CONTRIBUTING.md) for local checks and the [Steamworks workflow comparison](doc/steamworks-achievement-workflow.md) for the background to bulk import support.

### Agent instructions

Use the Oxford comma before the final conjunction in every list of three or more items in project prose. For example, write “definitions, translations, and icons”.
