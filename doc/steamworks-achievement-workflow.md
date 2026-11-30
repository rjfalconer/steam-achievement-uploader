# Steamworks achievement workflow

Steamworks supports editing achievements, creating sets and moving achievements between sets. It can generate greyscale icons for locked achievements and flag missing translations. The base set is created automatically. Players can track completion by set. [Steamworks achievement guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20) · [Valve's player-facing announcement](https://store.steampowered.com/news/app/593110/view/685269908095762671)

Under **Bulk Import/Export**, Steamworks exports separate CSVs for achievement definitions, achievement localisation and set localisation. It matches definitions by API name and accepts icon files named `<api_name>_ACHIEVED.png` and `<api_name>_UNACHIEVED.png`. Create a custom set in the editor first, then use its ID in the definitions CSV. Review the pending changes before saving the draft. Publishing is a separate step. [Steamworks achievement guide](https://partner.steamgames.com/doc/features/achievements/ach_guide) · [Valve's developer announcement](https://store.steampowered.com/news/group/4145017/view/677385962174549063)

The `prepare` command checks native Steamworks CSVs and copies them without rewriting any settings or translations. It can also normalise artwork to 256 × 256 PNGs or convert the original project CSV. Use it when achievement data lives alongside the game source or a build produces the data or artwork. For occasional edits, use the Steamworks editor or edit its exports directly. [CLI workflow](../AchievementUploader/README.md#prepare-a-steamworks-import)

## Where the CLI could go next

1. **Validate in CI.** Add a validation-only command with file and row diagnostics. Check the mapping from API names to code, required translations and artwork before review.
2. **Compare exports.** Diff definitions by API name and translations by language. Call out permission changes, set moves and omissions. Steamworks keeps omitted achievements by default, so show them separately from changes that an import applies.
3. **Prepare generated assets.** Add game-specific conversion or additional icon transforms only when a repeatable build workflow needs them. Steamworks already covers standard greyscale generation, editing and import review.

Keep Steamworks as the place to sign in, review and publish. Valve documents `GetSchemaForGame` for reading published data and `SetUserStatsForGame` for updating individual players' stats and achievements. The documented workflow for changing achievement definitions is the Steamworks editor. A desktop editor or an authenticated uploader would duplicate much of that workflow. [Steamworks Web API reference](https://partner.steamgames.com/doc/webapi/ISteamUserStats) · [Steamworks achievement guide](https://partner.steamgames.com/doc/features/achievements/ach_guide)
