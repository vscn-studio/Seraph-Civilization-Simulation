# Seraph Civilization Simulation

[简体中文](README.md) · [Changelog](CHANGELOG.md)

Seraph Civilization Simulation (`vsscsmod`), version **1.0.12**.

Supports Vintage Story 1.22.3–1.22.7. Install on both the client and server.

Exit the game completely and restart after updating mods containing DLLs. Once 1.0.12 has loaded in the current process, the built-in downloader flags mods containing DLLs and the game prompts for a restart before entering another world. Restart manually on the first upgrade or after using an external updater.

If joining fails with a missing `vsscsmod.channel` or `VsscpLampItem`, check the game's `Mods` directory and the data directory's `Mods` and `ModsByServer` folders. Enable only the version matching the server. `vsscsmod.dll` registers `VsscpLampItem` as the compatibility name for `FuelLampItem`.

## Features

- Server admin Jack (HansJack) introduces the modpack and tutorial. Click the dialogue, press Space or press Right to reveal the line and again to continue. Press Left to go back, or skip to the name prompt at the top right. Jack says goodbye after the server confirms your name, then normal character creation resumes. You can copy the community and wiki links and server QQ group number.
- The client saves unfinished reading positions per world and player in `ModConfig/SeraphCivilizationDialogue.json`. Reconnecting resumes the dialogue. Finishing the farewell clears the entry. Names and authentication messages stay out of this file. With LauncherGoAuth installed, watch for sign-in reminders and use Ctrl+Tab to check chat history afterward.
- The Civilization Core menu includes announcements, tutorials, tribes, trading and administrator settings.
- Spawn settlements: assign player spawn locations with capacity limits, terrain and climate checks, and optional manually placed settlements.
- Lives and reincarnation: limited lives, respawn protection, return to a tribe, and reincarnation rules.
- Tribe management: creation, invitations, member permissions, and leadership transfers. After a leader has been offline for more than 7 real days, leadership passes to the living member with the most online time over the last 7 days. If no active member is available, the leader remains unchanged.
- Territory protection: a fixed 16×16 core by default, extending 10 blocks downward and without an upper height limit. No main hall is required, and membership does not expand the core. Includes building reinforcement, recovery, and fire protection.
- Paper maps: Immersive Maps compatibility, waypoint pinning, freehand closed regions, intersecting region detection, region names and colors, list editing and deletion, and territory name notifications on entry.
- Custom territories: a leader can set a drawn closed region as the actual protected territory if it contains the original 16×16 core. Ordinary drawings are saved on the current paper map and can be shared with it.
- Map display: global text and icon scaling, individual marker icon scaling, and hidden coordinates and other geographic details in map interfaces.
- Player trading: offers, barter, and mixed payments. Trade history is stored only on the server.
- Administration and compatibility: mod allowlists/blocklists, lore restrictions, interaction restrictions during sleep, third-party mod compatibility, and diagnostic logs.
- QP pantographs: mode viewing and left-click shape copying from existing chiseled blocks are allowed regardless of claims or reinforcement; explicit QP copy locks still apply. Pasting, planing, rotation, conversion of ordinary blocks and undo still require build/reinforcement permission. Empty-block cleanup and selection-box refresh remain enabled. Hand planers and mega pantographs resolve the voxel layer from the crosshair face with boundary-rounding correction. Plane mode affects the entire layer, material mode affects matching material in that layer, and island mode affects the connected matching-material region under the crosshair. Left-click removes; right-click adds outward from the hit face.

## Fuel and lighting

Bamboo and thatch recycling recipes account for the number of blocks returned. Existing Bricklayers luminous glass keeps its block IDs and appearance. The mod removes its light emission, crafting recipes and trader restocks.

With Candela installed, wooden lanterns, porcelain oil lamps, ship lanterns, illuminated boat decorations and cart lanterns require fuel. Hold one empty lamp and sneak-right-click the air with a beeswax candle, tallow candle or rendered fat in the hotbar. Each charge consumes one item and uses Candela’s beeswax or tallow duration. Time passes on the world calendar while a lamp is stored or its chunk is unloaded. Fireflies, glowing mineral powders and relics emit at most light level 3.

