using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Properties;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;

#endif





[Serializable]
public struct ReplicatedEntityData : IComponentData, IReplicatedComponent
{
    public WeakAssetReference assetGuid;    // Guid of asset this entity is created from
    // CreateProperty shows them in the inspector of the entity. They are not saved
    [NonSerialized, CreateProperty] public int id;
    [NonSerialized, CreateProperty] public int predictingPlayerId;

    public ReplicatedEntityData(WeakAssetReference guid)
    {
        this.assetGuid = guid;
        id = -1;
        predictingPlayerId = -1;
    }
    
    public static IReplicatedComponentSerializerFactory CreateSerializerFactory()
    {
        return new ReplicatedComponentSerializerFactory<ReplicatedEntityData>();
    }
    
    public void Serialize(ref SerializeContext context, ref NetworkWriter writer)
    {
        writer.WriteInt32("predictingPlayerId",predictingPlayerId);
    }

    public void Deserialize(ref SerializeContext context, ref NetworkReader reader)
    {
        predictingPlayerId = reader.ReadInt32();
    }     
}




// Identifies a replicated entity that was placed in a scene. Server and client number these entities in this order,
// so both give them the same network id. Same order as ByteArrayComp.
public struct SceneNetID : IComponentData, IComparable<SceneNetID>
{
    public const int Length = 16;

    public ulong high;
    public ulong low;

    public SceneNetID(byte[] netID)
    {
        high = BinaryPrimitives.ReadUInt64BigEndian(netID.AsSpan(0, 8));
        low = BinaryPrimitives.ReadUInt64BigEndian(netID.AsSpan(8, 8));
    }

    public int CompareTo(SceneNetID other)
    {
        // Highest first
        return high != other.high ? other.high.CompareTo(high) : other.low.CompareTo(low);
    }
}


// In an entity SubScene this is authoring only and gets baked. Anywhere else, and on prefabs that are spawned at runtime,
// the GameObject also needs a GameObjectEntity.
[ExecuteAlways, DisallowMultipleComponent]
public class ReplicatedEntity : MonoBehaviour, IEntitySetup
{
    // Saved on the prefabs, so keep the name
    [SerializeField] ReplicatedEntityData m_SerializedData;

    public byte[] netID;    // guid of instance. Used for identifying replicated entities from the scene

    public WeakAssetReference AssetGuid { get { return m_SerializedData.assetGuid; } }

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        // id and predictingPlayerId start at -1
        entityManager.AddComponentData(entity, new ReplicatedEntityData(m_SerializedData.assetGuid));

        if (HasNetID)
            entityManager.AddComponentData(entity, new SceneNetID(netID));
    }

    // Only objects placed in a scene have one
    bool HasNetID { get { return netID != null && netID.Length == SceneNetID.Length; } }

    class Baker : Baker<ReplicatedEntity>
    {
        public override void Bake(ReplicatedEntity authoring)
        {
            var entity = GetEntity(TransformUsageFlags.None);
            AddComponent(entity, new ReplicatedEntityData(authoring.AssetGuid));

            if (authoring.HasNetID)
                AddComponent(entity, new SceneNetID(authoring.netID));
        }
    }

#if UNITY_EDITOR
    private void Awake()
    {
        if (!EditorApplication.isPlaying)
            SetUniqueNetID();
    }

    public static Dictionary<byte[], ReplicatedEntity> netGuidMap = new Dictionary<byte[], ReplicatedEntity>(new ByteArrayComp());

    private void OnValidate()
    {
        if (EditorApplication.isPlaying)
            return;

        PrefabType prefabType = PrefabUtility.GetPrefabType(this);
        if (prefabType == PrefabType.Prefab || prefabType == PrefabType.ModelPrefab)
        {
            netID = null;
        }
        else
            SetUniqueNetID();

        UpdateAssetGuid();
    }

    public bool SetAssetGUID(string guidStr)
    {
        var guid = new WeakAssetReference(guidStr);
        if (!guid.Equals(m_SerializedData.assetGuid))
        {
            m_SerializedData.assetGuid = guid;
            PrefabUtility.SavePrefabAsset(gameObject);
            return true;
        }

        return false;
    }
    
    public void UpdateAssetGuid()
    {
        // Set type guid
        var stage = PrefabStageUtility.GetPrefabStage(gameObject);
        if (stage != null)
        {
            var guidStr = AssetDatabase.AssetPathToGUID(stage.assetPath);
            if(SetAssetGUID(guidStr))
                EditorSceneManager.MarkSceneDirty(stage.scene);
        }
    }
    
    private void SetUniqueNetID()
    {
        // Generate new if fresh object
        if (netID == null || netID.Length == 0)
        {
            var guid = System.Guid.NewGuid();
            netID = guid.ToByteArray();
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }

        // If we are the first add us
        if (!netGuidMap.ContainsKey(netID))
        {
            netGuidMap[netID] = this;
            return;
        }

        
        // Our guid is known and in use by another object??
        var oldReg = netGuidMap[netID];
        if (oldReg != null && oldReg.GetEntityId() != this.GetEntityId() && ByteArrayComp.instance.Equals(oldReg.netID, netID))
        {
            // If actually *is* another ReplEnt that has our netID, *then* we give it up (usually happens because of copy / paste)
            netID = System.Guid.NewGuid().ToByteArray();
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
        }
        netGuidMap[netID] = this;
    }

#endif
}



[DisableAutoCreation]
public partial class UpdateReplicatedOwnerFlag : BaseComponentSystem
{
    EntityQuery RepEntityDataGroup;

    int m_localPlayerId;
    bool m_initialized;

    private EntityCommandBuffer ecb;
    
    public UpdateReplicatedOwnerFlag(GameWorld world) : base(world)
    {}

    protected override void OnCreate()
    {
        base.OnCreate();
        RepEntityDataGroup = GetEntityQuery(typeof(ReplicatedEntityData));
    }
    
    public void SetLocalPlayerId(int playerId)
    {
        m_localPlayerId = playerId;
        m_initialized = true;
    }
    
    protected override void OnUpdate()
    {
        var entityArray = RepEntityDataGroup.ToEntityArray(Allocator.TempJob);
        var repEntityDataArray = RepEntityDataGroup.ToComponentDataArray<ReplicatedEntityData>(Allocator.TempJob);
        ecb = new EntityCommandBuffer(Allocator.TempJob);
        for (int i = 0; i < entityArray.Length; i++)
        {
            var repDataEntity = repEntityDataArray[i];
            var locallyControlled = m_localPlayerId == -1 || repDataEntity.predictingPlayerId == m_localPlayerId;

            SetFlagAndChildFlags(entityArray[i], locallyControlled);
        }
        ecb.Playback(EntityManager);
        ecb.Dispose();
        entityArray.Dispose();
        repEntityDataArray.Dispose();
    }

    void SetFlagAndChildFlags(Entity entity, bool set)
    {
        SetFlag(entity, set);
        
        if (EntityManager.HasComponent<EntityGroupChildren>(entity))
        {
            var buffer = EntityManager.GetBuffer<EntityGroupChildren>(entity);
            for (int i = 0; i < buffer.Length; i++)
            {
                SetFlag(buffer[i].entity, set);
            }
        } 
    }
    
    void SetFlag(Entity entity, bool set)
    {
        var flagSet = EntityManager.HasComponent<ServerEntity>(entity);
        if (flagSet != set)
        {
            if (set)
                ecb.AddComponent(entity, new ServerEntity());
            else
                ecb.RemoveComponent<ServerEntity>(entity);
        }  
    }
}
