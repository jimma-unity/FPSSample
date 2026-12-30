using Unity.Collections;
using Unity.Entities;
using UnityEngine;

public class PlayerModuleServer
{
    public PlayerModuleServer(GameWorld gameWorld, BundledResourceManager resourceSystem)
    {
        m_settings = Resources.Load<PlayerModuleSettings>("PlayerModuleSettings");
        m_resourceSystem = resourceSystem;

        m_world = gameWorld;
    }

    public void Shutdown()
    {
        Resources.UnloadAsset(m_settings);
    }

    public Entity CreatePlayer(GameWorld world, int playerId, string playerName, bool isReady)
    {
        var entityManager = m_world.GetEntityManager();
        var entity = m_resourceSystem.CreateEntity(m_settings.playerStateFactory);
        
        var playerState = entityManager.GetComponentData<PlayerStateData>(entity);
        playerState.playerId = playerId;
        playerState.playerName.CopyFromTruncated(playerName);
        entityManager.SetComponentData(entity, playerState);

        // Mark the playerstate as 'owned' by ourselves so we can reduce amount of
        // data replicated out from server
        var re = entityManager.GetComponentData<ReplicatedEntityData>(entity);
        re.predictingPlayerId = playerId;
        entityManager.SetComponentData(entity,re);
            
        return entity;
    }

    public void CleanupPlayer(Entity player)
    {
        m_world.RequestDespawn(player);
    }

    readonly GameWorld m_world;
    readonly BundledResourceManager m_resourceSystem;
    readonly PlayerModuleSettings m_settings;
}
