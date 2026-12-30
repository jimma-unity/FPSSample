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
    public SpinSystem(GameWorld gameWorld) : base(gameWorld) {}

    protected override void OnUpdate()
    {
        float dt = m_world.frameDuration;
        foreach (var spinRef in SystemAPI.Query<RefRO<ManagedRef<Spin>>>())
        {
            var spin = spinRef.ValueRO.Value.Value;
            spin.transform.Rotate(spin.rotationAxis, spin.speed * dt);
        }
    }
}
