using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Profiling;

public struct CharacterSpawnRequest : IComponentData
{
    public int characterType;
    public Vector3 position;
    public Quaternion rotation;
    public Entity playerEntity;

    private CharacterSpawnRequest(int characterType, Vector3 position, Quaternion rotation, Entity playerEntity)
    {
        this.characterType = characterType;
        this.position = position;
        this.rotation = rotation;
        this.playerEntity = playerEntity;
    }
    
    public static void Create(EntityCommandBuffer commandBuffer, int characterType, Vector3 position, Quaternion rotation, Entity playerEntity)
    {
        var data = new CharacterSpawnRequest(characterType, position, rotation, playerEntity);
        var e = commandBuffer.CreateEntity();
        commandBuffer.AddComponent(e, data);
    }
}

public struct CharacterDespawnRequest : IComponentData
{
    public Entity characterEntity;
    
    public static void Create(GameWorld world, Entity characterEntity)
    {
        var data = new CharacterDespawnRequest()
        {
            characterEntity = characterEntity,
        };
        var entity = world.GetEntityManager().CreateEntity(typeof(CharacterDespawnRequest));
        world.GetEntityManager().SetComponentData(entity, data);
    }
    
    public static void Create(EntityCommandBuffer commandBuffer, Entity characterEntity)
    {
        var data = new CharacterDespawnRequest()
        {
            characterEntity = characterEntity,
        };
        var e = commandBuffer.CreateEntity();
        commandBuffer.AddComponent(e, data);
    }
}

[DisableAutoCreation]
public partial class HandleCharacterSpawnRequests : BaseComponentSystem
{
    EntityQuery SpawnGroup;
    CharacterModuleSettings m_settings;
    
    public HandleCharacterSpawnRequests(GameWorld world, BundledResourceManager resourceManager, bool isServer) : base(world)
    {
        m_ResourceManager = resourceManager;
        m_settings = Resources.Load<CharacterModuleSettings>("CharacterModuleSettings");
    }
    
    protected override void OnCreate()
    {
        base.OnCreate();
        SpawnGroup = GetEntityQuery(typeof(CharacterSpawnRequest));
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        Resources.UnloadAsset(m_settings);
    }

    protected override void OnUpdate()
    {
        var requestArray = SpawnGroup.ToComponentDataArray<CharacterSpawnRequest>(Allocator.TempJob);
        if (requestArray.Length > 0)
        {
            var requestEntityArray = SpawnGroup.ToEntityArray(Allocator.TempJob);
            var ecb = new EntityCommandBuffer(Allocator.TempJob);

            // Copy requests as spawning will invalidate Group
            var spawnRequests = new CharacterSpawnRequest[requestArray.Length];
            for (var i = 0; i < requestArray.Length; i++)
            {
                spawnRequests[i] = requestArray[i];
                ecb.DestroyEntity(requestEntityArray[i]);
            }

            for (var i = 0; i < spawnRequests.Length; i++)
            {
                var request = spawnRequests[i];
                var playerState = EntityManager.GetComponentData<PlayerStateData>(request.playerEntity);
                playerState.controlledEntity = SpawnCharacter(m_world, playerState, request.position, request.rotation,
                    request.characterType, m_ResourceManager);
                EntityManager.SetComponentData(request.playerEntity, playerState);
            }

            ecb.Playback(EntityManager);
            ecb.Dispose();
            requestEntityArray.Dispose();
        }
        requestArray.Dispose();
    }

