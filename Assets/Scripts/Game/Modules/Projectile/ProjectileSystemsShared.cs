using Unity.Collections;
using UnityEngine;
using Unity.Entities;
using UnityEngine.Profiling;
using Unity.Mathematics;

[DisableAutoCreation]
public partial class CreateProjectileMovementCollisionQueries : BaseComponentSystem
{
    EntityQuery ProjectileGroup;

    public CreateProjectileMovementCollisionQueries(GameWorld world) : base(world) { }

    protected override void OnCreate()
    {
        base.OnCreate();
        ProjectileGroup = GetEntityQuery(typeof(UpdateProjectileFlag), typeof(ProjectileData), 
            ComponentType.Exclude<DespawningEntity>());
    }

    protected override void OnUpdate()
    {
        var entityArray = ProjectileGroup.ToEntityArray(Allocator.TempJob);
        var projectileDataArray = ProjectileGroup.ToComponentDataArray<ProjectileData>(Allocator.TempJob);
        var time = m_world.worldTime;
        var ecb = new EntityCommandBuffer(Allocator.TempJob);
        for (var i = 0; i < projectileDataArray.Length; i++)
        {
            var projectileData = projectileDataArray[i];
            if (projectileData.impactTick > 0)
                continue;

            var entity = entityArray[i];

            var collisionTestTick = time.tick - projectileData.collisionCheckTickDelay;

            var totalMoveDuration = time.DurationSinceTick(projectileData.startTick);
            var totalMoveDist = totalMoveDuration * projectileData.settings.velocity;

            var dir = Vector3.Normalize(projectileData.endPos - projectileData.startPos);
            var newPosition = (Vector3)projectileData.startPos + dir * totalMoveDist;
            var moveDist = math.distance(projectileData.position, newPosition);

            var collisionMask = ~(1U << projectileData.teamId);

            var queryReciever = World.GetExistingSystemManaged<RaySphereQueryReciever>();
            projectileData.rayQueryId = queryReciever.RegisterQuery(new RaySphereQueryReciever.Query()
            {
                hitCollisionTestTick = collisionTestTick,
                origin = projectileData.position,
                direction = dir,
                distance = moveDist,
                radius = projectileData.settings.collisionRadius,
                mask = collisionMask,
                ExcludeOwner = projectileData.projectileOwner,
            });
            ecb.SetComponent(entity,projectileData);
        }
        ecb.Playback(EntityManager);
        ecb.Dispose();
        entityArray.Dispose();
        projectileDataArray.Dispose();
    }
}

[DisableAutoCreation]
public partial class HandleProjectileMovementCollisionQuery : BaseComponentSystem
{
    EntityQuery ProjectileGroup;
    readonly bool m_applyDamage;

    // Clients only predict the impact. The server decides the damage
    public HandleProjectileMovementCollisionQuery(GameWorld world, bool applyDamage) : base(world)
    {
        m_applyDamage = applyDamage;
    }

    protected override void OnCreate()
    {
        base.OnCreate();
        ProjectileGroup = GetEntityQuery(typeof(UpdateProjectileFlag), typeof(ProjectileData), 
            ComponentType.Exclude<DespawningEntity>());
    }
    
