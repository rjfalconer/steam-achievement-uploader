# Steam Achievement Uploader

Manage Steamworks achievements and integer stats from the command line. Steam Achievement Uploader (SAU) compares your CSVs with the Steamworks draft so you can review and save changes without retyping them in the editor.

| Task | Command | Sign-in |
| --- | --- | --- |
| [Review additions and optional achievement updates](#sync-a-steamworks-draft) | `sync` | Steamworks or an offline snapshot |
| [Rename achievements in place](#rename-achievements-in-place) | `rename` | Steamworks |
| [Package CSVs, translations, and icons](#prepare-a-steamworks-import) | `prepare` | Only when importing in the browser |
| [Save or forget a Windows session](#sign-in-on-windows) | `login`, `logout` | Sign in once per app |

**Every Steamworks edit starts with a dry run.** SAU never publishes changes or edits player progress. [Command reference](doc/commands.md)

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

Export spreadsheets to CSV and keep your [definitions](doc/commands.md#sync-inputs) in source control. Preview missing achievements and stats with a folder of CSVs.

```sh
dotnet run -- sync --app-id 123456 --use-login --input definitions
```

Use `--csv` for a [single achievement CSV](doc/commands.md#single-file-csv-format). With either input, add `--update` to review edits to existing achievements or `--images` to include [icons](doc/commands.md#icons).

```sh
dotnet run -- sync --app-id 123456 --use-login --csv achievements.csv --update
```

**To save**, check the AppID and changes, then repeat the live command with `--apply` and the printed hash. The same rule applies to `rename`. Sync preserves omitted rows and blocks conflicting stats. [Review and recovery](doc/commands.md#review-and-apply)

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

[Steamworks workflow](doc/steamworks-achievement-workflow.md) · [Contributing](CONTRIBUTING.md)

## History

<details>
<summary>Why the uploader was built</summary>

> Achievements need to be entered manually, one at a time, requiring several clicks per achievement. For games with a large number of achievements, this is a tedious process. Additionally, the "Unachieved" icon for a game is nearly always implemented as a desaturated version of the "Achieved" icon, and yet both must be uploaded.

![Earlier Steamworks achievement editor](doc/partner-screenshot.jpg)

The CLI automated those updates, and `ImageProcessor` generated greyscale icons. [Steamworks now supports bulk import and greyscale generation](https://partner.steamgames.com/doc/features/achievements/ach_guide).

</details>
