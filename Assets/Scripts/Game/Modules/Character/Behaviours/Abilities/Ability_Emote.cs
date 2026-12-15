using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

public enum CharacterEmote
{
	None = 0,
	Victory,
	Defeat,
	DanceA,
}

[CreateAssetMenu(fileName = "Ability_Emote",menuName = "FPS Sample/Abilities/Emote")]
public class Ability_Emote : CharBehaviorFactory
{
	public struct InternalState : IComponentData
	{
		public int active;
		public int animDone;
	}

	public struct SerializerState : IReplicatedComponent, IComponentData
	{
		public CharacterEmote emote;
		public int emoteCount;

		public static IReplicatedComponentSerializerFactory CreateSerializerFactory()
		{
			return new ReplicatedComponentSerializerFactory<SerializerState>();
		}
		
		public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
		{
			writer.WriteInt16("emote", (short)emote);
			writer.WriteInt16("emoteCount", (short)emoteCount);
		}

		public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
		{
			emote = (CharacterEmote)reader.ReadInt16();
			emoteCount = reader.ReadInt16();
		}
	}
	
	public override Entity Create(EntityManager entityManager, List<Entity> entities)
	{
		var entity = CreateCharBehavior(entityManager);
		entities.Add(entity);
		
		entityManager.AddComponentData(entity, new InternalState());
		entityManager.AddComponentData(entity, new SerializerState());

		return entity;
	}
}


[DisableAutoCreation]
partial class Emote_RequestActive : BaseComponentSystem
{
	public Emote_RequestActive(GameWorld world) : base(world)
	{
	}

	protected override void OnUpdate()
	{
		foreach (var (charAbilityRO, abilityCtrlRW, entity) in
		         SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>>()
			         .WithAll<Ability_Emote.InternalState, ServerEntity>()
			         .WithNone<DespawningEntity>()
			         .WithEntityAccess())
		{
			var charAbility = charAbilityRO.ValueRO;
			ref var abilityCtrl = ref abilityCtrlRW.ValueRW;

			if (abilityCtrl.behaviorState == AbilityControl.State.Active || abilityCtrl.behaviorState == AbilityControl.State.Cooldown)
				continue;

			var command = EntityManager.GetComponentData<UserCommandComponentData>(charAbility.character).command;
			abilityCtrl.behaviorState = command.emote != CharacterEmote.None ?
				AbilityControl.State.RequestActive : AbilityControl.State.Idle;
		}
	}
}


[DisableAutoCreation]
partial class Emote_Update : BaseComponentSystem
{
	public Emote_Update(GameWorld world) : base(world)
	{
	}

	protected override void OnUpdate()
	{
		foreach (var (charAbilityRO, abilityCtrlRW, internalStateRW, serializerStateRW, abilityEntity) in
				 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>, RefRW<Ability_Emote.InternalState>, RefRW<Ability_Emote.SerializerState>>()
					 .WithAll<ServerEntity>()
					 .WithNone<DespawningEntity>()
					 .WithEntityAccess())
		{
			var charAbility = charAbilityRO.ValueRO;
			ref var abilityCtrl = ref abilityCtrlRW.ValueRW;
			ref var internalState = ref internalStateRW.ValueRW;
			ref var serializerState = ref serializerStateRW.ValueRW;

			if (abilityCtrl.active == 0)
			{
				// If deactivate from outside we need to clean up
				if (internalState.active == 1)
					Deactivate(abilityEntity, charAbility, ref abilityCtrl, ref internalState, ref serializerState);
				continue;
			}

			// Cancel if moving or requested 
			var command = EntityManager.GetComponentData<UserCommandComponentData>(charAbility.character).command;
			var moving = command.moveMagnitude > 0; 
			if( moving)
			{
				Deactivate(abilityEntity, charAbility, ref abilityCtrl, ref internalState, ref serializerState);
				continue;
			}

			if (internalState.animDone == 1)
			{
				Deactivate(abilityEntity, charAbility, ref abilityCtrl, ref internalState, ref serializerState);
				continue;
			}


			if (command.emote != CharacterEmote.None)
			{
				var charPredictedState = EntityManager.GetComponentData<CharacterPredictedData>(charAbility.character);

				abilityCtrl.behaviorState = AbilityControl.State.Active;
				serializerState.emote = command.emote;
				serializerState.emoteCount = serializerState.emoteCount + 1;
				charPredictedState.cameraProfile = CameraProfile.ThirdPerson;
				internalState.active = 1;

				EntityManager.SetComponentData(charAbility.character, charPredictedState);
			}
		}
	}
	
	void Deactivate(Entity abilityEntity, CharBehaviour charAbility, ref AbilityControl abilityCtrl,
		ref Ability_Emote.InternalState internalState, ref Ability_Emote.SerializerState serializerState)
	{
		var charPredictedState = EntityManager.GetComponentData<CharacterPredictedData>(charAbility.character);

		abilityCtrl.behaviorState = AbilityControl.State.Idle;
		serializerState.emote = CharacterEmote.None;
		internalState.active = 0;
		internalState.animDone = 0;
		charPredictedState.cameraProfile = CameraProfile.FirstPerson;
		
		EntityManager.SetComponentData(charAbility.character, charPredictedState);
	}
}