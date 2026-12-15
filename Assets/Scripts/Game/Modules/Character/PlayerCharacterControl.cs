using UnityEngine;
using Unity.Entities;


public class PlayerCharacterControl : MonoBehaviour 
{
    public int characterType = -1; 
    public int requestedCharacterType = -1;
}

[DisableAutoCreation]
public partial class PlayerCharacterControlSystem : SystemBase
{
    public PlayerCharacterControlSystem(GameWorld gameWorld)
    {}

    protected override void OnUpdate()
    {
        foreach (var playerC in
                 SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<PlayerState>>()
                     .WithAll<PlayerCharacterControl>())
        {
            var player = playerC.Value;
            var controlledEntity = player.controlledEntity;

            if (controlledEntity == Entity.Null || !EntityManager.HasComponent<Character>(controlledEntity))
                continue;

            var character = EntityManager.GetComponentObject<Character>(controlledEntity);

            // Update character team
            character.teamId = player.teamIndex;

            // Update hit collision
            if (SystemAPI.HasComponent<HitCollisionOwnerData>(controlledEntity))
                SystemAPI.GetComponentRW<HitCollisionOwnerData>(controlledEntity).ValueRW.colliderFlags = 1U << character.teamId;

            character.characterName = player.playerName;
        }
    }
}

