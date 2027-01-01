using System;
using System.Collections.Generic;
using JetBrains.Annotations;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Serialization;

public struct CharacterEventsData : IComponentData
{
	public float minFootstepInterval;
	public UnityObjectRef<SoundDef> footstepLeft;
	public UnityObjectRef<SoundDef> footstepRight;
	public UnityObjectRef<SoundDef> land;
	public UnityObjectRef<SoundDef> doubleJump;
	public UnityObjectRef<SoundDef> jumpStart;
	public UnityObjectRef<Transform> soundParent;

	public CharacterPredictedData.LocoState previousLocoState;

	public bool active;
	public bool nextFootLeft;
	public float lastFootstepTime;

	// Set by animation events and state changes, cleared when the sound is played
	public bool onFootDown;
	public bool onLand;
	public bool onDoubleJump;
	public bool onJumpStart;

	public void GenerateStateChangeEvents(in CharacterInterpolatedData animState)
	{
		if (animState.charLocoState != previousLocoState)

		{
			if (animState.charLocoState == CharacterPredictedData.LocoState.DoubleJump)
			{
				onDoubleJump = true;
			}

			if (animState.charLocoState == CharacterPredictedData.LocoState.Stand ||
				animState.charLocoState == CharacterPredictedData.LocoState.GroundMove)
			{
				if (previousLocoState == CharacterPredictedData.LocoState.InAir ||
					previousLocoState == CharacterPredictedData.LocoState.DoubleJump)
				{
					onLand = true;
				}
			}

			if (animState.charLocoState == CharacterPredictedData.LocoState.Jump)
			{
				onJumpStart = true;
			}

			previousLocoState = animState.charLocoState;
		}
	}
}

[DisallowMultipleComponent]
public class CharacterEvents : MonoBehaviour, IEntitySetup
{
	public float minFootstepInterval = 0.2f;
	public SoundDef footstepLeft;
	public SoundDef footstepRight;
    [FormerlySerializedAs("landSound")]
    public SoundDef land;
	[FormerlySerializedAs("doubleJumpSound")]
	public SoundDef doubleJump;
	[FormerlySerializedAs("jumpStartSound")]
	public SoundDef jumpStart;

	public void SetupEntity(EntityManager entityManager, Entity entity)
	{
		entityManager.AddComponentData(entity, new CharacterEventsData
		{
			minFootstepInterval = minFootstepInterval,
			footstepLeft = footstepLeft,
			footstepRight = footstepRight,
			land = land,
			doubleJump = doubleJump,
			jumpStart = jumpStart,
			soundParent = transform,
		});
	}

	// Animation event, sent by the Animator
    void OnCharEvent(AnimationEvent e)
    {
        if (!TryGetComponent<GameObjectEntity>(out var gameObjectEntity))
            return;

        var entity = gameObjectEntity.Entity;
        var entityManager = gameObjectEntity.EntityManager;
        if (!entityManager.HasComponent<CharacterEventsData>(entity))
            return;

        var charEvents = entityManager.GetComponentData<CharacterEventsData>(entity);
        switch (e.stringParameter)
        {
            case "FootDown":
            case "LeftFootDown":
            case "RightFootDown":
                charEvents.onFootDown = true;
                break;
            case "Land":
                charEvents.onLand = true;
                break;
        }
        entityManager.SetComponentData(entity, charEvents);
    }
}


[DisableAutoCreation]
public partial class HandleCharacterEvents : SystemBase
{
	protected override void OnUpdate()
	{
		foreach (var (charEventsRW, charPresentationRO) in
				SystemAPI.Query<RefRW<CharacterEventsData>, RefRO<CharacterPresentationData>>())
		{
			ref var charEvents = ref charEventsRW.ValueRW;
			var charPresentation = charPresentationRO.ValueRO;

			var presentationState = SystemAPI.GetComponent<CharacterInterpolatedData>(charPresentation.character);  
			charEvents.GenerateStateChangeEvents(presentationState);
			
			//Fire sounds based on active events
			if (!charEvents.active)
				continue;

			// TODO clear events first frame active, so we dont fire all events accumulated while inactive
			
			var soundParent = charEvents.soundParent.Value;
			GameDebug.Assert(charEvents.footstepLeft.Value && charEvents.footstepRight.Value, "Footstep on {0} not set up", soundParent);

			if (charEvents.onFootDown)
			{
				if (SystemAPI.Time.ElapsedTime > charEvents.lastFootstepTime + charEvents.minFootstepInterval)
				{
					var sound = charEvents.nextFootLeft ? charEvents.footstepLeft : charEvents.footstepRight;
					Game.SoundSystem.Play(sound.Value, soundParent);
					charEvents.nextFootLeft = !charEvents.nextFootLeft;
					charEvents.lastFootstepTime = (float)SystemAPI.Time.ElapsedTime;
				}

				charEvents.onFootDown = false;
			}

			if (charEvents.onLand)
			{
				if (charEvents.land.Value != null)
				{
					Game.SoundSystem.Play(charEvents.land.Value, soundParent);
					charEvents.onLand = false;
				}
			}

			if (charEvents.onDoubleJump)
			{
				if (charEvents.doubleJump.Value != null)
				{
					Game.SoundSystem.Play(charEvents.doubleJump.Value, soundParent);
					charEvents.onDoubleJump = false;
				}
			}

			if (charEvents.onJumpStart)
			{
				if (charEvents.jumpStart.Value != null)
				{
					Game.SoundSystem.Play(charEvents.jumpStart.Value, soundParent);
					charEvents.onJumpStart = false;
				}
			}
		}
	}
}
