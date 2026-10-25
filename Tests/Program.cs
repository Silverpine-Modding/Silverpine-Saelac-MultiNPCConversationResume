using HarmonyLib;
using Mono.Cecil;
using MultiNPCConversationResume;

int checks = 0;
void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
void Set(object owner, string name, object value) => AccessTools.Field(owner.GetType(), name).SetValue(owner, value);
T Get<T>(object owner, string name) => (T)AccessTools.Field(owner.GetType(), name).GetValue(owner)!;
NeuralNPC Make(NPCName id)
{
    var npc = new NeuralNPC { npcName = id, Name = id.ToString() };
    npc.dialogElements.Add(new() { speakerType = SpeakerType.System, contents = "Location: Inn. New group scene.", turnCount = 100 });
    npc.dialogElements.Add(new() { speakerType = SpeakerType.Player, contents = "Where next?", turnCount = 100 });
    npc.dialogElements.Add(new() { speakerType = SpeakerType.NPC, contents = "Bob: The forest.", turnCount = 100 });
    npc.dialogElements.MarkNewDialog();
    NeuralNPC.neuralNPCs[id] = npc;
    return npc;
}
List<NeuralNPC> Reset()
{
    ResumeController.Reset(); Plugin.Enabled.Value = true; Plugin.ResumeWindowTurns.Value = 10;
    Plugin.Log.Warnings.Clear(); Player.Instance = new(); WorldInfoManager.Instance = new(); SettingsUI.Instance = new(); DialogBox.Instance = new();
    NeuralNPC.neuralNPCs.Clear(); NeuralNPC.ThrowOnDisplay = false; NeuralNPC.DisplayCalls = 0;
    ConversationObserver.ConversationObserverController.IsPlayerAway = false;
    CustomContentDefinition_NPC.loaded.Clear(); CustomContentDefinition_PlayerCharacter.loaded.Clear();
    var group = new List<NeuralNPC> { Make(NPCName.Alice), Make(NPCName.Bob) };
    NeuralNPC.currentActiveDialogNeuralNPC = group[1];
    NeuralNPC.initialMultiDialogParticipants = group.ToList(); NeuralNPC.multiDialogParticipants = group.ToList();
    return group;
}
void Remember(List<NeuralNPC> group, NeuralNPC? next = null, string display = "Bob: The forest.")
{
    NeuralNPC.multiDialogParticipants = group.ToList();
    ResumeController.RememberDisplay(group[1], next, display);
    var closed = ResumeController.CaptureClosing(DialogBox.Instance);
    Check(closed != null, "Valid group should be captured when leaving");
    ResumeController.Store.Remember(closed!);
    ResumeController.ClearDisplay();
    NeuralNPC.multiDialogParticipants = null!; NeuralNPC.initialMultiDialogParticipants = null!;
    DialogBox.Instance.isOpen = false;
}
bool Resume(List<NeuralNPC> group, string? message = null) => ResumeController.TryResume(message, group[0], group);

var group = Reset(); Remember(group, group[0]);
var hashes = group.Select(ResumeController.HistoryHash).ToArray();
int events = 0; foreach (var npc in group) npc.OnBeforeDialogBegins += () => events++;
Check(Resume(group.AsEnumerable().Reverse().ToList()), "Participant order must not change resume eligibility");
Check(NeuralNPC.DisplayCalls == 1 && NeuralNPC.DisplayedSpeaker == group[1], "Must restore the last speaker, not the clicked NPC");
Check(NeuralNPC.NextSpeaker == group[0] && NeuralNPC.DisplayedText == "Bob: The forest.", "Must restore the queued NPC turn and exact text");
Check(NeuralNPC.currentActiveDialogNeuralNPC == group[1] && NeuralNPC.initialMultiDialogParticipants.Count == 2 && NeuralNPC.multiDialogParticipants.Count == 2, "Native group lifecycle must be restored");
Check(events == 2 && group.All(n => Get<int>(n, "preDialogRelationshipLevel") == n.relationshipLevel), "Entry callbacks and relationship baseline required");
Check(group.All(n => Get<Direction>(n, "preDialogVisualDirection") == Direction.Down), "Exit direction must be captured before turning");
Check(hashes.SequenceEqual(group.Select(ResumeController.HistoryHash)), "Resume must not add greetings, player turns, or duplicate NPC lines");
Check(group.All(n => n.dialogElements.Count(d => d.speakerType == SpeakerType.NewDialogMarker) == 1), "Exactly one native dialogue boundary required");
Check(group.All(n => Get<int>(n, "lastTalkedToPlayerTurnCount") == 100), "Reopening must not extend the native timer");
Check(ResumeController.Store.Capture() == "[]", "Active group must consume its closed-session record");
var repeatedClose = ResumeController.CaptureClosing(DialogBox.Instance);
Check(repeatedClose != null, "Resumed group can be remembered again without another generated turn");
ResumeController.Store.Remember(repeatedClose!); ResumeController.ClearDisplay();
WorldInfoManager.Instance.TotalTurnCount = 109;
Check(Resume(group), "Nine elapsed turns should still resume");

