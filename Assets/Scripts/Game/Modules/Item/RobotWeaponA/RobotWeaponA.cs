using System;
using UnityEngine;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.VFX;

// One element for each barrel in GunBarrelSetup.barrels
[InternalBufferCapacity(0)]
public struct GunBarrelState : IBufferElementData
{
    public Vector3 startPosition;
    public float animTime;
}

[Serializable]
public class GunBarrelSetup
{
    public Transform[] barrels;
    public VisualEffect[] muzzleFlash;
    public SoundDef fireSound;
    public AnimationCurve fireAnimCurve;

    [NonSerialized] public SoundSystem.SoundHandle fireSoundHandle;    // Managed, so it can't be in RobotWeaponData
}

public struct RobotWeaponData : IComponentData
{
    public TickEventHandler primFireEvent;
    public TickEventHandler secFireEvent;
    public TickEventHandler meleeImpactEvent;
    public int barrelIndex;
}

// Effects, sounds and barrels. Systems get it through ManagedRef, the state is in RobotWeaponData and GunBarrelState
[ClientOnlyComponent]
public class RobotWeaponA : MonoBehaviour, IEntitySetup
{
    public GunBarrelSetup barrelSetup;
    
    public SoundDef secondaryFireSound;
    public VisualEffect secondaryMuzzleFlash;
    
    public SoundDef meleeImpactSound;
    public VisualEffect meleeImpactEffect;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new RobotWeaponData
        {
            primFireEvent = new TickEventHandler(0.5f),
            secFireEvent = new TickEventHandler(0.5f),
            meleeImpactEvent = new TickEventHandler(0.5f),
        });
        entityManager.AddBuffer<GunBarrelState>(entity);    // Filled by the first update
    }
}


// System
[DisableAutoCreation]
public partial class System_RobotWeaponA : BaseComponentSystem
{
    public System_RobotWeaponA(GameWorld world) : base(world)
    {
    }

    protected override void OnUpdate()
    {
        foreach (var (weaponRef, weaponDataRW, barrelStates, charPresentationRO) in
                 SystemAPI.Query<RefRO<ManagedRef<RobotWeaponA>>, RefRW<RobotWeaponData>, DynamicBuffer<GunBarrelState>, RefRO<CharacterPresentationData>>()
                     .WithNone<DespawningEntity>())
        {
            var charPresentation = charPresentationRO.ValueRO;

            if (!charPresentation.isVisible)
                continue;

            var charRepAll = SystemAPI.GetComponent<CharacterReplicatedData>(charPresentation.character);
            Update(m_world.worldTime, weaponRef.ValueRO.Value.Value, ref weaponDataRW.ValueRW, barrelStates, ref charRepAll, m_world.frameDuration);
        }
    }


