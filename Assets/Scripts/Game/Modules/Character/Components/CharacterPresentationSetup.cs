using Unity.Entities;
using UnityEngine;

// On the entity of each body and item that shows a character
public struct CharacterPresentationData : IComponentData
{
    public Entity character;
    public Entity attachToPresentation;    // Null for bodies. Items follow the itemAttachBone of this presentation
    public bool updateTransform;
    public bool isVisible;    // Change it with CharacterPresentationSetup.SetVisible, which also updates the geometry
}

[DisallowMultipleComponent]
public class CharacterPresentationSetup : MonoBehaviour, IEntitySetup
{
    public GameObject geomtry;
    public Transform itemAttachBone;
    public AbilityUI[] uiPrefabs;    // TODO (mogensh) perhaps move UI to their own char presentation (so they are just just char and items)
    
    public Transform weaponBoneDebug;// TODO (mogensh) put these two debug properties somewhere appropriate
    public Vector3 weaponOffsetDebug;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new CharacterPresentationData { updateTransform = true, isVisible = true });
    }

    public static void SetVisible(EntityManager entityManager, Entity presentation, bool visible)
    {
        var data = entityManager.GetComponentData<CharacterPresentationData>(presentation);
        data.isVisible = visible;
        entityManager.SetComponentData(presentation, data);

        var geometry = entityManager.GetComponentData<ManagedRef<CharacterPresentationSetup>>(presentation).Value.Value.geomtry;
        if(geometry != null && geometry.activeSelf != visible)  
            geometry.SetActive(visible);
    }
}

[DisableAutoCreation]
public partial class UpdatePresentationRootTransform : BaseComponentSystem
{
    public UpdatePresentationRootTransform(GameWorld world) : base(world) {}

    protected override void OnUpdate()
    {
        foreach (var (charPresentationRO, setupRef) in
                 SystemAPI.Query<RefRO<CharacterPresentationData>, RefRO<ManagedRef<CharacterPresentationSetup>>>()
                     .WithNone<DespawningEntity>())
        {
            var charPresentation = charPresentationRO.ValueRO;

            if (!charPresentation.updateTransform)
                continue;

            if (charPresentation.attachToPresentation != Entity.Null)
                continue;

            var animState = SystemAPI.GetComponent<CharacterInterpolatedData>(charPresentation.character);
            var transform = setupRef.ValueRO.Value.Value.transform;
            transform.position = animState.position;
            transform.rotation = Quaternion.Euler(0f, animState.rotation, 0f);
        }
    }
}

[DisableAutoCreation]
public partial class UpdatePresentationAttachmentTransform : BaseComponentSystem
{
    public UpdatePresentationAttachmentTransform(GameWorld world) : base(world) {}

    protected override void OnUpdate()
    {
        foreach (var (charPresentationRO, setupRef) in
                 SystemAPI.Query<RefRO<CharacterPresentationData>, RefRO<ManagedRef<CharacterPresentationSetup>>>()
                     .WithNone<DespawningEntity>())
        {
            var charPresentation = charPresentationRO.ValueRO;

            if (!charPresentation.updateTransform)
                continue;

            if (charPresentation.attachToPresentation == Entity.Null)
                continue;


            if (!EntityManager.Exists(charPresentation.attachToPresentation))
            {
                GameDebug.LogWarning("Huhb ?");
                continue;
            }

            var refPresentation =
                SystemAPI.GetComponent<ManagedRef<CharacterPresentationSetup>>(charPresentation.attachToPresentation).Value.Value;

            var transform = setupRef.ValueRO.Value.Value.transform;
            transform.position = refPresentation.itemAttachBone.position;
            transform.rotation = refPresentation.itemAttachBone.rotation;
        }
    }
}