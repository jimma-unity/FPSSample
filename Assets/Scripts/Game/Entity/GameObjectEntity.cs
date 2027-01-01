using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;
using Unity.Collections;

//using UnityComponent = UnityEngine.Component;

namespace Unity.Entities
{
    [DisallowMultipleComponent]
    [ExecuteAlways]
    [AddComponentMenu("")]
    public class GameObjectEntity : MonoBehaviour
    {
        public World World
        {
            get
            {
                if (enabled && gameObject.activeInHierarchy)
                    ReInitializeEntityManagerAndEntityIfNecessary();
                return m_World;
            }
        }

        private World m_World;

        public EntityManager EntityManager
        {
            get
            {
                World w = World;
                if (w != null && w.IsCreated) return w.EntityManager;
                else return default;
            }
        }

        public Entity Entity
        {
            get
            {
                if (enabled && gameObject.activeInHierarchy)
                    ReInitializeEntityManagerAndEntityIfNecessary();
                return m_Entity;
            }
        }
        Entity m_Entity;

        // Creates the entity again if it was destroyed while the GameObject stayed (see GameWorld.CleanECSWorld)
        public void EnsureEntity()
        {
            if (enabled && gameObject.activeInHierarchy && m_World != null && (!m_World.IsCreated || !m_World.EntityManager.Exists(m_Entity)))
                Initialize();
        }

        void ReInitializeEntityManagerAndEntityIfNecessary()
        {
            // in case e.g., on a prefab that was open for edit when domain was unloaded
            // existing EntityManager lost all its data, so simply create a new one
            if (m_World != null && !m_World.IsCreated && !m_Entity.Equals(default))
                Initialize();
        }

        static List<Component> s_ComponentsCache = new List<Component>();

        // TODO: Very wrong error messages when creating entity with empty ComponentType array?
        public static Entity AddToEntityManager(EntityManager entityManager, GameObject gameObject)
        {
            var entity = CreateGameObjectEntity(entityManager, gameObject, s_ComponentsCache);
            s_ComponentsCache.Clear();
            return entity;
        }

        void Initialize()
        {
            DefaultWorldInitialization.DefaultLazyEditModeInitialize();
            if (World.DefaultGameObjectInjectionWorld != null)
            {
                m_World = World.DefaultGameObjectInjectionWorld;
                m_Entity = AddToEntityManager(m_World.EntityManager, gameObject);
            }
        }

        protected virtual void OnEnable()
        {
            Initialize();
        }

        protected virtual void OnDisable()
        {
            if (m_World != null && m_World.IsCreated)
            {
                var em = m_World.EntityManager;
                if (em.Exists(Entity))
                    em.DestroyEntity(Entity);
            }

            m_World = null;
            m_Entity = Entity.Null;
        }

        // Components with a binding in ManagedRefTypes are attached to the entity as ManagedRef<T>. Scripts that
        // implement IEntitySetup add their own data. Other components are not visible to ECS
        static Entity CreateGameObjectEntity(EntityManager entityManager, GameObject gameObject, List<Component> components)
        {
            GetEnabledComponents(gameObject, components);

            var componentTypes = new NativeList<ComponentType>(components.Count, Allocator.Temp);
            foreach (var component in components)
            {
                if (ManagedRefTypes.TryGet(component.GetType(), out var binding))
                    componentTypes.Add(binding.ComponentType);
            }

            var entity = entityManager.CreateEntity(entityManager.CreateArchetype(componentTypes.AsArray()));
            componentTypes.Dispose();

            foreach (var component in components)
            {
                if (ManagedRefTypes.TryGet(component.GetType(), out var binding))
                    binding.Set(entityManager, entity, component);
            }

            // After the loop above, so that all other components are in place
            foreach (var component in components)
            {
                if (component is IEntitySetup setup)
                    setup.SetupEntity(entityManager, entity);
            }

            return entity;
        }

        // Leaves out disabled scripts, and all but the first component of each type
        static void GetEnabledComponents(GameObject gameObject, List<Component> components)
        {
            gameObject.GetComponents(components);

            var count = 0;
            for (var i = 0; i < components.Count; i++)
            {
                var component = components[i];
                if (component == null)
                {
                    Debug.LogWarning($"The referenced script is missing on {gameObject.name}", gameObject);
                    continue;
                }

                if (component is GameObjectEntity || component is Behaviour { enabled: false })
                    continue;

                var isFirst = true;
                for (var j = 0; j < count; j++)
                    isFirst &= components[j].GetType() != component.GetType();

                if (isFirst)
                    components[count++] = component;
            }

            components.RemoveRange(count, components.Count - count);
        }
    }
}
