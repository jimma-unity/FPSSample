using Unity.Entities;
using UnityEngine;

[RequireComponent(typeof(Skeleton))]  
public class RagdollOwner : MonoBehaviour, IEntitySetup
{
    [Tooltip("The skeleton group of a Ragdoll Prefab")]
    public GameObject m_RagdollPrefab;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new RagdollData { prefab = m_RagdollPrefab });
        entityManager.AddBuffer<RagdollBone>(entity);
    }
}

public struct RagdollData : IComponentData
{
    public enum Phase
    {
        Inactive,
        PoseSampled,
        Active,
    }
    public Phase phase;
    public float timeUntilStart;
    public UnityObjectRef<GameObject> prefab;
    public UnityObjectRef<GameObject> instance;
}

// One per ragdoll bone that the character's skeleton has too. Filled when the ragdoll is created
[InternalBufferCapacity(0)]
public struct RagdollBone : IBufferElementData
{
    public UnityObjectRef<Transform> target;
    public UnityObjectRef<Transform> ragdoll;
    public Vector3 lastPosition;
    public Quaternion lastRotation;
}


[DisableAutoCreation]
public partial class HandleRagdollSpawn : InitializeComponentDataSystem<RagdollData, HandleRagdollSpawn.Initialized>
{
    public struct Initialized : IComponentData {}

    public HandleRagdollSpawn(GameWorld gameWorld, GameObject systemRoot) : base(gameWorld)
    {
        m_SystemRoot = systemRoot;
    }

    protected override void Initialize(Entity entity, RagdollData ragdoll)
    {
        var targetSkeleton = EntityManager.GetComponentData<ManagedRef<Skeleton>>(entity).Value.Value;

        // Create ragdoll instance
        var instance = GameObject.Instantiate(ragdoll.prefab.Value);
        instance.SetActive(false);
        instance.name = targetSkeleton.gameObject.name + "_Ragdoll";
            
        if(m_SystemRoot != null)
            instance.transform.SetParent(m_SystemRoot.transform);

        ragdoll.instance = instance;
        EntityManager.SetComponentData(entity, ragdoll);

        var ragdollSkeleton = instance.GetComponent<Skeleton>();
        var bones = EntityManager.GetBuffer<RagdollBone>(entity);

        for (var i = 0; i < ragdollSkeleton.bones.Length; i++)
        {
            var targetBoneIndex = targetSkeleton.GetBoneIndex(ragdollSkeleton.nameHashes[i]);
            if (targetBoneIndex == -1)
            {
//                    GameDebug.LogError("Ragdoll bone could not be mapped. Bone name:" + ragdollSkeleton.bones[i].name);
                continue;
            }

            bones.Add(new RagdollBone { target = targetSkeleton.bones[targetBoneIndex], ragdoll = ragdollSkeleton.bones[i] });
        }
    }

    readonly GameObject m_SystemRoot;
}


[DisableAutoCreation]
public partial class HandleRagdollDespawn : BaseComponentSystem
{
    public HandleRagdollDespawn(GameWorld gameWorld) : base(gameWorld)
    {}

    protected override void OnUpdate()
    {
        foreach (var ragdollRO in
                 SystemAPI.Query<RefRO<RagdollData>>()
                     .WithAll<DespawningEntity>())
        {
            GameObject.Destroy(ragdollRO.ValueRO.instance.Value);
        }
    }
}


[DisableAutoCreation]
public partial class UpdateRagdolls : BaseComponentSystem
{
    public UpdateRagdolls(GameWorld gameWorld) : base(gameWorld) {}

