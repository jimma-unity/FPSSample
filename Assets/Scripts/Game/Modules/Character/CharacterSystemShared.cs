using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using Unity.Entities;
using UnityEngine.Profiling;


[DisableAutoCreation]
public partial class HandleCharacterSpawn : InitializeComponentGroupSystem<CharacterData, HandleCharacterSpawn.Initialized>
{
    public struct Initialized : IComponentData {}
    
    bool server;
    public HandleCharacterSpawn(GameWorld gameWorld, BundledResourceManager resourceManager, bool server) : base(gameWorld)
    {
        m_resourceManager = resourceManager;
        this.server = server;
    }

    private List<Entity> entityBuffer = new List<Entity>(8);
    protected override void Initialize(ref EntityQuery group)
    {
        // We are not allowed to spawn prefabs while iterating EntityQuery so we copy list of entities.
        entityBuffer.Clear();
        {
            var entityArray = group.ToEntityArray(Allocator.TempJob);
            for (var i = 0; i < entityArray.Length; i++)
            {
                entityBuffer.Add(entityArray[i]);
            }

            entityArray.Dispose();
        }

        for (var i = 0; i < entityBuffer.Count; i++)
        {
            var charEntity = entityBuffer[i];
            
            var characterRepAll = EntityManager.GetComponentData<CharacterReplicatedData>(charEntity);
            
            var heroTypeRegistry = m_resourceManager.GetResourceRegistry<HeroTypeRegistry>();
            var heroTypeAsset = heroTypeRegistry.entries[characterRepAll.heroTypeIndex];
        
            var characterTypeAsset = heroTypeAsset.character;
            
            // Create main presentation
            var charPrefabGUID = server ? characterTypeAsset.prefabServer : characterTypeAsset.prefabClient;
            var charPrefab = m_resourceManager.GetSingleAssetResource(charPrefabGUID) as GameObject;
            var presentationGOE = m_world.Spawn<GameObjectEntity>(charPrefab);
            var charPresentationEntity = presentationGOE.Entity;

            var charPresentation = EntityManager.GetComponentData<CharacterPresentationData>(charPresentationEntity);
            charPresentation.character = charEntity;
            EntityManager.SetComponentData(charPresentationEntity, charPresentation);
            EntityManager.GetBuffer<CharacterPresentationElement>(charEntity).Add(new CharacterPresentationElement { presentation = charPresentationEntity });
            
            // Setup health
            var healthState = EntityManager.GetComponentData<HealthStateData>(charEntity);
            healthState.SetMaxHealth(heroTypeAsset.health);
            EntityManager.SetComponentData(charEntity,healthState);
            
            // Setup CharacterMoveQuery
            var moveQuery = EntityManager.GetComponentData<CharacterMoveQuery>(charEntity);
            var spawnPosition = EntityManager.GetComponentData<CharacterTeleportData>(charEntity).position;
            moveQuery.Initialize(heroTypeAsset.characterMovementSettings, heroTypeAsset.name, spawnPosition, charEntity);
            EntityManager.SetComponentData(charEntity, moveQuery);

            // Setup HitCollisionHistory
            if (EntityManager.HasComponent<HitCollisionData>(charPresentationEntity))
            {
                var hitCollisionData = EntityManager.GetComponentData<HitCollisionData>(charPresentationEntity);    
                hitCollisionData.hitCollisionOwner = charEntity;
                EntityManager.SetComponentData(charPresentationEntity, hitCollisionData);
            }
            else
            {
                var hitCollisionData = new HitCollisionData
                {
                    hitCollisionOwner = charEntity,
                };
                EntityManager.AddComponentData(charPresentationEntity, hitCollisionData);
            }
            
            
            var characterData = EntityManager.GetComponentData<CharacterData>(charEntity);
            characterData.heroType = heroTypeAsset;
            characterData.eyeHeight = heroTypeAsset.eyeHeight;
            characterData.presentation = charPresentationEntity;
            EntityManager.SetComponentData(charEntity, characterData);

            
            // Setup abilities
            GameDebug.Assert(EntityManager.Exists(characterRepAll.abilityCollection),"behavior controller entity does not exist");
            var buffer = EntityManager.GetBuffer<EntityGroupChildren>(characterRepAll.abilityCollection);
            for (int j = 0; j < buffer.Length; j++)
            {
                var childEntity = buffer[j].entity;
                if (EntityManager.HasComponent<CharBehaviour>(childEntity))
                {
                    var charBehaviour = EntityManager.GetComponentData<CharBehaviour>(childEntity);
                    charBehaviour.character = charEntity;
                    EntityManager.SetComponentData(childEntity, charBehaviour);
                }
            }            

            
            // Create items
            foreach (var itemEntry in heroTypeAsset.items)
            {
                var itemPrefabGuid = server ? itemEntry.itemType.prefabServer : itemEntry.itemType.prefabClient;

                if (!itemPrefabGuid.IsSet())
                    continue;
                
                var itemPrefab = m_resourceManager.GetSingleAssetResource(itemPrefabGuid) as GameObject;
                var itemGOE = m_world.Spawn<GameObjectEntity>(itemPrefab);

                var itemCharPresentation = EntityManager.GetComponentData<CharacterPresentationData>(itemGOE.Entity);
                itemCharPresentation.character = charEntity;
                itemCharPresentation.attachToPresentation = charPresentationEntity; 
                EntityManager.SetComponentData(itemGOE.Entity, itemCharPresentation);
                // Spawning invalidates the buffer, so get it again for each item
                EntityManager.GetBuffer<CharacterPresentationElement>(charEntity).Add(new CharacterPresentationElement { presentation = itemGOE.Entity });
            }
        }
    }


