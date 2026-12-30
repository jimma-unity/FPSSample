using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

public enum GameResult : byte
{
    None = 0,
    Defeat,
    Tie,
    Victory
}

public enum PlayerAction : byte
{
    None = 0,
    ChangeCharacter
}

public static class PlayerStateEnumExtensions
{
    public static string ToConstantString(this GameResult result) => result switch
    {
        GameResult.None => "",
        GameResult.Defeat => "DEFEAT",
        GameResult.Tie => "TIE",
        GameResult.Victory => "VICTORY",
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, null)
    };
    
    public static string ToConstantString(this PlayerAction action) => action switch
    {
        PlayerAction.None => "",
        PlayerAction.ChangeCharacter => "Press H to change character",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null)
    };
}

[Serializable]
public struct PlayerStateData : IComponentData, IReplicatedComponent
{
    public int playerId;
    public FixedString64Bytes playerName;
    public int teamIndex;   
    public int score;
    public Entity controlledEntity;
    public bool gameModeSystemInitialized;

    // These are only sync'hed to owning client
    public bool displayScoreBoard;
    public bool displayGameScore;
    public bool displayGameResult;
    public GameResult gameResult;

    public bool displayGoal;
    public float3 goalPosition;
    public uint goalDefendersColor;
    public uint goalAttackersColor;
    public uint goalAttackers;
    public uint goalDefenders;
    public FixedString64Bytes goalString;
    public PlayerAction playerAction;
    public float goalCompletion;

    // Non synchronized
    public bool enableCharacterSwitch;
    
    public static IReplicatedComponentSerializerFactory CreateSerializerFactory()
    {
        return new ReplicatedComponentSerializerFactory<PlayerStateData>();
    }    
    
    public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
    {
        writer.WriteInt32("playerId", playerId);
        writer.WriteString("playerName", playerName);
        writer.WriteInt32("teamIndex", teamIndex);
        writer.WriteInt32("score", score);
        context.refSerializer.SerializeReference(ref writer, "controlledEntity", controlledEntity);

        writer.SetFieldSection(NetworkWriter.FieldSectionType.OnlyPredicting);
        writer.WriteBoolean("displayScoreBoard", displayScoreBoard);
        writer.WriteBoolean("displayGameScore", displayGameScore);
        writer.WriteBoolean("displayGameResult", displayGameResult);
        writer.WriteByte("gameResult", (byte)gameResult);

        writer.WriteBoolean("displayGoal", displayGoal);
        writer.WriteVector3Q("goalPosition", goalPosition, 2);
        writer.WriteUInt32("goalDefendersColor", goalDefendersColor);
        writer.WriteUInt32("goalAttackersColor", goalAttackersColor);
        writer.WriteUInt32("goalAtackers", goalAttackers);
        writer.WriteUInt32("goalDefenders", goalDefenders);
        writer.WriteString("goalString", goalString);
        writer.WriteByte("actionString", (byte)playerAction);
        writer.WriteFloatQ("goalCompletion", goalCompletion, 2);
        writer.ClearFieldSection();
    }

    public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
    {
        playerId = reader.ReadInt32();
        playerName = reader.ReadFixedString64();
        teamIndex = reader.ReadInt32();
        score = reader.ReadInt32();
        context.refSerializer.DeserializeReference(ref reader, ref controlledEntity);

        displayScoreBoard = reader.ReadBoolean();
        displayGameScore = reader.ReadBoolean();
        displayGameResult = reader.ReadBoolean();
        gameResult = (GameResult)reader.ReadByte();

        displayGoal = reader.ReadBoolean();
        goalPosition = reader.ReadVector3Q();
        goalDefendersColor = reader.ReadUInt32();
        goalAttackersColor = reader.ReadUInt32();
        goalAttackers = reader.ReadUInt32();
        goalDefenders = reader.ReadUInt32();
        goalString = reader.ReadFixedString64();
        playerAction = (PlayerAction)reader.ReadByte();
        goalCompletion = reader.ReadFloatQ();
    }
}