    List<Entity> abilityList = new List<Entity>(16);
    public Entity SpawnCharacter(GameWorld world, in PlayerStateData owner, Vector3 position, Quaternion rotation, 
        int heroIndex, BundledResourceManager resourceSystem)
    {
        var heroTypeRegistry = resourceSystem.GetResourceRegistry<HeroTypeRegistry>();

        // The requested type comes from the client, so it can be anything
        heroIndex = Mathf.Clamp(heroIndex, 0, heroTypeRegistry.entries.Count - 1);
        var heroTypeAsset = heroTypeRegistry.entries[heroIndex];

        var replicatedEntityRegistry = resourceSystem.GetResourceRegistry<ReplicatedEntityRegistry>();
        var charEntity = replicatedEntityRegistry.Create(EntityManager, resourceSystem, m_world, m_settings.character, position, rotation);

        var characterData = EntityManager.GetComponentData<CharacterData>(charEntity);
        characterData.teamId = 0;
        EntityManager.SetComponentData(charEntity, characterData);
        EntityManager.SetComponentData(charEntity, new CharacterTeleportData { pending = true, position = position, rotation = rotation });

        var charRepAll = EntityManager.GetComponentData<CharacterReplicatedData>(charEntity);
        charRepAll.heroTypeIndex = heroIndex;
        
        //charRepAll.abilityCollection = heroTypeAsset.abilities.Create(EntityManager, resourceSystem, m_world);

        charRepAll.abilityCollection = resourceSystem.CreateEntity(heroTypeAsset.abilities);
        EntityManager.SetComponentData(charEntity,charRepAll);
        
        // Set as predicted by owner
        var replicatedEntity = EntityManager.GetComponentData<ReplicatedEntityData>(charEntity);
        replicatedEntity.predictingPlayerId = owner.playerId;
        EntityManager.SetComponentData(charEntity,replicatedEntity);
        
        
        var behaviorCtrlRepEntity = EntityManager.GetComponentData<ReplicatedEntityData>(charRepAll.abilityCollection);
        behaviorCtrlRepEntity.predictingPlayerId = owner.playerId;
        EntityManager.SetComponentData(charRepAll.abilityCollection, behaviorCtrlRepEntity);
        
        return charEntity;
    }

    readonly BundledResourceManager m_ResourceManager;
}


[DisableAutoCreation]
public partial class HandleCharacterDespawnRequests : BaseComponentSystem
{
    EntityQuery DespawnGroup;
//    EntityQuery ItemGroup;

    public HandleCharacterDespawnRequests(GameWorld world) : base(world)
    {}

    protected override void OnCreate()
    {
        base.OnCreate();
        DespawnGroup = GetEntityQuery(typeof(CharacterDespawnRequest));
//        ItemGroup = GetEntityQuery(typeof(CharacterItem));
    }
    
    protected override void OnUpdate()
    {
        var requestArray = DespawnGroup.ToComponentDataArray<CharacterDespawnRequest>(Allocator.TempJob);
        if (requestArray.Length > 0)
        {
            var requestEntityArray = DespawnGroup.ToEntityArray(Allocator.TempJob);
            var ecb = new EntityCommandBuffer(Allocator.TempJob);

            for (var i = 0; i < requestArray.Length; i++)
            {
                var request = requestArray[i];

                GameDebug.Assert(EntityManager.HasComponent<CharacterData>(request.characterEntity), "Character despawn requst entity is not a character");

                var characterName = EntityManager.GetComponentData<CharacterData>(request.characterEntity).characterName;
                GameDebug.Log("Despawning character:" + characterName + " tick:" + m_world.worldTime.tick);

                m_world.RequestDespawn(ecb, request.characterEntity);

                var charRepAll = EntityManager.GetComponentData<CharacterReplicatedData>(request.characterEntity);
                m_world.RequestDespawn(ecb, charRepAll.abilityCollection);

                ecb.DestroyEntity(requestEntityArray[i]);
            }
            
            ecb.Playback(EntityManager);
            ecb.Dispose();
            requestEntityArray.Dispose();
        }
        requestArray.Dispose();
    }
}

[DisableAutoCreation]
public partial class HandleDamage : BaseComponentSystem
{
    private EntityQuery Group;
    
    public HandleDamage(GameWorld gameWorld) : base(gameWorld)
    {}

    protected override void OnCreate()
    {
        base.OnCreate();
        Group = GetEntityQuery(typeof(HealthStateData), typeof(HitCollisionOwnerData));
    }
    
