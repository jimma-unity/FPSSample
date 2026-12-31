using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[CreateAssetMenu(fileName = "Ability_Chaingun",menuName = "FPS Sample/Abilities/Ability_Chaingun")]
public class Ability_Chaingun : CharBehaviorFactory
{
    public enum State
    {
        Idle,
        Fire,
        Reload,
    }
    
    public struct LocalState : IComponentData
    {
        public int lastFireTick;
    }
    
    [Serializable]
    public struct Settings : IComponentData
    {
        public UserCommand.Button fireButton;
        public UserCommand.Button reloadButton;

        public int clipSize;
        public float minFireRate;
        public float maxFireRate;
        public float fireRateAcceleration;
        public float reloadDuration;
        public float projectileRange;
        public WeakAssetReference projectileAssetGuid;
    }

    public struct PredictedState : IPredictedComponent<PredictedState>, IComponentData
    {
        public State state;
        public int actionStartTick;
        public int ammoInClip;
        public float fireRate;

        public void SetPhase(State action, int tick)
        {
            this.state = action;
            this.actionStartTick = tick;
        }
        
        public static IPredictedComponentSerializerFactory CreateSerializerFactory()
        {
            return new PredictedComponentSerializerFactory<PredictedState>();
        }

        public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
        {
            writer.WriteInt32("phase", (int)state);
            writer.WriteInt32("phaseStart", actionStartTick);
            writer.WriteInt32("ammoInClip", ammoInClip);
            writer.WriteFloatQ("fireRate", fireRate,2);
        }

        public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
        {
            state = (State)reader.ReadInt32();
            actionStartTick = reader.ReadInt32();
            ammoInClip = reader.ReadInt32();
            fireRate = reader.ReadFloatQ();
        }
        
#if UNITY_EDITOR
        public bool VerifyPrediction(ref PredictedState state)
        {
            return this.state == state.state
                   && actionStartTick == state.actionStartTick;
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
        var predictedState = new PredictedState
        {
            ammoInClip = settings.clipSize,
            fireRate = settings.minFireRate
        };

        entityManager.AddComponentData(entity, settings);
        entityManager.AddComponentData(entity, new LocalState());
        entityManager.AddComponentData(entity, predictedState);
        entityManager.AddComponentData(entity, new InterpolatedState());
        return entity;
    }
    
    static public State GetPreferredState(ref PredictedState predictedState, ref Settings settings, 
        ref UserCommand command)
    {
        if (command.buttons.IsSet(settings.reloadButton) && predictedState.ammoInClip < settings.clipSize)
        {
            return State.Reload;
        }
		
        var isIdle = predictedState.state == State.Idle;
        if (isIdle)
        {
            if (command.buttons.IsSet(settings.fireButton) && predictedState.ammoInClip == 0)
            {
                return State.Reload;
            }
        }

        return command.buttons.IsSet(settings.fireButton) ? State.Fire : State.Idle;
    }
}

[DisableAutoCreation]
partial class Chaingun_RequestActive : BaseComponentSystem
{
    public Chaingun_RequestActive(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        foreach (var (charAbilityRO, abilityCtrlRW, predictedStateRO, settingsRO) in
                 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>, RefRO<Ability_Chaingun.PredictedState>, RefRO<Ability_Chaingun.Settings>>()
                     .WithAll<ServerEntity>()
                     .WithNone<DespawningEntity>())
        {
            ref var abilityCtrl = ref abilityCtrlRW.ValueRW;

            if (abilityCtrl.behaviorState == AbilityControl.State.Active || abilityCtrl.behaviorState == AbilityControl.State.Cooldown)
                continue;

            // Local copies: GetPreferredState takes refs
            var predictedState = predictedStateRO.ValueRO;
            var settings = settingsRO.ValueRO;
            var command = SystemAPI.GetComponent<UserCommandComponentData>(charAbilityRO.ValueRO.character).command;
            var request = Ability_Chaingun.GetPreferredState(ref predictedState, ref settings, ref command);
            abilityCtrl.behaviorState = request != Ability_Chaingun.State.Idle ? AbilityControl.State.RequestActive : AbilityControl.State.Idle;
        }
    }
}


[DisableAutoCreation]
partial class Chaingun_Update : BaseComponentSystem
{
    private EntityCommandBuffer ecb;
    
    public Chaingun_Update(GameWorld world) : base(world)
    {
    }
    
