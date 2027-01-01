using UnityEngine;
using System.Collections.Generic;
using Unity.Collections;
using Object = UnityEngine.Object;

using Unity.Entities;
using Unity.Scenes;
using UnityEditor;
using UnityEngine.Profiling;


public struct DespawningEntity : IComponentData
{
}


[InternalBufferCapacity(16)]
public struct EntityGroupChildren : IBufferElementData
{
    public Entity entity;
}

[DisableAutoCreation]
public partial class DestroyDespawning : SystemBase
{
    EntityQuery Group;

    protected override void OnCreate()
    {
        base.OnCreate();
        Group = GetEntityQuery(typeof(DespawningEntity));
    }
    
    protected override void OnUpdate()
    {
        var entityArray = Group.ToEntityArray(Allocator.TempJob);
        var ecb = new EntityCommandBuffer(Allocator.TempJob);
        for (var i = 0; i < entityArray.Length; i++)
        {
            ecb.DestroyEntity(entityArray[i]);
        }
        ecb.Playback(EntityManager);
        ecb.Dispose();
        entityArray.Dispose();
    }
}

public class GameWorld
{
    
    // TODO (petera) this is kind of ugly. But very useful to look at worlds from outside for stats purposes...
    public static List<GameWorld> s_Worlds = new List<GameWorld>();

    public GameTime worldTime;

    public int lastServerTick;   

    public float frameDuration
    {
        get { return m_frameDuration; }
        set { m_frameDuration = value; }
    }


    public double nextTickTime = 0;

    // SceneRoot can be used to organize crated gameobject in scene view. Is null in standalone.
    public GameObject SceneRoot
    {
        get { return m_sceneRoot; }
    }
    
    public GameWorld(string name = "world")
    {
        GameDebug.Log("GameWorld " + name + " initializing");
        
        if (gameobjectHierarchy.IntValue == 1)
        {
            m_sceneRoot = new GameObject(name);
            GameObject.DontDestroyOnLoad(m_sceneRoot);
        }
        
        GameDebug.Assert(World.DefaultGameObjectInjectionWorld != null,"There is no active world");
        m_ECSWorld = World.DefaultGameObjectInjectionWorld;
        
        GameDebug.Assert(m_ECSWorld.IsCreated);
        
        m_EntityManager = m_ECSWorld.EntityManager;

        worldTime.tickRate = 60;

        nextTickTime = Game.frameTime;

        // Throws if another game world is running
        m_destroyDespawningSystem = m_ECSWorld.AddSystemManaged(new DestroyDespawning());

        s_Worlds.Add(this);
    }

    public void Shutdown()
    {
        GameDebug.Log("GameWorld " + m_ECSWorld.Name + " shutting down");
        
        foreach (var entity in m_dynamicEntities)
        {
            if (m_DespawnRequests.Contains(entity))
                continue;

//#if UNITY_EDITOR
            if (entity == null)
                continue;

            var gameObjectEntity = entity.GetComponent<GameObjectEntity>();
            if (gameObjectEntity != null && !m_EntityManager.Exists(gameObjectEntity.Entity))
                continue;
//#endif            
            
            RequestDespawn(entity);
        }
        ProcessDespawns();
        m_ECSWorld.DestroySystemManaged(m_destroyDespawningSystem);
        s_Worlds.Remove(this);
        
        // All game worlds share one ECS world, so it can only be cleaned when the last of them is gone
        if (s_Worlds.Count == 0)
            CleanECSWorld(m_ECSWorld);

        GameObject.Destroy(m_sceneRoot);
    }

    // Removes everything the game has added, so that the next game loop starts with a clean ECS world. The world itself
    // has to stay: GameObjects live in it, so Unity does not allow disposing it. Systems and entities without any of
    // our types belong to Unity (e.g. SceneSystem and the entities of GameObjects) and are left alone.
    static void CleanECSWorld(World world)
    {
        var gameAssembly = typeof(GameWorld).Assembly;
        var entityManager = world.EntityManager;
        entityManager.CompleteAllTrackedJobs();

        // Disabled SubScenes unload their entities. If the scene stays open, LevelManager.AreSubScenesLoaded enables them
        // again, which loads the entities in their original state
        foreach (var subScene in Object.FindObjectsByType<SubScene>())
        {
            if (subScene.AutoLoadScene)
                subScene.enabled = false;
        }

        // The game loops create all of our systems, and not all modules destroy theirs
        for (var i = world.Systems.Count - 1; i >= 0; i--)
        {
            var system = world.Systems[i];
            if (system.GetType().Assembly == gameAssembly)
                world.DestroySystemManaged(system);
        }

        var gameTypes = new List<ComponentType>();
        foreach (var typeInfo in TypeManager.AllTypes)
        {
            if (typeInfo.Type != null && typeInfo.Type.Assembly == gameAssembly && typeInfo.Category != TypeManager.TypeCategory.UnityEngineObject)
                gameTypes.Add(ComponentType.FromTypeIndex(typeInfo.TypeIndex));
        }

        using var query = entityManager.CreateEntityQuery(new EntityQueryDesc
        {
            Any = gameTypes.ToArray(),
            Options = EntityQueryOptions.IncludeDisabledEntities | EntityQueryOptions.IncludePrefab | EntityQueryOptions.IgnoreComponentEnabledState
        });
        entityManager.DestroyEntity(query.ToEntityArray(Allocator.Temp));
    }