    BundledResourceManager m_resourceManager;

}

[DisableAutoCreation]
public partial class HandleCharacterDespawn : BaseComponentSystem
{
    public HandleCharacterDespawn(GameWorld gameWorld) : base(gameWorld)
    {}

    protected override void OnUpdate()
    {
        var ecb = new EntityCommandBuffer(Allocator.TempJob);

        foreach (var (presentations, charEntity) in
                 SystemAPI.Query<DynamicBuffer<CharacterPresentationElement>>()
                     .WithAll<DespawningEntity>()
                     .WithEntityAccess())
        {
            EntityManager.GetComponentData<CharacterMoveQuery>(charEntity).Shutdown();

            // Remove presentations
            foreach (var element in presentations)
            {
                m_world.RequestDespawn(ecb, element.presentation);
            }
        }

        ecb.Playback(EntityManager);
        ecb.Dispose();
    }
}


[DisableAutoCreation]
public partial class UpdateTeleportation : BaseComponentSystem
{
    public UpdateTeleportation(GameWorld gameWorld) : base(gameWorld)
    {
    }

    protected override void OnUpdate()
    {
        foreach (var (predictedStateRW, userCommandRW, teleportRW) in
                 SystemAPI.Query<RefRW<CharacterPredictedData>, RefRW<UserCommandComponentData>, RefRW<CharacterTeleportData>>()
                     .WithNone<DespawningEntity>())
        {
            if (teleportRW.ValueRO.pending)
            {
                teleportRW.ValueRW.pending = false;
                var rotation = (Quaternion)teleportRW.ValueRO.rotation;

                ref var predictedState = ref predictedStateRW.ValueRW;
                predictedState.position = teleportRW.ValueRO.position;
                predictedState.velocity = rotation * Vector3.forward * predictedState.velocity.magnitude;

                ref var userCommandComponent = ref userCommandRW.ValueRW;
                userCommandComponent.ResetCommand(m_world.worldTime.tick, rotation.eulerAngles.y, 90);
            }
        }
    }
}

[DisableAutoCreation]
public partial class UpdateCharPresentationState : BaseComponentSystem
{
    const float k_StopMovePenalty = 0.075f;

    public UpdateCharPresentationState(GameWorld gameWorld) : base(gameWorld) {}

    protected override void OnUpdate()
    {
        var deltaTime = m_world.frameDuration;

        foreach (var (charPredictedStateRO, animStateRO, userCommandRO, entity) in
                 SystemAPI.Query<RefRO<CharacterPredictedData>, RefRO<CharacterInterpolatedData>, RefRO<UserCommandComponentData>>()
                     .WithAll<ServerEntity, CharacterData>()
                     .WithEntityAccess())
        {
            var charPredictedState = charPredictedStateRO.ValueRO;
            var animState = animStateRO.ValueRO;
            var userCommand = userCommandRO.ValueRO.command;

            // TODO: Move this into the network
            animState.position = charPredictedState.position;
            animState.charLocoTick = charPredictedState.locoStartTick;
            animState.sprinting = charPredictedState.sprinting;
            animState.charAction = charPredictedState.action;
            animState.charActionTick = charPredictedState.actionStartTick;
            animState.aimYaw = userCommand.lookYaw;
            animState.aimPitch = userCommand.lookPitch;
            animState.previousCharLocoState = animState.charLocoState;

            // Add small buffer between GroundMove and Stand, to reduce animation noise when there are gaps in between
            // input keypresses
            if (charPredictedState.locoState == CharacterPredictedData.LocoState.Stand
                && animState.charLocoState == CharacterPredictedData.LocoState.GroundMove
                && m_world.worldTime.DurationSinceTick(animState.lastGroundMoveTick) < k_StopMovePenalty)
            {
                animState.charLocoState = CharacterPredictedData.LocoState.GroundMove;
            }
            else
            {
                animState.charLocoState = charPredictedState.locoState;
            }

            var groundMoveVec = Vector3.ProjectOnPlane(charPredictedState.velocity, Vector3.up);
            animState.moveYaw = Vector3.Angle(Vector3.forward, groundMoveVec);
            var cross = Vector3.Cross(Vector3.forward, groundMoveVec);
            if (cross.y < 0)
                animState.moveYaw = 360 - animState.moveYaw;

            animState.damageTick = charPredictedState.damageTick;
            var damageDirOnPlane = Vector3.ProjectOnPlane(charPredictedState.damageDirection, Vector3.up);
            animState.damageDirection = Vector3.SignedAngle(Vector3.forward, damageDirOnPlane, Vector3.up);


            // Set anim state before anim state ctrl is running
            EntityManager.SetComponentData(entity, animState);

            // TODO (mogensh) perhaps we should not call presentation, but make system that updates presentation (and reads anim state)
            // Update presentationstate animstatecontroller
            var presentation = SystemAPI.GetComponent<CharacterData>(entity).presentation;
            var animStateCtrl = SystemAPI.GetComponent<ManagedRef<AnimStateController>>(presentation).Value.Value;
            animStateCtrl.UpdatePresentationState(m_world.worldTime, deltaTime);

            if (charPredictedState.locoState == CharacterPredictedData.LocoState.GroundMove)
            {
                animState = EntityManager.GetComponentData<CharacterInterpolatedData>(entity);
                animState.lastGroundMoveTick = m_world.worldTime.tick;
                EntityManager.SetComponentData(entity, animState);
            }
        }
    }
}


