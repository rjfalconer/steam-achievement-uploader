# Steamworks achievement workflow

Steamworks supports editing achievements, creating sets, and moving achievements between sets. It can generate greyscale icons for locked achievements and flag missing translations. The base set is created automatically. Players can track completion by set. [Steamworks achievement guide](https://partner.steamgames.com/doc/features/achievements/ach_guide#20) · [Valve's player-facing announcement](https://store.steampowered.com/news/app/593110/view/685269908095762671)

Under **Bulk Import/Export**, Steamworks exports separate CSVs for achievement definitions, achievement localisation, and set localisation. It matches definitions by API name and accepts icon files named `<api_name>_ACHIEVED.png` and `<api_name>_UNACHIEVED.png`. Create a custom set in the editor first, then use its ID in the definitions CSV. Review the pending changes before saving the draft. Publishing is a separate step. [Steamworks achievement guide](https://partner.steamgames.com/doc/features/achievements/ach_guide) · [Valve's developer announcement](https://store.steampowered.com/news/group/4145017/view/677385962174549063)

The `prepare` command checks native Steamworks CSVs and preserves their settings and translations. It can also normalise artwork to 256 × 256 PNGs or convert the original project CSV. [CLI workflow](../README.md#prepare-a-steamworks-import)

## Comparing drafts

[Sync](../README.md#sync-a-steamworks-draft) compares the draft against the requested INT stats, achievement definitions, and English text. This matters when Steamworks lists matching rows as modifications during a localisation import. Sync adds only missing definitions and reports differences for review. An offline comparison uses a saved snapshot.

Valve documents [SteamCMD for depot builds](https://partner.steamgames.com/doc/sdk/uploading), [the Stats editor for defining stats](https://partner.steamgames.com/doc/features/achievements/stats_guide), and [bulk CSV import for achievements](https://partner.steamgames.com/doc/features/achievements/ach_guide). The [Web API](https://partner.steamgames.com/doc/webapi/ISteamUserStats) exposes published data through `GetSchemaForGame`. Its `SetUserStatsForGame` method changes a player's progress. Sync uses the portal's draft editor requests, so it needs a Steamworks session. Sign-in and publishing remain separate steps.