    public void RegisterSceneEntities()
    {
        // GameObjects in scenes that stay open between game loops (preview without a level) have lost their entities
        foreach (var gameObjectEntity in Object.FindObjectsByType<GameObjectEntity>(FindObjectsSortMode.None))
            gameObjectEntity.EnsureEntity();

        // Replicated entities are sorted by their netID and numbered accordingly. They come from GameObjects in the
        // scenes or are baked in SubScenes
        var query = m_EntityManager.CreateEntityQuery(typeof(ReplicatedEntityData), typeof(SceneNetID));
        var entities = query.ToEntityArray(Allocator.Temp);
        var netIDs = query.ToComponentDataArray<SceneNetID>(Allocator.Temp);
        query.Dispose();

        var sceneEntities = new List<(SceneNetID netID, Entity entity)>(entities.Length);
        for (int i = 0; i < entities.Length; i++)
            sceneEntities.Add((netIDs[i], entities[i]));
        sceneEntities.Sort((a, b) => a.netID.CompareTo(b.netID));

        for (int i = 0; i < sceneEntities.Count; i++)
        {
            var entity = sceneEntities[i].entity;
            GameDebug.Assert(i == 0 || sceneEntities[i].netID.CompareTo(sceneEntities[i - 1].netID) != 0, "Two scene entities have the same netID");

            var replicatedEntityData = m_EntityManager.GetComponentData<ReplicatedEntityData>(entity);
            replicatedEntityData.id = i;
            m_EntityManager.SetComponentData(entity, replicatedEntityData);
            m_sceneEntities.Add(entity);

            // Baked entities have no GameObject
            if (m_EntityManager.HasComponent<ManagedRef<ReplicatedEntity>>(entity))
                m_gameObjects[entity] = m_EntityManager.GetComponentData<ManagedRef<ReplicatedEntity>>(entity).Value.Value.gameObject;
        }
    }
    
    public EntityManager GetEntityManager()    
    {
        return m_EntityManager;
    }

    public World GetECSWorld()    
    {
        return m_ECSWorld;
    }

    public T Spawn<T>(GameObject prefab) where T : Component
    {
        return Spawn<T>(prefab, Vector3.zero, Quaternion.identity);
    }

    public T Spawn<T>(GameObject prefab, Vector3 position, Quaternion rotation) where T : Component
    {
        Entity entity;
        var gameObject = SpawnInternal(prefab, position, rotation, out entity);
        if (gameObject == null)
            return null;

        var result = gameObject.GetComponent<T>();
        if (result == null)
        {
            GameDebug.Log(string.Format("Spawned entity '{0}' didn't have component '{1}'", prefab, typeof(T).FullName));
            return null;
        }

        return result;
    }
    
    public GameObject Spawn(string name, params System.Type[] components)
    {
        var go = new GameObject(name, components);
        RegisterInternal(go, true);
        return go;
    }

    public GameObject SpawnInternal(GameObject prefab, Vector3 position, Quaternion rotation, out Entity entity)
    {
        Profiler.BeginSample("GameWorld.SpawnInternal");
        
        var go = Object.Instantiate(prefab, position, rotation);

        entity = RegisterInternal(go, true);

        Profiler.EndSample();
        
        return go;
    }

    ////////////////////////////////////////////////////////////////////////////////

    public List<Entity> SceneEntities { get { return m_sceneEntities; } }

    public void RequestDespawn(GameObject entity)
    {
        if (m_DespawnRequests.Contains(entity))
        {
            GameDebug.Assert(false, "Trying to request depawn of same gameobject({0}) multiple times",entity.name);
            return;
        }

        var gameObjectEntity = entity.GetComponent<GameObjectEntity>();
        if(gameObjectEntity != null)
            m_EntityManager.AddComponent(gameObjectEntity.Entity, typeof(DespawningEntity));
        
        m_DespawnRequests.Add(entity);
    }

    public void RequestDespawn(GameObject entity, EntityCommandBuffer commandBuffer)
    {
        if (m_DespawnRequests.Contains(entity))
        {
            GameDebug.Assert(false, "Trying to request depawn of same gameobject({0}) multiple times",entity.name);
            return;
        }

        var gameObjectEntity = entity.GetComponent<GameObjectEntity>();
        if(gameObjectEntity != null)
            commandBuffer.AddComponent(gameObjectEntity.Entity, new DespawningEntity());
        
        m_DespawnRequests.Add(entity);
    }

