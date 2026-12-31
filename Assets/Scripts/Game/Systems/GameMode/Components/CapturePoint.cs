using System;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Authoring only. Capture points are placed in an entity SubScene and baked, so there is no GameObject at runtime
public class CapturePoint : MonoBehaviour
{
    public string objectiveName;
    public float radius;
    public float height;
    public byte captureIndex;
    public float captureTime = 10.0f;
    public SpawnPoint[] spawns;

    public enum Status
    {
        Locked,
        Active,
        Capturing,
        Healing,
        Contested,
        Completed
    }

    class Baker : Baker<CapturePoint>
    {
        public override void Bake(CapturePoint authoring)
        {
            var entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new CapturePointData
            {
                objectiveName = authoring.objectiveName,
                position = GetComponent<Transform>().position,
                radius = authoring.radius,
                height = authoring.height,
                captureIndex = authoring.captureIndex,
                captureTime = authoring.captureTime,
            });

            var spawns = AddBuffer<CapturePointSpawn>(entity);
            foreach (var spawn in authoring.spawns)
            {
                var spawnTransform = GetComponent<Transform>(spawn);
                if (spawnTransform != null)
                    spawns.Add(new CapturePointSpawn { position = spawnTransform.position, rotation = spawnTransform.rotation });
            }
        }
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        var position = transform.position;
        var halfHeight = height / 2;
        position.y += halfHeight;
        DebugDraw.Cylinder(position, Vector3.up, radius, halfHeight, Color.red);
    }
#endif
}



// Where a team can respawn while it holds the capture point
public struct CapturePointSpawn : IBufferElementData
{
    public float3 position;
    public quaternion rotation;
}



[Serializable]
public struct CapturePointData : IComponentData, IReplicatedComponent
{
    public FixedString64Bytes objectiveName;
    public float3 position;
    public float radius;
    public float height;
    public byte captureIndex;
    public float captureTime;

    public CapturePoint.Status status;
    public float captured;
    
    public static IReplicatedComponentSerializerFactory CreateSerializerFactory()
    {
        return new ReplicatedComponentSerializerFactory<CapturePointData>();
    }    
    
    public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
    {
        writer.WriteString("objectiveName", objectiveName);

        writer.WriteByte("status", (byte)status);
        writer.WriteFloatQ("captured", captured, 2);
    }

    public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
    {
        objectiveName = reader.ReadFixedString64();

        status = (CapturePoint.Status)reader.ReadByte();
        captured = reader.ReadFloatQ();

        // TODO (petera) replace with proper cross scene reference system
        foreach(var i in CapturePointReference.capturePointReferences)
        {
            if(i.index == captureIndex && i.animator != null)
            {
                int animatorState = 0;
                if (status == CapturePoint.Status.Capturing || status == CapturePoint.Status.Contested)
                    animatorState = 1;
                else if (status == CapturePoint.Status.Completed)
                    animatorState = 2;
                i.animator.SetInteger("Captured", animatorState);
            }
        }
    }
}
