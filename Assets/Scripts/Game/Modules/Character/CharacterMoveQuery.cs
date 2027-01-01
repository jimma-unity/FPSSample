using System;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Profiling;

// Moves the character's collider through the level. Movement_Update sets where it should go, HandleMovementQueries moves
// it and stores where it ended up. The collider is a separate object, created together with the presentations
public struct CharacterMoveQuery : IComponentData
{
    [Serializable]
    public struct Settings
    {
        public float slopeLimit;
        public float stepOffset;
        public float skinWidth;
        public float minMoveDistance;
        public float3 center;
        public float radius;
        public float height;
    }

    public int collisionLayer;
    public float3 moveQueryStart;
    public float3 moveQueryEnd;
    public float3 moveQueryResult;
    public bool isGrounded;

    public float skinWidth;
    public UnityObjectRef<CharacterController> charController;
    
    public void Initialize(in Settings settings, string name, float3 position, Entity hitCollOwner)
    {
        //GameDebug.Log("CharacterMoveQuery.Initialize");
        skinWidth = settings.skinWidth;
        var go = new GameObject("MoveColl_" + name,typeof(CharacterController), typeof(HitCollision));
        var charController = go.GetComponent<CharacterController>();
        this.charController = charController;
        charController.transform.position = position;
        charController.slopeLimit = settings.slopeLimit;
        charController.stepOffset = settings.stepOffset;
        charController.skinWidth = settings.skinWidth;
        charController.minMoveDistance = settings.minMoveDistance;
        charController.center = settings.center; 
        charController.radius = settings.radius; 
        charController.height = settings.height;

        var hitCollision = go.GetComponent<HitCollision>();
        hitCollision.owner = hitCollOwner;
    }

    public void Shutdown()
    {
        //GameDebug.Log("CharacterMoveQuery.Shutdown");
        GameObject.Destroy(charController.Value.gameObject);
    }
}


[DisableAutoCreation]
partial class HandleMovementQueries : BaseComponentSystem
{
    public HandleMovementQueries(GameWorld world) : base(world) {}

    protected override void OnUpdate()
    {
        foreach (var queryRW in SystemAPI.Query<RefRW<CharacterMoveQuery>>())
        {
            ref var query = ref queryRW.ValueRW;

            var charController = query.charController.Value;

            if (charController.gameObject.layer != query.collisionLayer)
                charController.gameObject.layer = query.collisionLayer;
            
            float3 currentControllerPos = charController.transform.position;
            if (math.distance(currentControllerPos, query.moveQueryStart) > 0.01f)
            {
                currentControllerPos = query.moveQueryStart;
                
                // JAPA ¯\_(ツ)_/¯ - Hack - previously Physics.autoSyncTransforms was active and setting the CharacterController transform directly was not an issue.
                // However, Physics.autoSyncTransforms is deprecated and to be removed. Without it active, setting the Transform *only* updates that value but not the internal Physics Character representation.
                // As such, when we subsequently call Move() below this block, what is actually moved is still at the old position.
                // Currently, the game spawns client-side players at 0,0,0 and so the delta between actual position and move destination can be huge, with collision in the way, etc.
                // The CharacterController does not have a teleport or other function, and we do not want to do Physics.SyncTransforms for each CharacterController.
                // So we are left with disable->change transform->enable which while clunky does at least update the internal representation.
                
                charController.enabled = false;
                charController.transform.position = currentControllerPos;
                charController.enabled = true;
            }

            var deltaPos = query.moveQueryEnd - currentControllerPos;
            charController.Move(deltaPos);
            query.moveQueryResult = charController.transform.position;
            query.isGrounded = charController.isGrounded;
        }
    }
}