    protected override void OnUpdate()
    {
        ecb = new EntityCommandBuffer(Allocator.TempJob);
        
        foreach (var (charAbilityRO, abilityCtrlRW, predictedStateRW, settingsRO, abilityEntity) in
                 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>, RefRW<Ability_Chaingun.PredictedState>, RefRO<Ability_Chaingun.Settings>>()
                     .WithAll<ServerEntity>()
                     .WithNone<DespawningEntity>()
                     .WithEntityAccess())
        {
            var charAbility = charAbilityRO.ValueRO;
            ref var abilityCtrl = ref abilityCtrlRW.ValueRW;
            ref var predictedState = ref predictedStateRW.ValueRW;
            var settings = settingsRO.ValueRO;

            var time = m_world.worldTime;

            // Adjust fire rate
            if (predictedState.state == Ability_Chaingun.State.Fire)
            {
                predictedState.fireRate += settings.fireRateAcceleration * time.tickDuration;
            }
            else
                predictedState.fireRate -= settings.fireRateAcceleration * time.tickDuration;
            predictedState.fireRate = Mathf.Clamp(predictedState.fireRate, settings.minFireRate, settings.maxFireRate);

            if (abilityCtrl.active == 0)
            {
                continue;
            }

            var command = SystemAPI.GetComponent<UserCommandComponentData>(charAbility.character).command;
            var request = Ability_Chaingun.GetPreferredState(ref predictedState, ref settings, ref command);

            switch (predictedState.state)
            {
                case Ability_Chaingun.State.Idle:
                    {
                        if (request == Ability_Chaingun.State.Reload)
                        {
                            EnterReloadingPhase(charAbility.character, ref abilityCtrl, ref predictedState, time.tick);
                            break;
                        }

                        if (request == Ability_Chaingun.State.Fire)
                        {
                            EnterFiringPhase(abilityEntity, charAbility.character, ref abilityCtrl, ref predictedState, ref settings, time.tick);
                            break;
                        }
                        break;
                    }
                case Ability_Chaingun.State.Fire:
                    {
                        var fireDuration = 1.0f / predictedState.fireRate;
                        var phaseDuration = time.DurationSinceTick(predictedState.actionStartTick);
                        if (phaseDuration > fireDuration)
                        {
                            if (request == Ability_Chaingun.State.Fire && predictedState.ammoInClip > 0)
                                EnterFiringPhase(abilityEntity, charAbility.character, ref abilityCtrl, ref predictedState, ref settings, time.tick);
                            else
                                EnterIdlePhase(charAbility.character, ref abilityCtrl, ref predictedState, time.tick);

                            break;
                        }
                        break;
                    }
                case Ability_Chaingun.State.Reload:
                    {
                        var phaseDuration = time.DurationSinceTick(predictedState.actionStartTick);
                        if (phaseDuration > settings.reloadDuration)
                        {
                            var neededInClip = settings.clipSize - predictedState.ammoInClip;
                            predictedState.ammoInClip += neededInClip;

                            EnterIdlePhase(charAbility.character, ref abilityCtrl, ref predictedState, time.tick);
                            break;
                        }
                        break;
                    }
            }
        }

        ecb.Playback(EntityManager);
        ecb.Dispose();
    }
    
    void EnterReloadingPhase(Entity characterEntity, ref AbilityControl abilityCtrl, 
        ref Ability_Chaingun.PredictedState predictedState, int tick)
    {
//        GameDebug.Log("Chaingun.EnterReloadingPhase");

        abilityCtrl.behaviorState = AbilityControl.State.Active;
        predictedState.SetPhase(Ability_Chaingun.State.Reload, tick);
        SystemAPI.GetComponentRW<CharacterPredictedData>(characterEntity).ValueRW
            .SetAction(CharacterPredictedData.Action.Reloading, tick);
    }

    void EnterIdlePhase(Entity characterEntity, ref AbilityControl abilityCtrl, 
        ref Ability_Chaingun.PredictedState predictedState, int tick)
    {
//        GameDebug.Log("Chaingun.EnterIdlePhase");

        abilityCtrl.behaviorState = AbilityControl.State.Idle;
        predictedState.SetPhase(Ability_Chaingun.State.Idle, tick);
        SystemAPI.GetComponentRW<CharacterPredictedData>(characterEntity).ValueRW
            .SetAction(CharacterPredictedData.Action.None, tick);
    }

    void EnterFiringPhase(Entity abilityEntity, Entity characterEntity, ref AbilityControl abilityCtrl
        , ref Ability_Chaingun.PredictedState predictedState, ref Ability_Chaingun.Settings settings, int tick)
    {
//        GameDebug.Log("Chaingun.EnterFiringPhase");

        var charPredictedStateRW = SystemAPI.GetComponentRW<CharacterPredictedData>(characterEntity);
        ref var charPredictedState = ref charPredictedStateRW.ValueRW;
        var character = EntityManager.GetComponentData<CharacterData>(characterEntity);

        abilityCtrl.behaviorState = AbilityControl.State.Active;
        predictedState.SetPhase(Ability_Chaingun.State.Fire, tick);
        predictedState.ammoInClip -= 1;
        charPredictedState.SetAction(CharacterPredictedData.Action.PrimaryFire, tick);

        // Only fire shot once for each tick (so it does not fire again when re-predicting)
        var localStateRW = SystemAPI.GetComponentRW<Ability_Chaingun.LocalState>(abilityEntity);
        if (tick > localStateRW.ValueRO.lastFireTick)
        {
            localStateRW.ValueRW.lastFireTick = tick;

            var command = SystemAPI.GetComponent<UserCommandComponentData>(characterEntity).command;
            var eyePos = charPredictedState.position + Vector3.up*character.eyeHeight; 
            var endPos = eyePos + command.lookDir * settings.projectileRange;

            //GameDebug.Log("Request Projectile. Tick:" + tick);
            ProjectileRequest.Create(ecb, tick, tick - command.renderTick,
                settings.projectileAssetGuid, characterEntity, character.teamId, eyePos, endPos);

            SystemAPI.GetComponentRW<Ability_Chaingun.InterpolatedState>(abilityEntity).ValueRW.fireTick = tick;
        }
    }
}
