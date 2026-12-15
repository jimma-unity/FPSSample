using Unity.Collections;
using Unity.Entities;

[DisableAutoCreation]
public partial class TeleporterSystemClient : BaseComponentSystem
{
	public TeleporterSystemClient(GameWorld gameWorld) : base(gameWorld) {}

	protected override void OnUpdate()
	{
		foreach (var (presentationRO, entity) in
		         SystemAPI.Query<RefRO<TeleporterPresentationData>>()
			         .WithAll<TeleporterClient>()
			         .WithEntityAccess())
		{
			var teleporterClient = EntityManager.GetComponentObject<TeleporterClient>(entity);
			var teleporterPresentation = presentationRO.ValueRO;

			if (teleporterClient.effectEvent.Update(m_world.worldTime, teleporterPresentation.effectTick))
			{
				if (teleporterClient.effect != null)
				{
					World.GetExistingSystemManaged<HandleSpatialEffectRequests>().Request(teleporterClient.effect,
						teleporterClient.effectTransform.position, teleporterClient.effectTransform.rotation);
				}
			}
		}
	}
}
