using Unity.Entities;
using UnityEngine;

[RequireComponent(typeof(GameObjectEntity))]
[DisallowMultipleComponent]
public class Character : MonoBehaviour, IEntitySetup
{
    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new CharacterData { teamId = -1, eyeHeight = 1.8f });
        entityManager.AddComponentData(entity, new CharacterGroundData());
        entityManager.AddComponentData(entity, new CharacterTeleportData());
        entityManager.AddComponentData(entity, new CharacterMoveQuery());
        entityManager.AddBuffer<CharacterPresentationElement>(entity);
        entityManager.AddComponentData(entity, new CharacterPredictedData());
        entityManager.AddComponentData(entity, new CharacterReplicatedData());
        entityManager.AddComponentData(entity, new CharacterInterpolatedData());
        entityManager.AddComponentData(entity, new HealthStateData());
        entityManager.AddComponentData(entity, new DamageHistoryData());
        entityManager.AddComponentData(entity, new RagdollStateData());
        entityManager.AddComponentData(entity, new UserCommandComponentData());
    }
}