foreach (var pair in new (string name, Action<List<NeuralNPC>> change)[]
{
    ("10-turn cutoff", _ => WorldInfoManager.Instance.TotalTurnCount = 110),
    ("clock rollback", _ => WorldInfoManager.Instance.TotalTurnCount = 99),
    ("departure", g => g[1].playerLeft = true),
    ("previous single conversation", g => g[1].lastDialogWasMulti = false),
    ("first meeting", g => Set(g[1], "metBefore", false)),
    ("forced memory reset", g => Set(g[0], "debug_alwaysClear", true)),
    ("renamed NPC", g => g[0].Name = "Replacement"),
    ("changed player", _ => Player.Instance.playerName = "Someone else"),
    ("changed language", _ => SettingsUI.Instance.Language = Language.Spanish),
    ("changed conversation timestamp", g => Set(g[1], "lastTalkedToPlayerTurnCount", 99)),
    ("edited history", g => g[0].dialogElements[1].contents = "Changed"),
    ("new pending player turn", g => g[0].dialogElements.Add(new() { speakerType = SpeakerType.Player, contents = "Wait!" })),
    ("added member", g => g.Add(Make(NPCName.Cara))),
    ("removed member", g => g.RemoveAt(1)),
    ("replaced member", g => g[1] = Make(NPCName.Cara)),
    ("duplicate member", g => g[1] = g[0]),
    ("disabled plugin", _ => Plugin.Enabled.Value = false)
})
{
    group = Reset(); Remember(group); pair.change(group);
    Check(!Resume(group), "Must use native fresh-scene path for " + pair.name);
    Check(NeuralNPC.DisplayCalls == 0, "No cached display on " + pair.name);
}
group = Reset(); Remember(group);
Check(!Resume(group, "A scripted opening"), "Explicit initial messages must reach native generation");
Check(!Resume(group, ""), "Even an empty explicit input must not be discarded");
Plugin.ResumeWindowTurns.Value = 20; WorldInfoManager.Instance.TotalTurnCount = 115;
Check(Resume(group), "Configured window should apply");

group = Reset(); Remember(group); var save = ResumeController.CaptureSave();
ResumeController.Reset(); Check(!Resume(group), "New-world reset must clear remembered groups");
ResumeController.Store.Restore(save);
Check(Resume(group), "Saved group must resume after restore");
Remember(group); var preserve = ResumeController.Store.Capture();
try { ResumeController.Store.Restore("[{\"Members\":null}]"); Check(false, "Invalid save must fail"); }
catch (System.IO.InvalidDataException) { Check(ResumeController.Store.Capture() == preserve, "Malformed restore must be atomic"); }
ResumeController.Store.Restore("[]"); Check(!Resume(group), "Save without records should use native behavior");

group = Reset(); Remember(group);
foreach (var npc in group)
{
    npc.dialogElements.MarkNewDialog();
    npc.dialogElements.Add(new() { speakerType = SpeakerType.TemporarySystem, contents = "Temporary" });
    npc.dialogElements.Add(new() { speakerType = SpeakerType.BecomePermanentSystemOnClear, contents = "Transient" });
}
Check(Resume(group), "Native marker movement and save-stripped entries must not invalidate a record");
group = Reset(); Remember(group); group[0].dialogElements[2].usedNPCActions.Add("give_item");
Check(!Resume(group), "Changed action metadata must not replay a stale line");

group = Reset(); NeuralNPC.multiDialogParticipants = group;
ResumeController.RememberDisplay(group[1], group[0], "Bob: The forest."); ResumeController.Interrupt();
var interrupted = ResumeController.CaptureClosing(DialogBox.Instance);
Check(interrupted != null && interrupted.NextSpeaker == null, "Interrupt must preserve the player's turn");
ResumeController.Store.Remember(interrupted!); Check(Resume(group) && NeuralNPC.NextSpeaker == null, "Interrupted conversation reopens with player input");
ResumeController.ClearDisplay(); Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Pending/failed generation must not remember an old display");

