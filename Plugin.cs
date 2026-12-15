using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Silverpine.ModdingTools;

namespace MultiNPCConversationResume;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
[BepInDependency(Silverpine.ModdingTools.Plugin.PluginGuid, "1.10.2")]
public sealed class Plugin : BaseUnityPlugin
{
    public const string PluginGuid = "Saelac.Silverpine.MultiNPCConversationResume";
    public const string PluginName = "Multi-NPC Conversation Resume";
    public const string PluginVersion = "1.0.1";
    internal static ManualLogSource Log = null!;
    internal static ConfigEntry<bool> Enabled = null!;
    internal static ConfigEntry<int> ResumeWindowTurns = null!;

    private void Awake()
    {
        Log = Logger;
        Enabled = Config.Bind("General", "Enabled", true, "Resume recent conversations with the same group of NPCs.");
        ResumeWindowTurns = Config.Bind("General", "ResumeWindowTurns", 10,
            new ConfigDescription("Resume only when fewer than this many world turns have passed since each NPC's recorded conversation time. 10 matches native one-on-one dialogue. Reopening does not reset the timer.",
                new AcceptableValueRange<int>(1, 1440)));
        ModSaveData.Register(PluginGuid, new ModSaveDataDefinition
        {
            Id = PluginGuid + ".conversations", CurrentVersion = 2, Migrate = ResumeStore.Migrate,
            Capture = ResumeController.CaptureSave, Restore = ResumeController.Store.Restore,
            Reset = ResumeController.Reset
        });
        new Harmony(PluginGuid).PatchAll(typeof(Plugin).Assembly);
        Logger.LogInfo($"{PluginName} {PluginVersion} loaded.");
        // Static hooks and registrations survive Silverpine destroying the bootstrap plugin host.
    }
}

[HarmonyPatch(typeof(NeuralNPC), "TriggerMultiDialog")]
internal static class ResumeGroupPatch
{
    [HarmonyPriority(Priority.Last)]
    private static bool Prefix(string initialPlayerMessage, NeuralNPC initialSpeaker, List<NeuralNPC> participants, bool __runOriginal)
    {
        if (!__runOriginal) return true;
        if (ResumeController.TryResume(initialPlayerMessage, initialSpeaker, participants)) return false;
        ResumeController.Forget(participants);
        return true;
    }
}

[HarmonyPatch(typeof(NeuralNPC), "TriggerDialog")]
internal static class SingleConversationPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(NeuralNPC __instance, bool __runOriginal)
    {
        if (__runOriginal) ResumeController.Forget(__instance);
    }
}

[HarmonyPatch(typeof(NeuralNPC), "DisplayMultiDialogText")]
internal static class DisplayGroupPatch
{
    // Silverpine rewrites the text argument with display markup inside the method.
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(string text, out string __state) => __state = text;

    private static void Postfix(NeuralNPC speaker, NeuralNPC nextSpeaker, string __state, bool __runOriginal)
    {
        if (!__runOriginal) { ResumeController.ClearDisplay(); return; }
        try { ResumeController.RememberDisplay(speaker, nextSpeaker, __state); }
        catch (Exception ex) { ResumeController.ClearDisplay(); Plugin.Log.LogWarning("Could not track displayed group turn: " + ex); }
    }
}

[HarmonyPatch(typeof(DialogBox), nameof(DialogBox.StopContinueOnlyMode))]
internal static class InterruptedGroupPatch
{
    private static void Postfix(bool __runOriginal) { if (__runOriginal) ResumeController.Interrupt(); }
}

// Clear the displayed-turn candidate before any async next-speaker selection or generation.
// Closing during a failed/pending request must never replay the preceding successful response.
[HarmonyPatch]
internal static class PendingTurnPatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(NeuralNPC), "OnMultiInputCallback");
        yield return AccessTools.Method(typeof(NeuralNPC), "GenerateMultiDialog");
    }
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(bool __runOriginal) { if (__runOriginal) ResumeController.ClearDisplay(); }
}

[HarmonyPatch(typeof(DialogBox), nameof(DialogBox.EndDialog))]
internal static class RememberClosedGroupPatch
{
    [HarmonyPriority(Priority.First)]
    [HarmonyBefore("salt.silverpine.conversationobserver")]
    private static void Prefix(DialogBox __instance, out ResumeRecord? __state) =>
        __state = ResumeController.CaptureClosing(__instance);

    private static void Postfix(DialogBox __instance, ResumeRecord? __state, bool __runOriginal)
    {
        if (__runOriginal && !__instance.isOpen && __state != null)
            try { ResumeController.Store.Remember(__state); }
            catch (Exception ex) { Plugin.Log.LogWarning("Could not store closed group: " + ex); }
    }
}

[HarmonyPatch(typeof(DialogBox), nameof(DialogBox.CloseBox))]
internal static class ClosedBoxPatch
{
    private static void Postfix(bool __runOriginal) { if (__runOriginal) ResumeController.ClearDisplay(); }
}
