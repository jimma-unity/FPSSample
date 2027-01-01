using Unity.Collections;
using UnityEngine;
using Unity.Entities;
using UnityEditor;
using UnityEngine.Profiling;

public struct DestructiblePropData : IComponentData
{
	public float health;
}

public class DestructibleProp : MonoBehaviour, IEntitySetup
{
	public float health = 10;    // At the start. The current health is in DestructiblePropData

	public Vector3 splashDamageOffset;
	public SplashDamageSettings splashDamage;
	
	public GameObject[] collision;

	public void SetupEntity(EntityManager entityManager, Entity entity)
	{
		entityManager.AddComponentData(entity, new DestructiblePropData { health = health });
	}

#if UNITY_EDITOR
	void OnDrawGizmos()
	{
		if (Selection.activeGameObject != gameObject)
			return;
		
		if (splashDamage.radius > 0)
		{
			Gizmos.color = Color.red;
			Gizmos.DrawWireSphere(transform.position + splashDamageOffset,splashDamage.radius);
			Gizmos.color = Color.yellow;
			Gizmos.DrawWireSphere(transform.position + splashDamageOffset,splashDamage.falloffStartRadius);
		}
	}
#endif
}

[DisableAutoCreation]
public partial class UpdateDestructableProps : BaseComponentSystem
{
	public UpdateDestructableProps(GameWorld world) : base(world)
	{
	}

	protected override void OnUpdate()
	{
		var ecb = new EntityCommandBuffer(Allocator.TempJob);

		// SetActive on collision objects can create/destroy GameObjectEntity entities, so iterate a copy
		var query = SystemAPI.QueryBuilder()
			.WithAll<HitCollisionOwnerData, DestructablePropReplicatedData, DestructiblePropData, ManagedRef<DestructibleProp>>().Build();
		var entityArray = query.ToEntityArray(Allocator.Temp);

		for (int i = 0; i < entityArray.Length; i++)
		{
			var entity = entityArray[i];
			var propData = EntityManager.GetComponentData<DestructiblePropData>(entity);

			if (propData.health <= 0)
				continue;

			var damageBuffer = EntityManager.GetBuffer<DamageEvent>(entity);

			if (damageBuffer.Length == 0)
				continue;

			var instigator = Entity.Null;
			for(int j=0;j<damageBuffer.Length;j++)
			{
				var damageEvent = damageBuffer[j];
				propData.health -= damageEvent.damage;

				if (damageEvent.instigator != Entity.Null)
					instigator = damageEvent.instigator;

				if (propData.health < 0)
					break;
			}
			damageBuffer.Clear();
			EntityManager.SetComponentData(entity, propData);

			if (propData.health <= 0)
			{
				var prop = EntityManager.GetComponentData<ManagedRef<DestructibleProp>>(entity).Value.Value;

				var hitCollOwner = EntityManager.GetComponentData<HitCollisionOwnerData>(entity);
				hitCollOwner.collisionEnabled = 0;
				EntityManager.SetComponentData(entity, hitCollOwner);

				foreach (var gameObject in prop.collision)
				{
					gameObject.SetActive(false);
				}

				var replicatedState = EntityManager.GetComponentData<DestructablePropReplicatedData>(entity);
				replicatedState.destroyedTick = m_world.worldTime.tick;

				// Create splash damage
				if (prop.splashDamage.radius > 0)
				{
					var collisionMask = ~0;
					if (instigator != Entity.Null && EntityManager.HasComponent<CharacterData>(instigator))
					{
						var character = EntityManager.GetComponentData<CharacterData>(instigator);
						collisionMask = ~(1 << character.teamId);
					}

					var splashCenter = prop.transform.position + prop.splashDamageOffset;
					SplashDamageRequest.Create(ecb, m_world.worldTime.tick, instigator, splashCenter,
						collisionMask, prop.splashDamage);
				}

				EntityManager.SetComponentData(entity, replicatedState);
			}
		}

		entityArray.Dispose();
		ecb.Playback(EntityManager);
		ecb.Dispose();
	}
}