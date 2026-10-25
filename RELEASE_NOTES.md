# Multi-NPC Conversation Resume v1.0.0

Initial release for Silverpine 1.7.3 by **Saelac and ChatGPT**.

Leave a group conversation and return to the same NPCs to reopen the last response without generating a new greeting. The plugin restores the last speaker and the queued next turn, including returning control to the player when **Interrupt** was used before leaving.

- Matches the native one-on-one **10-world-turn** window and departure checks by default. The turn window is configurable.
- Matches participants regardless of selection order or which NPC is clicked.
- Preserves closed-conversation records across save/load using Modding Tools.
- Uses normal group dialogue controls, vendor actions, and custom portrait loading without replaying the old response's NPC actions.
- Starts a fresh scene when the group or its history changes, a member has another conversation, an explicit opening is supplied, or the resume window expires.
- Leaves one-on-one dialogue behavior unchanged.

## Install

Requires **BepInEx 5** and [**Modding Tools 1.10.2 or newer**](https://github.com/Silverpine-Modding/Silverpine-Saelac-Modding-Tools/releases/latest), including its bundled Newtonsoft.Json DLL.

Extract `MultiNPCConversationResume-1.0.0.zip` into the Silverpine game directory, keeping the included `BepInEx/plugins` folder structure, then restart the game. The first conversation after installation establishes a resume record.

Settings are created at `BepInEx/config/Saelac.Silverpine.MultiNPCConversationResume.cfg`. Save records use the matching save's `.moddingtools` companion file; keep it alongside the save when copying saves.

If using Conversation Observer, use **Interrupt** to rejoin before leaving to retain resume behavior. Closing while **Step Away** is active starts a fresh scene on return.

## Validation

Release build passes with zero warnings and zero errors. All **116 automated checks** pass, covering resume eligibility, native bookkeeping, next-speaker handling, persistence, failure rollback, and installed binary contracts. Controller tests use game doubles; **in-game playtesting has not been performed**.
