using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Entities;
using UnityEngine.Playables;


public struct ItemActionTimelineData : IComponentData
{
    public CharacterPredictedData.Action prevAction;
    public int prevActionTick;
    public UnityObjectRef<PlayableDirector> currentTimeline;
}

[InternalBufferCapacity(0)]
public struct ItemActionTimelineElement : IBufferElementData
{
    public CharacterPredictedData.Action action;
    public UnityObjectRef<PlayableDirector> director;
}

public class ItemActionTimelineTrigger : MonoBehaviour, IEntitySetup
{
    [Serializable]
    public struct ActionTimelines
    {
        public CharacterPredictedData.Action action;
        public PlayableDirector director;   
    }
    public ActionTimelines[] actionTimelines;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new ItemActionTimelineData());
        var timelines = entityManager.AddBuffer<ItemActionTimelineElement>(entity);
        foreach (var map in actionTimelines) 
        {
            if(map.director != null)
                timelines.Add(new ItemActionTimelineElement { action = map.action, director = map.director });
        }
    }
}

// System
[DisableAutoCreation]
public partial class UpdateItemActionTimelineTrigger : BaseComponentSystem
{
    public UpdateItemActionTimelineTrigger(GameWorld world) : base(world) {}

    protected override void OnUpdate()
    {
        foreach (var (charPresentationRO, stateRW, timelines) in
                 SystemAPI.Query<RefRO<CharacterPresentationData>, RefRW<ItemActionTimelineData>, DynamicBuffer<ItemActionTimelineElement>>()
                     .WithNone<DespawningEntity>())
        {
            var charPresentation = charPresentationRO.ValueRO;

            if (!charPresentation.isVisible)
                continue;

            var animState = SystemAPI.GetComponent<CharacterInterpolatedData>(charPresentation.character);
            Update(ref stateRW.ValueRW, timelines, animState);
        }
    }


    static void Update(ref ItemActionTimelineData state, DynamicBuffer<ItemActionTimelineElement> timelines, in CharacterInterpolatedData animState)
    {
        var newAction = state.prevAction != animState.charAction;
        var newActionTick = state.prevActionTick != animState.charActionTick;
        if (newAction || newActionTick)
        {
            foreach (var timeline in timelines)
            {
                if (timeline.action != animState.charAction)
                    continue;

                var director = timeline.director.Value;
                var currentTimeline = state.currentTimeline.Value;
                if (currentTimeline != null && director != currentTimeline)
                {
                    currentTimeline.Stop();
                }

                state.currentTimeline = director;
                director.time = 0;
                director.Play();
                break;
            }
        }
        state.prevAction = animState.charAction;
        state.prevActionTick = animState.charActionTick;
    }
}
