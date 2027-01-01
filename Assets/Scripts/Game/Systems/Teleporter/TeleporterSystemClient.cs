using Unity.Entities;

[DisableAutoCreation]
public partial class TeleporterSystemClient : BaseComponentSystem
{
	public TeleporterSystemClient(GameWorld gameWorld) : base(gameWorld) {}

	protected override void OnUpdate()
	{
		foreach (var (teleporterRW, presentationRO) in
		         SystemAPI.Query<RefRW<TeleporterClientData>, RefRO<TeleporterPresentationData>>())
		{
			ref var teleporter = ref teleporterRW.ValueRW;
			if (teleporter.effectEvent.Update(m_world.worldTime, presentationRO.ValueRO.effectTick))
			{
				World.GetExistingSystemManaged<HandleSpatialEffectRequests>().Request(teleporter.effect.Value,
					teleporter.effectPosition, teleporter.effectRotation);
			}
		}
	}
}
