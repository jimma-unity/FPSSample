using Unity.Collections;
using Unity.Entities;
using UnityEngine;

public abstract partial class BaseComponentSystem : SystemBase
{
    protected BaseComponentSystem(GameWorld world)
    {
        m_world = world;
    }

    readonly protected GameWorld m_world;
}

public abstract partial class InitializeComponentSystem<T> : BaseComponentSystem
	where T : MonoBehaviour
{
	public struct SystemState : IComponentData {}
	EntityQuery IncomingGroup;
	
	public InitializeComponentSystem(GameWorld world) : base(world) {}

	protected override void OnCreate()
	{
		base.OnCreate();
		IncomingGroup = GetEntityQuery(typeof(T),ComponentType.Exclude<SystemState>());
	}
    
	protected override void OnUpdate()
	{
		var incomingEntityArray = IncomingGroup.ToEntityArray(Allocator.TempJob);
		var ecb = new EntityCommandBuffer(Allocator.TempJob);
		if (incomingEntityArray.Length > 0)
		{
			var incomingComponentArray = IncomingGroup.ToComponentArray<T>();
			for (var i = 0; i < incomingComponentArray.Length; i++)
			{
				var entity = incomingEntityArray[i];
				ecb.AddComponent(entity,new SystemState());

				Initialize(entity, incomingComponentArray[i]);
			}
		}
		
		ecb.Playback(EntityManager);
		ecb.Dispose();
		incomingEntityArray.Dispose();
	}

	protected abstract void Initialize(Entity entity, T component);
}

public abstract partial class InitializeComponentDataSystem<T,K> : BaseComponentSystem
	where T : unmanaged, IComponentData
	where K : unmanaged, IComponentData
{
	
	EntityQuery IncomingGroup;
	
	public InitializeComponentDataSystem(GameWorld world) : base(world) {}

	protected override void OnCreate()
	{
		base.OnCreate();
		IncomingGroup = GetEntityQuery(typeof(T),ComponentType.Exclude<K>());
	}
    
	protected override void OnUpdate()
	{
		var incomingEntityArray = IncomingGroup.ToEntityArray(Allocator.TempJob);
		var ecb = new EntityCommandBuffer(Allocator.TempJob);
		if (incomingEntityArray.Length > 0)
		{
			var incomingComponentDataArray = IncomingGroup.ToComponentDataArray<T>(Allocator.TempJob);
			for (var i = 0; i < incomingComponentDataArray.Length; i++)
			{
				var entity = incomingEntityArray[i];
				ecb.AddComponent(entity,new K());

				Initialize(entity, incomingComponentDataArray[i]);
			}
			incomingComponentDataArray.Dispose();
		}
		ecb.Playback(EntityManager);
		ecb.Dispose();
		incomingEntityArray.Dispose();
	}

	protected abstract void Initialize(Entity entity, T component);
}



public abstract partial class DeinitializeComponentDataSystem<T> : BaseComponentSystem
	where T : unmanaged, IComponentData
{
	EntityQuery OutgoingGroup;

	public DeinitializeComponentDataSystem(GameWorld world) : base(world) {}

	protected override void OnCreate()
	{
		base.OnCreate();
		OutgoingGroup = GetEntityQuery(typeof(T), typeof(DespawningEntity));
	}
    
	protected override void OnUpdate()
	{
		var outgoingComponentArray = OutgoingGroup.ToComponentDataArray<T>(Allocator.TempJob);
		var outgoingEntityArray = OutgoingGroup.ToEntityArray(Allocator.TempJob);
		for (var i = 0; i < outgoingComponentArray.Length; i++)
		{
			Deinitialize(outgoingEntityArray[i], outgoingComponentArray[i]);
		}

		outgoingComponentArray.Dispose();
		outgoingEntityArray.Dispose();
	}

	protected abstract void Deinitialize(Entity entity, T component);
}

public abstract partial class InitializeComponentGroupSystem<T,S> : BaseComponentSystem
	where T : MonoBehaviour
	where S : unmanaged, IComponentData
{
	EntityQuery IncomingGroup;

	public InitializeComponentGroupSystem(GameWorld world) : base(world) {}

	protected override void OnCreate()
	{
		base.OnCreate();
		IncomingGroup = GetEntityQuery(ManagedRefTypes.GetComponentType<T>(), ComponentType.Exclude<S>());
	}
    
	protected override void OnUpdate()
	{
		var incomingEntityArray = IncomingGroup.ToEntityArray(Allocator.TempJob);
		var ecb = new EntityCommandBuffer(Allocator.TempJob);
		if (incomingEntityArray.Length > 0)
		{
			for (var i = 0; i < incomingEntityArray.Length; i++)
			{
				var entity = incomingEntityArray[i];
				ecb.AddComponent(entity, new S());
			}
			Initialize(ref IncomingGroup);
		}
		incomingEntityArray.Dispose();
		ecb.Playback(EntityManager);
		ecb.Dispose();
	}

	protected abstract void Initialize(ref EntityQuery group);
}



public abstract partial class DeinitializeComponentGroupSystem<T> : BaseComponentSystem
	where T : MonoBehaviour
{
	EntityQuery OutgoingGroup;

	public DeinitializeComponentGroupSystem(GameWorld world) : base(world) {}

	protected override void OnCreate()
	{
		base.OnCreate();
		OutgoingGroup = GetEntityQuery(ManagedRefTypes.GetComponentType<T>(), typeof(DespawningEntity));
	}
    
	protected override void OnUpdate()
	{
		if (OutgoingGroup.IsEmpty == false)
			Deinitialize(ref OutgoingGroup);
	}

	protected abstract void Deinitialize(ref EntityQuery group);
}
