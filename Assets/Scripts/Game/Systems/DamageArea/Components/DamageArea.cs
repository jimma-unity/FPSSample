using Unity.Entities;
using UnityEngine;

public struct DamageAreaData : IComponentData
{
    public bool instantKill;
    public float hitsPerSecond;
    public float damagePerHit;
}

// Added and removed by the trigger of the damage area
[InternalBufferCapacity(4)]
public struct DamageAreaCharacterElement : IBufferElementData
{
    public Entity hitCollisionOwner;
    public int nextDamageTick;
}

[ServerOnlyComponent]
[RequireComponent(typeof(BoxCollider))]
public class DamageArea : MonoBehaviour, IEntitySetup
{
    public bool instantKill = false;
    public float hitsPerSecond = 3;
    public float damagePerHit = 25;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new DamageAreaData
        {
            instantKill = instantKill,
            hitsPerSecond = hitsPerSecond,
            damagePerHit = damagePerHit,
        });
        entityManager.AddBuffer<DamageAreaCharacterElement>(entity);
    }

    private void Awake()
    {
        gameObject.layer = LayerMask.NameToLayer("damagearea");
    }

    void OnTriggerEnter(Collider c)
    {
        if (c.TryGetComponent<HitCollision>(out var hitCollision) && TryGetCharactersInside(out var charactersInside))
            charactersInside.Add(new DamageAreaCharacterElement { hitCollisionOwner = hitCollision.owner, nextDamageTick = 0 });
    }

    void OnTriggerExit(Collider c)
    {
        if (!c.TryGetComponent<HitCollision>(out var hitCollision) || !TryGetCharactersInside(out var charactersInside))
            return;

        for (var i = 0; i < charactersInside.Length; i++)
        {
            if (charactersInside[i].hitCollisionOwner == hitCollision.owner)
            {
                charactersInside.RemoveAtSwapBack(i);
                break;
            }
        }
    }

    bool TryGetCharactersInside(out DynamicBuffer<DamageAreaCharacterElement> charactersInside)
    {
        charactersInside = default;
        if (!TryGetComponent<GameObjectEntity>(out var gameObjectEntity))
            return false;

        var entity = gameObjectEntity.Entity;
        var entityManager = gameObjectEntity.EntityManager;
        if (!entityManager.HasBuffer<DamageAreaCharacterElement>(entity))
            return false;

        charactersInside = entityManager.GetBuffer<DamageAreaCharacterElement>(entity);
        return true;
    }

#if UNITY_EDITOR
    void OnDrawGizmosSelected()
    {
        var c = GetComponent<BoxCollider>();
        Gizmos.matrix = transform.localToWorldMatrix;
        if (gameObject == UnityEditor.Selection.activeGameObject)
        {
            // If we are directly selected (and not just our parent is selected)
            // draw with negative size to get an 'inside out' cube we can see from the inside
            Gizmos.color = new Color(1.0f, 1.0f, 0.5f, 0.8f);
            Gizmos.DrawCube(c.center, -c.size);
        }
        Gizmos.color = new Color(1.0f, 0.5f, 0.5f, 0.3f);
        Gizmos.DrawCube(c.center, c.size);
    }
#endif
}