    protected override void OnUpdate()
    {
        var entityArray = Group.ToEntityArray(Allocator.TempJob);
        var healthStateArray = Group.ToComponentDataArray<HealthStateData>(Allocator.TempJob);
        var collOwnerArray = Group.ToComponentDataArray<HitCollisionOwnerData>(Allocator.TempJob);
        for (int i = 0; i < entityArray.Length; i++)
        {
            var healthState = healthStateArray[i];
            
            if (healthState.health <= 0)
                continue;

            var entity = entityArray[i]; 
            var collOwner = collOwnerArray[i];

            var isDamaged = false;
            var impulseVec = Vector3.zero;
            var damage = 0.0f;
            var damageVec = Vector3.zero;
    
    
            // Apply hitcollider damage events
            var damageBuffer = EntityManager.GetBuffer<DamageEvent>(entity);
            for (var eventIndex=0;eventIndex < damageBuffer.Length; eventIndex++)
            {
                isDamaged = true;
    
                var damageEvent = damageBuffer[eventIndex];
    
                //GameDebug.Log(string.Format("ApplyDamage. Target:{0} Instigator:{1} Dam:{2}", healthState.name, m_world.GetGameObjectFromEntity(damageEvent.instigator), damageEvent.damage ));
                healthState.ApplyDamage(ref damageEvent, m_world.worldTime.tick);
                EntityManager.SetComponentData(entity,healthState);
                
                impulseVec += damageEvent.direction * damageEvent.impulse;
                damageVec += damageEvent.direction * damageEvent.damage;
                damage += damageEvent.damage;
    
                //damageHistory.ApplyDamage(ref damageEvent, m_world.worldTime.tick);
    
                if (damageBuffer[eventIndex].instigator != Entity.Null && EntityManager.Exists(damageEvent.instigator) && EntityManager.HasComponent<DamageHistoryData>(damageEvent.instigator))
                {
                    var instigatorDamageHistory = EntityManager.GetComponentData<DamageHistoryData>(damageEvent.instigator);
                    if (m_world.worldTime.tick > instigatorDamageHistory.inflictedDamage.tick)
                    {
                        instigatorDamageHistory.inflictedDamage.tick = m_world.worldTime.tick;
                        instigatorDamageHistory.inflictedDamage.lethal = 0;
                    }
                    if(healthState.health <= 0)
                        instigatorDamageHistory.inflictedDamage.lethal = 1;
                    
                    EntityManager.SetComponentData(damageEvent.instigator,instigatorDamageHistory);
                }
    
                collOwner.collisionEnabled = healthState.health > 0 ? 1 : 0;
                EntityManager.SetComponentData(entity,collOwner);
            }
            damageBuffer.Clear();
    
            if (isDamaged)
            {
                var damageImpulse = impulseVec.magnitude;
                var damageDir = damageImpulse > 0 ? impulseVec.normalized : damageVec.normalized;
                
                var charPredictedState = EntityManager.GetComponentData<CharacterPredictedData>(entity);
                charPredictedState.damageTick = m_world.worldTime.tick;
                charPredictedState.damageDirection = damageDir;
                charPredictedState.damageImpulse = damageImpulse;
                EntityManager.SetComponentData(entity, charPredictedState);
    
                if (healthState.health <= 0)
                {
                    var ragdollState =  EntityManager.GetComponentData<RagdollStateData>(entity);
                    ragdollState.ragdollActive = 1;
                    ragdollState.impulse = impulseVec;
                    EntityManager.SetComponentData(entity,ragdollState);
                }
            }
        }

        collOwnerArray.Dispose();
        healthStateArray.Dispose();
        entityArray.Dispose();
    }
}

