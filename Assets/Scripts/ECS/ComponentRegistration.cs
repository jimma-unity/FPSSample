using Unity.Entities;

// JAPA ¯\_(ツ)_/¯ - No idea why this was necessary before but now needs to be commented. To investigate.
//[assembly: RegisterGenericComponentType(typeof(InitializeComponentGroupSystem<Character, HandleCharacterSpawn.Initialized>))]
//[assembly: RegisterGenericComponentType(typeof(InitializeComponentSystem<AnimStateController>))]
[assembly: RegisterGenericComponentType(typeof(InitializeComponentSystem<AnimStateController>.SystemState))]
[assembly: RegisterGenericComponentType(typeof(InitializeComponentSystem<RagdollOwner>.SystemState))]

// JAPA ¯\_(ツ)_/¯ - These would ideally ultimately be removed (or at least partially) as it indicates
// we are accessing types from ECS code that we ideally should not.

// ManagedRef<T> for MonoBehaviours migrated off managed components (see ECS/ManagedRef.cs)
[assembly: RegisterGenericComponentType(typeof(ManagedRef<CharacterPresentationSetup>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<ClientProjectile>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<DestructibleProp>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<DestructiblePropPresentation>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<Fan>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<GrenadeClient>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<HitCollisionHistory>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<Mover>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<PlayerCamera>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<ReplicatedEntity>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<RobotWeaponA>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<Spin>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<TerraformerWeaponA>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<TranslateScale>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<Twist>))]

// Packages
[assembly: RegisterGenericComponentType(typeof(HDDynamicResolution))]

// Engine
[assembly: RegisterUnityEngineComponentType(typeof(UnityEngine.Animator))]
[assembly: RegisterUnityEngineComponentType(typeof(UnityEngine.AudioListener))]
[assembly: RegisterUnityEngineComponentType(typeof(UnityEngine.AudioReverbFilter))]
[assembly: RegisterUnityEngineComponentType(typeof(UnityEngine.Camera))]
[assembly: RegisterUnityEngineComponentType(typeof(UnityEngine.Canvas))]
[assembly: RegisterUnityEngineComponentType(typeof(UnityEngine.MeshFilter))]
[assembly: RegisterUnityEngineComponentType(typeof(UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData))]
[assembly: RegisterUnityEngineComponentType(typeof(UnityEngine.RectTransform))]
[assembly: RegisterUnityEngineComponentType(typeof(UnityEngine.UI.CanvasScaler))]
[assembly: RegisterUnityEngineComponentType(typeof(UnityEngine.UI.GraphicRaycaster))]
