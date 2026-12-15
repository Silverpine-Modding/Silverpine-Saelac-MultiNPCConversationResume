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
    NeuralNPC.npcFunctionsBeingInvoked = false;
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
    NeuralNPC.currentActiveDialogNeuralNPC = group[1];
    DialogBox.Instance.isOpen = true;
    ResumeController.RememberDisplay(group[1], next, display);
    var closed = ResumeController.CaptureClosing(DialogBox.Instance);
    Check(closed != null, "Valid group should be captured when leaving");
    ResumeController.Store.Remember(closed!);
    ResumeController.ClearDisplay();
    foreach (var npc in group)
        if (Get<object?>(npc, "dialogSprite") != null) npc.ReleaseLargeAssets();
    NeuralNPC.multiDialogParticipants = null!; NeuralNPC.initialMultiDialogParticipants = null!;
    DialogBox.Instance.isOpen = false;
}
bool Resume(List<NeuralNPC> group, string? message = null) => ResumeController.TryResume(message, group[0], group);

if (args.Contains("--bench"))
{
    var members = Reset();
    for (int id = 3; id <= 500; ++id) Make((NPCName)id);
    foreach (var n in members)
        for (int i = 0; i < 160; i++)
            n.dialogElements.Insert(0, new() { speakerType = SpeakerType.Player, contents = new string('x', 400), turnCount = 90 });
    Measure("Empty save (500 NPCs)", 500, () => ResumeController.CaptureSave());
    Measure("Unmatched group (2 long histories)", 500, () => Resume(members));
    Measure("Hash 160 previous messages", 250, () => HistoryFingerprint.Compute(members[0]));
    Remember(members);
    Measure("Save one valid group (500 NPCs)", 200, () => ResumeController.CaptureSave());
    return;
}

static void Measure(string label, int count, Action work)
{
    for (int i = 0; i < 15; ++i) work();
    var timer = new System.Diagnostics.Stopwatch();
    long start = GC.GetAllocatedBytesForCurrentThread();
    timer.Start();
    for (int i = 0; i < count; ++i) work();
    timer.Stop();
    long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
    Console.WriteLine($"{label}  {bytes / count:N0} bytes/op  {timer.Elapsed.TotalMilliseconds * 1000 / count:F1} us/op");
}

var group = Reset(); Remember(group, group[0]);
var hashes = group.Select(HistoryFingerprint.Compute).ToArray();
int events = 0; foreach (var npc in group) npc.OnBeforeDialogBegins += () => events++;
Check(Resume(group.AsEnumerable().Reverse().ToList()), "Participant order must not change resume eligibility");
Check(NeuralNPC.DisplayCalls == 1 && NeuralNPC.DisplayedSpeaker == group[1], "Must restore the last speaker, not the clicked NPC");
Check(NeuralNPC.NextSpeaker == group[0] && NeuralNPC.DisplayedText == "Bob: The forest.", "Must restore the queued NPC turn and exact text");
Check(NeuralNPC.currentActiveDialogNeuralNPC == group[1] && NeuralNPC.initialMultiDialogParticipants.Count == 2 && NeuralNPC.multiDialogParticipants.Count == 2, "Native group lifecycle must be restored");
Check(events == 2 && group.All(n => Get<int>(n, "preDialogRelationshipLevel") == n.relationshipLevel), "Entry callbacks and relationship baseline required");
Check(group.All(n => Get<Direction>(n, "preDialogVisualDirection") == Direction.Down), "Exit direction must be captured before turning");
Check(hashes.SequenceEqual(group.Select(HistoryFingerprint.Compute)), "Resume must not add greetings, player turns, or duplicate NPC lines");
Check(group.All(n => n.dialogElements.Count(d => d.speakerType == SpeakerType.NewDialogMarker) == 1), "Exactly one native dialogue boundary required");
Check(group.All(n => Get<int>(n, "lastTalkedToPlayerTurnCount") == 100), "Reopening must not extend the native timer");
Check(ResumeController.Store.Capture() == "[]", "Active group must consume its closed-session record");
var repeatedClose = ResumeController.CaptureClosing(DialogBox.Instance);
Check(repeatedClose != null, "Resumed group can be remembered again without another generated turn");
ResumeController.Store.Remember(repeatedClose!); ResumeController.ClearDisplay();
foreach (var npc in group) npc.ReleaseLargeAssets();
DialogBox.Instance.isOpen = false;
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

