using Unity.Collections;
using UnityEngine;
using Unity.Entities;
using UnityEditor;
using UnityEngine.Profiling;

public class DestructibleProp : MonoBehaviour
{
	public float health = 10;

	public Vector3 splashDamageOffset;
	public SplashDamageSettings splashDamage;
	
	public GameObject[] collision;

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
			.WithAll<HitCollisionOwnerData, DestructablePropReplicatedData, DestructibleProp>().Build();
		var entityArray = query.ToEntityArray(Allocator.Temp);

		for (int i = 0; i < entityArray.Length; i++)
		{
			var entity = entityArray[i];
			var prop = EntityManager.GetComponentObject<DestructibleProp>(entity);

			if (prop.health <= 0)
				continue;

			var damageBuffer = EntityManager.GetBuffer<DamageEvent>(entity);

			if (damageBuffer.Length == 0)
				continue;

			var instigator = Entity.Null;
			for(int j=0;j<damageBuffer.Length;j++)
			{
				var damageEvent = damageBuffer[j];
				prop.health -= damageEvent.damage;

				if (damageEvent.instigator != Entity.Null)
					instigator = damageEvent.instigator;

				if (prop.health < 0)
					break;
			}
			damageBuffer.Clear();

			if (prop.health <= 0)
			{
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