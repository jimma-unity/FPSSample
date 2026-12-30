using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public struct SpectatorCamData : IComponentData, IReplicatedComponent
{
    public float3 position;
    public quaternion rotation;
    
    public static IReplicatedComponentSerializerFactory CreateSerializerFactory()
    {
        return new ReplicatedComponentSerializerFactory<SpectatorCamData>();
    }

    public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
    {
        writer.WriteVector3Q("pos",position,1);
        writer.WriteQuaternionQ("rot",rotation,1);
    }

    public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
    {
        position = reader.ReadVector3Q();
        rotation = reader.ReadQuaternionQ();
    }
}



[RequireComponent(typeof(GameObjectEntity))]
public class SpectatorCam : MonoBehaviour, IEntitySetup
{
    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new SpectatorCamData());
        entityManager.AddComponentData(entity, new UserCommandComponentData());
    }

    // Does nothing if the entity is not a spectator cam, or is already being despawned
    public static void RequestDespawn(GameWorld world, EntityCommandBuffer commandBuffer, Entity entity)
    {
        if (CanDespawn(world, entity))
            world.RequestDespawn(commandBuffer, entity);
    }

    public static void RequestDespawn(GameWorld world, Entity entity)
    {
        if (CanDespawn(world, entity))
            world.RequestDespawn(entity);
    }

    static bool CanDespawn(GameWorld world, Entity entity)
    {
        var entityManager = world.GetEntityManager();
        return entityManager.HasComponent<SpectatorCamData>(entity) && !entityManager.HasComponent<DespawningEntity>(entity);
    }
}




public struct SpectatorCamSpawnRequest : IComponentData
{
    public Entity playerEntity;
    public Vector3 position;
    public Quaternion rotation;
    
    public static void Create(EntityCommandBuffer commandBuffer, Vector3 position, Quaternion rotation, Entity playerEntity)
    {
        var data = new SpectatorCamSpawnRequest()
        {
            playerEntity = playerEntity,
            position = position,
            rotation = rotation,
        };
        var e = commandBuffer.CreateEntity();
        commandBuffer.AddComponent(e, data);
    }
}

[DisableAutoCreation]
public partial class UpdateSpectatorCam : BaseComponentSystem
{
    EntityQuery Group;
    
    public UpdateSpectatorCam(GameWorld world) : base(world)
    {}

    protected override void OnCreate()
    {
        base.OnCreate();
        Group = GetEntityQuery(typeof(UserCommandComponentData), typeof(SpectatorCamData));
    }

    protected override void OnUpdate()
    {
        var spectatorCamEntityArray = Group.ToEntityArray(Allocator.TempJob);
        var spectatorCamArray = Group.ToComponentDataArray<SpectatorCamData>(Allocator.TempJob);
        var userCommandArray = Group.ToComponentDataArray<UserCommandComponentData>(Allocator.TempJob);
        for (var i = 0; i < spectatorCamArray.Length; i++)
        {
            var command = userCommandArray[i].command;
            var spectatorCam = spectatorCamArray[i];

            spectatorCam.rotation = Quaternion.Euler(new Vector3(90 - command.lookPitch, command.lookYaw, 0));

            var forward = math.mul(spectatorCam.rotation,Vector3.forward);
            var right = math.mul(spectatorCam.rotation,Vector3.right);
            var maxVel = 3 * m_world.worldTime.tickInterval;
            var moveDir = forward * Mathf.Cos(command.moveYaw*Mathf.Deg2Rad)  + right * Mathf.Sin(command.moveYaw*Mathf.Deg2Rad);
            spectatorCam.position += moveDir * maxVel * command.moveMagnitude;

            EntityManager.SetComponentData(spectatorCamEntityArray[i], spectatorCam);
        }

        spectatorCamEntityArray.Dispose();
        spectatorCamArray.Dispose();
        userCommandArray.Dispose(); 
    }
}


[DisableAutoCreation]
public partial class HandleSpectatorCamRequests : BaseComponentSystem
{
    EntityQuery Group;   

    public HandleSpectatorCamRequests(GameWorld world, BundledResourceManager resourceManager) : base(world)
    {
        m_ResourceManager = resourceManager;
        m_Settings = Resources.Load<SpectatorCamSettings>("SpectatorCamSettings");
    }

    protected override void OnCreate()
    {
        base.OnCreate();
        Group = GetEntityQuery(typeof(SpectatorCamSpawnRequest));
    }

    protected override void OnUpdate()
    {
        var requestArray = Group.ToComponentDataArray<SpectatorCamSpawnRequest>(Allocator.TempJob);
        if (requestArray.Length == 0)
        {
            requestArray.Dispose();
            return;
        }

        var entityArray = Group.ToEntityArray(Allocator.TempJob);
        var ecb = new EntityCommandBuffer(Allocator.TempJob);

        
        // Copy requests as spawning will invalidate Group
        var spawnRequests = new SpectatorCamSpawnRequest[requestArray.Length];
        for (var i = 0; i < requestArray.Length; i++)
        {
            spawnRequests[i] = requestArray[i];
            ecb.DestroyEntity(entityArray[i]);
        }

        for(var i =0;i<spawnRequests.Length;i++)
        {
            var request = spawnRequests[i];
            var resource = m_ResourceManager.GetSingleAssetResource(m_Settings.spectatorCamPrefab);

            GameDebug.Assert(resource != null);


            var prefab = (GameObject)resource;
            GameDebug.Log("Spawning spectatorcam");
            
            
            var goe = m_world.Spawn<GameObjectEntity>(prefab);
            goe.name = prefab.name;
            var entity = goe.Entity;

            var spectatorCam = EntityManager.GetComponentData<SpectatorCamData>(entity);
            spectatorCam.position = request.position;
            spectatorCam.rotation = request.rotation;
            EntityManager.SetComponentData(entity,spectatorCam);
            
            var playerState = EntityManager.GetComponentData<PlayerStateData>(request.playerEntity);
            playerState.controlledEntity = entity;
            EntityManager.SetComponentData(request.playerEntity, playerState);
        }
        
        ecb.Playback(EntityManager);
        ecb.Dispose();
        entityArray.Dispose();
        requestArray.Dispose();
    }

    readonly SpectatorCamSettings m_Settings;
    readonly BundledResourceManager m_ResourceManager;
}