    protected override void OnUpdate()
    {
        // Ragdoll instances are plain GameObject.Instantiate copies with no GameObjectEntity,
        // so SetActive(true) in IntializeRagdoll does not create entities
        foreach (var (charPresentationRO, ragdollRW, bonesRW, entity) in
                 SystemAPI.Query<RefRO<CharacterPresentationData>, RefRW<RagdollData>, DynamicBuffer<RagdollBone>>()
                     .WithNone<DespawningEntity>()
                     .WithEntityAccess())
        {
            var charPresentation = charPresentationRO.ValueRO;
            ref var ragdoll = ref ragdollRW.ValueRW;
            var bones = bonesRW;

            GameDebug.Assert(ragdoll.instance.Value != null, "Ragdoll instance is NULL for entity: {0}", entity);
            GameDebug.Assert(EntityManager.Exists(charPresentation.character), "CharPresentation character does not exist");
            GameDebug.Assert(EntityManager.HasComponent<RagdollStateData>(charPresentation.character), "CharPresentation character does not have RagdollState");

            var ragdollState = SystemAPI.GetComponent<RagdollStateData>(charPresentation.character);
            if (ragdollState.ragdollActive == 0)
                continue;

            switch (ragdoll.phase)
            {
                case RagdollData.Phase.Inactive:

                    ragdoll.timeUntilStart -= m_world.frameDuration;

                    if(ragdoll.timeUntilStart <= m_world.worldTime.tickInterval)
                    {
                        // Store bone transforms so they can be used to calculate bone velocity next frame
                        for (int boneIndex = 0; boneIndex < bones.Length; boneIndex++)
                        {
                            ref var bone = ref bones.ElementAt(boneIndex);
                            var target = bone.target.Value;
                            bone.lastPosition = target.position;
                            bone.lastRotation = target.rotation;
                        }

                        ragdoll.phase = RagdollData.Phase.PoseSampled;
                    }

                    break;
                case RagdollData.Phase.PoseSampled:

                    IntializeRagdoll(ragdoll.instance.Value, bones, true, ragdollState.impulse);
                    ragdoll.phase = RagdollData.Phase.Active;

                    break;
                case RagdollData.Phase.Active:

                    for (int boneIndex = 0; boneIndex < bones.Length; boneIndex++)
                    {
                        var target = bones[boneIndex].target.Value;
                        var ragdollBone = bones[boneIndex].ragdoll.Value;
                        target.position = ragdollBone.position;
                        target.rotation = ragdollBone.rotation;
                    }
                    break;
            }
        }
    }

    void IntializeRagdoll(GameObject ragdollInstance, DynamicBuffer<RagdollBone> bones, bool useAnimSpeed, Vector3 impulse)
    {
        ragdollInstance.SetActive(true);

        // Setup ragdoll
        var invFrameTime = 1.0f / m_world.frameDuration;
        for (int boneIndex = 0; boneIndex < bones.Length; boneIndex++)
        {
            var bone = bones[boneIndex];
            var target = bone.target.Value;
            var ragdollBone = bone.ragdoll.Value;

            // Set start position
            var position = target.position;
            var rotation = target.rotation;
            ragdollBone.position = position;
            ragdollBone.rotation = rotation;

            // Set bone velocity
            var rigidBody = ragdollBone.GetComponent<Rigidbody>();
            if (rigidBody == null) 
                continue;   

            if (useAnimSpeed)
            {
                rigidBody.AddTorque(GetAngularVelocity(bone.lastRotation, rotation, invFrameTime), ForceMode.VelocityChange);
            }
            
            var velocity = Vector3.zero;
            //velocity += (position - bone.lastPosition) * invFrameTime;
            velocity += impulse; 
            rigidBody.AddForce(velocity, ForceMode.VelocityChange);
        }
   
    }

    // World space, in radians per second, taking the short way round
    static Vector3 GetAngularVelocity(Quaternion from, Quaternion to, float invDeltaTime)
    {
        (to * Quaternion.Inverse(from)).ToAngleAxis(out var angle, out var axis);
        if (angle > 180)
            angle -= 360;
        return axis * (angle * Mathf.Deg2Rad * invDeltaTime);
    }
}