    void Update(GameTime time, RobotWeaponA weapon, ref RobotWeaponData weaponData, DynamicBuffer<GunBarrelState> barrelStates, ref CharacterReplicatedData charRepAll, float deltaTime)
    {
        GameDebug.Assert(weapon.barrelSetup != null && weapon.barrelSetup.barrels.Length > 0, "Robotweapon has no barrels defined");

        // Initialize barrels
        if (barrelStates.Length == 0)
        {
            foreach (var barrel in weapon.barrelSetup.barrels)
                barrelStates.Add(new GunBarrelState { startPosition = barrel.localPosition, animTime = 1 });
        }

        // Update using chaingun ability state
        var chaingunAbility = charRepAll.FindAbilityWithComponent(EntityManager,typeof(Ability_Chaingun.InterpolatedState));
        GameDebug.Assert(chaingunAbility != Entity.Null,"AbilityController does not own a Ability_Chaingun ability");
        var chaingunInterpolatedState = EntityManager.GetComponentData<Ability_Chaingun.InterpolatedState>(chaingunAbility);
        
        if (weaponData.primFireEvent.Update(time, chaingunInterpolatedState.fireTick))
        {
            weaponData.barrelIndex = (weaponData.barrelIndex + 1) % barrelStates.Length;

            var index = weaponData.barrelIndex;
            barrelStates.ElementAt(index).animTime = 0;
            weapon.barrelSetup.muzzleFlash[index].Play();
            if (weapon.barrelSetup.fireSoundHandle.IsValid() && weapon.barrelSetup.fireSoundHandle.emitter.playing)
                Game.SoundSystem.Stop(weapon.barrelSetup.fireSoundHandle, 0.1f);
            weapon.barrelSetup.fireSoundHandle = Game.SoundSystem.Play(weapon.barrelSetup.fireSound, 
                weapon.barrelSetup.muzzleFlash[index].transform.position);
        }
        
        // Update using grenade ability state
        var grenadeAbility = charRepAll.FindAbilityWithComponent(EntityManager,typeof(Ability_GrenadeLauncher.InterpolatedState));
        GameDebug.Assert(grenadeAbility != Entity.Null,"AbilityController does not own a Ability_GrenadeLauncher ability");
        var grenadeInterpolatedState = EntityManager.GetComponentData<Ability_GrenadeLauncher.InterpolatedState>(grenadeAbility);
        if (weaponData.secFireEvent.Update(time, grenadeInterpolatedState.fireTick))
        {
            if (weapon.secondaryFireSound != null)
                Game.SoundSystem.Play(weapon.secondaryFireSound, weapon.transform.position);

            if (weapon.secondaryMuzzleFlash != null)
                weapon.secondaryMuzzleFlash.Play();   
        }


        // Update using Melee ability ability state
        var meleeAbility = charRepAll.FindAbilityWithComponent(EntityManager,typeof(Ability_Melee.InterpolatedState));
        GameDebug.Assert(meleeAbility != Entity.Null,"AbilityController does not own a Ability_Melee ability");
        var meleeInterpolatedState = EntityManager.GetComponentData<Ability_Melee.InterpolatedState>(meleeAbility);
        if (weaponData.meleeImpactEvent.Update(time, meleeInterpolatedState.impactTick))
        {
            if(weapon.meleeImpactSound != null)
                Game.SoundSystem.Play(weapon.meleeImpactSound, weapon.transform.position);// TODO this should be hand position
                
            if(weapon.meleeImpactEffect != null)
                weapon.meleeImpactEffect.Play();
        }
        
        // Update barrel state
        for (var i = 0; i < barrelStates.Length; i++)
        {
            barrelStates.ElementAt(i).animTime += deltaTime;
        }

        // Apply barrel state
        for (var i = 0; i < barrelStates.Length; i++)
        {
            var localPos = barrelStates[i].startPosition;

            var animDuration = weapon.barrelSetup.fireAnimCurve[weapon.barrelSetup.fireAnimCurve.length - 1].time;
            if (barrelStates[i].animTime < animDuration)
            {
                var offset = weapon.barrelSetup.fireAnimCurve.Evaluate(barrelStates[i].animTime);
                localPos.z += offset;
            }

            weapon.barrelSetup.barrels[i].transform.localPosition = localPos;
        }
    }
}


[DisableAutoCreation]
public partial class RobotWeaponClientProjectileSpawnHandler : InitializeComponentGroupSystem<ClientProjectileData,RobotWeaponClientProjectileSpawnHandler.Initialzied>
{
    public struct Initialzied : IComponentData {}

    private EntityQuery WeaponGroup;
    
    public RobotWeaponClientProjectileSpawnHandler(GameWorld world) : base(world)
    {}

    protected override void OnCreate()
    {
        base.OnCreate();
        WeaponGroup = GetEntityQuery(ComponentType.ReadOnly<ManagedRef<RobotWeaponA>>(), ComponentType.ReadOnly<RobotWeaponData>(), ComponentType.ReadOnly<CharacterPresentationData>());
    }

    protected override void Initialize(ref EntityQuery group)
    {
        var clientProjectileEntityArray = group.ToEntityArray(Allocator.Temp);
        var clientProjectileArray = group.ToComponentDataArray<ClientProjectileData>(Allocator.Temp);
        var weaponArray = WeaponGroup.ToComponentDataArray<ManagedRef<RobotWeaponA>>(Allocator.Temp);
        var weaponDataArray = WeaponGroup.ToComponentDataArray<RobotWeaponData>(Allocator.Temp);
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
                    var index = weaponDataArray[j].barrelIndex;
                    var pos = weapon.barrelSetup.barrels[index].position;
//                    GameDebug.Log("MATCH weapon:" + weapon.name + "proj count;" + clientProjectileArray.Length + " Index:" + index + "muzzlepos:" + pos + " tick:" + m_world.worldTime.tick);
                    clientProjectile.SetMuzzlePosition(projectileData, pos);
                    EntityManager.SetComponentData(clientProjectileEntityArray[i], clientProjectile);
                    break;
                }
            }
        }
    }
}
