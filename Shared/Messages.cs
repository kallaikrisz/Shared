using System.Text.Json.Serialization;

namespace Shared;

// Üzenettípusok (kliens–szerver protokoll)
public static class MsgTypes
{
    public const string Join = "Join";
    public const string Welcome = "Welcome";
    public const string StartGame = "StartGame";
    public const string Hit = "Hit";
    public const string Stand = "Stand";
    public const string GameState = "GameState";
    public const string Error = "Error";
}

// Alap üzenet – minden üzenet tartalmaz egy "type" mezőt
public record MessageBase([property: JsonPropertyName("type")] string Type);

// -------- Kliens → Szerver üzenetek --------
public record JoinMessage(string name) : MessageBase(MsgTypes.Join);
public record StartGameMessage(string playerId) : MessageBase(MsgTypes.StartGame);
public record HitMessage(string playerId) : MessageBase(MsgTypes.Hit);
public record StandMessage(string playerId) : MessageBase(MsgTypes.Stand);

// -------- Szerver → Kliens üzenetek --------
public record WelcomeMessage(string playerId) : MessageBase(MsgTypes.Welcome);
public record ErrorMessage(string reason) : MessageBase(MsgTypes.Error);
public record GameStateMessage(GameStateDto state) : MessageBase(MsgTypes.GameState);
