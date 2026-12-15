# Validation

`Tests.csproj` runs the production resume controller and save-record store against small game doubles. The installed Unity/Mono Harmony library does not initialize under .NET 9, so the harness supplies only the reflection-helper subset used by the controller. Mono.Cecil checks the real installed game's fields and Harmony target signatures, plus the Modding Tools save API. The harness does not execute Harmony detours or Unity rendering.

Covered cases include participant-order independence, last/next speaker restoration, interrupted NPC turns, native bookkeeping, unchanged history, repeated reopening, the exact time boundary, departures, changed group/identity/language/history, explicit opening messages, new-world reset, save restoration, malformed data, transient history entries, failed generation, Conversation Observer departure, custom portraits, and rollback after a display failure.

Run from the game root:

```powershell
dotnet run --project 'Plugin Development/MultiNPCConversationResume/Tests/Tests.csproj' -c Release -- .
```

For a local allocation and timing comparison, run the Release build with the benchmark flag.

```powershell
dotnet run --project 'Plugin Development/MultiNPCConversationResume/Tests/Tests.csproj' -c Release -- --bench
```

The benchmark uses 500 registered NPCs and two histories with 160 additional 400-character lines each. It reports per-operation allocations on the calling thread and elapsed time after warm-up. These measurements apply to the .NET harness. Unity uses a different runtime.

## Manual in-game checks

1. Start a two-NPC conversation, leave after a completed response, and immediately select the same group through the other NPC. Confirm the previous response reopens without a generation request.
2. Leave during a Continue turn; reopen and continue. Confirm the expected NPC speaks. Repeat after Interrupt and confirm typed player input is accepted.
3. Reopen with a different group, after ten world turns, and after the NPCs register that you left. Confirm normal fresh-scene generation.
4. Leave, save, load that save, and reopen the same group within the turn window.
5. Repeat with a custom NPC portrait and with Conversation Participant Picker. Confirm portraits and normal Leave cleanup work after several reopenings.
6. Load a 1.0.0 save with a resumable conversation. Confirm the speaker name appears once, translated text is preserved and Continue selects the queued speaker. Save and verify the updated companion contains no cached dialogue text for this plugin.
7. Edit an earlier line or clear one member's history. Save to the same slot and check that the group is gone from the current companion. Repeat with an unrelated group present and verify that group still resumes.
8. Check that an Arrival Meetings roster notice, a forced close and a Conversation Observer Step Away close cannot become the next greeting.

Do not distribute the test executable or its game doubles with the plugin.
