using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

[ServerOnlyComponent]
public class SpawnPoint : MonoBehaviour
{
    public int teamIndex;

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        Gizmos.DrawCube(transform.position + transform.up, new Vector3(0.5f, 2.0f, 0.5f));
        Gizmos.DrawRay(transform.position + transform.up * 1.5f, transform.forward);
    }
#endif

    class Baker : Baker<SpawnPoint>
    {
        public override void Bake(SpawnPoint authoring)
        {
            var spawnTransform = GetComponent<Transform>();
            AddComponent(GetEntity(TransformUsageFlags.None), new SpawnPointData
            {
                teamIndex = authoring.teamIndex,
                position = spawnTransform.position,
                rotation = spawnTransform.rotation,
            });
        }
    }
}

// Baked version of SpawnPoint, for spawn points that are placed in an entity SubScene
public struct SpawnPointData : IComponentData
{
    public int teamIndex;
    public float3 position;
    public quaternion rotation;
}