    protected override void OnUpdate()
    {
        var entityArray = ProjectileGroup.ToEntityArray(Allocator.TempJob);
        var projectileDataArray = ProjectileGroup.ToComponentDataArray<ProjectileData>(Allocator.TempJob);
        var queryReciever = World.GetExistingSystemManaged<RaySphereQueryReciever>();
        var ecb = new EntityCommandBuffer(Allocator.TempJob);
        for (var i = 0; i < projectileDataArray.Length; i++)
        {
            var projectileData = projectileDataArray[i];
            
            if (projectileData.impactTick > 0)
                continue;
            
            RaySphereQueryReciever.Query query;
            RaySphereQueryReciever.QueryResult queryResult;
            queryReciever.GetResult(projectileData.rayQueryId, out query, out queryResult);
            
            var projectileVec = projectileData.endPos - projectileData.startPos;
            var projectileDir = Vector3.Normalize(projectileVec);
            var newPosition = (Vector3)projectileData.position + projectileDir * query.distance;

            var impact = queryResult.hit == 1;
            if (impact)
            {
                projectileData.impacted = 1;
                projectileData.impactPos = queryResult.hitPoint;
                projectileData.impactNormal = queryResult.hitNormal;
                projectileData.impactTick = m_world.worldTime.tick;

                // Owner can despawn while projectile is in flight, so we need to make sure we dont send non existing instigator
                var damageInstigator = EntityManager.Exists(projectileData.projectileOwner) ? projectileData.projectileOwner : Entity.Null;

                var collisionHit = queryResult.hitCollisionOwner != Entity.Null;
                if (m_applyDamage && collisionHit)
                {
                    if (damageInstigator != Entity.Null)
                    {
                        if (EntityManager.HasComponent<DamageEvent>(queryResult.hitCollisionOwner))
                        {
                            var damageEventBuffer = EntityManager.GetBuffer<DamageEvent>(queryResult.hitCollisionOwner);
                            DamageEvent.AddEvent(damageEventBuffer, damageInstigator, projectileData.settings.impactDamage, projectileDir, projectileData.settings.impactImpulse);
                        }
                    }
                }

                if (m_applyDamage && projectileData.settings.splashDamage.radius > 0)
                {
                    if (damageInstigator != Entity.Null)
                    {
                        var collisionMask = ~(1 << projectileData.teamId);
                        SplashDamageRequest.Create(ecb, query.hitCollisionTestTick, damageInstigator, queryResult.hitPoint, collisionMask, projectileData.settings.splashDamage);
                    }
                }

                newPosition = queryResult.hitPoint;
            }

            if (ProjectileModuleServer.drawDebug.IntValue == 1)
            {
                var color = impact ? Color.red : Color.green;
                Debug.DrawLine(projectileData.position, newPosition, color, 2);
                DebugDraw.Sphere(newPosition, 0.1f, color, impact ? 2 : 0);
            }

            projectileData.position = newPosition;
            ecb.SetComponent(entityArray[i],projectileData);
        }
        ecb.Playback(EntityManager);
        ecb.Dispose();
        entityArray.Dispose();
        projectileDataArray.Dispose();
    }
}


[DisableAutoCreation]
public partial class DespawnProjectiles : BaseComponentSystem
{
    EntityQuery ProjectileGroup;

    public DespawnProjectiles(GameWorld world) : base(world) { }

    protected override void OnCreate()
    {
        base.OnCreate();
        ProjectileGroup = GetEntityQuery(typeof(ProjectileData));
    }
    
    protected override void OnUpdate()
    {
        var time = m_world.worldTime;
        var entityArray = ProjectileGroup.ToEntityArray(Allocator.TempJob);
        var projectileDataArray = ProjectileGroup.ToComponentDataArray<ProjectileData>(Allocator.TempJob);
        var ecb = new EntityCommandBuffer(Allocator.TempJob);
        for (var i = 0; i < projectileDataArray.Length; i++)
        {
            var projectileData = projectileDataArray[i];
            
            if (projectileData.impactTick > 0)
            {
                if (m_world.worldTime.DurationSinceTick(projectileData.impactTick) > 1.0f)
                {
                    ecb.AddComponent(entityArray[i],new DespawningEntity());
                }
                continue;
            }

            var age = time.DurationSinceTick(projectileData.startTick);
            var toOld = age > projectileData.maxAge;
            if (toOld)
            {
                ecb.AddComponent(entityArray[i],new DespawningEntity());
            }
        }
        ecb.Playback(EntityManager);
        ecb.Dispose();
        entityArray.Dispose();
        projectileDataArray.Dispose();
    }
}



