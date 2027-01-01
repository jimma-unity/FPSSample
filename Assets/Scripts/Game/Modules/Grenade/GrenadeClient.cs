using Unity.Entities;
using UnityEngine;

public struct GrenadeClientData : IComponentData
{
    public bool exploded;
    public int bounceTick;
}

public class GrenadeClient : MonoBehaviour, IEntitySetup
{
    public GameObject geometry;
    public SpatialEffectTypeDefinition explodeEffect;
    public SoundDef bounceSound;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new GrenadeClientData());
    }
}