group = Reset(); Remember(group); ResumeController.Forget(group[1]);
Check(!Resume(group), "A later one-on-one/group start involving a member invalidates the old group");
group = Reset(); Remember(group); ResumeController.Forget(Make(NPCName.Cara));
Check(Resume(group), "Unrelated NPC conversation should not invalidate the group");

group = Reset(); Remember(group);
CustomContentDefinition_NPC.loaded[group[0].Name] = new();
var art = new CustomContentDefinition_PlayerCharacter(); CustomContentDefinition_PlayerCharacter.loaded["Art"] = art;
Check(Resume(group) && art.ClaimCalls == 1 && group[0].dialogNudeSprite == art.dialogNudeSprite, "Custom portraits must reclaim original assets");

group = Reset(); Remember(group); var beforeFailure = group.Select(HistoryFingerprint.Compute).ToArray();
NeuralNPC.ThrowOnDisplay = true;
Check(!Resume(group), "Display failure must fall back to native flow");
Check(beforeFailure.SequenceEqual(group.Select(HistoryFingerprint.Compute)) && group.All(n => n.Mover.currentVisualDirection == Direction.Down), "Failure must restore history and orientation");
Check(NeuralNPC.multiDialogParticipants == null && group.All(n => n.ReleaseCalls == 1), "Failure must release portraits and restore group globals");
Check(Plugin.Log.Warnings.Count == 1, "Fallback should explain the failure in the log");

Check(group.All(n => n.dialogElements.Last().speakerType == SpeakerType.NewDialogMarker), "Rollback restores trailing markers exactly");

foreach (var change in new (string label, Action<List<NeuralNPC>> apply)[]
{
    ("cleared", g => g[1].dialogElements.Clear()),
    ("compressed", g => g[1].dialogElements.RemoveAt(0)),
    ("edited", g => g[1].dialogElements[0].contents += "!"),
    ("action changed", g => g[0].dialogElements[2].usedNPCActions.Add("give_item")),
    ("later player message", g => g[0].dialogElements.Add(new() {speakerType = SpeakerType.Player, contents = "Hi"})),
    ("missing NPC", g => NeuralNPC.neuralNPCs.Remove(g[1].npcName)),
    ("renamed", g => g[0].Name = "Replacement"),
    ("different player", _ => Player.Instance.playerName = "Different"),
    ("different language", _ => SettingsUI.Instance.Language = Language.Spanish),
    ("first encounter", g => Set(g[1], "metBefore", false)),
    ("reset requested", g => Set(g[0], "debug_alwaysClear", true)),
    ("elapsed", _ => WorldInfoManager.Instance.TotalTurnCount = 110),
    ("rollback", _ => WorldInfoManager.Instance.TotalTurnCount = 99),
    ("new timestamp", g => Set(g[0], "lastTalkedToPlayerTurnCount", 99)),
    ("departed", g => g[0].playerLeft = true),
    ("single", g => g[1].lastDialogWasMulti = false),
    ("disabled", _ => Plugin.Enabled.Value = false)
})
{
    group = Reset(); Remember(group); change.apply(group);
    Check(ResumeController.CaptureSave() == "[]" && ResumeController.Store.Empty, "Save must prune group when " + change.label);
}

