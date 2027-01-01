using System;
using Unity.Entities;
using UnityEngine;

// On the entity of a presentation. Added when the presentation is created (UpdatePresentationOwners)
public struct PresentationEntityData : IComponentData
{
    public Entity ownerEntity;
}

public class PresentationEntity : MonoBehaviour
{
    [AssetType(typeof(ReplicatedEntityFactory))]
    public WeakAssetReference presentationOwner;
    
    public UInt16 platformFlags;    // Project specific
    public UInt32 type;        // Owner type dependent
    public UInt16 variation;   // Variation, replicated on owner
}