[DisableAutoCreation]
public partial class GroundTest : BaseComponentSystem
{
    EntityQuery Group;

    public GroundTest(GameWorld gameWorld) : base(gameWorld)
    {
        m_defaultLayer = LayerMask.NameToLayer("Default");
        m_playerLayer = LayerMask.NameToLayer("collision_player");
        m_platformLayer = LayerMask.NameToLayer("Platform");

        m_mask = 1 << m_defaultLayer | 1 << m_playerLayer | 1 << m_platformLayer;
    }

    protected override void OnCreate()
    {
        base.OnCreate();
        Group = GetEntityQuery(typeof(ServerEntity), typeof(CharacterData), typeof(CharacterPredictedData));
    }

    List<Entity> m_entityBuffer = new List<Entity>();

    protected override void OnUpdate()
    {
        var startOffset = 1f;
        var distance = 3f;

        var count = Group.CalculateEntityCount();
        var rayCommands = new NativeArray<RaycastCommand>(count, Allocator.TempJob);
        var rayResults = new NativeArray<RaycastHit>(count, Allocator.TempJob);

        m_entityBuffer.Clear();
        var idx = 0;
        foreach (var (charPredictedStateRO, entity) in
                 SystemAPI.Query<RefRO<CharacterPredictedData>>()
                     .WithAll<ServerEntity, CharacterData>()
                     .WithEntityAccess())
        {
            var charPredictedState = charPredictedStateRO.ValueRO;
            var origin = charPredictedState.position + Vector3.up * startOffset;
            rayCommands[idx] = new RaycastCommand(origin, Vector3.down, new QueryParameters(m_mask), distance);
            m_entityBuffer.Add(entity);
            idx++;
        }

        var handle = RaycastCommand.ScheduleBatch(rayCommands, rayResults, 10);
        handle.Complete();

        for (var i = 0; i < m_entityBuffer.Count; i++)
        {
            var groundCollider = rayResults[i].collider;
            var hasGround = groundCollider != null;
            var onPlatform = hasGround && groundCollider.gameObject.layer == m_platformLayer;
            EntityManager.SetComponentData(m_entityBuffer[i], new CharacterGroundData
            {
                altitude = (hasGround ? rayResults[i].distance : distance) - startOffset,
                onPlatform = onPlatform,
                platformHeight = onPlatform ? groundCollider.transform.position.y : 0
            });
        }

        rayCommands.Dispose();
        rayResults.Dispose();
    }

    readonly int m_defaultLayer;
    readonly int m_playerLayer;
    readonly int m_platformLayer;
    readonly int m_mask;
}




[DisableAutoCreation]
public partial class ApplyPresentationState : BaseComponentSystem    
{
    public ApplyPresentationState(GameWorld world) : base(world)
    {}

    protected override void OnUpdate()
    {
        var deltaTime = m_world.frameDuration;
        foreach (var animStateCtrlRO in
                 SystemAPI.Query<RefRO<ManagedRef<AnimStateController>>>()
                     .WithAll<CharacterPresentationData>()
                     .WithNone<DespawningEntity>())
        {
            var animStateCtrl = animStateCtrlRO.ValueRO.Value.Value;
            animStateCtrl.ApplyPresentationState(m_world.worldTime, deltaTime);
        }
    }

}



