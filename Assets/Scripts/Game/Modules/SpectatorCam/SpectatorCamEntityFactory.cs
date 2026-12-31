using Unity.Entities;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[CreateAssetMenu(fileName = "SpectatorCamEntityFactory", menuName = "FPS Sample/SpectatorCam/SpectatorCamEntityFactory")]
public class SpectatorCamEntityFactory : ReplicatedEntityFactory
{
    public override Entity Create(EntityManager entityManager, BundledResourceManager resourceManager, 
        GameWorld world)
    {
        var entity = entityManager.CreateEntity(typeof(ReplicatedEntityData), typeof(SpectatorCamData), 
            typeof(UserCommandComponentData));
        entityManager.SetComponentData(entity, new ReplicatedEntityData(guid));
        return entity;
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(SpectatorCamEntityFactory))]
public class SpectatorCamEntityFactoryEditor : ReplicatedEntityFactoryEditor<SpectatorCamEntityFactory>
{
}
#endif
