using Unity.Entities;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Profiling;

[RequireComponent(typeof(Animator))]
[DisallowMultipleComponent]
public class AnimStateController : MonoBehaviour 
{
    public bool fireAnimationEvents;
    
    static ProfilerMarker updateMarker = new("AnimStateController.Update");
    static ProfilerMarker applyMarker = new("AnimStateController.Apply");

    public AnimGraphAsset animStateDefinition;

    void OnDisable()
    {
        Deinitialize();
    }

    public void Initialize(EntityManager entityManager, Entity owner, Entity character)
    {
        m_Animator = entityManager.GetComponentData<ManagedRef<Animator>>(owner).Value.Value;

        m_Animator.fireEvents = fireAnimationEvents;
        
        GameDebug.Assert(animStateDefinition != null,"No animStateDefinition defined for AnimStateController:" + this.name);

        Profiler.BeginSample("Create graph");
        m_PlayableGraph = PlayableGraph.Create(name);
        Profiler.EndSample();
    
#if UNITY_EDITOR        
        //GraphVisualizerClient.Show(m_PlayableGraph);
#endif
        
        Profiler.BeginSample("Instantiate playables");
        m_animGraph = animStateDefinition.Instatiate(entityManager, owner, m_PlayableGraph, character);
        Profiler.EndSample();
        
        m_animGraphLogic = m_animGraph as IGraphLogic;
        
        m_PlayableGraph.Play();

        var outputPlayable = Playable.Null;
        var outputPort = 0;
        m_animGraph.GetPlayableOutput(0, ref outputPlayable, ref outputPort);

        // Set graph output
        var animationOutput = AnimationPlayableOutput.Create(m_PlayableGraph, "Animator", m_Animator);
        animationOutput.SetSourcePlayable(outputPlayable, outputPort);
    }

    public void Deinitialize()
    {
        if (m_PlayableGraph.IsValid())
        {
            m_animGraph.Shutdown();
            m_PlayableGraph.Destroy();
        }
    }

    public void UpdatePresentationState(GameTime time, float deltaTime)
    {
        using (updateMarker.Auto())
        {
            m_animGraphLogic?.UpdateGraphLogic(time, deltaTime);
        }
    }
    
    public void ApplyPresentationState(GameTime time, float deltaTime)   //
    {
        using (applyMarker.Auto())
        {
            m_animGraph?.ApplyPresentationState(time, deltaTime);
        }
    } 

    IAnimGraphInstance m_animGraph;
    IGraphLogic m_animGraphLogic;
    Animator m_Animator;
    PlayableGraph m_PlayableGraph;
}

[DisableAutoCreation]
public partial class HandleAnimStateCtrlSpawn : InitializeComponentDataSystem<ManagedRef<AnimStateController>, HandleAnimStateCtrlSpawn.Initialized>
{
    public struct Initialized : IComponentData {}

    public HandleAnimStateCtrlSpawn(GameWorld world)
        : base(world) { }
    
    protected override void Initialize(Entity entity, ManagedRef<AnimStateController> component)
    {

        var charPresentation = EntityManager.GetComponentData<CharacterPresentationData>(entity);
        
        component.Value.Value.Initialize(EntityManager, entity, charPresentation.character);
    }
}

[DisableAutoCreation]
public partial class HandleAnimStateCtrlDespawn : BaseComponentSystem
{
    public HandleAnimStateCtrlDespawn(GameWorld world)
        : base(world) { }

    protected override void OnUpdate()
    {
        // Deinitialize only tears down the PlayableGraph (no structural changes), so iterate the query directly
        foreach (var animStateCtrlRO in
                 SystemAPI.Query<RefRO<ManagedRef<AnimStateController>>>()
                     .WithAll<DespawningEntity>())
        {
            animStateCtrlRO.ValueRO.Value.Value.Deinitialize();
        }
    }
}
