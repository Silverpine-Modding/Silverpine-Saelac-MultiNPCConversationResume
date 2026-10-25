# Multi-NPC Conversation Resume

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

The first group conversation after installing the plugin establishes a resume record. Existing saves work normally; older conversations without a record start a new scene once.

By default, every participant must have talked to you fewer than **10 world turns** ago and must not have registered your departure. These are the native one-on-one eligibility rules adapted to a group. Closing the window is different from leaving the NPCs' sight. Reopening does not extend the timer.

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

Closed conversation records are stored through Modding Tools in the save's `.moddingtools` companion file. Keep that file with its matching save when copying saves. The native save format is unchanged. New games and saves without resume records start with an empty cache. Records are checked against each NPC's identity, history, and native conversation state before use.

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

Automated checks exercise the actual resume controller and store with game doubles, plus reflection/patch contracts against the installed Silverpine and Modding Tools binaries. They do not replace an in-game playtest. See `Tests/README.md` for the manual checks.
