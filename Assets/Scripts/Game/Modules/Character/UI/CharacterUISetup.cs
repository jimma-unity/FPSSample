using Unity.Entities;
using UnityEngine;

public struct CharacterUIData : IComponentData
{
    public UnityObjectRef<CharacterHealthUI> healthUIPrefab;
}

public class CharacterUISetup : MonoBehaviour, IEntitySetup
{
    public CharacterHealthUI healthUIPrefab;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new CharacterUIData { healthUIPrefab = healthUIPrefab });
    }
}


