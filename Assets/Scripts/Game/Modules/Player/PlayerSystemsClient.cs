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
        Group = GetEntityQuery(typeof(PlayerState));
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
        var playerStateArray = Group.ToComponentArray<PlayerState>();
        for(var playerIndex=0;playerIndex < playerStateArray.Length; playerIndex++)
        {
            if (playerStateArray[playerIndex].playerId == m_LocalPlayer.playerId)
            {
                m_LocalPlayer.playerState = playerStateArray[playerIndex];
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

            if (localPlayer.playerState == null)
                continue;

            var player = localPlayer.playerState;

            if (player.controlledEntity != localPlayer.controlledEntity)
            {
                localPlayer.controlledEntity = player.controlledEntity;
            }
        }
    }
}