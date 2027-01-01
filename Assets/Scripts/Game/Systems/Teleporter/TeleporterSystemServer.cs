using Unity.Entities;

[DisableAutoCreation]
public partial class TeleporterSystemServer : BaseComponentSystem
{
    public TeleporterSystemServer(GameWorld gameWorld) : base(gameWorld) {}

    protected override void OnUpdate()
    {
        foreach (var (teleporterRW, presentationRW) in
                 SystemAPI.Query<RefRW<TeleporterServerData>, RefRW<TeleporterPresentationData>>())
        {
            var character = teleporterRW.ValueRO.characterInside;
            if (character == Entity.Null)
                continue;

            if (SystemAPI.HasComponent<CharacterData>(character))
            {
                SystemAPI.SetComponent(character, new CharacterTeleportData
                {
                    pending = true,
                    position = teleporterRW.ValueRO.exitPosition,
                    rotation = teleporterRW.ValueRO.exitRotation,
                });

                presentationRW.ValueRW.effectTick = m_world.worldTime.tick;
            }
            teleporterRW.ValueRW.characterInside = Entity.Null;
        }
    }
}
