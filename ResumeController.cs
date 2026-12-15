using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MultiNPCConversationResume;

internal static class ResumeController
{
    internal static readonly ResumeStore Store = new();
    private static DisplayedTurn? displayed;
    private static readonly FieldInfo LastTalk = Field("lastTalkedToPlayerTurnCount");
    private static readonly FieldInfo Translation = Field("lastTranslation");
    private static readonly FieldInfo Met = Field("metBefore");
    private static readonly FieldInfo Before = Field("OnBeforeDialogBegins");
    private static readonly FieldInfo PreRelationship = Field("preDialogRelationshipLevel");
    private static readonly FieldInfo PreDirection = Field("preDialogVisualDirection");
    private static readonly FieldInfo TimeBias = Field("dialogTimeBias");
    private static readonly FieldInfo Portrait = Field("dialogSprite");
    private static readonly FieldInfo Expressions = Field("expressionSprites");
    private static readonly FieldInfo Expression = Field("currentExpression");
    private static readonly FieldInfo ForceClear = Field("debug_alwaysClear");
    private static readonly FieldInfo IsNpcDialog = AccessTools.Field(typeof(DialogBox), "isNPCDIalog");
    private static readonly MethodInfo Display = AccessTools.Method(typeof(NeuralNPC), "DisplayMultiDialogText");
    private static readonly Lazy<PropertyInfo?> ObserverAway = new(() =>
    {
        // Optional plugin. Resolve after BepInEx has finished loading all plugins.
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var observer = assembly.GetType("ConversationObserver.ConversationObserverController", false);
            if (observer != null) return AccessTools.Property(observer, "IsPlayerAway");
        }
        return null;
    });

    private static FieldInfo Field(string name) => AccessTools.Field(typeof(NeuralNPC), name) ??
        throw new MissingFieldException(typeof(NeuralNPC).FullName, name);

    private sealed class DisplayedTurn
    {
        internal NeuralNPC[] Participants = null!;
        internal NeuralNPC Speaker = null!;
        internal NeuralNPC? Next;
        internal string Raw = "", Text = "", PlayerName = "";
        internal Language Language;
    }

    internal static void ClearDisplay() => displayed = null;
    internal static void Interrupt() { if (displayed != null) displayed.Next = null; }
    internal static void Reset() { Store.Clear(); ClearDisplay(); }

    private static bool Registered(NeuralNPC npc) => npc != null &&
        NeuralNPC.neuralNPCs.TryGetValue(npc.npcName, out var current) && current == npc;

    internal static void Forget(NeuralNPC npc)
    {
        ClearDisplay();
        if (!Store.Empty && Registered(npc)) Store.Forget((int)npc.npcName);
    }

    internal static void Forget(List<NeuralNPC>? participants)
    {
        ClearDisplay();
        if (participants == null || Store.Empty) return;
        foreach (var npc in participants)
            if (Registered(npc)) Store.Forget((int)npc.npcName);
    }

    private static string? LastLine(NeuralNPC npc)
    {
        var speech = npc.dialogElements.FindLast(d => d.speakerType == SpeakerType.NPC || d.speakerType == SpeakerType.Player);
        return speech?.speakerType == SpeakerType.NPC ? speech.contents : null;
    }

    private static bool NamedLine(string? line, string name) =>
        !string.IsNullOrEmpty(line) && line!.Length > name.Length + 1 && line[name.Length] == ':' &&
        line.StartsWith(name, StringComparison.Ordinal);

    private static bool Ready => Plugin.Enabled.Value && Player.Instance != null &&
        WorldInfoManager.Instance != null && SettingsUI.Instance != null;

    private static bool Eligible(NeuralNPC npc, int lastTalk)
    {
        long elapsed = (long)WorldInfoManager.Instance.TotalTurnCount - lastTalk;
        return elapsed >= 0 && elapsed < Plugin.ResumeWindowTurns.Value && !npc.playerLeft && npc.lastDialogWasMulti &&
            (bool)Met.GetValue(npc)! && !(bool)ForceClear.GetValue(npc)!;
    }

    internal static void RememberDisplay(NeuralNPC speaker, NeuralNPC? nextSpeaker, string text)
    {
        ClearDisplay();
        var participants = NeuralNPC.multiDialogParticipants;
        if (!Ready || speaker == null || participants == null || participants.Count < 2 ||
            !participants.Contains(speaker) || (nextSpeaker != null && !participants.Contains(nextSpeaker))) return;
        string? raw = LastLine(speaker);
        string name = speaker.GetFinalName();
        Language language = SettingsUI.Instance.GetDialogLanguage();
        // Other mods can display status notices through the same UI method.
        if (!NamedLine(raw, name) || (text != raw && (language == Language.English ||
            !NamedLine(text, name) || text != (string?)Translation.GetValue(speaker)))) return;
        displayed = new DisplayedTurn
        {
            Participants = participants.ToArray(), Speaker = speaker, Next = nextSpeaker,
            Raw = raw!, Text = text, PlayerName = Player.Instance.playerName, Language = language
        };
    }

    internal static ResumeRecord? CaptureClosing(DialogBox box)
    {
        try
        {
            var turn = displayed;
            if (turn == null || !Ready || !box.isOpen || box.endDialogQueued || box.isAnimatingText ||
                NeuralNPC.npcFunctionsBeingInvoked || !(bool)IsNpcDialog.GetValue(box)! ||
                turn.Speaker == null || turn.Speaker != NeuralNPC.currentActiveDialogNeuralNPC ||
                turn.PlayerName != Player.Instance.playerName || turn.Language != SettingsUI.Instance.GetDialogLanguage() ||
                ObserverAway.Value?.GetValue(null) is true) return null;
            var participants = NeuralNPC.multiDialogParticipants;
            if (participants == null || participants.Count != turn.Participants.Length) return null;
            var record = new ResumeRecord
            {
                Speaker = (int)turn.Speaker.npcName,
                NextSpeaker = turn.Next == null ? (int?)null : (int)turn.Next.npcName,
                PlayerName = turn.PlayerName, Language = (int)turn.Language
            };
            if (turn.Text != turn.Raw)
            {
                if (turn.Text != (string?)Translation.GetValue(turn.Speaker)) return null;
                record.TranslationHash = ResumeRecord.HashTranslation(turn.Text);
            }
            for (int i = 0; i < participants.Count; ++i)
            {
                var npc = participants[i];
                if (!Registered(npc) || Array.IndexOf(turn.Participants, npc) < 0 || participants.IndexOf(npc) != i ||
                    LastLine(npc) != turn.Raw) return null;
                int lastTalk = (int)LastTalk.GetValue(npc)!;
                if (!Eligible(npc, lastTalk)) return null;
                record.Members.Add(new MemberRecord { Id = (int)npc.npcName, Name = npc.GetFinalName(), LastTalkTurn = lastTalk });
            }
            // Game actions can still change the line's metadata after DisplayMultiDialogText.
            for (int i = 0; i < participants.Count; ++i)
                record.Members[i].HistoryHash = HistoryFingerprint.Compute(participants[i]);
            return record;
        }
        catch (Exception ex) { Plugin.Log.LogWarning("Could not remember group conversation: " + ex); return null; }
    }

    // Saving and reopening must reject the same stale data, including edits to earlier lines.
    private static string? ResolveText(ResumeRecord record)
    {
        if (record.PlayerName != Player.Instance.playerName || record.Language != (int)SettingsUI.Instance.GetDialogLanguage())
            return null;
        var registry = NeuralNPC.neuralNPCs;
        if (!registry.TryGetValue((NPCName)record.Speaker, out var speaker) || speaker == null) return null;
        string? raw = LastLine(speaker);
        if (!NamedLine(raw, speaker.GetFinalName())) return null;
        string? text = raw;
        if (record.TranslationHash != null)
        {
            text = (string?)Translation.GetValue(speaker);
            if (record.Language == (int)Language.English || !NamedLine(text, speaker.GetFinalName())) return null;
            // A migrated v1 translation may have had its gold amounts formatted by the UI.
            if (ResumeRecord.HashTranslation(text!) != record.TranslationHash &&
                ResumeRecord.HashTranslation(NeuralNPC.MakeGoldIcon(text!)) != record.TranslationHash) return null;
        }
        foreach (var member in record.Members)
        {
            if (!registry.TryGetValue((NPCName)member.Id, out var npc) || npc == null || (int)npc.npcName != member.Id ||
                !Eligible(npc, member.LastTalkTurn) || (int)LastTalk.GetValue(npc)! != member.LastTalkTurn ||
                npc.GetFinalName() != member.Name || LastLine(npc) != raw) return null;
        }
        foreach (var member in record.Members)
            if (HistoryFingerprint.Compute(registry[(NPCName)member.Id]) != member.HistoryHash) return null;
        return text;
    }

    private static bool StillValid(ResumeRecord record)
    {
        try { return ResolveText(record) != null; }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning("Discarding unreadable group conversation: " + ex.Message);
            return false;
        }
    }

    internal static string CaptureSave()
    {
        if (Store.Empty) return "[]";
        if (!Ready) Reset();
        else Store.Prune(StillValid);
        return Store.Capture();
    }

    internal static bool TryResume(string? initialMessage, NeuralNPC initialSpeaker, List<NeuralNPC> participants)
    {
        if (Store.Empty || initialMessage != null || !Ready || participants == null || participants.Count < 2 ||
            initialSpeaker == null || !participants.Contains(initialSpeaker) || NeuralNPC.npcFunctionsBeingInvoked ||
            DialogBox.Instance == null) return false;
        var record = Store.Find((int)initialSpeaker.npcName);
        if (record == null || record.Members.Count != participants.Count) return false;
        try
        {
            for (int i = 0; i < participants.Count; ++i)
            {
                var npc = participants[i];
                if (!Registered(npc) || Store.Find((int)npc.npcName) != record || participants.IndexOf(npc) != i ||
                    Portrait.GetValue(npc) != null) return false;
                var routine = npc.GetComponent<NPCRoutineExecutor>()?.currentRoutine;
                if (routine == null || !DialogBox.Instance.IsEndDialogAllowed(npc)) return false;
                var happening = routine.GetRoutineArgument<IHappeningRoutineArgument>();
                if (happening != null && happening.TryGetHappeningString(out _)) return false;
            }
            string? text = ResolveText(record);
            if (text == null) return false;
            var speaker = NeuralNPC.neuralNPCs[(NPCName)record.Speaker];
            var next = record.NextSpeaker.HasValue ? NeuralNPC.neuralNPCs[(NPCName)record.NextSpeaker.Value] : null;
            Open(participants, speaker, next, text);
            Store.Forget(record.Speaker);
            return true;
        }
        catch (Exception ex)
        {
            ClearDisplay();
            Plugin.Log.LogWarning("Could not resume group; starting a normal conversation: " + ex);
            return false;
        }
    }

    private static void Open(List<NeuralNPC> participants, NeuralNPC speaker, NeuralNPC? next, string text)
    {
        var oldSpeaker = NeuralNPC.currentActiveDialogNeuralNPC;
        var oldInitial = NeuralNPC.initialMultiDialogParticipants;
        var oldParticipants = NeuralNPC.multiDialogParticipants;
        var player = Player.Instance;
        var oldExpression = player.currentExpression;
        Direction oldPlayerDirection = player.entityMover.currentVisualDirection;
        var backups = new List<EntryBackup>(participants.Count);
        foreach (var npc in participants) backups.Add(new EntryBackup(npc));
        try
        {
            player.currentExpression = null;
            foreach (var backup in backups) backup.PreparePortrait();
            NeuralNPC.currentActiveDialogNeuralNPC = speaker;
            foreach (var backup in backups) backup.Enter();
            player.entityMover.TurnTowards(speaker.transform.GetVector2IntPosition());
            NeuralNPC.initialMultiDialogParticipants = new List<NeuralNPC>(participants);
            NeuralNPC.multiDialogParticipants = new List<NeuralNPC>(participants);
            // Normal generation resets a previous Continue label here before showing the line.
            DialogBox.Instance.DisplayLoading("", accessedFromInsideDialogBox: true);
            Display.Invoke(null, new object?[] { speaker, next, text });
        }
        catch
        {
            NeuralNPC.currentActiveDialogNeuralNPC = oldSpeaker;
            NeuralNPC.initialMultiDialogParticipants = oldInitial;
            NeuralNPC.multiDialogParticipants = oldParticipants;
            foreach (var backup in backups)
                try { backup.Restore(); } catch (Exception cleanup) { Plugin.Log.LogWarning("Resume cleanup: " + cleanup.Message); }
            player.currentExpression = oldExpression;
            player.entityMover.HandleDirectionalSprite(oldPlayerDirection);
            throw;
        }
    }

    private sealed class EntryBackup
    {
        private readonly NeuralNPC npc;
        private readonly EntityMover mover;
        private readonly object preDirection, preRelationship, bias;
        private readonly object? expression;
        private readonly Direction direction;
        private readonly int relationship;
        private int movedMarker = -1, markerDestination;
        private bool prepared, entered;

        internal EntryBackup(NeuralNPC npc)
        {
            this.npc = npc;
            mover = npc.GetComponent<EntityMover>();
            direction = mover.currentVisualDirection;
            relationship = npc.relationshipLevel;
            preDirection = PreDirection.GetValue(npc)!;
            preRelationship = PreRelationship.GetValue(npc)!;
            bias = TimeBias.GetValue(npc)!;
            expression = Expression.GetValue(npc);
        }

        internal void PreparePortrait()
        {
            if (CustomContentDefinition_NPC.loaded.TryGetValue(npc.GetFinalName(), out var definition) && definition.enabled &&
                (npc.IsCustomNPC() || definition.overrideExisting) &&
                CustomContentDefinition_PlayerCharacter.loaded.TryGetValue(definition.customPlayerCharacterDefinitionName, out var art))
            {
                try
                {
                    // Claim records the owner before it opens the SILC archive, which can fail.
                    art.ClaimLargeAssets(npc.gameObject);
                    if (art.assets.dialogSprite == null) throw new InvalidOperationException("Missing custom portrait.");
                    Expressions.SetValue(npc, art.assets.expressionSprites);
                    npc.dialogNudeSprite = art.dialogNudeSprite;
                    Portrait.SetValue(npc, art.assets.dialogSprite);
                }
                catch
                {
                    Expressions.SetValue(npc, null);
                    npc.dialogNudeSprite = null;
                    art.ReleaseLargeAssets(npc.gameObject);
                    throw;
                }
            }
            else
            {
                var sprite = Resources.Load<Sprite>("Sprites/NPC/sprite_npc_" + npc.npcName.ToString().ToLowerInvariant() + "_big");
                if (sprite == null) throw new InvalidOperationException("Missing portrait for " + npc.npcName);
                Portrait.SetValue(npc, sprite);
                Expressions.SetValue(npc, new List<Sprite>());
                prepared = true;
                Expressions.SetValue(npc, Resources.LoadAll<Sprite>($"Sprites/NPC/Expressions/{npc.npcName}").ToList());
            }
            prepared = true;
        }

        internal void Enter()
        {
            entered = true;
            if (npc.relationshipLevel < 1) npc.relationshipLevel = 1;
            (Before.GetValue(npc) as Action)?.Invoke();
            PreRelationship.SetValue(npc, npc.relationshipLevel);
            TimeBias.SetValue(npc, 0);
            PreDirection.SetValue(npc, mover.currentVisualDirection);
            mover.TurnTowards(Player.Instance.transform.GetVector2IntPosition());
            Expression.SetValue(npc, null);
            // The next-speaker prompt reads only after the last marker. Preserve the scene
            // boundary, repairing a trailing marker left by an older version if necessary.
            var history = npc.dialogElements;
            int marker = history.FindLastIndex(d => d.speakerType == SpeakerType.NewDialogMarker || d.speakerType == SpeakerType.NPC);
            if (marker >= 0 && history[marker].speakerType == SpeakerType.NewDialogMarker)
            {
                int line = history.FindLastIndex(d => d.speakerType == SpeakerType.NPC);
                if (line < 0) return;
                MoveMarker(history, marker, line);
                movedMarker = marker;
                markerDestination = line;
            }
        }

        private static void MoveMarker(List<NeuralNPC.DialogElement> history, int from, int to)
        {
            var marker = history[from];
            history.RemoveAt(from);
            history.Insert(to, marker);
        }

        internal void Restore()
        {
            try
            {
                if (!entered) return;
                if (movedMarker >= 0) MoveMarker(npc.dialogElements, markerDestination, movedMarker);
                npc.relationshipLevel = relationship;
                PreDirection.SetValue(npc, preDirection);
                PreRelationship.SetValue(npc, preRelationship);
                TimeBias.SetValue(npc, bias);
                Expression.SetValue(npc, expression);
                mover.HandleDirectionalSprite(direction);
            }
            finally
            {
                if (prepared) npc.ReleaseLargeAssets();
            }
        }
    }
}
