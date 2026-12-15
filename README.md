# Multi-NPC Conversation Resume 1.0.1

A BepInEx plugin for Silverpine 1.7.3 by **Saelac and ChatGPT**.

[Download the latest release](https://github.com/Silverpine-Modding/Silverpine-Saelac-MultiNPCConversationResume/releases/latest).

Leave a conversation and talk to the same group again to reopen its last NPC response. The last speaker, translated text, and next speaker are restored without requesting a new greeting from the dialogue model. If you interrupted the NPCs before leaving, the conversation resumes on your turn.

## Requirements and installation

- BepInEx 5 for Silverpine.
- [Modding Tools 1.10.2 or newer](https://github.com/Silverpine-Modding/Silverpine-Saelac-Modding-Tools/releases/latest), including its bundled Newtonsoft.Json DLL.

Copy the `MultiNPCConversationResume` folder into `BepInEx/plugins`, then start or restart the game. The release ZIP includes the `BepInEx/plugins` directory structure. No changes to the original game DLL are needed.

## How to use

1. Start a group conversation and wait for an NPC response.
2. Choose **Leave**.
3. Talk again and select the same NPCs. The order of the participants and which NPC you click do not matter.

The first completed group conversation after installation establishes a resume record. Version 1.0.1 reads existing 1.0.0 records. Older conversations without a record start a new scene once.

By default, fewer than **10 world turns** must have passed since each participant's recorded conversation time. Closing the window is different from leaving the NPCs' sight. Once any participant registers your departure, the group starts fresh. Reopening does not extend the timer.

A changed group, intervening conversation involving one of its members, edited/cleared history, explicit scripted opening, changed dialogue language, or forced new scene uses the game's normal conversation startup. Conversations involving unrelated NPCs do not discard a group's record. One-on-one dialogue remains native.

The plugin uses the normal group display and input callbacks, including **Continue**, **Interrupt**, and vendor actions. It does not replay NPC actions associated with the remembered line. Portraits, including custom SILC portraits, are loaded through the game's usual asset APIs.

Conversation Participant Picker uses the same native entry point and is supported. Groups changed by Arrival Meetings can establish a new record after a subsequent NPC response. Closing while Conversation Observer's **Step Away** mode is active starts a new scene when you return; use **Interrupt** to rejoin before leaving if you want to resume. Incomplete or failed responses are not remembered.

## Settings

Created on first launch in `BepInEx/config/Saelac.Silverpine.MultiNPCConversationResume.cfg`:

| Setting | Default | Purpose |
| --- | --- | --- |
| `General.Enabled` | `true` | Enable group conversation resumption. |
| `General.ResumeWindowTurns` | `10` | Exclusive elapsed-turn cutoff; 1–1440. Ten matches the native one-on-one cutoff. |

## Save support

Silverpine saves each NPC's own conversation history and last translation. Reopening uses the lines already present in those histories and keeps the current scene available to the next-speaker prompt. The plugin cannot recover dialogue the game has cleared.

Modding Tools stores a small record for each eligible closed group in the save's `.moddingtools` companion file. It contains identities, names, turn numbers, language, speaker order and fingerprints of the saved histories and translation. Version 1.0.1 writes no dialogue text. Keep the companion with its matching save when copying saves.

The plugin checks the records again when you save. Clearing, compressing or editing any member's saved history, changing language, or exceeding the turn window removes that group's record from the newly written companion. Disabling the plugin in its settings and saving clears all its records for that slot. An empty list can remain under the plugin's key. Other save slots and backups keep their own data, including any text saved by version 1.0.0. Modding Tools can preserve unreadable or unavailable plugin data for recovery, so uninstalling alone does not erase records.

## Build and validation

From the game directory:

```powershell
dotnet build 'Plugin Development/MultiNPCConversationResume/MultiNPCConversationResume.csproj' -c Release
dotnet run --project 'Plugin Development/MultiNPCConversationResume/Tests/Tests.csproj' -c Release -- .
```

The projects reference installed game and framework assemblies. `SilverpineGameDir` can be supplied as an MSBuild property when the source is outside the game's `Plugin Development` directory. Install only the release plugin DLL and README, not test binaries.

For a standalone clone, run from the repository directory and replace the example game path with your installation:

```powershell
dotnet build MultiNPCConversationResume.csproj -c Release -p:SilverpineGameDir="C:\Games\Silverpine"
dotnet run --project Tests/Tests.csproj -c Release -p:SilverpineGameDir="C:\Games\Silverpine" -- "C:\Games\Silverpine"
```

Automated checks exercise the resume controller and store with game doubles and verify hook signatures against the installed Silverpine and Modding Tools binaries. See `Tests/README.md` for benchmarks and manual checks.
