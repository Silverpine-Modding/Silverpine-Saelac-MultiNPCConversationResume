using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace MultiNPCConversationResume;

internal sealed class MemberRecord
{
    public int Id;
    public string Name = "";
    public string HistoryHash = "";
    public int LastTalkTurn;
}

internal sealed class ResumeRecord
{
    public List<MemberRecord> Members = new();
    public int Speaker;
    public int? NextSpeaker;
    public string RawText = "";
    public string DisplayText = "";
    public string PlayerName = "";
    public int Language;
}

internal sealed class MemberStatus
{
    internal MemberRecord Record = new();
    internal bool MetBefore, WasMulti, PlayerLeft, ForceNew;
    internal string LastSpeech = "";
    internal bool LastSpeechWasNpc;
}

internal sealed class ResumeStore
{
    private readonly List<ResumeRecord> records = new();

    internal void Clear() => records.Clear();

    internal void Forget(IEnumerable<int> members)
    {
        var ids = new HashSet<int>(members);
        records.RemoveAll(r => r.Members.Any(m => ids.Contains(m.Id)));
    }

    internal void Remember(ResumeRecord record)
    {
        Validate(record);
        Forget(record.Members.Select(m => m.Id));
        records.Add(record);
    }

    internal ResumeRecord? Find(IReadOnlyList<MemberStatus> members, int turn, int window, string player, int language)
    {
        if (members.Count < 2 || members.Select(m => m.Record.Id).Distinct().Count() != members.Count) return null;
        return records.FirstOrDefault(r => Matches(r, members, turn, window, player, language));
    }

    internal static bool Matches(ResumeRecord r, IReadOnlyList<MemberStatus> members, int turn, int window, string player, int language)
    {
        if (r.PlayerName != player || r.Language != language || r.Members.Count != members.Count) return false;
        foreach (var member in members)
        {
            var saved = r.Members.FirstOrDefault(m => m.Id == member.Record.Id);
            long elapsed = (long)turn - member.Record.LastTalkTurn;
            if (saved == null || saved.Name != member.Record.Name || saved.HistoryHash != member.Record.HistoryHash ||
                saved.LastTalkTurn != member.Record.LastTalkTurn || !member.MetBefore || !member.WasMulti ||
                member.PlayerLeft || member.ForceNew || elapsed < 0 || elapsed >= window ||
                !member.LastSpeechWasNpc || member.LastSpeech != r.RawText) return false;
        }
        return true;
    }

    internal string Capture() => JsonConvert.SerializeObject(records);

    internal void Restore(string json)
    {
        var restored = JsonConvert.DeserializeObject<List<ResumeRecord>>(json) ?? throw new InvalidDataException("Missing conversation records.");
        if (restored.Count > 4096) throw new InvalidDataException("Too many conversation records.");
        var seen = new HashSet<int>();
        foreach (var record in restored)
        {
            Validate(record);
            if (record.Members.Any(m => !seen.Add(m.Id))) throw new InvalidDataException("Overlapping conversation records.");
        }
        records.Clear();
        records.AddRange(restored);
    }

    private static void Validate(ResumeRecord record)
    {
        if (record == null || record.Members == null || record.Members.Count < 2 || record.Members.Count > 4096 ||
            record.Members.Any(m => m == null || string.IsNullOrEmpty(m.Name) || string.IsNullOrEmpty(m.HistoryHash)) ||
            record.Members.Select(m => m.Id).Distinct().Count() != record.Members.Count ||
            !record.Members.Any(m => m.Id == record.Speaker) ||
            (record.NextSpeaker.HasValue && !record.Members.Any(m => m.Id == record.NextSpeaker.Value)) ||
            string.IsNullOrEmpty(record.RawText) || string.IsNullOrEmpty(record.DisplayText) || record.PlayerName == null)
            throw new InvalidDataException("Invalid conversation resume record.");
    }
}
