using Unity.Entities;


public struct PlayerCharacterControl : IComponentData
{
    // -1 means not set
    public int characterType; 
    public int requestedCharacterType;
}

[DisableAutoCreation]
public partial class PlayerCharacterControlSystem : SystemBase
{
    public PlayerCharacterControlSystem(GameWorld gameWorld)
    {}

    protected override void OnUpdate()
    {
        foreach (var playerC in
                 SystemAPI.Query<RefRO<PlayerStateData>>()
                     .WithAll<PlayerCharacterControl>())
        {
            ref readonly var player = ref playerC.ValueRO;
            var controlledEntity = player.controlledEntity;

            if (controlledEntity == Entity.Null || !EntityManager.HasComponent<CharacterData>(controlledEntity))
                continue;

            ref var character = ref SystemAPI.GetComponentRW<CharacterData>(controlledEntity).ValueRW;

            // Update character team
            character.teamId = player.teamIndex;

            // Update hit collision
            if (SystemAPI.HasComponent<HitCollisionOwnerData>(controlledEntity))
                SystemAPI.GetComponentRW<HitCollisionOwnerData>(controlledEntity).ValueRW.colliderFlags = 1U << character.teamId;

            character.characterName = player.playerName;
        }
    }
}

