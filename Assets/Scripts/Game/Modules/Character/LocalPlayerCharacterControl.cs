using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using Unity.Entities;
using UnityEditor;
using UnityEngine.InputSystem;


[RequireComponent(typeof(LocalPlayer))]
[RequireComponent(typeof(PlayerCameraSettings))]
public class LocalPlayerCharacterControl : MonoBehaviour     
{
    [ConfigVar(Name = "char.showhistory", DefaultValue = "0", Description = "Show last char loco states")]
    public static ConfigVar ShowHistory;
    
    public Entity lastRegisteredControlledEntity;      

    public CharacterHealthUI healthUI;
    public IngameHUD hud;

    public int lastDamageInflictedTick;
    public int lastDamageReceivedTick;

    public List<AbilityUI> registeredCharUIs = new List<AbilityUI>();

    public class FirstPersonData
    {
        public Entity char3P;
        public Entity char1P;
        public List<CharacterPresentationSetup> presentations = new List<CharacterPresentationSetup>();
    }

    public FirstPersonData firstPerson = new FirstPersonData(); 

    CharacterPredictedData[] historyBuffer;
    private int historyFirstIndex;
    private int historyCount;
    
    public void ShowCharacterHistory(in CharacterPredictedData predictedState)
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

    public void ClearCharacterHistory()
    {
        historyFirstIndex = 0;
        historyCount = 0;
    }
}


[DisableAutoCreation]
public partial class UpdateCharacter1PSpawn : BaseComponentSystem  
{
    public UpdateCharacter1PSpawn(GameWorld world, BundledResourceManager resourceManager) : base(world)
    {
        m_ResourceManager = resourceManager;
    }

