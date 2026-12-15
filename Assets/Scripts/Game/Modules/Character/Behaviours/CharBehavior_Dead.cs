using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

[CreateAssetMenu(fileName = "Dead",menuName = "FPS Sample/Abilities/Dead")]
public class CharBehavior_Dead : CharBehaviorFactory
{
    public struct InternalState : IComponentData
    {
        public int foo;
    }
    
    public override Entity Create(EntityManager entityManager, List<Entity> entities)
    {
        var entity = CreateCharBehavior(entityManager);
        entities.Add(entity);
		
        // Ability components
        entityManager.AddComponentData(entity, new InternalState());

        return entity;
    }
}


[DisableAutoCreation]
partial class Dead_RequestActive : BaseComponentSystem
{
    public Dead_RequestActive(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        foreach (var (charAbilityRO, abilityCtrlRW) in
                 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>>()
                     .WithAll<CharBehavior_Dead.InternalState, ServerEntity>()
                     .WithNone<DespawningEntity>())
        {
            var charAbility = charAbilityRO.ValueRO;
            ref var abilityCtrl = ref abilityCtrlRW.ValueRW;

            if (abilityCtrl.behaviorState == AbilityControl.State.Active || abilityCtrl.behaviorState == AbilityControl.State.Cooldown)
                continue;

            if (abilityCtrl.active == 0)
            {
                var healthState = EntityManager.GetComponentData<HealthStateData>(charAbility.character);
                if (healthState.health <= 0)
                {
                    abilityCtrl.behaviorState = AbilityControl.State.RequestActive;
                }
            }
        }
    }
}


[DisableAutoCreation]
partial class Dead_Update : BaseComponentSystem
{
    public Dead_Update(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        foreach (var (charAbilityRO, abilityCtrlRW) in
                 SystemAPI.Query<RefRO<CharBehaviour>, RefRW<AbilityControl>>()
                     .WithAll<CharBehavior_Dead.InternalState, ServerEntity>()
                     .WithNone<DespawningEntity>())
        {
            var charAbility = charAbilityRO.ValueRO;
            ref var abilityCtrl = ref abilityCtrlRW.ValueRW;

            if (abilityCtrl.active == 0)
                continue;

            if (abilityCtrl.behaviorState != AbilityControl.State.Active)
            {
                abilityCtrl.behaviorState = AbilityControl.State.Active;

                var charPredictedState = EntityManager.GetComponentData<CharacterPredictedData>(charAbility.character);
                charPredictedState.cameraProfile = CameraProfile.ThirdPerson;
                EntityManager.SetComponentData(charAbility.character, charPredictedState);
            }
        }
    }
}