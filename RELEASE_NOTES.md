# Multi-NPC Conversation Resume 1.0.1

For Silverpine 1.7.3 by **Saelac and ChatGPT**.

## Changes

- Saving now drops a group's record if any participant's history was cleared, compressed or edited. The same checks apply when reopening a conversation.
- New companion records contain only resume metadata and fingerprints. Silverpine keeps the dialogue and translations. Valid version 1.0.0 records migrate on load and are rewritten on the next successful save.
- Reopening preserves the current scene for next-speaker selection. Older trailing markers are moved before the last response.
- Restored responses use the game's own formatting once. Interrupt restores the player's turn, and participant notices, unfinished turns and scripted encounters no longer qualify as ordinary replies.
- Failed custom portrait loads release partially claimed assets. Temporary NPC adapters cannot reuse a registered NPC's record.
- Empty saves skip all NPCs. Unmatched groups skip history hashing. Hashing uses a bounded reusable buffer, and saving checks only recorded groups. Full validation adds CPU work when a valid group is saved.

## Install

Requires BepInEx 5 and [Modding Tools 1.10.2 or newer](https://github.com/Silverpine-Modding/Silverpine-Saelac-Modding-Tools/releases/latest), including its bundled Newtonsoft.Json DLL.

Extract `MultiNPCConversationResume-1.0.1.zip` into the Silverpine game directory and restart the game. Replace the previous DLL in the same folder. Settings and the default ten-turn window are unchanged.

Keep each save with its matching `.moddingtools` companion. A successful save updates that slot. Existing backups and other slots retain their own data. Older plugin versions cannot read the new record format.

## Validation

The Release build passed with no warnings or errors. All 198 automated checks and 28 isolated Unity checks passed. The Unity run used Silverpine's native NPC serialization, dialogue callbacks and Modding Tools 1.15.0 with fixed model and translation responses. It covered migration from the released 1.0.0 DLL, repeated reopening, Continue, Interrupt, player input, Step Away and companion cleanup. It did not use a live model or a personal save.
