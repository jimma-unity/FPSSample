using Unity.Entities;

// JAPA ¯\_(ツ)_/¯ - These would ideally ultimately be removed (or at least partially) as it indicates
// we are accessing types from ECS code that we ideally should not.

// ManagedRef<T> for MonoBehaviours migrated off managed components (see ECS/ManagedRef.cs)
[assembly: RegisterGenericComponentType(typeof(ManagedRef<UnityEngine.Animator>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<AnimStateController>))]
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
[assembly: RegisterGenericComponentType(typeof(ManagedRef<Skeleton>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<Spin>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<TerraformerWeaponA>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<TranslateScale>))]
[assembly: RegisterGenericComponentType(typeof(ManagedRef<Twist>))]
