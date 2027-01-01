using Unity.Collections;
using UnityEngine;
using Unity.Entities;
using UnityEditor;
using UnityEngine.InputSystem;


// The first-person character of the local player. On the entity of the local player
public struct FirstPersonData : IComponentData
{
    public Entity char3P;    // The controlled character that the first-person presentations were spawned for
    public Entity char1P;
}

// The first-person presentations of the character and of its items
[InternalBufferCapacity(4)]
public struct FirstPersonPresentationElement : IBufferElementData
{
    public Entity presentation;
}


[DisableAutoCreation]
public partial class UpdateCharacter1PSpawn : BaseComponentSystem  
{
    public UpdateCharacter1PSpawn(GameWorld world, BundledResourceManager resourceManager) : base(world)
    {
        m_ResourceManager = resourceManager;
    }

    protected override void OnUpdate()
    {
        // Spawning creates entities, so find the changes first
        var changes = new NativeList<(Entity localPlayer, Entity char3P)>(Allocator.Temp);
        foreach (var (localPlayer, firstPerson, entity) in
                 SystemAPI.Query<RefRO<LocalPlayerData>, RefRO<FirstPersonData>>()
                     .WithEntityAccess())
        {
            var controlledEntity = localPlayer.ValueRO.controlledEntity;
            var controlledChar3PEntity = EntityManager.Exists(controlledEntity) && EntityManager.HasComponent<CharacterData>(controlledEntity)
                ? controlledEntity
                : Entity.Null;

            if (firstPerson.ValueRO.char3P != controlledChar3PEntity)
                changes.Add((entity, controlledChar3PEntity));
        }

        if (changes.Length > 0)
        {
            var ecb = new EntityCommandBuffer(Allocator.TempJob);
            var presentations = new NativeList<FirstPersonPresentationElement>(4, Allocator.Temp);
            foreach (var (localPlayerEntity, charClientEntity) in changes)
            {
                // Despawn all previous presentation
                foreach (var element in EntityManager.GetBuffer<FirstPersonPresentationElement>(localPlayerEntity))
                {
                    m_world.RequestDespawn(ecb, element.presentation);
                }

                presentations.Clear();
                var firstPerson = new FirstPersonData { char3P = charClientEntity };

                // TODO (mogensh) do all creation of character presentation one place ?
                // Spawn new 1P Presentation
                if (charClientEntity != Entity.Null)
                {
                    GameDebug.Log("Spawning 1P char and items");

                    var heroType = EntityManager.GetComponentData<CharacterData>(charClientEntity).heroType.Value;
        
                    // Create 1P character
                    var char1PGUID = heroType.character.prefab1P;
                    var prefab1P = m_ResourceManager.GetSingleAssetResource(char1PGUID) as GameObject;
                    var char1PGOE = m_world.Spawn<GameObjectEntity>(prefab1P);
                    var char1PEntity = char1PGOE.Entity;
                    firstPerson.char1P = char1PEntity;

                    var char1PPresentation = EntityManager.GetComponentData<CharacterPresentationData>(char1PEntity);
                    char1PPresentation.character = charClientEntity;
                    char1PPresentation.updateTransform = false;
                    EntityManager.SetComponentData(char1PEntity, char1PPresentation);
                    presentations.Add(new FirstPersonPresentationElement { presentation = char1PEntity });
                    
                    // Create 1P items
                    foreach (var itemEntry in heroType.items)
                    {
                        var item1PGUID = itemEntry.itemType.prefab1P;
                        if (item1PGUID.IsSet())
                        {
                            var itemPrefab1P = m_ResourceManager.GetSingleAssetResource(item1PGUID) as GameObject;
                            var itemGOE = m_world.Spawn<GameObjectEntity>(itemPrefab1P);
                            var itemEntity = itemGOE.Entity;
                            
                            var itemPresentation = EntityManager.GetComponentData<CharacterPresentationData>(itemEntity);
                            itemPresentation.character = charClientEntity;
                            itemPresentation.attachToPresentation = char1PEntity;
                            EntityManager.SetComponentData(itemEntity, itemPresentation);
                            presentations.Add(new FirstPersonPresentationElement { presentation = itemEntity });
                        }
                    }
                }

                EntityManager.SetComponentData(localPlayerEntity, firstPerson);
                EntityManager.GetBuffer<FirstPersonPresentationElement>(localPlayerEntity).CopyFrom(presentations.AsArray());
            }
            ecb.Playback(EntityManager);
            ecb.Dispose();
        }
    }

