# Steam Achievement Uploader

Manage Steamworks achievements and integer stats from the command line. Steam Achievement Uploader (SAU) compares your CSVs with the Steamworks draft so you can review and save changes without retyping them in the editor.

| Task | Command | Sign-in |
| --- | --- | --- |
| [Preview and add missing definitions](#sync-a-steamworks-draft) | `sync` | Steamworks or an offline snapshot |
| [Rename achievements in place](#rename-achievements-in-place) | `rename` | Steamworks |
| [Package CSVs, translations, and icons](#prepare-a-steamworks-import) | `prepare` | Only when importing in the browser |
| [Create or update achievements immediately](#direct-upload) | `--csv` without a subcommand | Steamworks |
| [Save or forget a Windows session](#sign-in-on-windows) | `login`, `logout` | Sign in once per app |

SAU never publishes changes or edits player progress. [Command reference](doc/commands.md)

## Try it offline

With the .NET 10 SDK installed, run these commands from the repository root. The [sample CSVs](data/demo) and [empty draft](data/draft.json) are included.

```sh
cd AchievementUploader
dotnet run -- sync --app-id 123456 --input ../data/demo --current ../data/draft.json
```

![Terminal output from the offline comparison showing two new stats, two linked achievements, zero conflicts, and no writes.](doc/sync-preview.svg)

## Use your own app

Stay in `AchievementUploader`. Replace `123456` in commands and filenames with your AppID. Saving changes requires [Edit App Metadata](https://partner.steamgames.com/doc/gettingstarted/managing_users).

### Sign in on Windows

```sh
dotnet run -- login --app-id 123456
```

Sign in to Steamworks, then select **Use this session**. To forget the local session, run `dotnet run -- logout --app-id 123456`. [Other platforms and build agents](doc/commands.md#authentication)

### Sync a Steamworks draft

Keep your [definition CSVs](doc/commands.md#sync-inputs) in a `definitions` folder in source control. Export spreadsheets to CSV first.

```sh
dotnet run -- sync --app-id 123456 --use-login --input definitions
```

**`sync` and `rename` start with a dry run.** To save a reviewed plan, repeat its command with `--apply` and the printed hash. Sync preserves omitted rows and stops on conflicts. [Save a snapshot for offline checks](doc/commands.md#snapshots-and-backups)

### Rename achievements in place

Save `{ "FIRST_WIN": "RACE_WIN" }` as `names.json`. [Back up the draft and preview the rename](doc/commands.md#rename-achievements) before editing your CSVs. Keep the backup private.

```sh
mkdir artifacts
dotnet run -- sync --app-id 123456 --use-login --input definitions --backup artifacts/editor.json
dotnet run -- rename --app-id 123456 --use-login --backup artifacts/editor.json --map names.json
```

### Prepare a Steamworks import

```sh
dotnet run -- prepare --app-id 123456 --csv ../data/achievements.csv --output artifacts/import
```

This packages the sample CSV. For your app, use your own CSV and a new output folder. Drop the files into **Bulk Import/Export** in Steamworks and review **Pending Changes**. [Steamworks CSVs and artwork](doc/commands.md#prepare-an-import) · [Achievement Sets](doc/achievement-sets/README.md)

### Direct upload

**Writes immediately**, including updates to existing achievements. Use your own [single-file CSV](doc/commands.md#single-file-csv-format).

```sh
dotnet run -- --app-id 123456 --use-login --csv achievements.csv
```

[Steamworks workflow](doc/steamworks-achievement-workflow.md) · [Contributing](CONTRIBUTING.md)

## History

<details>
<summary>Why the uploader was built</summary>

> Achievements need to be entered manually, one at a time, requiring several clicks per achievement. For games with a large number of achievements, this is a tedious process. Additionally, the "Unachieved" icon for a game is nearly always implemented as a desaturated version of the "Achieved" icon, and yet both must be uploaded.

![Earlier Steamworks achievement editor](doc/partner-screenshot.jpg)

The CLI automated those updates, and `ImageProcessor` generated greyscale icons. [Steamworks now supports bulk import and greyscale generation](https://partner.steamgames.com/doc/features/achievements/ach_guide).

</details>
