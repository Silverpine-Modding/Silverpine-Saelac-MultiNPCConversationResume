using MultiNPCConversationResume;

// The game's bundled Harmony targets Unity/Mono and cannot initialize on .NET 9.
// Controller tests need only its reflection helpers; hook signatures are checked
// separately against the installed binary with Cecil.
namespace HarmonyLib
{
    internal static class AccessTools
    {
        private const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
        internal static System.Reflection.FieldInfo Field(Type type, string name) => type.GetField(name, Flags)!;
        internal static System.Reflection.MethodInfo Method(Type type, string name) => type.GetMethod(name, Flags)!;
        internal static System.Reflection.PropertyInfo? Property(Type type, string name) => type.GetProperty(name, Flags);
        internal static Type? TypeByName(string name) => typeof(AccessTools).Assembly.GetType(name);
    }
}

namespace MultiNPCConversationResume
{
    internal static class Plugin
    {
        internal static Setting<bool> Enabled = new() { Value = true };
        internal static Setting<int> ResumeWindowTurns = new() { Value = 10 };
        internal static LogStub Log = new();
    }
    internal sealed class Setting<T> { internal T Value = default!; }
    internal sealed class LogStub
    {
        internal List<string> Warnings = new();
        internal void LogDebug(string message) { }
        internal void LogWarning(string message) => Warnings.Add(message);
    }
}

namespace UnityEngine
{
    public class Sprite { }
    public class GameObject { }
    public class Transform { }
    public struct Vector2Int { }
    public static class Resources
    {
        public static T Load<T>(string path) where T : new() => new();
        public static T[] LoadAll<T>(string path) where T : new() => new[] { new T() };
    }
}