    BundledResourceManager m_ResourceManager;
}


[DisableAutoCreation]
public partial class UpdateCharacterCamera : BaseComponentSystem
{
    [ConfigVar(Name = "char.showhistory", DefaultValue = "0", Description = "Show last char loco states")]
    public static ConfigVar ShowHistory;

    private const float k_default3PDisst = 2.5f;
    private float camDist3P = k_default3PDisst;

    public UpdateCharacterCamera(GameWorld world) : base(world) {}

    public void ToggleFOrceThirdPerson()
    {
        forceThirdPerson = !forceThirdPerson;
    }

    protected override void OnUpdate()
    {
        // SetVisible toggles child geometry only (GameObjectEntity is on the presentation root), so no structural changes
        foreach (var (localPlayerRO, firstPersonRO, firstPersonPresentations, cameraSettingsRW) in
                 SystemAPI.Query<RefRO<LocalPlayerData>, RefRO<FirstPersonData>, DynamicBuffer<FirstPersonPresentationElement>, RefRW<PlayerCameraSettings>>()
                     .WithNone<DespawningEntity>())
        {
            var localPlayer = localPlayerRO.ValueRO;
            var firstPerson = firstPersonRO.ValueRO;
            ref var cameraSettings = ref cameraSettingsRW.ValueRW;

            if (localPlayer.controlledEntity == Entity.Null || !EntityManager.HasComponent<CharacterData>(localPlayer.controlledEntity))
            {
                controlledEntity = Entity.Null;
                continue;
            }

            if (firstPerson.char1P == Entity.Null)
            {
                controlledEntity = Entity.Null;
                continue;
            }

            GameDebug.Assert(EntityManager.HasComponent<CharacterInterpolatedData>(localPlayer.controlledEntity),"Controlled entity has no animstate");

            var characterData = SystemAPI.GetComponent<CharacterData>(localPlayer.controlledEntity);
            var charPredictedState = SystemAPI.GetComponent<CharacterPredictedData>(localPlayer.controlledEntity);

            var animState = SystemAPI.GetComponent<CharacterInterpolatedData>(localPlayer.controlledEntity);
            var character1P = SystemAPI.GetComponent<Character1PData>(firstPerson.char1P);

            // Check if this is first time update is called with this controlled entity
            var characterChanged = localPlayer.controlledEntity != controlledEntity;
            if (characterChanged)
            {
                controlledEntity = localPlayer.controlledEntity;
                ClearCharacterHistory();
            }

            // Update character visibility
            var camProfile = forceThirdPerson ? CameraProfile.ThirdPerson : charPredictedState.cameraProfile;
            var thirdPerson = camProfile != CameraProfile.FirstPerson;
            foreach (var element in SystemAPI.GetBuffer<CharacterPresentationElement>(localPlayer.controlledEntity))
            {
                CharacterPresentationSetup.SetVisible(EntityManager, element.presentation, thirdPerson);
            }
            foreach (var element in firstPersonPresentations)
            {
                CharacterPresentationSetup.SetVisible(EntityManager, element.presentation, !thirdPerson);
            }

            // Update camera settings
            var userCommand = SystemAPI.GetComponent<UserCommandComponentData>(localPlayer.controlledEntity);
            var lookRotation = userCommand.command.lookRotation;

            cameraSettings.isEnabled = true;

            // Update FOV
            if(characterChanged)
                cameraSettings.fieldOfView = Game.configFov.FloatValue;
            var settings = characterData.heroType.Value.sprintCameraSettings;
            var targetFOV = animState.sprinting == 1 ? settings.FOVFactor* Game.configFov.FloatValue : Game.configFov.FloatValue;
            var speed = targetFOV > cameraSettings.fieldOfView ? settings.FOVInceraetSpeed : settings.FOVDecreaseSpeed;
            cameraSettings.fieldOfView = Mathf.MoveTowards(cameraSettings.fieldOfView, targetFOV, speed);

            switch (camProfile)
            {
                case CameraProfile.FirstPerson:
                {
                    var eyePos = charPredictedState.position + Vector3.up*characterData.eyeHeight;

                    // Set camera position and adjust 1P char. As 1P char is scaled down we need to "up-scale" camera
                    // animation to world space. We dont want to upscale cam transform relative to 1PChar so we adjust
                    // position accordingly
                    var root1P = character1P.root.Value;
                    var cameraTransform1P = character1P.cameraTransform.Value;
                    var camLocalOffset = cameraTransform1P.position - root1P.position;
                    var cameraRotationOffset = Quaternion.Inverse(root1P.rotation)*cameraTransform1P.rotation;
                    var camWorldOffset = camLocalOffset/root1P.localScale.x;
                    var camWorldPos = eyePos + camWorldOffset;
                    var charWorldPos = camWorldPos - camLocalOffset;

                    cameraSettings.position = camWorldPos;
                    cameraSettings.rotation = userCommand.command.lookRotation * cameraRotationOffset;

                    // Character1P is on the root of the 1P char
                    root1P.position = charWorldPos;
                    root1P.rotation = userCommand.command.lookRotation;

                    break;
                }

                case CameraProfile.Shoulder:
                case CameraProfile.ThirdPerson:
                {
#if UNITY_EDITOR
                    if (Mouse.current == null) continue;
                    var scrollY = Mouse.current.scroll.ReadValue().y;
                    if (scrollY > 0)
                    {
                        camDist3P -= 0.2f;
                    }
                    if (scrollY < 0)
                    {
                        camDist3P += 0.2f;
                    }
#endif


                    var eyePos = charPredictedState.position + Vector3.up*characterData.eyeHeight;
                    cameraSettings.position = eyePos;
                    cameraSettings.rotation = lookRotation;

                    // Simpe offset of camera for better 3rd person view. This is only for animation debug atm
                    var viewDir = cameraSettings.rotation * Vector3.forward;
                    cameraSettings.position += -camDist3P * viewDir;
                    cameraSettings.position += lookRotation*Vector3.right*0.5f + lookRotation*Vector3.up*0.5f;
                    break;
                }
            }


            // TODO (mogensh) find better place to put this.
            if (ShowHistory.IntValue > 0)
            {
                ShowCharacterHistory(charPredictedState);
            }
        }
    }

