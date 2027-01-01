using System;
using Unity.Entities;
using UnityEngine;

public struct Character1PData : IComponentData
{
    public UnityObjectRef<Transform> root;
    public UnityObjectRef<Transform> cameraTransform;
}

public class Character1P : MonoBehaviour, IEntitySetup
{
    public Transform cameraTransform;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new Character1PData { root = transform, cameraTransform = cameraTransform });
    }
}
