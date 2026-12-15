using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Entities;

[DisableAutoCreation]
public partial class DamageAreaSystemServer : SystemBase
{
    public DamageAreaSystemServer(GameWorld gameWorld)
    {
        m_GameWorld = gameWorld;
    }

    protected override void OnUpdate()
    {
        foreach (var areaC in SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<DamageArea>>())
        {
            var area = areaC.Value;
            var damageAmount = area.damagePerHit;
            var ticksBetweenDamage = Mathf.FloorToInt(1.0f / (area.hitsPerSecond * m_GameWorld.worldTime.tickInterval));
            if (area.instantKill)
                damageAmount = 100000.0f;
            var charactersInside = area.charactersInside;

            // Iterating backwards as we need to clear out any destroyed characters
            for (var i = charactersInside.Count - 1; i >= 0; --i)
            {
                if (charactersInside[i].hitCollisionOwner == Entity.Null || !EntityManager.Exists(charactersInside[i].hitCollisionOwner))
                {
                    charactersInside.EraseSwap(i);
                    continue;
                }

                var healthState = SystemAPI.GetComponent<HealthStateData>(charactersInside[i].hitCollisionOwner);
                if (healthState.health <= 0)
                    continue;
                
                if (m_GameWorld.worldTime.tick > charactersInside[i].nextDamageTick)
                {
                    var damageEventBuffer = SystemAPI.GetBuffer<DamageEvent>(charactersInside[i].hitCollisionOwner);
                    DamageEvent.AddEvent(damageEventBuffer, Entity.Null, damageAmount, Vector3.zero, 0);

                    var info = charactersInside[i];
                    info.nextDamageTick = m_GameWorld.worldTime.tick + ticksBetweenDamage;
                    charactersInside[i] = info;
                }
            }
        }
    }
    GameWorld m_GameWorld;
}
