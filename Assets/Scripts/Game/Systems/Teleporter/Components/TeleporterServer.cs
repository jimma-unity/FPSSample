using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public struct TeleporterServerData : IComponentData
{
    public Entity characterInside;    // Set by the trigger, cleared by the system
    public float3 exitPosition;
    public quaternion exitRotation;
}

[DisallowMultipleComponent]
[ServerOnlyComponent]
public class TeleporterServer : MonoBehaviour, IEntitySetup
{
    public TeleporterServer targetTeleporter;
    public Vector3 spawnPosition;
    public SpatialEffectTypeDefinition effect;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        // Portals don't move, so the exit only has to be calculated once
        if (targetTeleporter != null)
            entityManager.AddComponentData(entity, new TeleporterServerData
            {
                exitPosition = targetTeleporter.GetSpawnPositionWorld(),
                exitRotation = targetTeleporter.GetSpawnRotationWorld(),
            });
    }

    void OnTriggerStay(Collider c)
    {
        if (!c.TryGetComponent<HitCollision>(out var hitCollision) || !TryGetComponent<GameObjectEntity>(out var gameObjectEntity))
            return;

        var entity = gameObjectEntity.Entity;
        var entityManager = gameObjectEntity.EntityManager;
        if (!entityManager.HasComponent<TeleporterServerData>(entity))
            return;

        // System is responsible for removing characters
        var teleporter = entityManager.GetComponentData<TeleporterServerData>(entity);
        if (teleporter.characterInside != Entity.Null)
            return;

        teleporter.characterInside = hitCollision.owner;
        entityManager.SetComponentData(entity, teleporter);
    }

    public Vector3 GetSpawnPositionWorld()
    {
        return transform.TransformPoint(spawnPosition);
    }

    public Quaternion GetSpawnRotationWorld()
    {
        var q = Quaternion.identity;
        q.SetLookRotation(transform.TransformDirection(spawnPosition.normalized));
        return q;
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        Gizmos.DrawCube(transform.TransformPoint(spawnPosition) + Vector3.up * 0.10f, Vector3.one * 0.2f);
    }
#endif
}
