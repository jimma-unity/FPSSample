using Unity.Collections;
using Unity.Entities;

[DisableAutoCreation]
public partial class TeleporterSystemServer : BaseComponentSystem
{
    public TeleporterSystemServer(GameWorld gameWorld) : base(gameWorld) {}

    protected override void OnUpdate()
    {
        foreach (var (presentationRW, entity) in
                 SystemAPI.Query<RefRW<TeleporterPresentationData>>()
                     .WithAll<TeleporterServer>()
                     .WithEntityAccess())
        {
            var t = EntityManager.GetComponentObject<TeleporterServer>(entity);

            if (t.characterInside != null)
            {
                if (t.characterInside.owner != Entity.Null && EntityManager.HasComponent<Character>(t.characterInside.owner))
                {
                    var character = EntityManager.GetComponentObject<Character>(t.characterInside.owner);

                    var dstPos = t.targetTeleporter.GetSpawnPositionWorld();
                    var dstRot = t.targetTeleporter.GetSpawnRotationWorld();

                    character.TeleportTo(dstPos, dstRot);

                    ref var presentation = ref presentationRW.ValueRW;
                    presentation.effectTick = m_world.worldTime.tick;
                }
                t.characterInside = null;
            }
        }
    }
}
