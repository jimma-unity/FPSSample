using Unity.Entities;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[CreateAssetMenu(fileName = "PlayerStateEntityFactory", menuName = "FPS Sample/Player/PlayerStateEntityFactory")]
public class PlayerStateEntityFactory : ReplicatedEntityFactory
{
    public override Entity Create(EntityManager entityManager, BundledResourceManager resourceManager, 
        GameWorld world)
    {
        var entity = entityManager.CreateEntity(typeof(ReplicatedEntityData), typeof(PlayerStateData), 
            typeof(PlayerCharacterControl));
        entityManager.SetComponentData(entity, new ReplicatedEntityData(guid));
        entityManager.SetComponentData(entity, new PlayerCharacterControl
        {
            characterType = -1,
            requestedCharacterType = -1
        });
        return entity;
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(PlayerStateEntityFactory))]
public class PlayerStateEntityFactoryEditor : ReplicatedEntityFactoryEditor<PlayerStateEntityFactory>
{
}
#endif
