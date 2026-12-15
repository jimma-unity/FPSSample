using Unity.Collections;
using Unity.Entities;
using UnityEngine;

public class SpectatorCamControl : MonoBehaviour
{
}

[DisableAutoCreation]
public partial class UpdateSpectatorCamControl : BaseComponentSystem
{
    public UpdateSpectatorCamControl(GameWorld world) : base(world)
    {}

    protected override void OnUpdate()
    {
        foreach (var (localPlayerC, cameraSettingsC) in
                 SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<LocalPlayer>, SystemAPI.ManagedAPI.UnityEngineComponent<PlayerCameraSettings>>()
                     .WithAll<SpectatorCamControl>())
        {
            var localPlayer = localPlayerC.Value;
            var controlledEntity = localPlayer.controlledEntity;

            if (controlledEntity == Entity.Null || !EntityManager.HasComponent<SpectatorCamData>(controlledEntity))
                continue;

            var spectatorCam = SystemAPI.GetComponent<SpectatorCamData>(controlledEntity);
            var cameraSettings = cameraSettingsC.Value;
            cameraSettings.isEnabled = true;
            cameraSettings.position = spectatorCam.position;
            cameraSettings.rotation = spectatorCam.rotation;
        }
    }
}