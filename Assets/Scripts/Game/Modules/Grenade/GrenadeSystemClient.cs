using UnityEngine;
using Unity.Entities;



[DisableAutoCreation]
public partial class ApplyGrenadePresentation : BaseComponentSystem
{
    public ApplyGrenadePresentation(GameWorld world) : base(world) { }

    protected override void OnUpdate()
    {
        foreach (var (grenadeClientRef, grenadeDataRW, presentationRO) in
                 SystemAPI.Query<RefRO<ManagedRef<GrenadeClient>>, RefRW<GrenadeClientData>, RefRO<PresentationEntityData>>()
                     .WithNone<DespawningEntity>())
        {
            var grenadeClient = grenadeClientRef.ValueRO.Value.Value;
            ref var grenadeData = ref grenadeDataRW.ValueRW;
            var presentation = presentationRO.ValueRO;
            if (!EntityManager.Exists(presentation.ownerEntity))
            {
                GameDebug.LogError("ApplyGrenadePresentation. Entity does not exist;" + presentation.ownerEntity);
                continue;
            }

            var interpolatedState = SystemAPI.GetComponent<Grenade.InterpolatedState>(presentation.ownerEntity);

            grenadeClient.transform.position = interpolatedState.position;

            if(interpolatedState.bouncetick > grenadeData.bounceTick)
            {
                grenadeData.bounceTick = interpolatedState.bouncetick;
                Game.SoundSystem.Play(grenadeClient.bounceSound, interpolatedState.position);
            }

            if (interpolatedState.exploded == 1 && !grenadeData.exploded)
            {
                grenadeData.exploded = true;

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