## Controls

| Action | Function |
| --- | --- |
| Tap Tab | Open or close the Civilization Core menu |
| Tribe → Details → Show territory | Toggle translucent borders. The setting survives closing the menu and resets on leaving the tribe or world. |
| Hold Tab | Show yourself and online tribe members; release to hide |
| Ctrl+Tab | Show chat history |
| Aim at a player with an offer within 5 blocks, then press Ctrl+T | Open the trade window |
| Map window → Switch next to a waypoint | Pin or unpin a waypoint, even on a locked map. Off-sheet pins appear along the edge in their direction. |
| Map window → Draw Region | Hold a charcoal pencil in the offhand and draw a closed region with the left mouse button |
| Map window → Settings | Adjust map text and marker icon scaling |
| Civilization Core → Administrator Settings | View, save, reload, reset, or refresh configuration; administrators only |

## Paper maps

With Immersive Maps installed, the original 3×3 recipes produce blank papyrus and parchment maps. Holding a map no longer records a location automatically.

- **Draw** by holding the blank map in your main hand and a charcoal pencil in your off hand. Right-click to record your current location and spend one point of pencil durability. The result works like a regular map.
- **Attach** a blank or drawn ordinary map by holding it in your main hand and pressing **Ctrl + right-click** on any block face. This also works while holding a pencil without redrawing the map. The targeted voxel marks the top left corner. Papyrus covers 12×12 voxels and parchment covers 16×16. You need building permission across the footprint. Sheets cannot overlap.
- **Orientation** stays as it was in your hand, including terrain, waypoints and drawn regions. Wall maps face out. Floor and ceiling maps follow your heading at placement. Maps stay fixed without aligning to north or turning with the viewer.
- **Join sheets** by holding a blank and pressing **Ctrl + right-click** near the edge of mounted blank paper. Sheets sharing an edge on the same plane join automatically. You can add blanks beside previously printed sheets.
- **Copy** an unlocked, drawn ordinary map with a charcoal pencil in your off hand. Aim at mounted blank paper and press **Shift + right-click**. The crosshair marks the center. A papyrus original spans 12 voxels and a parchment original spans 16. The map keeps its angle and markers. Ink outside the paper is clipped. Added sheets stay blank until you copy again.
- **Pencil wear** costs one durability per affected sheet per copy. A sheet spanning several blocks counts once. Reprinting replaces the previous image on each touched sheet. Insufficient durability or missing build access cancels the entire copy. Directly mounted originals cannot be overwritten.
- **Take down** the map with **Ctrl + left-click** on any part. In survival, a printed sheet retains its material and carries the latest complete map data. Unused sheets stay blank. Each sheet returns to your inventory or drops at your feet if your inventory is full. A plain left-click leaves it in place. Removing the block supporting the top left corner drops the sheet.

## Recovering old maps

Version 1.0.9 removes ground layouts and stitched maps. Keep Immersive Maps installed and break an existing map bundle to recover its contents. To separate a stitched map, unlock it, hold it in your main hand and press Ctrl + right-click. Each original sheet keeps the current waypoints. Extra sheets drop at your feet if your inventory is full.

## Commands

`/vscncs` is a compatibility alias for `/vsscsmod`. In this table, “Admin” means a caller with the `controlserver` privilege or the server console.