public enum Direction { Down, Left, Up }
public enum NPCName { Alice = 1, Bob, Cara, Dan, Eve }
public enum SpeakerType { Player, NPC, System, TemporarySystem, BecomePermanentSystemOnClear, NewDialogMarker }
public enum Language { English, Spanish = 4 }
public interface IHappeningRoutineArgument { bool TryGetHappeningString(out string s); }
public class NPCRoutineExecutor : IHappeningRoutineArgument
{
    public NPCRoutineExecutor currentRoutine => this;
    public bool HasEvent;
    public T? GetRoutineArgument<T>() where T : class => this as T;
    public bool TryGetHappeningString(out string s) { s = "Event"; return HasEvent; }
}
public class EntityMover
{
    public Direction currentVisualDirection = Direction.Down;
    public void TurnTowards(UnityEngine.Vector2Int position) => currentVisualDirection = Direction.Up;
    public void HandleDirectionalSprite(Direction direction) => currentVisualDirection = direction;
}
public static class TransformExtensions
{
    public static UnityEngine.Vector2Int GetVector2IntPosition(this UnityEngine.Transform transform) => new();
}
public class Player
{
    public static Player Instance = new();
    public string playerName = "Player";
    public UnityEngine.Sprite? currentExpression;
    public EntityMover entityMover = new();
    public UnityEngine.Transform transform = new();
}
public class WorldInfoManager { public static WorldInfoManager Instance = new(); public int TotalTurnCount = 100; }
public class SettingsUI
{
    public static SettingsUI Instance = new();
    public Language Language;
    public Language GetDialogLanguage() => Language;
}
public class DialogBox
{
    public static DialogBox Instance = new();
    private bool isNPCDIalog = true;
    public bool isOpen = true, endDialogQueued, isAnimatingText;
    public string Label = "Talk";
    public bool AllowEnd = true;
    public bool IsEndDialogAllowed(NeuralNPC npc) => AllowEnd;
    public void DisplayLoading(string reason, bool accessedFromInsideDialogBox) => Label = "Talk";
}
public class NeuralNPC
{
    public class DialogElement
    {
        public SpeakerType speakerType;
        public string contents = "";
        public int turnCount;
        public List<string> usedNPCActions = new();
    }
    public static Dictionary<NPCName, NeuralNPC> neuralNPCs = new();
    public static bool npcFunctionsBeingInvoked;
    public static string MakeGoldIcon(string text) => text.Replace("2 gold", "<coin>2</coin>");
    private string lastTranslation = "";
    public static NeuralNPC currentActiveDialogNeuralNPC = null!;
    public static List<NeuralNPC> initialMultiDialogParticipants = null!, multiDialogParticipants = null!;
    public NPCName npcName;
    public string Name = "";
    public bool lastDialogWasMulti = true, playerLeft;
    public List<DialogElement> dialogElements = new();
    public int relationshipLevel = 10;
    public UnityEngine.Sprite? dialogNudeSprite;
    public UnityEngine.GameObject gameObject = new();
    public UnityEngine.Transform transform = new();
    public EntityMover Mover = new();
    private int lastTalkedToPlayerTurnCount = 100, preDialogRelationshipLevel, dialogTimeBias;
    private Direction preDialogVisualDirection;
    private bool metBefore = true, debug_alwaysClear;
    private UnityEngine.Sprite? dialogSprite, currentExpression;
    private List<UnityEngine.Sprite>? expressionSprites;
    public event Action? OnBeforeDialogBegins;
    public static int DisplayCalls;
    public static NeuralNPC? DisplayedSpeaker, NextSpeaker;
    public static string DisplayedText = "";
    public static bool ThrowOnDisplay;
    public int ReleaseCalls;
    public NPCRoutineExecutor Executor = new();
    public T GetComponent<T>() where T : class => (Mover as T ?? Executor as T)!;
    public string GetFinalName() => Name;
    public bool IsCustomNPC() => true;
    public void ReleaseLargeAssets() { ReleaseCalls++; dialogSprite = null; expressionSprites = null; dialogNudeSprite = null; }
    private static void DisplayMultiDialogText(NeuralNPC speaker, NeuralNPC? nextSpeaker, string text)
    {
        if (ThrowOnDisplay) throw new InvalidOperationException("Simulated native display failure");
        DisplayCalls++; DisplayedSpeaker = speaker; NextSpeaker = nextSpeaker; DisplayedText = text;
        DialogBox.Instance.isOpen = true;
        if (nextSpeaker != null) DialogBox.Instance.Label = "Continue";
        ResumeController.RememberDisplay(speaker, nextSpeaker, text);
    }
}
public static class DialogElementListExtensions
{
    public static void MarkNewDialog(this List<NeuralNPC.DialogElement> history)
    {
        history.RemoveAll(d => d.speakerType == SpeakerType.NewDialogMarker);
        history.Add(new() { speakerType = SpeakerType.NewDialogMarker, turnCount = WorldInfoManager.Instance.TotalTurnCount });
    }
}
public class CustomContentDefinition_NPC
{
    public static Dictionary<string, CustomContentDefinition_NPC> loaded = new();
    public bool enabled = true, overrideExisting;
    public string customPlayerCharacterDefinitionName = "Art";
}
public class CustomContentDefinition_PlayerCharacter
{
    public static Dictionary<string, CustomContentDefinition_PlayerCharacter> loaded = new();
    public class Assets { public UnityEngine.Sprite dialogSprite = new(); public List<UnityEngine.Sprite> expressionSprites = new(); }
    public Assets assets = new();
    public UnityEngine.Sprite? dialogNudeSprite = new();
    public int ClaimCalls, ReleaseCalls;
    public bool ThrowOnClaim;
    public void ClaimLargeAssets(UnityEngine.GameObject owner)
    {
        ClaimCalls++;
        if (ThrowOnClaim) throw new IOException("Missing SILC archive");
    }
    public void ReleaseLargeAssets(UnityEngine.GameObject owner) => ReleaseCalls++;
}
namespace ConversationObserver
{
    internal static class ConversationObserverController { internal static bool IsPlayerAway { get; set; } }
}
