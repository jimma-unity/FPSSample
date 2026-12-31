using Unity.Collections;
using Unity.Entities;
using UnityEngine;

[DisableAutoCreation]
public partial class UpdateCharacterUI : BaseComponentSystem
{
    EntityQuery Group;   

    public UpdateCharacterUI(GameWorld world) : base(world)
    {
        m_prefab = Resources.Load<IngameHUD>("Prefabs/CharacterHUD");       
    }

    protected override void OnCreate()
    {
        base.OnCreate();
        Group = GetEntityQuery(typeof(LocalPlayer), typeof(PlayerCameraSettings),
            typeof(LocalPlayerCharacterControl));
    }

    protected override void OnDestroy()
    {
        var entityArray = Group.ToEntityArray(Allocator.TempJob);
        var ecb = new EntityCommandBuffer(Allocator.TempJob);
        for (int i = 0; i < entityArray.Length; i++)
        {
            var characterControl = EntityManager.GetComponentObject<LocalPlayerCharacterControl>(entityArray[i]);
            if (characterControl.hud == null)
                continue;
            m_world.RequestDespawn(characterControl.hud.gameObject, ecb);
        }
        ecb.Playback(EntityManager);
        ecb.Dispose();
        entityArray.Dispose();
    }

    protected override void OnUpdate()
    {
        var time = m_world.worldTime;

        var entityArray = Group.ToEntityArray(Allocator.TempJob);

        GameDebug.Assert(entityArray.Length <= 1, "There should never be more than 1 local player!");

        for (var i = 0; i < entityArray.Length; i++)
        {
            var entity = entityArray[i];
            var player = EntityManager.GetComponentObject<LocalPlayer>(entity);
            var characterControl = EntityManager.GetComponentObject<LocalPlayerCharacterControl>(entity);
            var cameraSettings = EntityManager.GetComponentObject<PlayerCameraSettings>(entity);

            if (characterControl.hud == null)
                characterControl.hud = m_world.Spawn<IngameHUD>(m_prefab.gameObject);

            // Handle controlled entity change
            if (characterControl.lastRegisteredControlledEntity != player.controlledEntity)
            {
                // Delete all current UI elements
                if(characterControl.healthUI != null)
                    GameObject.Destroy(characterControl.healthUI.gameObject);
                characterControl.healthUI = null;
                
                foreach(var charUI in characterControl.registeredCharUIs)
                    GameObject.Destroy(charUI.gameObject);
                characterControl.registeredCharUIs.Clear();
                    
                // 
                characterControl.lastRegisteredControlledEntity = Entity.Null;


                // Set new controlled entity
                if (EntityManager.HasComponent<CharacterData>(player.controlledEntity))
                {
                    characterControl.lastRegisteredControlledEntity = player.controlledEntity;
                }
                    

                // Build new UI elements
                if (characterControl.lastRegisteredControlledEntity != Entity.Null &&
                    EntityManager.Exists(characterControl.lastRegisteredControlledEntity))
                {
                    var characterEntity = characterControl.lastRegisteredControlledEntity;
                    var charPresentation = EntityManager.GetComponentData<CharacterData>(characterEntity).presentation;
                    
                    if (EntityManager.HasComponent<CharacterUISetup>(charPresentation))
                    {
                        // TODO (mogensh) we should move UI setup out to Hero setup (or something similar clientside)
                        var uiSetup = EntityManager.GetComponentObject<CharacterUISetup>(charPresentation);
                        if (uiSetup.healthUIPrefab != null)
                        {
                            characterControl.healthUI = GameObject.Instantiate(uiSetup.healthUIPrefab);
                            characterControl.healthUI.transform.SetParent(characterControl.hud.transform, false);
                        }
                    }

                    foreach (var element in EntityManager.GetBuffer<CharacterPresentationElement>(characterEntity))
                    {
                        var cherPresentation = EntityManager.GetComponentObject<CharacterPresentationSetup>(element.presentation);
                        if (cherPresentation.uiPrefabs == null || cherPresentation.uiPrefabs.Length == 0)
                            continue;

                        foreach (var uiPrefab in cherPresentation.uiPrefabs)
                        {
                            var abilityUI = GameObject.Instantiate(uiPrefab);
                            abilityUI.abilityOwner = characterEntity;
                        
                            abilityUI.transform.SetParent(characterControl.hud.transform, false);
                            characterControl.registeredCharUIs.Add(abilityUI);
                        }
                    }
                }
            }


            // Update current setup
            if (characterControl.lastRegisteredControlledEntity == Entity.Null)
                continue;

            // Check for damage inflicted and recieved
            var damageHistory = EntityManager.GetComponentData<DamageHistoryData>(characterControl.lastRegisteredControlledEntity);
            if (damageHistory.inflictedDamage.tick > characterControl.lastDamageInflictedTick)
            {
                characterControl.lastDamageInflictedTick = damageHistory.inflictedDamage.tick;
                characterControl.hud.ShowHitMarker(damageHistory.inflictedDamage.lethal == 1);
            }

            var charAnimState =
                EntityManager.GetComponentData<CharacterInterpolatedData>(characterControl
                    .lastRegisteredControlledEntity);
            if (charAnimState.damageTick > characterControl.lastDamageReceivedTick)
            {
                characterControl.hud.m_Crosshair.ShowHitDirectionIndicator(charAnimState.damageDirection);
                characterControl.lastDamageReceivedTick = charAnimState.damageTick;
            }

            // Update health
            if (characterControl.healthUI != null)
            {
                var healthState = EntityManager.GetComponentData<HealthStateData>(characterControl.lastRegisteredControlledEntity);
                characterControl.healthUI.UpdateUI(ref healthState);
            }
                

            // Without a player state this is the default, which shows no goal
            player.TryGetPlayerState(EntityManager, out var playerState);
            characterControl.hud.FrameUpdate(playerState, cameraSettings);

            foreach (var charUI in characterControl.registeredCharUIs)
            {
                charUI.UpdateAbilityUI(EntityManager, ref time);
            }
        }

        entityArray.Dispose();
    }

    IngameHUD m_prefab;
}