| Command | Permission | Purpose |
| --- | --- | --- |
| `/vsscsmod` | Admin | Show command help |
| `/vsscsmod cluster info` | Player | Show your spawn settlement |
| `/vsscsmod statuscopy` | Player | Export your own status report for troubleshooting |
| `/clientlogs` | Player | Open a confirmation dialog to upload your own client logs |
| `/vsscsmod reload config` | Admin | Reload the main configuration |
| `/vsscsmod reset <player>` | Admin | Reset the death count; offline players are reset on their next connection |
| `/vsscsmod resetall` | Admin | Reset death counts for all players |
| `/vsscsmod reset start <count>` | Admin | Enable resets on login, with a per-player reset limit |
| `/vsscsmod reset stop` | Admin | Stop resets on login |
| `/vsscsmod name reset <account-name, character-name, or UID>` | Admin | Require a player to enter their name again |
| `/vsscsmod sleep on`, `off`, `toggle`, `status` | Admin | Enable, disable, toggle, or inspect interaction restrictions during sleep |
| `/vsscsmod tribe list` | Admin | List tribes |
| `/vsscsmod tribe delete <tribe-name>` | Admin | Delete a tribe |
| `/vsscsmod tribe solo on`, `off`, `toggle`, `status` | Admin | Manage the solo tribe creation setting |
| `/vsscsmod territory debug` | Admin | Show territory diagnostics |
| `/vsscsmod cluster list`, `cluster infoall` | Admin | List spawn settlements or show full details |
| `/vsscsmod cluster who <player>` | Admin | Look up a player's spawn settlement |
| `/vsscsmod cluster tp <index>` | Admin | Teleport to a spawn settlement; indices start at 0 |
| `/vsscsmod cluster assign <player> <friend>` | Admin | Assign an online player to an online friend's spawn settlement and teleport them |
| `/vsscsmod cluster reset <player>` | Admin | Reassign an online player's spawn settlement and teleport them |
| `/vsscsmod cluster resetall` | Admin | Clear spawn settlement assignments and reassign online players |
| `/vsscsmod cluster reroll` | Admin | Regenerate the spawn settlement layout |
| `/vsscsmod content announcements list`, `content tutorials list` | Admin | List announcements or tutorials and their IDs |
| `/vsscsmod content announcements add <title> \| <HTML>` | Admin | Add an announcement; also works with `tutorials` |
| `/vsscsmod content announcements edit <ID> <title> \| <HTML>` | Admin | Edit an announcement; also works with `tutorials` |
| `/vsscsmod content announcements delete <ID>`, `content announcements clear` | Admin | Delete an announcement or clear all announcements; also works with `tutorials` |
| `/vsscsmod reload content [all/announcements/tutorials]` | Admin | Reload content files and synchronize online players |

For announcement `add` and `edit`, place `--notify` or `--silent` before the title to control notifications. Back up the world before deleting or clearing data, resetting assignments, or regenerating the layout.

## Configuration and data files

Paths below are relative to the game data directory of the corresponding client or server. Configuration files are generated on first use and can be edited through Administrator Settings.

| File or directory | Location and purpose |
| --- | --- |
| `ModConfig/SeraphCivilizationSimulation.json` | Server main configuration; [example](config/SeraphCivilizationSimulation.example.json) |
| `ModConfig/SeraphCivilizationLoreRestrictions.json` | Server lore restrictions; [example](config/SeraphCivilizationLoreRestrictions.example.json) |
| `ModConfig/vsscs-map-client.json` | Client map settings; `IconScale` and `FontScale` both default to `1`, with a range of `0.5–3` |
| `ModData/vscncs-content/worlds/<world-identifier-hash>/announcements.json` | Server announcements stored separately for each world |
| `ModData/vscncs-content/worlds/<world-identifier-hash>/tutorials.json` | Server tutorials stored separately for each world |
| World save | Tribe, territory, lives, spawn settlement assignments, and other state; deleting configuration files does not reset these |

Legacy `VscnCivilizationSimulation.json` and `VscnCivilizationLoreRestrictions.json` files are migrated automatically when the new files do not exist. If both versions exist, the new files take precedence.

### Common main configuration settings

