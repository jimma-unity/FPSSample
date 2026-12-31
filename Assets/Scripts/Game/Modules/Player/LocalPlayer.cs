using Unity.Entities;



// Component specifies that entity is on server or is predicted
public struct ServerEntity : IComponentData    // TODO (mogensh) move to ReplicatedModule rename to something relevant (as it is now tied to replicated entity predictiongPlayer) 
{
    public int foo;
}

// On the entity of the local player
public struct LocalPlayerData : IComponentData
{
    public int playerId;
    public Entity playerEntity;    // Has the PlayerStateData of this player. Null until it has been replicated
    public Entity controlledEntity;

    // Returns false if the player state has not been replicated yet or has been despawned 
    public bool TryGetPlayerState(EntityManager entityManager, out PlayerStateData playerState)
    {
        if (!entityManager.HasComponent<PlayerStateData>(playerEntity))
        {
            playerState = default;
            return false;
        }

        playerState = entityManager.GetComponentData<PlayerStateData>(playerEntity);
        return true;
    }
}

// The part of the local player that systems don't use: its commands and the connection they are sent on
public class LocalPlayer
{
    public Entity entity;    // Has LocalPlayerData. Null for thin clients
    public NetworkClient networkClient;

    public UserCommand command = UserCommand.defaultCommand;     
    public TickStateDenseBuffer<UserCommand> commandBuffer = new TickStateDenseBuffer<UserCommand>(NetworkConfig.commandClientBufferSize); 

    public float m_debugMoveDuration;
    public float m_debugMovePhaseDuration;
    public float m_debugMoveTurnSpeed;
    public float m_debugMoveMag;

    public LocalPlayer(NetworkClient networkClient)
    {
        this.networkClient = networkClient;
        command.lookPitch = 90;
    }

    // Returns false if the player state has not been replicated yet or has been despawned 
    public bool TryGetPlayerState(EntityManager entityManager, out PlayerStateData playerState)
    {
        return entityManager.GetComponentData<LocalPlayerData>(entity).TryGetPlayerState(entityManager, out playerState);
    }
}