    // Also despawns the GameObject, if the entity was spawned with one
    public void RequestDespawn(Entity entity)
    {
        if (TryGetGameObject(entity, out var gameObject))
        {
            RequestDespawn(gameObject);
            return;
        }

        m_EntityManager.AddComponent(entity, typeof(DespawningEntity));
        m_DespawnEntityRequests.Add(entity);
        
        if (m_EntityManager.HasComponent<EntityGroupChildren>(entity))
        {
            // Copy buffer as we dont have EntityCommandBuffer to perform changes            
            var buffer = m_EntityManager.GetBuffer<EntityGroupChildren>(entity);
            var entities = new Entity[buffer.Length];
            for (int i = 0; i < buffer.Length; i++)
            {
                entities[i] = buffer[i].entity;
            }
            
            for (int i = 0; i < entities.Length; i++)
            {
                m_EntityManager.AddComponent(entities[i], typeof(DespawningEntity));
                m_DespawnEntityRequests.Add(entities[i]);
            }
        }
    }
    
    // Also despawns the GameObject, if the entity was spawned with one
    public void RequestDespawn(EntityCommandBuffer commandBuffer, Entity entity)
    {
        if (TryGetGameObject(entity, out var gameObject))
        {
            RequestDespawn(gameObject, commandBuffer);
            return;
        }

        if (m_DespawnEntityRequests.Contains(entity))
        {
            GameDebug.Assert(false, "Trying to request depawn of same gameobject({0}) multiple times",entity);
            return;
        }
        commandBuffer.AddComponent(entity, new DespawningEntity());
        m_DespawnEntityRequests.Add(entity);

        if (m_EntityManager.HasComponent<EntityGroupChildren>(entity))
        {
            var buffer = m_EntityManager.GetBuffer<EntityGroupChildren>(entity);
            for (int i = 0; i < buffer.Length; i++)
            {
                commandBuffer.AddComponent(buffer[i].entity, new DespawningEntity());
                m_DespawnEntityRequests.Add(buffer[i].entity);
            }
        }
    }
    
    bool TryGetGameObject(Entity entity, out GameObject gameObject)
    {
        // The GameObject can have been destroyed without a despawn request
        return m_gameObjects.TryGetValue(entity, out gameObject) && gameObject != null;
    }

    public void ProcessDespawns()
    {
        foreach (var gameObject in m_DespawnRequests)
        {
            // The GameObject can have been destroyed since the request, e.g. with its scene
            if (gameObject != null && gameObject.TryGetComponent<GameObjectEntity>(out var gameObjectEntity))
                m_gameObjects.Remove(gameObjectEntity.Entity);

            m_dynamicEntities.Remove(gameObject);
            Object.Destroy(gameObject);
        }

        foreach (var entity in m_DespawnEntityRequests)
        {
            m_EntityManager.DestroyEntity(entity);
        }
        m_DespawnEntityRequests.Clear();
        m_DespawnRequests.Clear();

        m_destroyDespawningSystem.Update();
    }

    Entity RegisterInternal(GameObject gameObject, bool isDynamic)
    {
        // If gameObject has GameObjectEntity it is already registered in entitymanager. If not we register it here  
        var gameObjectEntity = gameObject.GetComponent<GameObjectEntity>();
        if(gameObjectEntity == null)
            GameObjectEntity.AddToEntityManager(m_EntityManager, gameObject);
        
        if (isDynamic)
            m_dynamicEntities.Add(gameObject);

        if (gameObjectEntity != null)
            m_gameObjects[gameObjectEntity.Entity] = gameObject;

        return gameObjectEntity != null ? gameObjectEntity.Entity : Entity.Null;
    }

    EntityManager m_EntityManager;
    World m_ECSWorld;

    GameObject m_sceneRoot;

    DestroyDespawning m_destroyDespawningSystem;

    List<GameObject> m_dynamicEntities = new List<GameObject>();
    // GameObjects of spawned and scene entities, so that despawning an entity can remove both. An object that is disabled
    // and enabled again gets a new entity, which is not in here (e.g. pooled client projectiles, which are never despawned)
    Dictionary<Entity, GameObject> m_gameObjects = new Dictionary<Entity, GameObject>();
    List<Entity> m_sceneEntities = new List<Entity>();
    List<GameObject> m_DespawnRequests = new List<GameObject>(32);
    List<Entity> m_DespawnEntityRequests = new List<Entity>(32);

    [ConfigVar(Name = "gameobjecthierarchy", Description = "Should gameobject be organized in a gameobject hierarchy", DefaultValue = "0")]
    static ConfigVar gameobjectHierarchy;
    
    float m_frameDuration;
}
