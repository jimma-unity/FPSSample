using Unity.Entities;

[DisableAutoCreation]
public partial class UpdateSpectatorCamControl : BaseComponentSystem
{
    public UpdateSpectatorCamControl(GameWorld world) : base(world)
    {}

    protected override void OnUpdate()
    {
        foreach (var (localPlayer, cameraSettingsRW) in
                 SystemAPI.Query<RefRO<LocalPlayerData>, RefRW<PlayerCameraSettings>>())
        {
            var controlledEntity = localPlayer.ValueRO.controlledEntity;

            if (controlledEntity == Entity.Null || !EntityManager.HasComponent<SpectatorCamData>(controlledEntity))
                continue;

            var spectatorCam = SystemAPI.GetComponent<SpectatorCamData>(controlledEntity);
            ref var cameraSettings = ref cameraSettingsRW.ValueRW;
            cameraSettings.isEnabled = true;
            cameraSettings.position = spectatorCam.position;
            cameraSettings.rotation = spectatorCam.rotation;
        }
    }
}