using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Serialization;

[Flags]
public enum HitCollisionFlags
{
    TeamA = 1 << 0,
    TeamB = 1 << 1,
}


[Serializable]
public struct HitCollisionOwnerData : IComponentData
{
    [EnumBitField(typeof(HitCollisionFlags))] 
    public uint colliderFlags;

    public int collisionEnabled;
}


[DisallowMultipleComponent]
[RequireComponent(typeof(GameObjectEntity))]
public class HitCollisionOwner : MonoBehaviour, IEntitySetup
{
    [FormerlySerializedAs("m_SerializedData")]
    public HitCollisionOwnerData initialData;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, initialData);
        entityManager.AddBuffer<DamageEvent>(entity);
    }
}
