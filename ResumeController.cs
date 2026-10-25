using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using UnityEngine;

namespace MultiNPCConversationResume;

internal static class ResumeController
{
    internal static readonly ResumeStore Store = new();
    private static ResumeRecord? displayed;
    private static readonly FieldInfo LastTalk = Field("lastTalkedToPlayerTurnCount");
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
    private static readonly FieldInfo QueuedEnd = AccessTools.Field(typeof(DialogBox), "endDialogQueued");
    private static readonly MethodInfo Display = AccessTools.Method(typeof(NeuralNPC), "DisplayMultiDialogText");

    private static FieldInfo Field(string name) => AccessTools.Field(typeof(NeuralNPC), name) ?? throw new MissingFieldException(typeof(NeuralNPC).FullName, name);
    internal static void ClearDisplay() => displayed = null;
    internal static void Interrupt() { if (displayed != null) displayed.NextSpeaker = null; }
    internal static void Reset() { Store.Clear(); ClearDisplay(); }
    internal static void Forget(IEnumerable<NeuralNPC> participants)
    {
        Store.Forget(participants.Where(n => n != null).Select(n => (int)n.npcName));
        ClearDisplay();
    }

    private static MemberStatus Status(NeuralNPC npc)
    {
        var speech = npc.dialogElements.LastOrDefault(d => d.speakerType == SpeakerType.NPC || d.speakerType == SpeakerType.Player);
        return new MemberStatus
        {
            Record = new MemberRecord { Id = (int)npc.npcName, Name = npc.GetFinalName(),
                HistoryHash = HistoryHash(npc), LastTalkTurn = (int)LastTalk.GetValue(npc)! },
            MetBefore = (bool)Met.GetValue(npc)!, WasMulti = npc.lastDialogWasMulti, PlayerLeft = npc.playerLeft,
            ForceNew = (bool)ForceClear.GetValue(npc)!, LastSpeech = speech?.contents ?? "",
            LastSpeechWasNpc = speech?.speakerType == SpeakerType.NPC
        };
    }

