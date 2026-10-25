# Validation

`Tests.csproj` runs the production resume controller and save-record store against small game doubles. The installed Unity/Mono Harmony library does not initialize under .NET 9, so the harness supplies only the reflection-helper subset used by the controller. Mono.Cecil checks the real installed game's fields and Harmony target signatures, plus the Modding Tools save API. The harness does not execute Harmony detours or Unity rendering.

Covered cases include participant-order independence, last/next speaker restoration, interrupted NPC turns, native bookkeeping, unchanged history, repeated reopening, the exact time boundary, departures, changed group/identity/language/history, explicit opening messages, new-world reset, save restoration, malformed data, transient history entries, failed generation, Conversation Observer departure, custom portraits, and rollback after a display failure.

Run from the game root:

```powershell
dotnet run --project 'Plugin Development/MultiNPCConversationResume/Tests/Tests.csproj' -c Release -- .
```

Manual in-game checks:

1. Start a two-NPC conversation, leave after a completed response, and immediately select the same group through the other NPC. Confirm the previous response reopens without a generation request.
2. Leave during a Continue turn; reopen and continue. Confirm the expected NPC speaks. Repeat after Interrupt and confirm typed player input is accepted.
3. Reopen with a different group, after ten world turns, and after the NPCs register that you left. Confirm normal fresh-scene generation.
4. Leave, save, load that save, and reopen the same group within the turn window.
5. Repeat with a custom NPC portrait and with Conversation Participant Picker. Confirm portraits and normal Leave cleanup work after several reopenings.

Do not distribute the test executable or its game doubles with the plugin.
