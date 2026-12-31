using Unity.Entities;
using UnityEditor;
using UnityEditor.Experimental.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(ReplicatedEntity))]
public class ReplicatedEntityEditor : Editor
{
    public override void OnInspectorGUI()
    {
        base.OnInspectorGUI();
        var replicatedEntity = target as ReplicatedEntity;
        GUILayout.Label("GUID:" + replicatedEntity.AssetGuid.GetGuidStr());

        // Baked objects have no GameObjectEntity. Their id is in the inspector of the entity
        var gameObjectEntity = replicatedEntity.GetComponent<GameObjectEntity>();
        if (!Application.isPlaying || gameObjectEntity == null || gameObjectEntity.Entity == Entity.Null)
            return;

        var entityManager = gameObjectEntity.EntityManager;
        if (entityManager.HasComponent<ReplicatedEntityData>(gameObjectEntity.Entity))
            GUILayout.Label("Network ID:" + entityManager.GetComponentData<ReplicatedEntityData>(gameObjectEntity.Entity).id);
    }
}
