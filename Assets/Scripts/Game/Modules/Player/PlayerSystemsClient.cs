using Unity.Collections;
using Unity.Entities;

[DisableAutoCreation]
public partial class ResolvePlayerReference : BaseComponentSystem
{
    EntityQuery Group;   
    
    public ResolvePlayerReference(GameWorld world) : base(world) {}

    protected override void OnCreate()
    {
        base.OnCreate();
        Group = GetEntityQuery(ComponentType.ReadOnly<PlayerStateData>());
    }

    public void SetLocalPlayer(LocalPlayer localPlayer)
    {
        m_LocalPlayer = localPlayer;
    }

    protected override void OnUpdate()
    {
        if (m_LocalPlayer == null)
            return;
        
        // Find player with correct player id
        var entityArray = Group.ToEntityArray(Allocator.Temp);
        var playerStateArray = Group.ToComponentDataArray<PlayerStateData>(Allocator.Temp);
        for(var playerIndex=0;playerIndex < playerStateArray.Length; playerIndex++)
        {
            if (playerStateArray[playerIndex].playerId == m_LocalPlayer.playerId)
            {
                m_LocalPlayer.playerEntity = entityArray[playerIndex];
                break;
            }
        }
    }

    LocalPlayer m_LocalPlayer;
}


// TODO (mogensh) rename this. Or can we get rid of it as it not only sets controlled entity on localPlayer?
[DisableAutoCreation]
public partial class UpdateServerEntityComponent : BaseComponentSystem
{
    public UpdateServerEntityComponent(GameWorld world) : base(world) {}

    protected override void OnUpdate()
    {
        foreach (var localPlayerC in
                 SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<LocalPlayer>>()
                     .WithNone<DespawningEntity>())
        {
            var localPlayer = localPlayerC.Value;

            if (!localPlayer.TryGetPlayerState(EntityManager, out var player))
                continue;

            if (player.controlledEntity != localPlayer.controlledEntity)
            {
                localPlayer.controlledEntity = player.controlledEntity;
            }
        }
    }
}