group = Reset(); Remember(group);
var another = new List<NeuralNPC> { Make(NPCName.Cara), Make(NPCName.Dan) };
foreach (var n in another) n.dialogElements[2].contents = "Dan: Hello.";
Remember(another, another[0], "Dan: Hello.");
var both = ResumeController.CaptureSave();
Check(!both.Contains("forest") && !both.Contains("Hello") && !both.Contains("DisplayText") && !both.Contains("RawText"), "No duplicate dialogue in save data");
ResumeController.Reset(); ResumeController.Store.Restore(both);
group[1].dialogElements.Clear();
Check(!ResumeController.CaptureSave().Contains("Bob") && Resume(another), "Prune only the affected group");
group = Reset(); Remember(group); save = ResumeController.CaptureSave();
var legacy = Newtonsoft.Json.Linq.JArray.Parse(save);
var old = (Newtonsoft.Json.Linq.JObject)legacy[0]!;
old.Remove("TranslationHash");
old["RawText"] = old["DisplayText"] = "Bob: The forest.";
ResumeController.Reset();
ResumeController.Store.Restore(ResumeStore.Migrate(1, legacy.ToString()));
Check(ResumeController.CaptureSave() == save && Resume(group), "Legacy English saves migrate without losing the last line");
const string label = "<font=\"CinzelDecorative-Regular SDF\">Bob:</font>";
old["DisplayText"] = label.Replace("Bob:", label) + " The forest.";
ResumeController.Reset();
ResumeController.Store.Restore(ResumeStore.Migrate(1, legacy.ToString()));
Check(ResumeController.CaptureSave() == save, "Nested native speaker markup must migrate as raw speech");
Check(group.All(n => n.dialogElements.FindLastIndex(d => d.speakerType == SpeakerType.NewDialogMarker) <
    n.dialogElements.FindLastIndex(d => d.speakerType == SpeakerType.NPC)), "Legacy marker must not hide resumed speech");
group = Reset();
const string translated = "Bob: El bosque.";
SettingsUI.Instance.Language = Language.Spanish;
Set(group[1], "lastTranslation", translated);
old["Language"] = (int)Language.Spanish;
old["DisplayText"] = label + " El bosque.";
ResumeController.Store.Restore(ResumeStore.Migrate(1, legacy.ToString()));
Check(Resume(group) && NeuralNPC.DisplayedText == translated, "Legacy translated saves use native translation");
Remember(group, null, translated);
save = ResumeController.CaptureSave();
Check(save.Contains("TranslationHash") && !save.Contains("bosque") && !save.Contains("forest"), "Translation metadata contains no text");
ResumeController.Reset(); ResumeController.Store.Restore(save);
Check(Resume(group) && NeuralNPC.DisplayedText == translated, "Translation survives a v2 save/load");
Remember(group, null, translated); Set(group[1], "lastTranslation", "Bob: Different");
Check(!Resume(group) && ResumeController.CaptureSave() == "[]", "Stale translation must be removed");
Set(group[1], "lastTranslation", "Bob: 2 gold.");
old["DisplayText"] = label + " <coin>2</coin>.";
ResumeController.Store.Restore(ResumeStore.Migrate(1, legacy.ToString()));
Check(Resume(group) && NeuralNPC.DisplayedText == "Bob: 2 gold.", "Legacy currency markup resolves to the native translation");
group = Reset();
old["Language"] = (int)Language.English; old["DisplayText"] = "Conversation updated.";
ResumeController.Store.Restore(ResumeStore.Migrate(1, legacy.ToString()));
Check(ResumeController.CaptureSave() == "[]", "A legacy UI notice cannot become a saved reply");
group = Reset(); Remember(group); save = ResumeController.CaptureSave();
foreach (var invalid in new[] { "[null]", "null", "{", save.Replace("\"Speaker\":2", "\"Speaker\":99"),
    save.Replace("\"NextSpeaker\":null", "\"NextSpeaker\":99"), save.Replace("\"Id\":1,", ""),
    save.Replace("\"Id\":1,", "\"Id\":2,"), save.TrimEnd(']') + "," + save.TrimStart('[') })
{
    try { ResumeController.Store.Restore(invalid); Check(false, "Expected invalid save to be rejected"); }
    catch (InvalidDataException) { Check(ResumeController.Store.Capture() == save, "Bad save cannot replace the current index"); }
}
Check(Resume(group), "Valid record still usable after bad restores");

