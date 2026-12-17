# AutoPromote for Magnetar

Server-side Space Engineers plugin that automatically promotes eligible connected players to a configured native game role. Intended for trusted fleet-combat, creative and testing servers. No Harmony patches, client plugin, Workshop mod or network service.

**Security:** Universal Admin promotion is intentionally disabled by default. Turning it on grants powerful in-game administrative tools to every eligible player, including strangers if the server is open. Restrict admission independently. AutoPromote is not an authentication or whitelist system. Do not combine it with Quasar's player-access/Discord-role management or an admission grace period: promotion may conflict with those policies. A launch-time Quasar whitelist flag inhibits AutoPromote, but this is not a complete runtime integration.

## Install

Add [TaeHub](https://github.com/Taeleus/TaeHub) in Quasar (repository `Taeleus/TaeHub`, branch `main`), select **AutoPromote (Magnetar)** in your server profile and restart. Alternatively use the local dev-folder source manifest at the repository root.

## Configuration

| Setting | Default |
|---|---|
| Enabled | true |
| PromoteAllPlayers | **false** |
| PromotionLevel | Admin |
| PromoteExistingPlayers | true |
| SteamIdAllowList | empty |
| SteamIdExcludeList | empty |
| LogPromotions | true |

For a trusted all-admin test server, enable PromoteAllPlayers and leave PromotionLevel at Admin. For a selective server, keep PromoteAllPlayers off and enter SteamID64 values as decimal strings in the allow list. Exclusions win in both modes. Invalid IDs disable promotion until corrected. Bots and zero IDs are skipped. Supported roles: Scripter, Moderator, SpaceMaster, Admin. Owner is not assignable.

Apply changes on Quasar's Plugins page. Settings save immediately to the existing instance's `Storage/AutoPromote.Magnetar.xml` on regular servers; canonical managed deployments own storage. The plugin checks the connected player list every 60 game updates (about one second at 60 Hz), on the game thread; it never scans grids or the world. Promotion is attempted only for newly observed players or existing players when the policy changes if PromoteExistingPlayers is enabled. With that option off, the initial connected snapshot is excluded. Reconnects between snapshots can be missed; already-admin and higher-ranked users are always skipped. Native requests are verified against the actual promotion level, with at most three attempts per eligibility cycle. No permanent polling of a successfully processed player's role; a manual demotion is not immediately undone, but rejoining or an opted-in policy re-evaluation can promote again.

**Disabling the plugin, changing its role, removing an allow-list entry or adding an exclusion does not revoke a previously granted role.** Space Engineers may save native promotion levels with the world. Demote affected players manually if you want to revoke their privileges. Do not grant privileges on an untrusted world.

Diagnostics: `!autopromote status` (admin only), and the plugin log. Look for `Promotion verified` rather than just a request.

## Qualification

Development release 0.1.0-dev. Native promotion call and connected-player API match Quasar.Agent's existing implementation and Keen API documentation. The optional standalone policy tests run with `dotnet run --project Tests/PolicyTests.csproj`; this is not a test of the real game. Compile and verify against the installed server before calling this production-ready. Test an ordinary account, an existing admin, a bot or zero ID, allow/exclude precedence, reconnect, manual demotion, disabling, and config persistence across restarts. Use a disposable world/backup and trusted accounts.

Source layout: only ServerPlugin is compiled by Magnetar. No binaries or game DLLs are distributed.
