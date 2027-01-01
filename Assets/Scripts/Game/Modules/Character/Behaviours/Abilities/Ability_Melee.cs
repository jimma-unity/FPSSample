using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

[CreateAssetMenu(fileName = "Ability_Melee",menuName = "FPS Sample/Abilities/Ability_Melee")]
public class Ability_Melee : CharBehaviorFactory
{
    public enum Phase
    {
        Idle,
        Punch,
        Hold,
    }
    
    public struct LocalState : IComponentData
    {
        public int lastHitCheckTick;
        public int rayQueryId;
    }
    
    [Serializable]
    public struct Settings : IComponentData
    {
        public UserCommand.Button activateButton;
        
        public float damage;
        public float damageDist;
        public float damageRadius;
        public float damageImpulse;
        public float impactTime;
        public int punchPerSecond;

        public CharacterPredictedData.Action punchAction;
    }

    public struct PredictedState : IPredictedComponent<PredictedState>, IComponentData
    {
        public Phase phase;
        public int phaseStartTick;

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
            writer.WriteInt32("startTick", phaseStartTick);
        }

        public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
        {
            phase = (Phase)reader.ReadInt32();
            phaseStartTick = reader.ReadInt32();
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
        public int impactTick;
        
        public static IInterpolatedComponentSerializerFactory CreateSerializerFactory()
        {
            return new InterpolatedComponentSerializerFactory<InterpolatedState>();
        }

        public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
        {
            writer.WriteInt32("impactTick", impactTick);
        }

        public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
        {
            impactTick = reader.ReadInt32();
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
        var localState = new Ability_Melee.LocalState
        {
            rayQueryId = -1,
        };
        entityManager.AddComponentData(entity, localState);
        entityManager.AddComponentData(entity, new PredictedState());
        entityManager.AddComponentData(entity, new InterpolatedState());
        return entity;
    }
}



[DisableAutoCreation]
partial class Melee_RequestActive : BaseComponentSystem
{
    public Melee_RequestActive(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        foreach (var (charAbilityRO, abilityCtrlRW, settingsRO, entity) in
                 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>, RefRO<Ability_Melee.Settings>>()
                     .WithAll<Ability_Melee.PredictedState, ServerEntity>()
                     .WithNone<DespawningEntity>()
                     .WithEntityAccess())
        {
            var charAbility = charAbilityRO.ValueRO;
            ref var abilityCtrl = ref abilityCtrlRW.ValueRW;
            var settings = settingsRO.ValueRO;

            if (abilityCtrl.behaviorState == AbilityControl.State.Active || abilityCtrl.behaviorState == AbilityControl.State.Cooldown)
                continue;

            var command = EntityManager.GetComponentData<UserCommandComponentData>(charAbility.character).command;
            abilityCtrl.behaviorState = command.buttons.IsSet(settings.activateButton) ?
                AbilityControl.State.RequestActive : AbilityControl.State.Idle;
        }
    }
}


[DisableAutoCreation]
partial class Melee_Update : BaseComponentSystem
{
    public Melee_Update(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        var time = m_world.worldTime;
        var queryReciever = World.GetExistingSystemManaged<RaySphereQueryReciever>();

        foreach (var (charAbilityRO, abilityCtrlRW, localStateRW, predictedStateRW, settingsRO, abilityEntity) in
                 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>, RefRW<Ability_Melee.LocalState>,
                         RefRW<Ability_Melee.PredictedState>, RefRO<Ability_Melee.Settings>>()
                     .WithAll<ServerEntity>()
                     .WithNone<DespawningEntity>()
                     .WithEntityAccess())
        {
            var charAbility = charAbilityRO.ValueRO;
            ref var abilityCtrl = ref abilityCtrlRW.ValueRW;
            ref var localState = ref localStateRW.ValueRW;
            ref var predictedState = ref predictedStateRW.ValueRW;
            var settings = settingsRO.ValueRO;

            if (abilityCtrl.active == 0)
            {
                if (predictedState.phase != Ability_Melee.Phase.Idle)
                    predictedState.SetPhase(Ability_Melee.Phase.Idle, time.tick);
                continue;
            }

            switch (predictedState.phase)
            {
                case Ability_Melee.Phase.Idle:
                    {
                        var charPredictedState = EntityManager.GetComponentData<CharacterPredictedData>(charAbility.character);

                        abilityCtrl.behaviorState = AbilityControl.State.Active;
                        predictedState.SetPhase(Ability_Melee.Phase.Punch, time.tick);
                        charPredictedState.SetAction(settings.punchAction, time.tick);

                        EntityManager.SetComponentData(charAbility.character, charPredictedState);

                        break;
                    }
                case Ability_Melee.Phase.Punch:
                    {
                        var phaseDuration = time.DurationSinceTick(predictedState.phaseStartTick);
                        if (phaseDuration >= settings.impactTime)
                        {
                            var character = EntityManager.GetComponentData<CharacterData>(charAbility.character);
                            var charPredictedState = EntityManager.GetComponentData<CharacterPredictedData>(charAbility.character);
                            var command = EntityManager.GetComponentData<UserCommandComponentData>(charAbility.character).command;
                            var viewDir = command.lookDir;
                            var eyePos = charPredictedState.position + Vector3.up*character.eyeHeight;

                            predictedState.SetPhase(Ability_Melee.Phase.Hold, time.tick);

                            localState.rayQueryId = queryReciever.RegisterQuery(new RaySphereQueryReciever.Query()
                            {
                                origin = eyePos,
                                direction = viewDir,
                                distance = settings.damageDist,
                                ExcludeOwner = charAbility.character,
                                hitCollisionTestTick = command.renderTick,
                                radius = settings.damageRadius,
                                mask = ~0U,
                            });

                            break;
                        }
                        break;
                    }
                case Ability_Melee.Phase.Hold:
                    {
                        var holdEndDuration = 1.0f / settings.punchPerSecond - settings.impactTime;
                        var phaseDuration = time.DurationSinceTick(predictedState.phaseStartTick);
                        if (phaseDuration > holdEndDuration)
                        {
                            var charPredictedState = EntityManager.GetComponentData<CharacterPredictedData>(charAbility.character);

                            abilityCtrl.behaviorState = AbilityControl.State.Idle;
                            predictedState.SetPhase(Ability_Melee.Phase.Idle, time.tick);
                            charPredictedState.SetAction(CharacterPredictedData.Action.None, time.tick);

                            EntityManager.SetComponentData(charAbility.character, charPredictedState);

                            break;
                        }

                        break;
                    }
            }
        }
    }
}


[DisableAutoCreation]
partial class Melee_HandleCollision : BaseComponentSystem
{
    readonly bool m_applyDamage;

