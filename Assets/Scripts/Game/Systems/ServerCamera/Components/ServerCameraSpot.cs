using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

// Authoring component: only has an effect when placed in an entity SubScene
[ServerOnlyComponent]
public class ServerCameraSpot : MonoBehaviour
{
    class Baker : Baker<ServerCameraSpot>
    {
        public override void Bake(ServerCameraSpot authoring)
        {
            var spotTransform = GetComponent<Transform>();
            AddComponent(GetEntity(TransformUsageFlags.None), new ServerCameraSpotData
            {
                position = spotTransform.position,
                rotation = spotTransform.rotation,
            });
        }
    }
}

public struct ServerCameraSpotData : IComponentData
{
    public float3 position;
    public quaternion rotation;
}
