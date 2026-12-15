using System;
using Unity.Entities;
using UnityEngine;

[DisallowMultipleComponent]
public class CharacterPresentationSetup : MonoBehaviour
{
    public GameObject geomtry;
    public Transform itemAttachBone;
    public AbilityUI[] uiPrefabs;    // TODO (mogensh) perhaps move UI to their own char presentation (so they are just just char and items)
    
    public Transform weaponBoneDebug;// TODO (mogensh) put these two debug properties somewhere appropriate
    public Vector3 weaponOffsetDebug;

    [NonSerialized] public Entity character;

    [NonSerialized] public bool updateTransform = true;
    [NonSerialized] public Entity attachToPresentation;
    
    public bool IsVisible
    {
        get { return isVisible; }
    }
    
    public void SetVisible(bool visible)
    {
        isVisible = visible;
        if(geomtry != null && geomtry.activeSelf != visible)  
            geomtry.SetActive(visible);
    }

    [NonSerialized] bool isVisible = true;
}

[DisableAutoCreation]
public partial class UpdatePresentationRootTransform : BaseComponentSystem
{
    public UpdatePresentationRootTransform(GameWorld world) : base(world) {}

    protected override void OnUpdate()
    {
        foreach (var charPresentationC in
                 SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<CharacterPresentationSetup>>()
                     .WithNone<DespawningEntity>())
        {
            var charPresentation = charPresentationC.Value;

            if (!charPresentation.updateTransform)
                continue;

            if (charPresentation.attachToPresentation != Entity.Null)
                continue;

            var animState = SystemAPI.GetComponent<CharacterInterpolatedData>(charPresentation.character);
            charPresentation.transform.position = animState.position;
            charPresentation.transform.rotation = Quaternion.Euler(0f, animState.rotation, 0f);
        }
    }
}

[DisableAutoCreation]
public partial class UpdatePresentationAttachmentTransform : BaseComponentSystem
{
    public UpdatePresentationAttachmentTransform(GameWorld world) : base(world) {}

    protected override void OnUpdate()
    {
        foreach (var charPresentationC in
                 SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<CharacterPresentationSetup>>()
                     .WithNone<DespawningEntity>())
        {
            var charPresentation = charPresentationC.Value;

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
                EntityManager.GetComponentObject<CharacterPresentationSetup>(charPresentation.attachToPresentation);

            charPresentation.transform.position = refPresentation.itemAttachBone.position;
            charPresentation.transform.rotation = refPresentation.itemAttachBone.rotation;
        }
    }
}