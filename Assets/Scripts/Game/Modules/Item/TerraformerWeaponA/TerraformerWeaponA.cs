using System;
using UnityEngine.Playables;
using UnityEngine;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.VFX;

public struct TerraformerWeaponData : IComponentData
{
    public TickEventHandler primaryFireEvent;
    public TickEventHandler secondaryFireEvent;
    public TickEventHandler meleeImpactEvent;
    public Vector3 lastGrenadeFuelWorldPos;
}

// Effects, sounds and transforms. Systems get it through ManagedRef, the state is in TerraformerWeaponData
[DisallowMultipleComponent]
[ClientOnlyComponent]
public class TerraformerWeaponA : MonoBehaviour, IEntitySetup
{
    public Transform muzzle;
    
    public PlayableDirector timelineGrenadeRefill;

    public Transform grenadeFuelBase;
    public Transform magazineFuelBase;

    public Transform[] vents;
    public float ventDampSpeed = 5;
    public float ventStartSpeed = 1000;

    public SoundDef primaryFireSound;
    public VisualEffect primaryMuzzleFlash;
    public HitscanEffectTypeDefinition hitscanEffect;
    public SpatialEffectTypeDefinition environmentImpactEffect;
    public SpatialEffectTypeDefinition characterImpactEffect;

    public SoundDef secondaryFireSound;
    public VisualEffect secondaryMuzzleFlash;
    
    public SoundDef meleeImpactSound;
    public VisualEffect meleeImpactEffect;
    
    [NonSerialized] public SoundSystem.SoundHandle primaryFireSoundHandle;    // Managed, so it can't be in TerraformerWeaponData

    public float[] ventRotationSpeed;
    public int nextVentIndex;

    public CharacterPredictedData.Action m_prevAction;

    void Awake()
    {
        if (vents != null)
            ventRotationSpeed = new float[vents.Length];
    }

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new TerraformerWeaponData
        {
            primaryFireEvent = new TickEventHandler(0.5f),
            secondaryFireEvent = new TickEventHandler(0.5f),
            meleeImpactEvent = new TickEventHandler(0.5f),
        });
    }
}

// System
[DisableAutoCreation]
public partial class UpdateTerraformerWeaponA : BaseComponentSystem
{
    public UpdateTerraformerWeaponA(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        // Effect Request() calls only queue work for later systems, so no structural changes in the loop
        foreach (var (charPresentationRO, weaponRef, weaponDataRW) in
                 SystemAPI.Query<RefRO<CharacterPresentationData>, RefRO<ManagedRef<TerraformerWeaponA>>, RefRW<TerraformerWeaponData>>()
                     .WithNone<DespawningEntity>())
        {
            var charPresentation = charPresentationRO.ValueRO;

            if (!charPresentation.isVisible)
                continue;

            var charRepAll = SystemAPI.GetComponent<CharacterReplicatedData>(charPresentation.character);
            Update(m_world.worldTime, weaponRef.ValueRO.Value.Value, ref weaponDataRW.ValueRW, ref charRepAll);
        }
    }


