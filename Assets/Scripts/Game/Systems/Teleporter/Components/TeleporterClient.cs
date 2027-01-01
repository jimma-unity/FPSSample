using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public struct TeleporterClientData : IComponentData
{
    public UnityObjectRef<SpatialEffectTypeDefinition> effect;
    public float3 effectPosition;
    public quaternion effectRotation;
    public TickEventHandler effectEvent;
}

[DisallowMultipleComponent]
[ClientOnlyComponent]
public class TeleporterClient : MonoBehaviour, IEntitySetup
{
    public SpatialEffectTypeDefinition effect;
    public Transform effectTransform;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        // Portals don't move, so neither does the effect
        if (effect != null)
            entityManager.AddComponentData(entity, new TeleporterClientData
            {
                effect = effect,
                effectPosition = effectTransform.position,
                effectRotation = effectTransform.rotation,
                effectEvent = new TickEventHandler(0.5f),
            });
    }
}


