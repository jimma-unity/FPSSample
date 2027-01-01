using System.Collections.Generic;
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
        Group = GetEntityQuery(ComponentType.ReadOnly<LocalPlayerData>(), ComponentType.ReadOnly<PlayerCameraSettings>());
    }

    protected override void OnDestroy()
    {
        // The health and ability UIs are children of the HUD
        if (m_HUD != null)
            m_world.RequestDespawn(m_HUD.gameObject);
    }

    protected override void OnUpdate()
    {
        var time = m_world.worldTime;

        var localPlayerArray = Group.ToComponentDataArray<LocalPlayerData>(Allocator.Temp);
        GameDebug.Assert(localPlayerArray.Length <= 1, "There should never be more than 1 local player!");
        if (localPlayerArray.Length == 0)
            return;

        var player = localPlayerArray[0];
        var cameraSettings = Group.ToComponentDataArray<PlayerCameraSettings>(Allocator.Temp)[0];

        if (m_HUD == null)
            m_HUD = m_world.Spawn<IngameHUD>(m_prefab.gameObject);

        // Handle controlled entity change
        if (m_ControlledEntity != player.controlledEntity)
        {
            // Delete all current UI elements
            if(m_HealthUI != null)
                GameObject.Destroy(m_HealthUI.gameObject);
            m_HealthUI = null;
            
            foreach(var charUI in m_AbilityUIs)
                GameObject.Destroy(charUI.gameObject);
            m_AbilityUIs.Clear();
                
            // 
            m_ControlledEntity = Entity.Null;


            // Set new controlled entity
            if (EntityManager.HasComponent<CharacterData>(player.controlledEntity))
            {
                m_ControlledEntity = player.controlledEntity;
            }
                

            // Build new UI elements
            if (m_ControlledEntity != Entity.Null &&
                EntityManager.Exists(m_ControlledEntity))
            {
                var characterEntity = m_ControlledEntity;
                var charPresentation = EntityManager.GetComponentData<CharacterData>(characterEntity).presentation;
                
                if (EntityManager.HasComponent<CharacterUIData>(charPresentation))
                {
                    // TODO (mogensh) we should move UI setup out to Hero setup (or something similar clientside)
                    var healthUIPrefab = EntityManager.GetComponentData<CharacterUIData>(charPresentation).healthUIPrefab.Value;
                    if (healthUIPrefab != null)
                    {
                        m_HealthUI = GameObject.Instantiate(healthUIPrefab);
                        m_HealthUI.transform.SetParent(m_HUD.transform, false);
                    }
                }

                foreach (var element in EntityManager.GetBuffer<CharacterPresentationElement>(characterEntity))
                {
                    var cherPresentation = EntityManager.GetComponentData<ManagedRef<CharacterPresentationSetup>>(element.presentation).Value.Value;
                    if (cherPresentation.uiPrefabs == null || cherPresentation.uiPrefabs.Length == 0)
                        continue;

                    foreach (var uiPrefab in cherPresentation.uiPrefabs)
                    {
                        var abilityUI = GameObject.Instantiate(uiPrefab);
                        abilityUI.abilityOwner = characterEntity;
                    
                        abilityUI.transform.SetParent(m_HUD.transform, false);
                        m_AbilityUIs.Add(abilityUI);
                    }
                }
            }
        }


        // Update current setup
        if (m_ControlledEntity == Entity.Null)
            return;

        // Check for damage inflicted and recieved
        var damageHistory = EntityManager.GetComponentData<DamageHistoryData>(m_ControlledEntity);
        if (damageHistory.inflictedDamage.tick > m_LastDamageInflictedTick)
        {
            m_LastDamageInflictedTick = damageHistory.inflictedDamage.tick;
            m_HUD.ShowHitMarker(damageHistory.inflictedDamage.lethal == 1);
        }

        var charAnimState =
            EntityManager.GetComponentData<CharacterInterpolatedData>(m_ControlledEntity);
        if (charAnimState.damageTick > m_LastDamageReceivedTick)
        {
            m_HUD.m_Crosshair.ShowHitDirectionIndicator(charAnimState.damageDirection);
            m_LastDamageReceivedTick = charAnimState.damageTick;
        }

        // Update health
        if (m_HealthUI != null)
        {
            var healthState = EntityManager.GetComponentData<HealthStateData>(m_ControlledEntity);
            m_HealthUI.UpdateUI(ref healthState);
        }
            

        // Without a player state this is the default, which shows no goal
        player.TryGetPlayerState(EntityManager, out var playerState);
        m_HUD.FrameUpdate(playerState, cameraSettings);

        foreach (var charUI in m_AbilityUIs)
        {
            charUI.UpdateAbilityUI(EntityManager, ref time);
        }
    }

    readonly IngameHUD m_prefab;

    IngameHUD m_HUD;
    CharacterHealthUI m_HealthUI;
    readonly List<AbilityUI> m_AbilityUIs = new List<AbilityUI>();
    Entity m_ControlledEntity;    // The character that the UI was built for
    int m_LastDamageInflictedTick;
    int m_LastDamageReceivedTick;
}