    void Update(GameTime time, TerraformerWeaponA weapon, ref TerraformerWeaponData weaponData, ref CharacterReplicatedData charRepAll)
    {
        // Update using AutoRifle ability state
        var autoRifleAbility = charRepAll.FindAbilityWithComponent(EntityManager,typeof(Ability_AutoRifle.InterpolatedState));
        GameDebug.Assert(autoRifleAbility != Entity.Null,"AbilityController does not own a Ability_AutoRifle ability");
        var autoRifleInterpolatedState = EntityManager.GetComponentData<Ability_AutoRifle.InterpolatedState>(autoRifleAbility);
        if (weaponData.primaryFireEvent.Update(time, autoRifleInterpolatedState.fireTick))
        {
            if(weapon.primaryFireSound != null)
            {
                if (weapon.primaryFireSoundHandle.IsValid() && weapon.primaryFireSoundHandle.emitter.playing)
                    Game.SoundSystem.Stop(weapon.primaryFireSoundHandle, 0.05f);
                weapon.primaryFireSoundHandle = Game.SoundSystem.Play(weapon.primaryFireSound, weapon.muzzle);
            }
                
            if(weapon.primaryMuzzleFlash != null)
                weapon.primaryMuzzleFlash.Play();

            if (weapon.hitscanEffect != null)
            {
                World.GetExistingSystemManaged<HandleHitscanEffectRequests>().Request(weapon.hitscanEffect, 
                    weapon.muzzle.position, autoRifleInterpolatedState.fireEndPos);
            }

            if (autoRifleInterpolatedState.impactType != Ability_AutoRifle.ImpactType.None)
            {
                var rotation = Quaternion.LookRotation(autoRifleInterpolatedState.impactNormal);
                if (autoRifleInterpolatedState.impactType == Ability_AutoRifle.ImpactType.Character)
                {
                    World.GetExistingSystemManaged<HandleSpatialEffectRequests>().Request(weapon.characterImpactEffect, 
                        autoRifleInterpolatedState.fireEndPos, rotation);
                }
                else
                {
                    World.GetExistingSystemManaged<HandleSpatialEffectRequests>().Request(weapon.environmentImpactEffect, 
                        autoRifleInterpolatedState.fireEndPos, rotation);
                }
            }
        }
   
        // Update using ProjectileLauncher ability state
        var rocketAbility = charRepAll.FindAbilityWithComponent(EntityManager,typeof(Ability_ProjectileLauncher.InterpolatedState));
        GameDebug.Assert(rocketAbility != Entity.Null,"AbilityController does not own a Ability_ProjectileLauncher ability");
        var rocketLaunchInterpolatedState = EntityManager.GetComponentData<Ability_ProjectileLauncher.InterpolatedState>(rocketAbility);
        if (weaponData.secondaryFireEvent.Update(time, rocketLaunchInterpolatedState.fireTick))
        {
            if(weapon.secondaryFireSound != null)
                Game.SoundSystem.Play(weapon.secondaryFireSound, weapon.muzzle);
                
            if(weapon.secondaryMuzzleFlash != null)
                weapon.secondaryMuzzleFlash.Play();
        }

        // Update using Melee ability ability state
        var meleeAbility = charRepAll.FindAbilityWithComponent(EntityManager,typeof(Ability_Melee.InterpolatedState));
        GameDebug.Assert(meleeAbility != Entity.Null,"AbilityController does not own a Ability_Melee ability");
        var meleeInterpolatedState = EntityManager.GetComponentData<Ability_Melee.InterpolatedState>(meleeAbility);
        if (weaponData.meleeImpactEvent.Update(time, meleeInterpolatedState.impactTick))
        {
            if(weapon.meleeImpactSound != null)
                Game.SoundSystem.Play(weapon.meleeImpactSound, weapon.transform.position);
                
            if(weapon.meleeImpactEffect != null)
                weapon.meleeImpactEffect.Play();
        }
        
        

        // Vents disabled vents until we find out what to do with them
        // Update vents
//            if (entity.vents != null)
//            {
//                for (int ventIndex = 0; ventIndex < entity.vents.Length; ventIndex++)
//                {
//                    if (entity.ventRotationSpeed[ventIndex] == 0)
//                        continue;
//
//                    // Rotate
//                    float deltaRot = entity.ventRotationSpeed[ventIndex] * m_world.frameDuration;
//                    Vector3 eulerRot = entity.vents[ventIndex].rotation.eulerAngles;
//                    eulerRot.z += deltaRot;
//                    entity.vents[ventIndex].rotation = Quaternion.Euler(eulerRot);
//
//                    // Damp speed
//                    float deltaSpeed = entity.ventDampSpeed * m_world.frameDuration;
//                    float absSpeed = Mathf.Abs(entity.ventRotationSpeed[ventIndex]);
//                    if (deltaSpeed >= absSpeed)
//                        entity.ventRotationSpeed[ventIndex] = 0;
//                    else
//                        entity.ventRotationSpeed[ventIndex] -= Mathf.Sign(entity.ventRotationSpeed[ventIndex]) * deltaSpeed;
//                }
//
//                Character.State.Action newAction = weapon.action;
//                if (newAction != entity.m_prevAction)
//                {
//                    if (newAction == Character.State.Action.PrimaryFire)
//                    {
//                        entity.ventRotationSpeed[entity.nextVentIndex] = entity.ventStartSpeed;
//                        entity.ventRotationSpeed[entity.nextVentIndex + 1] = -entity.ventStartSpeed;
//                        entity.nextVentIndex = (entity.nextVentIndex + 2) % entity.vents.Length;
//                    }
//                    if (newAction == Character.State.Action.SecondaryFire)
//                    {
//                        entity.timelineGrenadeRefill.time = 0;
//                        entity.timelineGrenadeRefill.Play();
//                    }
//
//                    entity.m_prevAction = newAction;
//                }
//            }


        // Velocity based ammo fuel angle 
        if(weapon.grenadeFuelBase != null)
        {
            Vector3 basePos = weapon.grenadeFuelBase.position;
            Vector3 moveVec = basePos - weaponData.lastGrenadeFuelWorldPos;
            weaponData.lastGrenadeFuelWorldPos = basePos;

            Vector3 rotateAxis = Vector3.Cross(moveVec, Vector3.up).normalized;
            float moveVel = moveVec.magnitude / m_world.frameDuration;
            float angle = moveVel * 2;
            Quaternion targetRot = Quaternion.AngleAxis(-angle, rotateAxis);

            weapon.grenadeFuelBase.rotation = Quaternion.Lerp(weapon.grenadeFuelBase.rotation, targetRot, 3 * m_world.frameDuration);

        }
    }
}


