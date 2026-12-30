using Unity.Entities;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[CreateAssetMenu(fileName = "GameModeEntityFactory", menuName = "FPS Sample/GameMode/GameModeEntityFactory")]
public class GameModeEntityFactory : ReplicatedEntityFactory
{
    public override Entity Create(EntityManager entityManager, BundledResourceManager resourceManager, 
        GameWorld world)
    {
        var entity = entityManager.CreateEntity(typeof(ReplicatedEntityData), typeof(GameModeData));
        entityManager.SetComponentData(entity, new ReplicatedEntityData(guid));
        return entity;
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(GameModeEntityFactory))]
public class GameModeEntityFactoryEditor : ReplicatedEntityFactoryEditor<GameModeEntityFactory>
{
}
#endif
