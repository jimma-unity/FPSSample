using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

[CreateAssetMenu(fileName = "Ability_ProjectileLauncher",menuName = "FPS Sample/Abilities/Ability_ProjectileLauncher")]
public class Ability_ProjectileLauncher : CharBehaviorFactory
{
    public enum Phase
    {
        Idle,
        Active,
        Cooldown,
    }
    
    public struct LocalState : IComponentData
    {
        public int lastFireTick;
    }
    
    [Serializable]
    public struct Settings : IComponentData
    {
        public UserCommand.Button activateButton;
        
        public float activationDuration;        
        public float cooldownDuration;
        public CharacterPredictedData.Action fireAction;
        public float projectileRange;
        public WeakAssetReference projectileAssetGuid;
    }

    public struct PredictedState : IPredictedComponent<PredictedState>, IComponentData
    {
        public int activeTick;

        public static IPredictedComponentSerializerFactory CreateSerializerFactory()
        {
            return new PredictedComponentSerializerFactory<PredictedState>();
        }
        
        public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
        {
            writer.WriteInt32("activeTick", activeTick);
        }

        public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
        {
            activeTick = reader.ReadInt32();
        }
#if UNITY_EDITOR
        public bool VerifyPrediction(ref PredictedState state)
        {
            return activeTick == state.activeTick;
        }
#endif    
    }
    
    public struct InterpolatedState : IInterpolatedComponent<InterpolatedState>, IComponentData
    {
        public int fireTick;
        
        public static IInterpolatedComponentSerializerFactory CreateSerializerFactory()
        {
            return new InterpolatedComponentSerializerFactory<InterpolatedState>();
        }
        
        public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
        {
            writer.WriteInt32("fireTick", fireTick);
        }

        public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
        {
            fireTick = reader.ReadInt32();
        }

        public void Interpolate(ref SerializeContext context, ref InterpolatedState first, ref InterpolatedState last,
            float t)
        {
            this = first;
        }
    }
    
    public Settings settings;

    public override Entity Create(EntityManager entityManager, List<Entity> entities)
    {
        var entity = CreateCharBehavior(entityManager);
        entities.Add(entity);
		
        // Ability components
        entityManager.AddComponentData(entity, settings);
        entityManager.AddComponentData(entity, new LocalState());
        entityManager.AddComponentData(entity, new PredictedState());
        entityManager.AddComponentData(entity, new InterpolatedState());
        return entity;
    }
}
                  
[DisableAutoCreation]
partial class ProjectileLauncher_RequestActive : BaseComponentSystem
{
    public ProjectileLauncher_RequestActive(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        foreach (var (charAbilityRO, abilityCtrlRW, settingsRO) in
                 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>, RefRO<Ability_ProjectileLauncher.Settings>>()
                     .WithAll<Ability_ProjectileLauncher.PredictedState, ServerEntity>()
                     .WithNone<DespawningEntity>())
        {
            ref var abilityCtrl = ref abilityCtrlRW.ValueRW;

            if (abilityCtrl.behaviorState == AbilityControl.State.Active || abilityCtrl.behaviorState == AbilityControl.State.Cooldown)
                continue;

            var command = SystemAPI.GetComponent<UserCommandComponentData>(charAbilityRO.ValueRO.character).command;
            abilityCtrl.behaviorState = command.buttons.IsSet(settingsRO.ValueRO.activateButton) ?
                AbilityControl.State.RequestActive : AbilityControl.State.Idle;
        }
    }
}



[DisableAutoCreation]
partial class ProjectileLauncher_Update : BaseComponentSystem
{
    public ProjectileLauncher_Update(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        var time = m_world.worldTime;
        var ecb = new EntityCommandBuffer(Allocator.TempJob);

        foreach (var (abilityCtrlRW, predictedStateRW, settingsRO, entity) in
                 SystemAPI.Query<RefRW<AbilityControl>, RefRW<Ability_ProjectileLauncher.PredictedState>, RefRO<Ability_ProjectileLauncher.Settings>>()
                     .WithAll<ServerEntity>()
                     .WithNone<DespawningEntity>()
                     .WithEntityAccess())
        {
            ref var abilityCtrl = ref abilityCtrlRW.ValueRW;
            ref var predictedState = ref predictedStateRW.ValueRW;
            var state = settingsRO.ValueRO;

            switch (abilityCtrl.behaviorState)
            {
                case AbilityControl.State.RequestActive:
                    if (abilityCtrl.active == 1)
                    {
                        var charAbility = SystemAPI.GetComponent<CharBehaviour>(entity);
                        var character = EntityManager.GetComponentData<CharacterData>(charAbility.character);
                        var charPredictedStateRW = SystemAPI.GetComponentRW<CharacterPredictedData>(charAbility.character);
                        ref var charPredictedState = ref charPredictedStateRW.ValueRW;

                        abilityCtrl.behaviorState = AbilityControl.State.Active;
                        predictedState.activeTick = time.tick;

//                        GameDebug.Log("Ability_ProjectileLauncher SetAction:" + state.fireAction + " tick:" + time.tick);
                        charPredictedState.SetAction(state.fireAction, time.tick);

                        // Only spawn once for each tick (so it does not fire again when re-predicting)
                        var localStateRW = SystemAPI.GetComponentRW<Ability_ProjectileLauncher.LocalState>(entity);
                        if (time.tick > localStateRW.ValueRO.lastFireTick)
                        {
                            localStateRW.ValueRW.lastFireTick = time.tick;

                            var eyePos = charPredictedState.position + Vector3.up*character.eyeHeight;
                            var command = SystemAPI.GetComponent<UserCommandComponentData>(charAbility.character).command;

                            var endPos = eyePos + command.lookDir * state.projectileRange;
                            ProjectileRequest.Create(ecb, time.tick, time.tick - command.renderTick,
                                state.projectileAssetGuid, charAbility.character, character.teamId, eyePos, endPos);

                            SystemAPI.GetComponentRW<Ability_ProjectileLauncher.InterpolatedState>(entity).ValueRW.fireTick = time.tick;
                        }
                    }
                    break;
                case AbilityControl.State.Active:
                {
                    var phaseDuration = time.DurationSinceTick(predictedState.activeTick);
                    if (phaseDuration > state.activationDuration)
                    {
                        var charAbility = SystemAPI.GetComponent<CharBehaviour>(entity);

                        abilityCtrl.behaviorState = AbilityControl.State.Cooldown;

//                        GameDebug.Log("Ability_ProjectileLauncher SetAction:" + CharPredictedStateData.Action.None + " tick:" + time.tick);
                        SystemAPI.GetComponentRW<CharacterPredictedData>(charAbility.character).ValueRW
                            .SetAction(CharacterPredictedData.Action.None, time.tick);
                    }
                    break;
                }
                case AbilityControl.State.Cooldown:
                {
                    var phaseDuration = time.DurationSinceTick(predictedState.activeTick);
                    if (phaseDuration > state.cooldownDuration)
                    {
                        abilityCtrl.behaviorState = AbilityControl.State.Idle;
                    }
                    break;
                }
            }
        }

        ecb.Playback(EntityManager);
        ecb.Dispose();
    }
}

