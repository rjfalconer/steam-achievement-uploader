# Steam Achievement Uploader

Steamworks supports bulk achievement imports and exports. This repository provides tools for Steam app developers who want to turn local achievement data and artwork into files for Steamworks.

## Projects

This repository contains two related tools:

### [AchievementUploader](AchievementUploader/README.md)
The main command-line tool that automates the process of defining achievements for Steam applications by:
- Reading achievement data from CSV files
- Uploading achievement icons (achieved and unachieved states)
- Creating or updating achievements through the Steamworks portal
- Optionally generating greyscale _unachieved images automatically

### [ImageProcessor](ImageProcessor/README.md)
A standalone utility that generates greyscale (desaturated) versions of achievement images for the unachieved state. This functionality is also available as an option in the main AchievementUploader tool.

## Quick start

For most users, the `AchievementUploader` tool with the `--generate-images` option provides a complete solution:

1. Visit [Steamworks](https://partner.steamgames.com/apps/achievements/) and sign in. 
1. Open your browser dev tools (probably F12) and look for "Storage" or "Cookies"
1. Make a note of the values of `sessionid` and `steamLoginSecure`. The app will use these values to authenticate as you.
1. Navigate to the `AchievementUploader` directory
1. Build the project: `dotnet build`
1. Run with your data: 
   ```bash
   dotnet run -- --csv achievements.csv --images ./achievements --session-id <your-session> --steam-login-secure <your-login> --app-id <your-app-id> --generate-images
   ```

See the [AchievementUploader README](AchievementUploader/README.md) for detailed usage instructions.

## Achievement Sets

Steamworks groups achievements into sets for the base game, DLC or other content. Create each custom set in **Manage Achievements** before importing its achievements.

![Steamworks guide excerpt showing where to create and name a set](doc/steamworks-creating-a-set.jpg)

Use the existing set ID in the definitions CSV's `setid` column. Leave the column blank for base-game achievements.

![Steamworks guide excerpt showing the setid column in Achievement Definitions CSV](doc/steamworks-set-id-csv.jpg)

Screenshots from [Valve's Steamworks achievement guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20). The [Achievement Sets guide](AchievementUploader/README.md#achievement-sets) shows how to prepare import files from this repository's CSV format. See the [Steamworks workflow comparison](doc/steamworks-achievement-workflow.md) for when to use each workflow.

## Sample data

The repository includes sample data to demonstrate the expected format:
- `data/achievements.csv` - Example achievement definitions
- `data/` - Sample achievement icons

## Requirements

- .NET 10 SDK
- Valid Steam Partner account with app access
