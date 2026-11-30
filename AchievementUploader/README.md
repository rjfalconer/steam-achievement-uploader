# Steam Achievement Uploader

A C# command-line tool that automates the process of defining achievements for Steam applications. This tool eliminates the manual work of uploading achievements through the Steam Partner portal by bulk processing CSV data and images.

![](../doc/partner-screenshot.jpg)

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

## Achievement Sets

Use `prepare` to create files for the Steamworks achievements editor. Run this from the repository root with your app ID and a new output directory.

```sh
dotnet run --project AchievementUploader -- prepare --csv data/achievements.csv --images data --app-id 123456 --output steamworks-import
```

1. Open the app's achievements editor in Steamworks and choose **Bulk Import/Export**.
2. Select the generated definitions CSV, localisation CSV and any PNGs.
3. Review **Pending Changes** before choosing **Save imported data**. Saving updates the app draft. Publish separately when ready.

Create new sets in Steamworks and look up their IDs in **Export Set Localization**. Add a `setid` column after the four required columns in the input CSV. Leave it blank for the base game set. Keep the existing IDs and definition settings for rows you are updating, since importing can change them.

```csv
ID,Display Name,Description,Hidden,setid
ACH_FIRST_WIN,First win,Win a game,false,
ACH_DLC_WIN,Expedition win,Finish an expedition,false,42
```

`--images` accepts PNG and JPEG files named after each achievement's API name. The export fits each image into a square 256×256 PNG. Add `--generate-images` to fill in missing unachieved icons. See [Valve's achievement editor guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20).

## Direct upload

```bash
dotnet run -- --csv <csv-file> --images <images-directory> --session-id <session-id> --steam-login-secure <steam-login> --app-id <app-id> [--generate-images]
```

### Parameters

- `--csv`: Path to the CSV file containing achievement data
- `--images`: Path to the directory containing achievement images
- `--session-id`: Steam session ID cookie value
- `--steam-login-secure`: Steam login secure cookie value  
- `--app-id`: Your Steam App ID
- `--permission`: Who is allowed to grant the achievement (0 = Client, 1 = Server, 2 = Official game server)
- `--generate-images`: (Optional) Generate greyscale _unachieved versions of achievement images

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

Steam suggests that images should be 256x256 pixels in JPEG format, but this is not enforced by this tool.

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
  --app-id "1234567" \
  --generate-images
```

## Notes

- The tool adds a 1-second delay between API requests to be respectful to Steam's servers
- If an achievement already exists, it will be updated with the new data