group = Reset();
foreach (var n in group)
{
    var marker = n.dialogElements.Last();
    n.dialogElements.RemoveAt(3);
    n.dialogElements.Insert(1, marker);
}
var original = group.Select(n => n.dialogElements.ToArray()).ToArray();
Remember(group);
DialogBox.Instance.Label = "Continue";
Check(Resume(group) && DialogBox.Instance.Label == "Talk", "Player reentry resets stale Continue label");
Check(group.Select((n,i) => n.dialogElements.SequenceEqual(original[i])).All(b => b), "Normal boundaries and all history objects stay intact");

group = Reset(); Remember(group);
group[0].Executor.HasEvent = true;
Check(!Resume(group), "Routine-driven opening must reach native flow");
group[0].Executor.HasEvent = false;
DialogBox.Instance.AllowEnd = false;
Check(!Resume(group), "Non-dismissible scenes must reach native flow");
DialogBox.Instance.AllowEnd = true;
var adapter = new NeuralNPC { npcName = group[0].npcName, Name = "Alice" };
Check(!Resume(new() { adapter, group[1] }), "Unregistered adapter cannot reuse a real NPC's identity");
ResumeController.Forget(adapter);
Check(Resume(group), "Adapter does not consume the registered NPC's record");
group = Reset(); Remember(group);
CustomContentDefinition_NPC.loaded[group[1].Name] = new();
art = new() { ThrowOnClaim = true }; CustomContentDefinition_PlayerCharacter.loaded["Art"] = art;
Check(!Resume(group) && art.ClaimCalls == 1 && art.ReleaseCalls == 1, "Failed custom load must release its claim");
Check(group[0].ReleaseCalls == 1 && group[1].ReleaseCalls == 0, "Rollback releases only acquired portraits once");

group = Reset();
ResumeController.RememberDisplay(group[1], null, "Conversation updated.");
Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Participant update is not a dialogue turn");
ResumeController.RememberDisplay(group[0], null, "Bob: The forest.");
Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Mismatched speaker cannot be saved");
ResumeController.RememberDisplay(group[1], Make(NPCName.Cara), "Bob: The forest.");
Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Queued speaker must be a group member");
ResumeController.RememberDisplay(group[1], null, "Bob: The forest.");
DialogBox.Instance.isAnimatingText = true;
Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Incomplete text cannot be saved");
DialogBox.Instance.isAnimatingText = false; NeuralNPC.npcFunctionsBeingInvoked = true;
Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Pending actions cannot be saved");
NeuralNPC.npcFunctionsBeingInvoked = false;
NeuralNPC.currentActiveDialogNeuralNPC = group[0];
Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Changed active speaker cannot be saved");
NeuralNPC.currentActiveDialogNeuralNPC = group[1];
NeuralNPC.multiDialogParticipants![0] = group[1];
Check(ResumeController.CaptureClosing(DialogBox.Instance) == null, "Duplicate member cannot be saved");
group = Reset(); Remember(group);
var unrelated = Make(NPCName.Eve);
unrelated.dialogElements = null!;
Check(ResumeController.CaptureSave() != "[]" && Resume(group), "Unrelated NPC history is never inspected");

// Verify reflection and patch contracts against the installed game, not only the test doubles.
string root = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
using var game = AssemblyDefinition.ReadAssembly(Path.Combine(root, "Silverpine_Data", "Managed", "Assembly-CSharp.dll"));
var native = game.MainModule.Types.Single(t => t.Name == "NeuralNPC");
foreach (string field in new[] { "lastTalkedToPlayerTurnCount", "metBefore", "OnBeforeDialogBegins", "preDialogRelationshipLevel", "preDialogVisualDirection", "dialogTimeBias", "dialogSprite", "expressionSprites", "currentExpression", "debug_alwaysClear", "lastTranslation" })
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
