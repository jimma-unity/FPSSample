using Unity.Collections;
using UnityEngine;
using Unity.Entities;

[ClientOnlyComponent]
public class Spin : MonoBehaviour
{
    public float speed = 10f;
    public Vector3 rotationAxis;
}

[DisableAutoCreation]
public partial class SpinSystem : BaseComponentSystem
{
    EntityQuery Group; 
    
    public SpinSystem(GameWorld gameWorld) : base(gameWorld) {}

    protected override void OnCreate()
    {
        base.OnCreate();
        Group = GetEntityQuery(typeof(Spin));
    }

    protected override void OnUpdate()
    {
        var entityArray = Group.ToEntityArray(Allocator.Temp);
        float dt = m_world.frameDuration;
        for(int i = 0, c = entityArray.Length; i<c; i++)
        {
            var g = EntityManager.GetComponentObject<Spin>(entityArray[i]);
            g.transform.Rotate(g.rotationAxis, g.speed * dt);
        }
        entityArray.Dispose();
    }
}