    bool forceThirdPerson;
    Entity controlledEntity;

    CharacterPredictedData[] historyBuffer;
    private int historyFirstIndex;
    private int historyCount;
    
    void ShowCharacterHistory(in CharacterPredictedData predictedState)
    {
        if(historyBuffer == null)
            historyBuffer = new CharacterPredictedData[30];
        
        var nextIndex = (historyFirstIndex + historyCount) % historyBuffer.Length;
        historyBuffer[nextIndex] = predictedState;
//        GameDebug.Log(state.locoState + " sprint:" + state.sprinting + " action:" + state.action);
            
        if (historyCount < historyBuffer.Length)
            historyCount++;
        else
            historyFirstIndex = (historyFirstIndex + 1) % historyBuffer.Length;


        for (int i = 0; i < historyCount; i++)
        {
            var index = (historyFirstIndex + i) % historyBuffer.Length;
            var state = historyBuffer[index];
            
            var y = 2 + i;
            
            {
                var color = (Color32)Color.HSVToRGB(0.21f*(int)state.locoState, 1, 1);
                var colorRGB = ((color.r >> 4) << 8) | ((color.g >> 4) << 4) | (color.b >> 4); 
                DebugOverlay.Write(2,y, "^{0}{1}",  colorRGB.ToString("X3"), state.locoState.ToString());
            }
            DebugOverlay.Write(14,y, state.sprinting == 1 ? "Sprint" : "no-sprint");
            {
                var color = (Color32)Color.HSVToRGB(0.21f*(int)state.action, 1, 1);
                var colorRGB = ((color.r >> 4) << 8) | ((color.g >> 4) << 4) | (color.b >> 4); 
                DebugOverlay.Write(26,y, "^{0}{1}:{2}",  colorRGB.ToString("X3"), state.action.ToString(), state.actionStartTick);
            }
        }

    }

    void ClearCharacterHistory()
    {
        historyFirstIndex = 0;
        historyCount = 0;
    }
}