| Setting | Default | Purpose |
| --- | --- | --- |
| `ModPolicy.Enabled` / `Mode` / `Mods` | `true` / `Whitelist` / `[]` | Mod validation switch, allowlist or blocklist mode, and mod ID/version rules; version `*` accepts any version |
| `Clusters.Enabled` / `TotalClusters` | `true` / `10` | Enable spawn settlements and set their count |
| `Clusters.ClusterRadius` / `MaxPlayersPerCluster` | `250` / `15` | Spawn radius and assignment capacity per settlement |
| `Clusters.AssignmentMode` | `Sequential` | Assignment mode: `Sequential`, `Balanced`, or `Random` |
| `Clusters.ManualClusters` | `[]` | Manually specified spawn settlements using absolute world coordinates `X/Y/Z` |
| `Respawn.Enabled` / `InitialLives` | `true` / `3` | Enable life rules and set initial lives; `-1` means unlimited |
| `Respawn.ProtectionSeconds` | `10` | Respawn protection duration in seconds |
| `Respawn.ReincarnationChance` / `ReincarnationLives` | `1.0` / `3` | Reincarnation probability and lives after reincarnation |
| `Respawn.NewbornMinimumLivingMembers` | `5` | Minimum living tribe members required for returning to a tribe |
| `Sleep.Enabled` | `true` | Restrict interactions during sleep |
| `Tribes.AllowSoloCreation` | `false` | Allow solo tribe creation |
| `Territory.BoundaryDisplayEnabled` / `CenterCooldownMinutes` | `true` / `60` | Boundary display and territory center relocation cooldown in minutes |
| `Territory.ReinforcementPerLivingMember` / `ReinforcementMaximum` | `10` / `200` | Reinforcement per living member and its cap |
| `Territory.ReinforcementRecoveryPerMemberPerMinute` / `ReinforcementRecoveryMaximumPerMinute` | `0.2` / `4` | Reinforcement recovery rate and its cap |
| `Territory.ReinforcementRecoveryDelaySeconds` | `600` | Delay before recovery begins after damage, in seconds |
| `TribeAuthorization.Enabled` / `ConstructionEnabled` / `BenefitsEnabled` | All `true` | Tribe authorization, construction permissions, and benefit permissions |
| `BuildingProtection.Enabled` | `true` | Building fire protection; material burn times and related settings are in the same section |
| `Roster.HeaderSvg` | Built-in SVG | Online member list header image; an empty string hides it |
| `DisableVintageCanvasArtistClass` | `true` | Disable the Vintage Canvas artist class; requires a restart after changes |

The default territory core size and height limits are fixed. Legacy main hall, population expansion, and outpost settings do not control them. Reloading configuration preserves existing spawn settlement coordinates and assignments; use settlement management commands when layout changes are needed.

Players awaiting assignment stay in place and take no damage while the first settlement generates, the server checks landing spots, and the teleport completes. Healing still works. The server saves the assignment and releases protection on arrival. If generation fails, no safe spot is found, or the teleport times out, protection ends and the previous spawn point remains. Each column request and teleport callback has a 60-second timeout. Searches across several columns can take longer.

Settlement selection reuses loaded terrain height maps. Landing searches share requests for the same chunk column and load at most two columns at a time. Players can arrive at the first validated settlement while the others generate in the background.

In `superflat` worlds the surface is one block below sea level. If `Clusters.AvoidOceans` is enabled or `Clusters.MinLandRatio` is positive, every candidate would fail, so the mod skips the search. Existing settlements and player assignments remain available. Worlds without settlements use the game's spawn point. For a new world, set `Clusters.ManualClusters` to specify coordinates or disable ocean avoidance and set the minimum land ratio to `0` for random placement. Plains in standard worlds are unaffected.

### Lore restrictions

| Setting | Default | Purpose |
| --- | --- | --- |
| `Enabled` | `true` | Master switch |
| `OnlyWhenLoreDisabled` | `true` | Apply restrictions only when lore is disabled in the world |
| `RemoveExistingRestrictedEntities` | `true` | Remove existing restricted entities |
| Other entity, drop, recipe, and item switches | All `true` | `true` enables the corresponding restriction; see the configuration example for individual fields |

Lore restriction changes require a server restart. In Administrator Settings, Reset loads a draft of the defaults; changes take effect only after Save and Apply.

## License

Copyright (c) 2026 HansJack. This project uses the [MIT License](LICENSE). Full third-party component and icon licenses are included in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). Both license files are distributed with the release package.
