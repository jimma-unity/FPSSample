using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

// Not replicated. The server and the clients fill these in themselves

public struct CharacterData : IComponentData
{
    public FixedString64Bytes characterName;
    public int teamId;
    public float eyeHeight;
    public UnityObjectRef<HeroTypeAsset> heroType;
    public Entity presentation;    // Main char presentation used updating animation state 
}

// The presentations of the character itself and of its items. Does not include the first-person ones, which
// the local player has (FirstPersonPresentationElement)
[InternalBufferCapacity(4)]
public struct CharacterPresentationElement : IBufferElementData
{
    public Entity presentation;
}

// Result of GroundTest
public struct CharacterGroundData : IComponentData
{
    public float altitude;
    public bool onPlatform;
    public float platformHeight;    // Only valid if onPlatform
}

public struct CharacterTeleportData : IComponentData
{
    public bool pending;
    public float3 position;
    public quaternion rotation;
}