[DisableAutoCreation]
public partial class TerraformerWeaponClientProjectileSpawnHandler : InitializeComponentGroupSystem<ClientProjectileData, TerraformerWeaponClientProjectileSpawnHandler.Initialized>
{
    public struct Initialized : IComponentData {}
    
    private EntityQuery WeaponGroup;
    
    public TerraformerWeaponClientProjectileSpawnHandler(GameWorld world) : base(world)
    {}

    protected override void OnCreate()
    {
        base.OnCreate();
        WeaponGroup = GetEntityQuery(ComponentType.ReadOnly<ManagedRef<TerraformerWeaponA>>(), ComponentType.ReadOnly<CharacterPresentationData>());
    }

    protected override void Initialize(ref EntityQuery group)
    {
        var clientProjectileEntityArray = group.ToEntityArray(Allocator.Temp);
        var clientProjectileArray = group.ToComponentDataArray<ClientProjectileData>(Allocator.Temp);
        var weaponArray = WeaponGroup.ToComponentDataArray<ManagedRef<TerraformerWeaponA>>(Allocator.Temp);
        var charPresentationArray =  WeaponGroup.ToComponentDataArray<CharacterPresentationData>(Allocator.Temp);
        
        for (var i = 0; i < clientProjectileArray.Length; i++)
        {
         var clientProjectile = clientProjectileArray[i];
        
         var projectileData = EntityManager.GetComponentData<ProjectileData>(clientProjectile.projectile);
         var projectileOwner = projectileData.projectileOwner;
        
         for (var j = 0; j < charPresentationArray.Length; j++)
         {
             var charPresentation = charPresentationArray[j];
        
             if (!charPresentation.isVisible)
                 continue;
             
             if (charPresentation.character == projectileOwner)
             {
                 var weapon = weaponArray[j].Value.Value;
                 var pos =  weapon.muzzle.position;
                 //GameDebug.Log("proj count;" + clientProjectileArray.Length + "muzzlepos:" + pos);
                 clientProjectile.SetMuzzlePosition(projectileData, pos);
                 EntityManager.SetComponentData(clientProjectileEntityArray[i], clientProjectile);
                 break;
             }
         }
        }
    }
}
