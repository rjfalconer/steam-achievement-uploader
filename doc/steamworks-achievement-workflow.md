# Steamworks achievement workflow

Steamworks supports editing achievements, creating sets, and moving achievements between sets. It can generate greyscale icons for locked achievements and flag missing translations. The base set is created automatically. Players can track completion by set. [Steamworks achievement guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20) · [Valve's player-facing announcement](https://store.steampowered.com/news/app/593110/view/685269908095762671)

Under **Bulk Import/Export**, Steamworks exports separate CSVs for achievement definitions, achievement localisation, and set localisation. It matches definitions by API name and accepts icon files named `<api_name>_ACHIEVED.png` and `<api_name>_UNACHIEVED.png`. Create a custom set in the editor first, then use its ID in the definitions CSV. Review the pending changes before saving the draft. Publishing is a separate step. [Steamworks achievement guide](https://partner.steamgames.com/doc/features/achievements/ach_guide) · [Valve's developer announcement](https://store.steampowered.com/news/group/4145017/view/677385962174549063)

The `prepare` command checks native Steamworks CSVs and preserves their settings and translations. It can also normalise artwork to 256 × 256 PNGs or generate Steamworks CSVs from a single achievement CSV. [CLI workflow](../README.md#prepare-a-steamworks-import)

In the demo import preview, Steamworks accepted all three CSVs, listed the custom set and its achievement as unchanged, and flagged three base-game achievements for modification. Review **Pending Changes** even when importing a fresh export.

## Comparing source data with the draft

Use [`sync`](../README.md#sync-a-steamworks-draft) to compare English text, stat definitions, and achievement settings against the editor. Keep the source CSVs in version control. Run an offline comparison against a saved snapshot in CI, then review a fresh live plan before saving. Include `--update` to edit existing achievements. Use `--images` for ready-to-upload icons or `prepare` for multilingual files and resized artwork.

For API name changes, [rename the existing achievement](../README.md#rename-achievements-in-place) before importing CSVs with the new name. A numeric API name is a string chosen by the game. It is independent of Steam’s stat and bit IDs. Deleting an achievement can remove it for players who earned it. [Valve’s achievement editor guide](https://partner.steamgames.com/doc/features/achievements/ach_guide)

Valve documents `GetSchemaForGame` for reading a game schema and `SetUserStatsForGame` for updating individual players’ stats and achievements. The draft editor uses separate [portal requests](../CONTRIBUTING.md#steamworks-requests). Publication remains a Steamworks decision. [Steamworks Web API reference](https://partner.steamgames.com/doc/webapi/ISteamUserStats)