    // Clients only predict the impact. The server decides the damage
    public Melee_HandleCollision(GameWorld world, bool applyDamage) : base(world)
    {
        m_applyDamage = applyDamage;
    }

    protected override void OnUpdate()
    {
        var queryReciever = World.GetExistingSystemManaged<RaySphereQueryReciever>();

        foreach (var (localStateRW, entity) in
                 SystemAPI.Query<RefRW<Ability_Melee.LocalState>>()
                     .WithAll<ServerEntity>()
                     .WithNone<DespawningEntity>()
                     .WithEntityAccess())
        {
            ref var localState = ref localStateRW.ValueRW;
            if (localState.rayQueryId == -1)
                continue;

            RaySphereQueryReciever.Query query;
            RaySphereQueryReciever.QueryResult queryResult;
            queryReciever.GetResult(localState.rayQueryId, out query, out queryResult);
            localState.rayQueryId = -1;

            if (queryResult.hitCollisionOwner != Entity.Null)
            {
                if (m_applyDamage)
                {
                    var charAbility = SystemAPI.GetComponent<CharBehaviour>(entity);
                    var settings = SystemAPI.GetComponent<Ability_Melee.Settings>(entity);

                    var damageEventBuffer = SystemAPI.GetBuffer<DamageEvent>(queryResult.hitCollisionOwner);
                    DamageEvent.AddEvent(damageEventBuffer, charAbility.character, settings.damage, query.direction, settings.damageImpulse);
                }

                SystemAPI.GetComponentRW<Ability_Melee.InterpolatedState>(entity).ValueRW.impactTick = m_world.worldTime.tick;
            }
        }
    }
}