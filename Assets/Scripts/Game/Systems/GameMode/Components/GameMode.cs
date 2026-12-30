using System;
using Unity.Collections;
using Unity.Entities;

// TODO (petera) Rename this to GameModeState or something even better

// This is data is replicated to the clients about the 'global' state of
// the game mode, scores etc.

[Serializable]
public struct GameModeData : IComponentData, IReplicatedComponent
{
    public int gameTimerSeconds;
    public FixedString64Bytes gameTimerMessage;
    public FixedString64Bytes teamName0;
    public FixedString64Bytes teamName1;
    public int teamScore0;
    public int teamScore1;
    
    public static IReplicatedComponentSerializerFactory CreateSerializerFactory()
    {
        return new ReplicatedComponentSerializerFactory<GameModeData>();
    }    
    
    public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
    {
        writer.WriteInt32("gameTimerSeconds", gameTimerSeconds);
        writer.WriteString("gameTimerMessage", gameTimerMessage);

        writer.WriteString("teamName0", teamName0);
        writer.WriteString("teamName1", teamName1);
        writer.WriteInt32("teamScore0", teamScore0);
        writer.WriteInt32("teamScore1", teamScore1);
    }

    public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
    {
        gameTimerSeconds = reader.ReadInt32();
        gameTimerMessage = reader.ReadFixedString64();

        teamName0 = reader.ReadFixedString64();
        teamName1 = reader.ReadFixedString64();
        teamScore0 = reader.ReadInt32();
        teamScore1 = reader.ReadInt32();
    }
}
