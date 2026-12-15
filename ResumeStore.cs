using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MultiNPCConversationResume;

internal sealed class MemberRecord
{
    [JsonRequired] public int Id;
    [JsonRequired] public string Name = "";
    [JsonRequired] public string HistoryHash = "";
    [JsonRequired] public int LastTalkTurn;
}

internal sealed class ResumeRecord
{
    [JsonRequired] public List<MemberRecord> Members = new();
    [JsonRequired] public int Speaker;
    public int? NextSpeaker;
    [JsonRequired] public string PlayerName = "";
    [JsonRequired] public int Language;
    // The original line is covered by HistoryHash. Translations are stored separately by Silverpine.
    public string? TranslationHash;

    internal static string HashTranslation(string text)
    {
        using var hash = SHA256.Create();
        return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(text)));
    }
}

internal sealed class ResumeStore
{
    private readonly List<ResumeRecord> records = new();
    // One conversation per member. A lookup never needs to read unrelated histories.
    private readonly Dictionary<int, ResumeRecord> byMember = new();
    internal bool Empty => records.Count == 0;
    internal ResumeRecord? Find(int id) => byMember.TryGetValue(id, out var record) ? record : null;

    internal void Clear()
    {
        records.Clear();
        byMember.Clear();
    }

    internal void Forget(int id)
    {
        if (byMember.TryGetValue(id, out var record))
        {
            records.Remove(record);
            Unindex(record);
        }
    }

    private void Unindex(ResumeRecord record)
    {
        foreach (var member in record.Members) byMember.Remove(member.Id);
    }

    internal void Prune(Predicate<ResumeRecord> keep)
    {
        for (int i = records.Count - 1; i >= 0; --i)
        {
            if (keep(records[i])) continue;
            Unindex(records[i]);
            records.RemoveAt(i);
        }
    }

    internal void Remember(ResumeRecord record)
    {
        Validate(record, new HashSet<int>());
        foreach (var member in record.Members) Forget(member.Id);
        Add(record);
    }

    private void Add(ResumeRecord record)
    {
        records.Add(record);
        foreach (var member in record.Members) byMember.Add(member.Id, record);
    }

    internal string Capture() => Empty ? "[]" : JsonConvert.SerializeObject(records);

    internal static string Migrate(int version, string payload)
    {
        if (version != 1) throw new InvalidDataException("Unsupported conversation record version.");
        var groups = JArray.Parse(payload);
        foreach (JObject group in groups)
        {
            var raw = (string?)group["RawText"];
            var display = (string?)group["DisplayText"];
            if (string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(display) || !(group["Members"] is JArray members))
                throw new InvalidDataException("Missing legacy dialogue.");
            // v1 captured the argument *after* Silverpine formatted the speaker and coins.
            // Repeated reopens could wrap the same name in several layers of font tags.
            foreach (var member in members)
            {
                if ((int?)member["Id"] != (int?)group["Speaker"]) continue;
                string label = (string?)member["Name"] + ":";
                string formatted = "<font=\"CinzelDecorative-Regular SDF\">" + label + "</font>";
                for (int depth = 0; depth < 32 && display!.Contains(formatted); ++depth)
                    display = display.Replace(formatted, label);
                break;
            }
            group.Remove("RawText");
            group.Remove("DisplayText");
            group["TranslationHash"] = raw == display || NeuralNPC.MakeGoldIcon(raw!) == display
                ? null : ResumeRecord.HashTranslation(display!);
        }
        return groups.ToString(Formatting.None);
    }

    internal void Restore(string json)
    {
        List<ResumeRecord>? restored;
        try { restored = JsonConvert.DeserializeObject<List<ResumeRecord>>(json); }
        catch (JsonException ex) { throw new InvalidDataException("Invalid conversation records.", ex); }
        if (restored == null || restored.Count > 4096) throw new InvalidDataException("Invalid conversation list.");
        var seen = new HashSet<int>();
        foreach (var record in restored) Validate(record, seen);
        Clear();
        foreach (var record in restored) Add(record);
    }

    private static void Validate(ResumeRecord record, HashSet<int> seen)
    {
        if (record?.Members == null || record.Members.Count < 2 || record.Members.Count > 4096 ||
            record.PlayerName == null || (record.TranslationHash != null && record.TranslationHash.Length != 44))
            throw new InvalidDataException("Invalid conversation resume record.");
        bool speaker = false, next = !record.NextSpeaker.HasValue;
        foreach (var member in record.Members)
        {
            if (member == null || string.IsNullOrEmpty(member.Name) || member.HistoryHash?.Length != 44 || !seen.Add(member.Id))
                throw new InvalidDataException("Invalid or overlapping conversation member.");
            speaker |= member.Id == record.Speaker;
            next |= member.Id == record.NextSpeaker;
        }
        if (!speaker || !next) throw new InvalidDataException("Invalid conversation speakers.");
    }
}
