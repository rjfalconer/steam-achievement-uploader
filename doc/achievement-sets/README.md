# Achievement Sets

Steamworks groups achievements into sets for the base game, DLC, or other content. Use `prepare` to include set assignments in a [Steamworks bulk import](../../README.md#prepare-a-steamworks-import).

1. In Steamworks, open **Manage Achievements** and create the custom set. Choose **Developer-only** for a test set.

   ![Valve's guide showing where to create and name a set](../steamworks-creating-a-set.jpg)

2. Open **Bulk Import/Export** and use **Export Set Localization** to find the ID of the set you created. To import translated set names, edit that file and pass it to `prepare` with `--set-localisation` alongside `--definitions`.
3. Put the ID in the `setid` column of the definitions CSV. Leave it blank for base-game achievements. With the [single-file CSV format](../commands.md#single-file-csv-format), add a `setid` column after the four required columns and run `prepare --csv`.

   ![Steamworks guide excerpt showing the setid column in Achievement Definitions CSV](../steamworks-set-id-csv.jpg)

4. Prepare the import, upload it in Steamworks, and review the set assignments under **Pending Changes** before saving. [Valve's Achievement Sets guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20)

The [sample CSVs](../../data/steamworks) show `SET_EXAMPLE_MILESTONE` assigned to set `1`. In this example, the set is called **Achievement Set Examples** and the achievement is displayed as **First milestone**. Use your own app's set ID before importing.

![First milestone in a demo achievement set](../steamworks-example-set.jpg)
