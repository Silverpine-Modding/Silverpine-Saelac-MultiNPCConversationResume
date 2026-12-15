using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MultiNPCConversationResume;

internal static class HistoryFingerprint
{
    // Keep the v1 binary representation so existing saves remain usable. Bound the retained
    // buffer and clear its contents after hashing. Nested calls borrow separate buffers.
    [ThreadStatic] private static MemoryStream? spare;

    internal static string Compute(NeuralNPC npc)
    {
        var stream = spare ?? new MemoryStream(4096);
        spare = null;
        try
        {
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                foreach (var d in npc.dialogElements)
                {
                    // Native load removes transient entries. Markers are structural, not dialogue.
                    if (d.speakerType == SpeakerType.NewDialogMarker || d.speakerType == SpeakerType.TemporarySystem ||
                        d.speakerType == SpeakerType.BecomePermanentSystemOnClear) continue;
                    writer.Write((int)d.speakerType);
                    writer.Write(d.turnCount);
                    writer.Write(d.contents ?? "");
                    writer.Write(d.usedNPCActions.Count);
                    foreach (string action in d.usedNPCActions) writer.Write(action);
                }
            }
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(stream.GetBuffer(), 0, (int)stream.Length));
        }
        finally
        {
            if (stream.Capacity <= 256 * 1024)
            {
                Array.Clear(stream.GetBuffer(), 0, (int)stream.Length);
                stream.SetLength(0);
                spare = stream;
            }
            else stream.Dispose();
        }
    }
}
