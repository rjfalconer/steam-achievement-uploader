# Steam Achievement Uploader

A C# command-line tool for validating Steamworks achievement CSVs and preparing artwork for bulk import.

## Requirements

- .NET 10 SDK
- Valid Steam Partner account with access to the app

## Installation

1. Clone the repository
2. Navigate to the `AchievementUploader` directory
3. Build the project:
   ```bash
   dotnet build
   ```

## Prepare a Steamworks import

Export the CSVs from **Bulk Import/Export** in Steamworks. Keep the native headers, which may include help text in parentheses. The `prepare` command checks the files and copies them unchanged, preserving per-achievement settings and every language column. Run this example from the repository root using the included demo exports.

```sh
dotnet run --project AchievementUploader -- prepare --definitions data/steamworks/123456-achievements-definitions.csv --localisation data/steamworks/123456-achievements-localisation.csv --set-localisation data/steamworks/123456-achievement-sets-localisation.csv --images data --app-id 123456 --output steamworks-import
```

For your app, supply your own app ID, definitions and a new output directory. `--localisation`, `--set-localisation` and `--images` are optional. When uploading definitions alongside translations or icons, Steamworks applies them only to achievements in those definitions. Set IDs and linked stats must already exist in the target app. Steamworks checks them when you import. [Valve's bulk import guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20)

Use Valve's exported `-localization.csv` files as inputs or name your own files `-localisation.csv`. Steamworks accepted both spellings for achievement and set localisation in the demo import preview. `prepare` writes the British spelling and preserves the CSV contents.

Use `--images` with PNG or JPEG source files. Name them `<api_name>_ACHIEVED` and `<api_name>_UNACHIEVED` with their extension. The command also reads the original project names `<api_name>` and `<api_name>_unachieved`. It fits the artwork into 256 × 256 PNGs and writes it with Steamworks' suffixes. For a standard greyscale unachieved icon, supply the achieved artwork and select **Automatically generate unachieved icons** when importing in Steamworks.

Upload the resulting files under **Bulk Import/Export**. Review **Pending Changes** before choosing **Save imported data**. Saving updates the app draft. Publish separately when ready.

Review the preview even when importing a fresh export. In the demo, Steamworks accepted all three CSVs. It listed the custom set and its achievement as unmodified and put three base-game achievements under **To Modify**. The import was left unsaved.

## Steamworks sign-in

**Browser sign-in for bulk import.** After preparing the files, the CLI prints the link to your app's achievements editor. Add `--open-steamworks` to open that link in your default browser. Steamworks uses your existing browser session or prompts you to sign in. Your Steamworks account needs **Edit App Metadata** for the app. The browser holds the session and you upload and review the files there. The CLI prepares the files offline and receives no Steam credentials. [Steamworks account permissions](https://partner.steamgames.com/doc/gettingstarted/managing_users)

**Session cookies for direct upload.** Sign in to Steamworks in your browser using an account with the same app permission. Copy `sessionid` and `steamLoginSecure` from the Steamworks site's browser storage and pass them to the [direct upload command](#direct-upload). The CLI uses those session credentials to send requests to Steamworks on your behalf.

Valve's documented OAuth permissions cover specific Steam Web API services. Achievement administration uses the Steamworks portal session. [Valve's OAuth documentation](https://partner.steamgames.com/doc/webapi_overview/oauth)

## Achievement Sets

Create sets in **Manage Achievements**. Look up the IDs in **Export Set Localization** and enter them in the definitions CSV's `setid` column. The example definitions contain three base-game achievements with blank set IDs and `SET_EXAMPLE_MILESTONE` assigned to set `1`. Set localisation names the existing set. [Example files](../data/steamworks) · [Valve's Achievement Sets guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20)

## Convert the original project CSV

If you already use the original `ID,Display Name,Description,Hidden` format, run `prepare` once with `--csv` in place of `--definitions` to produce native files. Optional fields after `Hidden` carry the linked stat and its integer minimum and maximum. An optional `setid` column assigns a row to an existing set and can appear in any position after the four required columns. Set `--permission` to the original grant permission (`0` for Client, `1` for GameServer or `2` for OfficialGameServer). Use an export to preserve archive status and existing translations when editing a Steamworks configuration.

```sh
dotnet run --project AchievementUploader -- prepare --csv data/achievements.csv --images data --app-id 123456 --output steamworks-import
```

## Direct upload

This workflow supports existing scripts that send the original project CSV directly to Steamworks. For native CSVs and set assignments, use [`prepare`](#prepare-a-steamworks-import).

```bash
dotnet run -- --csv <csv-file> --images <images-directory> --session-id <session-id> --steam-login-secure <steam-login> --app-id <app-id>
```

### Parameters

- `--csv`: Path to the CSV file containing achievement data
- `--images`: Path to the directory containing achievement images
- `--session-id`: Steam session ID cookie value
- `--steam-login-secure`: Steam login secure cookie value  
- `--app-id`: Your Steam App ID
- `--permission`: Who is allowed to grant the achievement (0 = Client, 1 = Server, 2 = Official game server)

### CSV Format

The CSV file should contain achievement data in the following format:
```csv
ID,Display Name,Description,Hidden
1,First Achievement,Complete the first task,0
2,Second Achievement,Complete the second task,true
```
(You can use either "true/false" or "0/1" to represent the Hidden status)

### Image Files

Achievement images should be placed in the images directory with the following naming convention:
- Achieved icon: `{ID}.jpg` (e.g., `1.jpg`)
- Unachieved icon: `{ID}_unachieved.jpg` (e.g., `1_unachieved.jpg`)

Supply the artwork you want the CLI to upload. Use the editor's **Generate** action to create a greyscale icon for an individual achievement.

## Getting Steam Session Cookies

1. Log into your Steam Partner account at https://partner.steamgames.com
2. Navigate to your app's achievement configuration page
3. Open browser developer tools (F12)
4. Go to the Application/Storage tab and find the Cookies section
5. Copy the values for:
   - `sessionid`
   - `steamLoginSecure`

## Example

```bash
dotnet run -- \
  --csv "./achievements.csv" \
  --images "./achievement_icons" \
  --session-id "[short string]" \
  --steam-login-secure "[very long string]" \
  --app-id "1234567"
```

## Notes

- The tool adds a 1-second delay between API requests to be respectful to Steam's servers
- If an achievement already exists, it will be updated with the new data
