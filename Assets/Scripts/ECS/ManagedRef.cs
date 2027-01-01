using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

// Unmanaged reference from an entity to a Unity object (typically a MonoBehaviour on the entity's GameObject).
// Replaces managed components (AddComponentObject / GetComponentObject), which Entities deprecates.
// The reference is an object id, looked up on access (main thread only). Ids are only valid within a session,
// so never replicate or persist them.
public struct ManagedRef<T> : IComponentData where T : UnityEngine.Object
{
    public UnityObjectRef<T> Value;
}

// Component types that GameObjectEntity exposes to ECS as ManagedRef<T>. Types that are not listed stay invisible to ECS.
// Every entry also needs [assembly: RegisterGenericComponentType(typeof(ManagedRef<T>))] in ComponentRegistration.cs.
public static class ManagedRefTypes
{
    public abstract class Binding
    {
        public abstract ComponentType ComponentType { get; }
        public abstract void Set(EntityManager entityManager, Entity entity, Component component);
    }

    sealed class Binding<T> : Binding where T : Component
    {
        public override ComponentType ComponentType => ComponentType.ReadWrite<ManagedRef<T>>();

        public override void Set(EntityManager entityManager, Entity entity, Component component)
        {
            entityManager.SetComponentData(entity, new ManagedRef<T> { Value = (T)component });
        }
    }

    // Built once and never modified, so it carries no state between Play sessions
    static readonly Dictionary<Type, Binding> s_Bindings = new Dictionary<Type, Binding>
    {
        { typeof(Animator), new Binding<Animator>() },
        { typeof(AnimStateController), new Binding<AnimStateController>() },
        { typeof(CharacterPresentationSetup), new Binding<CharacterPresentationSetup>() },
        { typeof(ClientProjectile), new Binding<ClientProjectile>() },
        { typeof(DestructibleProp), new Binding<DestructibleProp>() },
        { typeof(DestructiblePropPresentation), new Binding<DestructiblePropPresentation>() },
        { typeof(Fan), new Binding<Fan>() },
        { typeof(GrenadeClient), new Binding<GrenadeClient>() },
        { typeof(HitCollisionHistory), new Binding<HitCollisionHistory>() },
        { typeof(Mover), new Binding<Mover>() },
        { typeof(PlayerCamera), new Binding<PlayerCamera>() },
        { typeof(ReplicatedEntity), new Binding<ReplicatedEntity>() },
        { typeof(RobotWeaponA), new Binding<RobotWeaponA>() },
        { typeof(Skeleton), new Binding<Skeleton>() },
        { typeof(Spin), new Binding<Spin>() },
        { typeof(TerraformerWeaponA), new Binding<TerraformerWeaponA>() },
        { typeof(TranslateScale), new Binding<TranslateScale>() },
        { typeof(Twist), new Binding<Twist>() },
    };

    public static bool TryGet(Type componentType, out Binding binding)
    {
        return s_Bindings.TryGetValue(componentType, out binding);
    }

    // The component type that entities carry for T: ManagedRef<T> for a Unity component, T itself for a plain component
    public static ComponentType GetComponentType<T>()
    {
        if (TryGet(typeof(T), out var binding))
            return binding.ComponentType;

        // Entities never have it, so a query would silently find nothing
        if (typeof(UnityEngine.Object).IsAssignableFrom(typeof(T)))
            throw new ArgumentException(typeof(T).Name + " has no binding in ManagedRefTypes");

        return ComponentType.ReadWrite<T>();
    }
}