    internal static string HistoryHash(NeuralNPC npc)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
            foreach (var d in npc.dialogElements)
            {
                // Markers move on resume; the other two types are stripped by native save loading.
                if (d.speakerType == SpeakerType.NewDialogMarker || d.speakerType == SpeakerType.TemporarySystem ||
                    d.speakerType == SpeakerType.BecomePermanentSystemOnClear) continue;
                writer.Write((int)d.speakerType); writer.Write(d.turnCount); writer.Write(d.contents ?? "");
                writer.Write(d.usedNPCActions.Count);
                foreach (string action in d.usedNPCActions) writer.Write(action);
            }
        using var hash = SHA256.Create();
        return Convert.ToBase64String(hash.ComputeHash(stream.ToArray()));
    }

    internal static void RememberDisplay(NeuralNPC speaker, NeuralNPC? nextSpeaker, string text)
    {
        ClearDisplay();
        if (!Plugin.Enabled.Value || speaker == null || string.IsNullOrEmpty(text)) return;
        var participants = NeuralNPC.multiDialogParticipants;
        if (participants == null || participants.Count < 2 || !participants.Contains(speaker)) return;
        var speech = speaker.dialogElements.LastOrDefault(d => d.speakerType == SpeakerType.NPC || d.speakerType == SpeakerType.Player);
        if (speech?.speakerType != SpeakerType.NPC) return;
        displayed = new ResumeRecord
        {
            Members = participants.Select(n => new MemberRecord { Id = (int)n.npcName, Name = n.GetFinalName() }).ToList(),
            Speaker = (int)speaker.npcName,
            NextSpeaker = nextSpeaker != null && participants.Contains(nextSpeaker) ? (int?)nextSpeaker.npcName : null,
            RawText = speech.contents, DisplayText = text, PlayerName = Player.Instance.playerName,
            Language = (int)SettingsUI.Instance.GetDialogLanguage()
        };
    }

    internal static ResumeRecord? CaptureClosing(DialogBox box)
    {
        try
        {
            if (!Plugin.Enabled.Value || displayed == null || !(bool)IsNpcDialog.GetValue(box)! || (bool)QueuedEnd.GetValue(box)!) return null;
            // Observer's EndDialog prefix clears this flag; our prefix runs before it.
            var observer = AccessTools.TypeByName("ConversationObserver.ConversationObserverController");
            if (observer != null && AccessTools.Property(observer, "IsPlayerAway")?.GetValue(null) is true) return null;
            var participants = NeuralNPC.multiDialogParticipants;
            if (participants == null || participants.Count != displayed.Members.Count ||
                participants.Any(n => n == null || !displayed.Members.Any(m => m.Id == (int)n.npcName && m.Name == n.GetFinalName()))) return null;
            var states = participants.Select(Status).ToList();
            if (states.Any(s => !s.LastSpeechWasNpc || s.LastSpeech != displayed.RawText)) return null;
            return new ResumeRecord
            {
                Members = states.Select(s => s.Record).ToList(), Speaker = displayed.Speaker,
                NextSpeaker = displayed.NextSpeaker, RawText = displayed.RawText, DisplayText = displayed.DisplayText,
                PlayerName = displayed.PlayerName, Language = displayed.Language
            };
        }
        catch (Exception ex) { Plugin.Log.LogWarning("Could not remember group conversation: " + ex); return null; }
    }

    internal static string CaptureSave()
    {
        // Only closed, completed conversations are persisted. Drop expired/departed groups.
        if (WorldInfoManager.Instance != null && Player.Instance != null)
        {
            foreach (var npc in NeuralNPC.neuralNPCs.Values)
            {
                long elapsed = (long)WorldInfoManager.Instance.TotalTurnCount - (int)LastTalk.GetValue(npc)!;
                if (npc.playerLeft || !npc.lastDialogWasMulti || elapsed < 0 || elapsed >= Plugin.ResumeWindowTurns.Value)
                    Store.Forget(new[] { (int)npc.npcName });
            }
        }
        return Store.Capture();
    }

    internal static bool TryResume(string? initialMessage, NeuralNPC initialSpeaker, List<NeuralNPC> participants)
    {
        if (!Plugin.Enabled.Value || initialMessage != null || participants == null || participants.Count < 2 ||
            participants.Any(n => n == null) || !participants.Contains(initialSpeaker)) return false;
        List<EntryBackup>? backups = null;
        var oldSpeaker = NeuralNPC.currentActiveDialogNeuralNPC;
        var oldInitial = NeuralNPC.initialMultiDialogParticipants;
        var oldParticipants = NeuralNPC.multiDialogParticipants;
        var oldExpression = Player.Instance.currentExpression;
        Direction oldPlayerDirection = Player.Instance.entityMover.currentVisualDirection;
        try
        {
            var record = Store.Find(participants.Select(Status).ToList(), WorldInfoManager.Instance.TotalTurnCount,
                Plugin.ResumeWindowTurns.Value, Player.Instance.playerName, (int)SettingsUI.Instance.GetDialogLanguage());
            if (record == null) return false;
            var speaker = participants.Single(n => (int)n.npcName == record.Speaker);
            var next = record.NextSpeaker.HasValue ? participants.Single(n => (int)n.npcName == record.NextSpeaker.Value) : null;
            backups = participants.Select(n => new EntryBackup(n)).ToList();
            Player.Instance.currentExpression = null;
            foreach (var backup in backups) { backup.Prepared = true; PreparePortrait(backup.Npc); }
            NeuralNPC.currentActiveDialogNeuralNPC = speaker;
            foreach (var npc in participants)
            {
                if (npc.relationshipLevel < 1) npc.relationshipLevel = 1;
                (Before.GetValue(npc) as Action)?.Invoke();
                PreRelationship.SetValue(npc, npc.relationshipLevel);
                TimeBias.SetValue(npc, 0);
                var mover = npc.GetComponent<EntityMover>();
                PreDirection.SetValue(npc, mover.currentVisualDirection);
                mover.TurnTowards(Player.Instance.transform.GetVector2IntPosition());
                // Portrait assets were unloaded on exit, so stale expression sprites cannot be reused.
                Expression.SetValue(npc, null);
                npc.dialogElements.MarkNewDialog();
            }
            Player.Instance.entityMover.TurnTowards(speaker.transform.GetVector2IntPosition());
            NeuralNPC.initialMultiDialogParticipants = new List<NeuralNPC>(participants);
            NeuralNPC.multiDialogParticipants = new List<NeuralNPC>(participants);
            Display.Invoke(null, new object?[] { speaker, next, record.DisplayText });
            Store.Forget(participants.Select(n => (int)n.npcName));
            RememberDisplay(speaker, next, record.DisplayText);
            Plugin.Log.LogDebug("Resumed group conversation with " + string.Join(", ", participants.Select(n => n.GetFinalName())));
            return true;
        }
        catch (Exception ex)
        {
            // Restore native bookkeeping before falling back to the usual new-scene path.
            if (backups != null) foreach (var backup in backups)
                try { backup.Restore(); } catch (Exception cleanup) { Plugin.Log.LogWarning("Resume cleanup: " + cleanup.Message); }
            NeuralNPC.currentActiveDialogNeuralNPC = oldSpeaker;
            NeuralNPC.initialMultiDialogParticipants = oldInitial;
            NeuralNPC.multiDialogParticipants = oldParticipants;
            Player.Instance.currentExpression = oldExpression;
            Player.Instance.entityMover.HandleDirectionalSprite(oldPlayerDirection);
            ClearDisplay();
            Plugin.Log.LogWarning("Could not resume group; starting a normal conversation: " + ex);
            return false;
        }
    }

    private static void PreparePortrait(NeuralNPC npc)
    {
        if (CustomContentDefinition_NPC.loaded.TryGetValue(npc.GetFinalName(), out var definition) && definition.enabled &&
            (npc.IsCustomNPC() || definition.overrideExisting) &&
            CustomContentDefinition_PlayerCharacter.loaded.TryGetValue(definition.customPlayerCharacterDefinitionName, out var art))
        {
            art.ClaimLargeAssets(npc.gameObject);
            Portrait.SetValue(npc, art.assets.dialogSprite);
            npc.dialogNudeSprite = art.dialogNudeSprite;
            Expressions.SetValue(npc, art.assets.expressionSprites);
        }
        else
        {
            Portrait.SetValue(npc, Resources.Load<Sprite>("Sprites/NPC/sprite_npc_" + npc.npcName.ToString().ToLowerInvariant() + "_big"));
            Expressions.SetValue(npc, Resources.LoadAll<Sprite>($"Sprites/NPC/Expressions/{npc.npcName}").ToList());
        }
    }

    private sealed class EntryBackup
    {
        internal readonly NeuralNPC Npc;
        internal bool Prepared;
        private readonly List<NeuralNPC.DialogElement> history;
        private readonly object preDirection, preRelationship, bias;
        private readonly object? expression;
        private readonly Direction direction;
        private readonly int relationship;
        internal EntryBackup(NeuralNPC npc)
        {
            Npc = npc; history = npc.dialogElements.ToList(); direction = npc.GetComponent<EntityMover>().currentVisualDirection;
            relationship = npc.relationshipLevel; preDirection = PreDirection.GetValue(npc)!;
            preRelationship = PreRelationship.GetValue(npc)!; bias = TimeBias.GetValue(npc)!; expression = Expression.GetValue(npc);
        }
        internal void Restore()
        {
            Npc.dialogElements.Clear(); Npc.dialogElements.AddRange(history);
            Npc.relationshipLevel = relationship;
            PreDirection.SetValue(Npc, preDirection); PreRelationship.SetValue(Npc, preRelationship);
            TimeBias.SetValue(Npc, bias); Expression.SetValue(Npc, expression);
            Npc.GetComponent<EntityMover>().HandleDirectionalSprite(direction);
            if (Prepared && Portrait.GetValue(Npc) != null) Npc.ReleaseLargeAssets();
        }
    }
}
