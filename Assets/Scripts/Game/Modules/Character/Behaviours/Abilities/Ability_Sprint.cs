using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

[CreateAssetMenu(fileName = "Ability_Sprint",menuName = "FPS Sample/Abilities/Ability_Sprint")]
public class Ability_Sprint : CharBehaviorFactory
{
    [Serializable]
    public struct Settings : IComponentData
    {
	    public UserCommand.Button activateButton;
        public float stopDelay;
    }
	
    public struct PredictedState : IPredictedComponent<PredictedState>, IComponentData
    {
        public int active;
        public int terminating;
        public int terminateStartTick;
			
	    public static IPredictedComponentSerializerFactory CreateSerializerFactory()
	    {
		    return new PredictedComponentSerializerFactory<PredictedState>();
	    }
	    
        public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
        {
            writer.WriteBoolean("active", active == 1);
            writer.WriteBoolean("terminating", terminating == 1);
            writer.WriteInt32("terminateStartTick", terminateStartTick);
        }

        public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
        {
            active = reader.ReadBoolean() ? 1 : 0;
            terminating = reader.ReadBoolean() ? 1 : 0;
            terminateStartTick = reader.ReadInt32();
        }
		
	
#if UNITY_EDITOR
        public bool VerifyPrediction(ref PredictedState state)
        {
            return true;
        }

        public override string ToString()
        {
            return "Sprint.State active:" + active + " terminating:" + terminating;
        }
#endif  
    }
    
    public Settings settings;
    
	public override Entity Create(EntityManager entityManager, List<Entity> entities)
	{
		var entity = CreateCharBehavior(entityManager);
		entities.Add(entity);

		// Ability components
		entityManager.AddComponentData(entity, new PredictedState());
		entityManager.AddComponentData(entity, settings);
		return entity;
	}
}


[DisableAutoCreation]
partial class Sprint_RequestActive : BaseComponentSystem
{
	public Sprint_RequestActive(GameWorld world) : base(world)
	{
	}

	protected override void OnUpdate()
	{
		foreach (var (charAbilityRO, abilityCtrlRW, settingsRO) in
				 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>, RefRO<Ability_Sprint.Settings>>()
					 .WithAll<Ability_Sprint.PredictedState, ServerEntity>()
					 .WithNone<DespawningEntity>())
		{
			ref var abilityCtrl = ref abilityCtrlRW.ValueRW;

			if (abilityCtrl.behaviorState == AbilityControl.State.Active || abilityCtrl.behaviorState == AbilityControl.State.Cooldown)
				continue;

			var command = EntityManager.GetComponentData<UserCommandComponentData>(charAbilityRO.ValueRO.character).command;
			abilityCtrl.behaviorState = command.buttons.IsSet(settingsRO.ValueRO.activateButton) ?
				AbilityControl.State.RequestActive : AbilityControl.State.Idle;
		}
	}
}


[DisableAutoCreation]
partial class Sprint_Update : BaseComponentSystem
{
	public Sprint_Update(GameWorld world) : base(world)
	{
	}

	protected override void OnUpdate()
	{
		foreach (var (charAbilityRO, abilityCtrlRW, predictedStateRW, settingsRO) in
				 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>, RefRW<Ability_Sprint.PredictedState>, RefRO<Ability_Sprint.Settings>>()
					 .WithAll<ServerEntity>()
					 .WithNone<DespawningEntity>())
		{
			var charAbility = charAbilityRO.ValueRO;
			ref var abilityCtrl = ref abilityCtrlRW.ValueRW;
			ref var predictedState = ref predictedStateRW.ValueRW;
			var settings = settingsRO.ValueRO;

			if (abilityCtrl.active == 0 && predictedState.active == 0)
			{
				continue;
			}

			var charPredictedState = EntityManager.GetComponentData<CharacterPredictedData>(charAbility.character);

			var command = EntityManager.GetComponentData<UserCommandComponentData>(charAbility.character).command;
			var sprintAllowed = command.moveMagnitude > 0 && (command.moveYaw < 90.0f || command.moveYaw > 270);
			var sprintRequested = sprintAllowed && command.buttons.IsSet(settings.activateButton);

			if (sprintRequested && predictedState.active == 0)
			{
				abilityCtrl.behaviorState = AbilityControl.State.Active;
				predictedState.active = 1;
				predictedState.terminating = 0;
			}

			var startTerminate = !sprintAllowed || abilityCtrl.requestDeactivate == 1;			
			if (startTerminate && predictedState.active == 1 && predictedState.terminating == 0)
			{
				predictedState.terminating = 1;
				predictedState.terminateStartTick = m_world.worldTime.tick;
			}

			if (predictedState.terminating == 1 && m_world.worldTime.DurationSinceTick(predictedState.terminateStartTick) >
			    settings.stopDelay)
			{
				abilityCtrl.behaviorState = AbilityControl.State.Idle;
				predictedState.active = 0;
				abilityCtrl.behaviorState = AbilityControl.State.Idle;
			}

			if (abilityCtrl.active == 0)
			{
				// Behavior was forcefully deactivated
				abilityCtrl.behaviorState = AbilityControl.State.Idle;
				predictedState.active = 0;
			}

			charPredictedState.sprinting = abilityCtrl.behaviorState == AbilityControl.State.Active && predictedState.active == 1 && predictedState.terminating == 0 ? 1 : 0;

			EntityManager.SetComponentData(charAbility.character, charPredictedState);
		}
	}
}