public class CharacterModuleServer : CharacterModuleShared
{
    public CharacterModuleServer(GameWorld world, BundledResourceManager resourceSystem): base(world)
    {
        // Handle spawn requests
        m_HandleCharacterSpawnRequests = m_world.GetECSWorld().AddSystemManaged(new HandleCharacterSpawnRequests(m_world, resourceSystem, true));
        m_HandleCharacterDespawnRequests = m_world.GetECSWorld().AddSystemManaged(new HandleCharacterDespawnRequests(m_world));

        // Handle controlled entity changed
        m_ControlledEntityChangedSystems.Add(m_world.GetECSWorld().AddSystemManaged(new PlayerCharacterControlSystem(m_world)));

        // Handle spawn
        CharacterBehaviours.CreateHandleSpawnSystems(m_world, m_HandleSpawnSystems, resourceSystem, true);

        // Handle despawn
        CharacterBehaviours.CreateHandleDespawnSystems(m_world, m_HandleDespawnSystems);
        
        // Behavior
        CharacterBehaviours.CreateAbilityRequestSystems(m_world, m_AbilityRequestUpdateSystems);
        m_MovementStartSystems.Add(m_world.GetECSWorld().AddSystemManaged(new UpdateTeleportation(m_world)));
        CharacterBehaviours.CreateMovementStartSystems(m_world,m_MovementStartSystems);
        CharacterBehaviours.CreateMovementResolveSystems(m_world,m_MovementResolveSystems);
        CharacterBehaviours.CreateAbilityStartSystems(m_world,m_AbilityStartSystems);
        CharacterBehaviours.CreateAbilityResolveSystems(m_world,m_AbilityResolveSystems, true);
        
        
        m_UpdateCharPresentationState = m_world.GetECSWorld().AddSystemManaged(new UpdateCharPresentationState(m_world));
        m_ApplyPresentationState = m_world.GetECSWorld().AddSystemManaged(new ApplyPresentationState(m_world));

        
        m_HandleDamage = m_world.GetECSWorld().AddSystemManaged(new HandleDamage(m_world));
        m_UpdatePresentationRootTransform = m_world.GetECSWorld().AddSystemManaged(new UpdatePresentationRootTransform(m_world));
        m_UpdatePresentationAttachmentTransform = m_world.GetECSWorld().AddSystemManaged(new UpdatePresentationAttachmentTransform(m_world));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        
        m_world.GetECSWorld().DestroySystemManaged(m_HandleCharacterDespawnRequests);
        
        m_world.GetECSWorld().DestroySystemManaged(m_UpdateCharPresentationState);

        m_world.GetECSWorld().DestroySystemManaged(m_HandleDamage);
        m_world.GetECSWorld().DestroySystemManaged(m_UpdatePresentationRootTransform);
        m_world.GetECSWorld().DestroySystemManaged(m_UpdatePresentationAttachmentTransform);
        m_world.GetECSWorld().DestroySystemManaged(m_ApplyPresentationState);
    }

    public void HandleSpawnRequests()
    {
        m_HandleCharacterDespawnRequests.Update();
        m_HandleCharacterSpawnRequests.Update();
    }

    public void HandleDamage()
    {
        m_HandleDamage.Update();
    }
    
    public void PresentationUpdate()
    {
        m_UpdateCharPresentationState.Update();
        m_ApplyPresentationState.Update();
    }

    public void AttachmentUpdate()
    {
        m_UpdatePresentationRootTransform.Update();    
        m_UpdatePresentationAttachmentTransform.Update();
    }
    
    public void CleanupPlayer(Entity player)
    {
        var controlledEntity = m_world.GetEntityManager().GetComponentData<PlayerStateData>(player).controlledEntity;
        if (m_world.GetEntityManager().HasComponent<CharacterData>(controlledEntity))
        {
            CharacterDespawnRequest.Create(m_world, controlledEntity);
        }
        else
            SpectatorCam.RequestDespawn(m_world, controlledEntity);
    }

   

    readonly HandleCharacterSpawnRequests m_HandleCharacterSpawnRequests;
    readonly HandleCharacterDespawnRequests m_HandleCharacterDespawnRequests;

    readonly UpdateCharPresentationState m_UpdateCharPresentationState;
    readonly ApplyPresentationState m_ApplyPresentationState;
    
    readonly HandleDamage m_HandleDamage;
    
    readonly UpdatePresentationRootTransform m_UpdatePresentationRootTransform;
    readonly UpdatePresentationAttachmentTransform m_UpdatePresentationAttachmentTransform;
}
