# Steam Achievement Uploader

Use Steamworks to edit achievements, manage Achievement Sets and review bulk imports. Use this CLI when you keep achievement data in Git, generate it from game content or need to prepare artwork in batches.

## Projects

- [AchievementUploader](AchievementUploader/README.md) validates Steamworks CSVs, preserves them byte for byte and optionally prepares PNGs for the editor. It can also convert the project's original CSV format.

## Quick start

1. In [Steamworks](https://partner.steamgames.com/apps/achievements/), open your app's achievements editor and choose **Bulk Import/Export**. Export definitions, achievement localisation and set localisation as needed.
2. Edit the CSVs in your repository and run [`prepare`](AchievementUploader/README.md#prepare-a-steamworks-import) to check them and normalise any supplied artwork. This step runs locally without Steam credentials.
3. Open the editor using the URL printed by `prepare`, or add `--open-steamworks` to open it in your browser automatically. Sign in if prompted. Drop the files into **Bulk Import/Export**, review **Pending Changes**, then save the draft. Publish separately when ready.

See [Steamworks sign-in](AchievementUploader/README.md#steamworks-sign-in) for both upload workflows.

![Steamworks Bulk Import/Export controls for definitions, achievement localisation and set localisation](doc/steamworks-bulk-export.jpg)

## Achievement Sets

Steamworks groups achievements into sets for the base game, DLC or other content. Create each custom set in **Manage Achievements** before importing its achievements.

![Valve's guide showing where to create and name a set](doc/steamworks-creating-a-set.jpg)

Choose **Developer-only** for a test set. Look up its ID in **Export Set Localization** and use it in the definitions CSV's `setid` column. Leave the column blank for base-game achievements.

![Steamworks guide excerpt showing the setid column in Achievement Definitions CSV](doc/steamworks-set-id-csv.jpg)

Valve documents [how to create a set and assign achievements to it](https://partner.steamgames.com/doc/features/achievements/ach_guide#20). In the example below, **First milestone** belongs to the developer-only set **Achievement Set Examples**.

![First milestone in a demo achievement set](doc/steamworks-example-set.jpg)

## Sample data

- [Steamworks CSV examples](data/steamworks) include base-game rows and the **First milestone** achievement in set `1`. Use your own app's set ID before importing.
- [Sample artwork](data) and the [original CSV example](data/achievements.csv) demonstrate image preparation and migration.

See the [Steamworks workflow comparison](doc/steamworks-achievement-workflow.md) for where CLI automation adds value.

## Requirements

- .NET 10 SDK
- Valid Steam Partner account with app access
