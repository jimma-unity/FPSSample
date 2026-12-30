using Unity.Entities;

// Implemented by MonoBehaviours that add their own data to the entity of their GameObject.
// GameObjectEntity calls it every time it creates the entity, so also when the ECS world was replaced and
// the entity is created again (OnEnable isn't called in that case).
// Only use the given entity in here: GameObjectEntity.Entity isn't assigned yet. Don't create GameObjects.
// Replaces ComponentDataProxy.
public interface IEntitySetup
{
    void SetupEntity(EntityManager entityManager, Entity entity);
}
