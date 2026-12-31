using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

[CreateAssetMenu(fileName = "Ability_GrenadeLauncher",menuName = "FPS Sample/Abilities/Ability_GrenadeLauncher")]
public class Ability_GrenadeLauncher : CharBehaviorFactory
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
        public float grenadeVelocity;
        public float grenadePitchAngle;
        public WeakAssetReference assetGuid;
    }


    public struct PredictedState : IPredictedComponent<PredictedState>, IComponentData
    {
        public Phase phase;
        public int phaseStartTick;
        public int fireRequestedTick;    

        public void SetPhase(Phase phase, int tick)
        {
            this.phase = phase;
            this.phaseStartTick = tick;
        }
        
        public static IPredictedComponentSerializerFactory CreateSerializerFactory()
        {
            return new PredictedComponentSerializerFactory<PredictedState>();
        }

        public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
        {
            writer.WriteInt32("phase", (int)phase);
            writer.WriteInt32("phaseStart", phaseStartTick);
            writer.WriteInt32("fireRequestedTick", fireRequestedTick);
        }

        public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
        {
            phase = (Phase)reader.ReadInt32();
            phaseStartTick = reader.ReadInt32();
            fireRequestedTick = reader.ReadInt32();
        }
#if UNITY_EDITOR        
        public bool VerifyPrediction(ref PredictedState state)
        {
            return phase == state.phase
                   && phaseStartTick == state.phaseStartTick;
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
		
        entityManager.AddComponentData(entity, settings);
        entityManager.AddComponentData(entity, new LocalState());
        entityManager.AddComponentData(entity, new PredictedState());
        entityManager.AddComponentData(entity, new InterpolatedState());
        return entity;
    }

}


[DisableAutoCreation]
partial class GrenadeLauncher_RequestActive : BaseComponentSystem
{
    public GrenadeLauncher_RequestActive(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        foreach (var (charAbilityRO, abilityCtrlRW, settingsRO) in
                 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>, RefRO<Ability_GrenadeLauncher.Settings>>()
                     .WithAll<Ability_GrenadeLauncher.PredictedState, ServerEntity>()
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
partial class GrenadeLauncher_Update : BaseComponentSystem
{
    public GrenadeLauncher_Update(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        var time = m_world.worldTime;
        var ecb = new EntityCommandBuffer(Allocator.TempJob);

        foreach (var (abilityCtrlRW, predictedStateRW, settingsRO, entity) in
                 SystemAPI.Query<RefRW<AbilityControl>, RefRW<Ability_GrenadeLauncher.PredictedState>, RefRO<Ability_GrenadeLauncher.Settings>>()
                     .WithAll<ServerEntity>()
                     .WithNone<DespawningEntity>()
                     .WithEntityAccess())
        {
            ref var abilityCtrl = ref abilityCtrlRW.ValueRW;
            ref var predictedState = ref predictedStateRW.ValueRW;
            var state = settingsRO.ValueRO;

            switch (predictedState.phase)
            {
                case Ability_GrenadeLauncher.Phase.Idle:
                    if (abilityCtrl.active == 1)
                    {
                        var charAbility = SystemAPI.GetComponent<CharBehaviour>(entity);
                        var charPredictedStateRW = SystemAPI.GetComponentRW<CharacterPredictedData>(charAbility.character);
                        ref var charPredictedState = ref charPredictedStateRW.ValueRW;
                        var character = EntityManager.GetComponentData<CharacterData>(charAbility.character);

                        abilityCtrl.behaviorState = AbilityControl.State.Active;

                        predictedState.SetPhase(Ability_GrenadeLauncher.Phase.Active, time.tick);

                        charPredictedState.SetAction(state.fireAction, time.tick);

                        // Only spawn once for each tick (so it does not fire again when re-predicting)
                        var localStateRW = SystemAPI.GetComponentRW<Ability_GrenadeLauncher.LocalState>(entity);
                        if (time.tick > localStateRW.ValueRO.lastFireTick)
                        {
                            localStateRW.ValueRW.lastFireTick = time.tick;

                            var eyePos = charPredictedState.position + Vector3.up*character.eyeHeight;

                            var command = SystemAPI.GetComponent<UserCommandComponentData>(charAbility.character).command;

                            var startDir = command.lookDir;
                            var right = math.cross(new float3(0, 1, 0),startDir);
                            var pitchRot = quaternion.AxisAngle(right,
                                -math.radians(state.grenadePitchAngle));
                            startDir = math.mul(pitchRot, startDir);

                            var velocity = startDir*state.grenadeVelocity;

                            GrenadeSpawnRequest.Create(ecb, state.assetGuid, eyePos,
                                velocity, charAbility.character, character.teamId);

                            SystemAPI.GetComponentRW<Ability_GrenadeLauncher.InterpolatedState>(entity).ValueRW.fireTick = time.tick;
                        }
                    }
                    break;
                case Ability_GrenadeLauncher.Phase.Active:
                {
                    var phaseDuration = time.DurationSinceTick(predictedState.phaseStartTick);
                    if (phaseDuration > state.activationDuration)
                    {
                        var charAbility = SystemAPI.GetComponent<CharBehaviour>(entity);

                        abilityCtrl.behaviorState = AbilityControl.State.Cooldown;

                        predictedState.SetPhase(Ability_GrenadeLauncher.Phase.Cooldown, time.tick);

                        SystemAPI.GetComponentRW<CharacterPredictedData>(charAbility.character).ValueRW
                            .SetAction(CharacterPredictedData.Action.None, time.tick);
                    }
                    break;
                }
                case Ability_GrenadeLauncher.Phase.Cooldown:
                {
                    var phaseDuration = time.DurationSinceTick(predictedState.phaseStartTick);
                    if (phaseDuration > state.cooldownDuration)
                    {
                        abilityCtrl.behaviorState = AbilityControl.State.Idle;

                        predictedState.SetPhase(Ability_GrenadeLauncher.Phase.Idle, time.tick);
                    }
                    break;
                }
            }
        }

        ecb.Playback(EntityManager);
        ecb.Dispose();
    }
}