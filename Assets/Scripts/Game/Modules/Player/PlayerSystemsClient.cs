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

    protected override void OnUpdate()
    {
        // Find player with correct player id
        var entityArray = Group.ToEntityArray(Allocator.Temp);
        var playerStateArray = Group.ToComponentDataArray<PlayerStateData>(Allocator.Temp);
        foreach (var localPlayer in SystemAPI.Query<RefRW<LocalPlayerData>>())
        {
            for(var playerIndex=0;playerIndex < playerStateArray.Length; playerIndex++)
            {
                if (playerStateArray[playerIndex].playerId == localPlayer.ValueRO.playerId)
                {
                    localPlayer.ValueRW.playerEntity = entityArray[playerIndex];
                    break;
                }
            }
        }
    }
}


// TODO (mogensh) rename this. Or can we get rid of it as it not only sets controlled entity on localPlayer?
[DisableAutoCreation]
public partial class UpdateServerEntityComponent : BaseComponentSystem
{
    public UpdateServerEntityComponent(GameWorld world) : base(world) {}

    protected override void OnUpdate()
    {
        foreach (var localPlayer in
                 SystemAPI.Query<RefRW<LocalPlayerData>>()
                     .WithNone<DespawningEntity>())
        {
            if (!localPlayer.ValueRO.TryGetPlayerState(EntityManager, out var player))
                continue;

            localPlayer.ValueRW.controlledEntity = player.controlledEntity;
        }
    }
}