    private List<LocalPlayerCharacterControl> charControlBuffer = new List<LocalPlayerCharacterControl>(2);
    private List<Entity> entityBuffer = new List<Entity>(2);
    protected override void OnUpdate()
    {
        charControlBuffer.Clear();
        entityBuffer.Clear();
        foreach (var (localPlayerC, characterControlC) in
                 SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<LocalPlayer>, SystemAPI.ManagedAPI.UnityEngineComponent<LocalPlayerCharacterControl>>())
        {
            var localPlayer = localPlayerC.Value;
            var characterControl = characterControlC.Value;

            var controlledChar3PEntity = EntityManager.Exists(localPlayer.controlledEntity) && EntityManager.HasComponent<CharacterData>(localPlayer.controlledEntity)
                ? localPlayer.controlledEntity
                : Entity.Null;

            if (characterControl.firstPerson.char3P != controlledChar3PEntity)
            {
                charControlBuffer.Add(characterControl);
                entityBuffer.Add(controlledChar3PEntity);
            }
        }

        if (charControlBuffer.Count > 0)
        {
            var ecb = new EntityCommandBuffer(Allocator.TempJob);
            for (var i = 0; i < charControlBuffer.Count; i++)
            {
                var charCtrl = charControlBuffer[i];
                var charClientEntity = entityBuffer[i];

                // Despawn all previous presentation
                foreach (var charPresentation in charCtrl.firstPerson.presentations)
                {
                    m_world.RequestDespawn(charPresentation.gameObject, ecb);
                }
                charCtrl.firstPerson.presentations.Clear();
                charCtrl.firstPerson.char1P = Entity.Null;
                charCtrl.firstPerson.char3P = charClientEntity;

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
                    charCtrl.firstPerson.char1P = char1PGOE.Entity;

                    var char1PEntity = char1PGOE.Entity;
                    var char1PPresentation = EntityManager.GetComponentObject<CharacterPresentationSetup>(char1PEntity);
                    char1PPresentation.character = charClientEntity;
                    char1PPresentation.updateTransform = false;
                    charCtrl.firstPerson.presentations.Add(char1PPresentation);
                    
                    // Create 1P items
                    foreach (var itemEntry in heroType.items)
                    {
                        var item1PGUID = itemEntry.itemType.prefab1P;
                        if (item1PGUID.IsSet())
                        {
                            var itemPrefab1P = m_ResourceManager.GetSingleAssetResource(item1PGUID) as GameObject;
                            var itemGOE = m_world.Spawn<GameObjectEntity>(itemPrefab1P);
                            var itemEntity = itemGOE.Entity;
                            
                            var itemPresentation = EntityManager.GetComponentObject<CharacterPresentationSetup>(itemEntity);
                            itemPresentation.character = charClientEntity;
                            itemPresentation.attachToPresentation = char1PEntity;
                            charCtrl.firstPerson.presentations.Add(itemPresentation);
                        }
                    }
                }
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
        foreach (var (localPlayerC, characterControlC, cameraSettingsC) in
                 SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<LocalPlayer>, SystemAPI.ManagedAPI.UnityEngineComponent<LocalPlayerCharacterControl>, SystemAPI.ManagedAPI.UnityEngineComponent<PlayerCameraSettings>>()
                     .WithNone<DespawningEntity>())
        {
            var localPlayer = localPlayerC.Value;
            var characterControl = characterControlC.Value;
            var cameraSettings = cameraSettingsC.Value;

            if (localPlayer.controlledEntity == Entity.Null || !EntityManager.HasComponent<CharacterData>(localPlayer.controlledEntity))
            {
                controlledEntity = Entity.Null;
                continue;
            }

            if (characterControl.firstPerson.char1P == Entity.Null)
            {
                controlledEntity = Entity.Null;
                continue;
            }

            GameDebug.Assert(EntityManager.HasComponent<CharacterInterpolatedData>(localPlayer.controlledEntity),"Controlled entity has no animstate");

            var characterData = SystemAPI.GetComponent<CharacterData>(localPlayer.controlledEntity);
            var charPredictedState = SystemAPI.GetComponent<CharacterPredictedData>(localPlayer.controlledEntity);

            var animState = SystemAPI.GetComponent<CharacterInterpolatedData>(localPlayer.controlledEntity);
            var character1P = EntityManager.GetComponentObject<Character1P>(characterControl.firstPerson.char1P);

            // Check if this is first time update is called with this controlled entity
            var characterChanged = localPlayer.controlledEntity != controlledEntity;
            if (characterChanged)
            {
                controlledEntity = localPlayer.controlledEntity;
                characterControl.ClearCharacterHistory();
            }

            // Update character visibility
            var camProfile = forceThirdPerson ? CameraProfile.ThirdPerson : charPredictedState.cameraProfile;
            var thirdPerson = camProfile != CameraProfile.FirstPerson;
            foreach (var element in SystemAPI.GetBuffer<CharacterPresentationElement>(localPlayer.controlledEntity))
            {
                EntityManager.GetComponentObject<CharacterPresentationSetup>(element.presentation).SetVisible(thirdPerson);
            }
            foreach (var charPress in characterControl.firstPerson.presentations)
            {
                charPress.SetVisible(!thirdPerson);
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
                    var camLocalOffset = character1P.cameraTransform.position - character1P.transform.position;
                    var cameraRotationOffset = Quaternion.Inverse(character1P.transform.rotation)*character1P.cameraTransform.rotation;
                    var camWorldOffset = camLocalOffset/character1P.transform.localScale.x;
                    var camWorldPos = eyePos + camWorldOffset;
                    var charWorldPos = camWorldPos - camLocalOffset;

                    cameraSettings.position = camWorldPos;
                    cameraSettings.rotation = userCommand.command.lookRotation * cameraRotationOffset;

                    var char1PPresentation = EntityManager.GetComponentObject<CharacterPresentationSetup>(characterControl.firstPerson.char1P);
                    char1PPresentation.transform.position = charWorldPos;
                    char1PPresentation.transform.rotation = userCommand.command.lookRotation;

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
            if (LocalPlayerCharacterControl.ShowHistory.IntValue > 0)
            {
                characterControl.ShowCharacterHistory(charPredictedState);
            }
        }
    }

    bool forceThirdPerson;
    Entity controlledEntity;
}
