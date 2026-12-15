using UnityEngine;
using Unity.Entities;



[DisableAutoCreation]
public partial class ApplyGrenadePresentation : BaseComponentSystem
{
    public ApplyGrenadePresentation(GameWorld world) : base(world) { }

    protected override void OnUpdate()
    {
        foreach (var (grenadeClientC, presentationC) in
                 SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<GrenadeClient>, SystemAPI.ManagedAPI.UnityEngineComponent<PresentationEntity>>()
                     .WithNone<DespawningEntity>())
        {
            var grenadeClient = grenadeClientC.Value;
            var presentation = presentationC.Value;
            if (!EntityManager.Exists(presentation.ownerEntity))
            {
                GameDebug.LogError("ApplyGrenadePresentation. Entity does not exist;" + presentation.ownerEntity);
                continue;
            }

            var interpolatedState = SystemAPI.GetComponent<Grenade.InterpolatedState>(presentation.ownerEntity);

            grenadeClient.transform.position = interpolatedState.position;

            if(interpolatedState.bouncetick > grenadeClient.bounceTick)
            {
                grenadeClient.bounceTick = interpolatedState.bouncetick;
                Game.SoundSystem.Play(grenadeClient.bounceSound, interpolatedState.position);
            }

            if (interpolatedState.exploded == 1 && !grenadeClient.exploded)
            {
                grenadeClient.exploded = true;

                grenadeClient.geometry.SetActive(false);

                if (grenadeClient.explodeEffect != null)
                {
                    World.GetExistingSystemManaged<HandleSpatialEffectRequests>().Request(grenadeClient.explodeEffect,
                        interpolatedState.position,Quaternion.identity);
                }
            }
        }
    }
}

