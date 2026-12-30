using System;
using Unity.Burst;
using Unity.Collections;
using UnityEngine;
using Unity.Entities;
using Unity.Mathematics;
using Random = System.Random;

[RequireComponent(typeof(GameObjectEntity))]
public class DestructiblePropPresentation : MonoBehaviour, IEntitySetup
{
    [Serializable]
    public class ShatterSettings
    {
        public Rigidbody[] rigidBodies;
        public float explosionForce = 10f;
        public float explosionRadius = 3;
        public float upwardsModifier = 0.5f;
        public ForceMode mode = ForceMode.Force;
        public Transform center;
        public float centerRnd = 0.3f;
    }

    public GameObject geometryRoot;
    public SpatialEffectTypeDefinition destructionEffect;
    public Transform destructionEffectTransform;
    public float triggerEffectTimeThreshold = 5.0f;
    public ShatterSettings shatterSettings;
    public GameObject[] collision;
    
    [NonSerialized] public bool triggered;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new DestructablePropReplicatedData());

        // TODO (mogensh) we can't setup entity references from prefabs, so we hardcode hitcollision ref to hitcollisionowner here
        // Checks the MonoBehaviour, because HitCollisionOwner may add its data to the entity after this
        if (TryGetComponent<HitCollisionOwner>(out _))
        {
            foreach (var coll in collision)
            {
                var hitColl = coll.GetComponent<HitCollision>();
                if (hitColl != null)
                    hitColl.owner = entity;
            }        
        }
    }
}

[DisableAutoCreation]
public partial class DestructiblePropSystemClient : BaseComponentSystem
{
    public DestructiblePropSystemClient(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        // SetActive on collision/shatter objects can create/destroy GameObjectEntity entities, so iterate copies
        var query = SystemAPI.QueryBuilder()
            .WithAll<DestructablePropReplicatedData, DestructiblePropPresentation>().Build();
        var entityArray = query.ToEntityArray(Allocator.Temp);
        var replicatedDataArray = query.ToComponentDataArray<DestructablePropReplicatedData>(Allocator.Temp);

        for (var i = 0; i < entityArray.Length; i++)
        {
            var presentation = EntityManager.GetComponentObject<DestructiblePropPresentation>(entityArray[i]);

            if (presentation.triggered)
                continue;

            var replicatedState = replicatedDataArray[i];
            if (replicatedState.destroyedTick == 0)
                continue;

            foreach (var renderer in presentation.geometryRoot.GetComponentsInChildren<Renderer>())
                renderer.enabled = false;

            presentation.triggered = true;

            foreach (var gameObject in presentation.collision)
            {
                gameObject.SetActive(false);
            }

            // Trigger effect if it just happened (otherwise late joiner will se effect when connecting)
            var time  = m_world.worldTime;
            if (time.DurationSinceTick(replicatedState.destroyedTick) < presentation.triggerEffectTimeThreshold)
            {
                for (var j = 0; j < presentation.shatterSettings.rigidBodies.Length; j++)
                {
                    var center = presentation.shatterSettings.center.position;
                    center.x += UnityEngine.Random.Range(-presentation.shatterSettings.centerRnd, presentation.shatterSettings.centerRnd);
                    center.y += UnityEngine.Random.Range(-presentation.shatterSettings.centerRnd, presentation.shatterSettings.centerRnd);
                    center.z += UnityEngine.Random.Range(-presentation.shatterSettings.centerRnd, presentation.shatterSettings.centerRnd);

                    var rigidBody = presentation.shatterSettings.rigidBodies[j];
                    rigidBody.gameObject.SetActive(true);
                    rigidBody.AddExplosionForce(presentation.shatterSettings.explosionForce, center,
                        presentation.shatterSettings.explosionRadius, presentation.shatterSettings.upwardsModifier, presentation.shatterSettings.mode);
                }

                if (presentation.destructionEffect != null)
                {
                    World.GetExistingSystemManaged<HandleSpatialEffectRequests>().Request(presentation.destructionEffect,
                        presentation.destructionEffectTransform.position, presentation.destructionEffectTransform.rotation);
                }
            }
        }

        entityArray.Dispose();
        replicatedDataArray.Dispose();
    }

}