group = Reset(); ResumeController.RememberDisplay(group[1], null, "Bob: The forest.");
Set(DialogBox.Instance, "endDialogQueued", true);
Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Error/forced close must not be resumable");
Set(DialogBox.Instance, "endDialogQueued", false);
ConversationObserver.ConversationObserverController.IsPlayerAway = true;
Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Observer-only scene needs a fresh player-return scene");
ConversationObserver.ConversationObserverController.IsPlayerAway = false;
NeuralNPC.multiDialogParticipants.Add(Make(NPCName.Cara));
Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Membership changed after the last displayed turn");

group = Reset(); Remember(group); ResumeController.Forget(new[] { group[1] });
Check(!Resume(group), "A later one-on-one/group start involving a member invalidates the old group");
group = Reset(); Remember(group); ResumeController.Forget(new[] { Make(NPCName.Cara) });
Check(Resume(group), "Unrelated NPC conversation should not invalidate the group");

group = Reset(); Remember(group);
CustomContentDefinition_NPC.loaded[group[0].Name] = new();
var art = new CustomContentDefinition_PlayerCharacter(); CustomContentDefinition_PlayerCharacter.loaded["Art"] = art;
Check(Resume(group) && art.ClaimCalls == 1 && group[0].dialogNudeSprite == art.dialogNudeSprite, "Custom portraits must reclaim original assets");

group = Reset(); Remember(group); var beforeFailure = group.Select(ResumeController.HistoryHash).ToArray();
NeuralNPC.ThrowOnDisplay = true;
Check(!Resume(group), "Display failure must fall back to native flow");
Check(beforeFailure.SequenceEqual(group.Select(ResumeController.HistoryHash)) && group.All(n => n.Mover.currentVisualDirection == Direction.Down), "Failure must restore history and orientation");
Check(NeuralNPC.multiDialogParticipants == null && group.All(n => n.ReleaseCalls == 1), "Failure must release portraits and restore group globals");
Check(Plugin.Log.Warnings.Count == 1, "Fallback should explain the failure in the log");

// Verify reflection and patch contracts against the installed game, not only the test doubles.
string root = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
using var game = AssemblyDefinition.ReadAssembly(Path.Combine(root, "Silverpine_Data", "Managed", "Assembly-CSharp.dll"));
var native = game.MainModule.Types.Single(t => t.Name == "NeuralNPC");
foreach (string field in new[] { "lastTalkedToPlayerTurnCount", "metBefore", "OnBeforeDialogBegins", "preDialogRelationshipLevel", "preDialogVisualDirection", "dialogTimeBias", "dialogSprite", "expressionSprites", "currentExpression", "debug_alwaysClear" })
    Check(native.Fields.Any(f => f.Name == field), "Native field missing: " + field);
foreach (var contract in new[]
{
    ("TriggerMultiDialog", true, new[] { "System.String", "NeuralNPC", "System.Collections.Generic.List`1<NeuralNPC>" }),
    ("TriggerDialog", false, new[] { "System.String" }),
    ("DisplayMultiDialogText", true, new[] { "NeuralNPC", "NeuralNPC", "System.String" }),
    ("OnMultiInputCallback", true, new[] { "NeuralNPC", "System.String" }),
    ("GenerateMultiDialog", true, new[] { "NeuralNPC", "System.Action", "System.Action" })
})
    Check(native.Methods.Any(m => m.Name == contract.Item1 && m.IsStatic == contract.Item2 && m.ReturnType.FullName == "System.Void" && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(contract.Item3)), "Native hook changed: " + contract.Item1);
var box = game.MainModule.Types.Single(t => t.Name == "DialogBox");
foreach (string field in new[] { "isNPCDIalog", "endDialogQueued" }) Check(box.Fields.Any(f => f.Name == field && f.FieldType.FullName == "System.Boolean"), "Native dialogue field missing: " + field);
foreach (string method in new[] { "EndDialog", "CloseBox", "StopContinueOnlyMode" }) Check(box.Methods.Any(m => m.Name == method && m.Parameters.Count == 0), "Native dialogue hook missing: " + method);
using var framework = AssemblyDefinition.ReadAssembly(Path.Combine(root, "BepInEx", "plugins", "ModdingTools", "ModdingTools.dll"));
Check(framework.MainModule.Types.Any(t => t.FullName == "Silverpine.ModdingTools.ModSaveData" && t.Methods.Any(m => m.Name == "Register")), "Installed framework must support save registration");
Console.WriteLine($"PASS: {checks} checks covering resume, lifecycle rollback, boundaries, history, persistence, and installed binary contracts.");
