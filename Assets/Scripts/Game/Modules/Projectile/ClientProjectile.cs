using System;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.VFX;

// The state of one flight. Client projectiles are pooled: activating one creates a new entity, so this starts empty each time
public struct ClientProjectileData : IComponentData
{
    public Entity projectile;
    public bool impacted;
    public float roll;
    public float3 startOffset;
    public float offsetScale;

    public void SetMuzzlePosition(in ProjectileData projectileData, float3 muzzlePos)
    {
        var dir = Vector3.Normalize(projectileData.endPos - projectileData.startPos);
        var deltaPos = muzzlePos - projectileData.startPos;
        var invQ = Quaternion.Inverse(Quaternion.LookRotation(dir));

        startOffset = invQ * deltaPos;
        offsetScale = 1;
    }
}

[ClientOnlyComponent]
public class ClientProjectile : MonoBehaviour, IEntitySetup
{
    // Settings
    public GameObject shellRoot;
    public GameObject trailRoot;
    public SoundDef thrustSound;
    public float rotationSpeed = 500;
    public float offsetScaleDuration = 0.5f;
    public SoundSystem.SoundHandle m_ThrustSoundHandle;
    public SpatialEffectTypeDefinition impactEffect;
    
    // Belongs to the pooled object, so it's kept between flights
    public bool IsVisible { get { return m_isVisible == 1; } }
    [NonSerialized] public int poolIndex;
    [NonSerialized] public int bufferIndex;

    public void SetupEntity(EntityManager entityManager, Entity entity)
    {
        entityManager.AddComponentData(entity, new ClientProjectileData());
    }
    
    public void SetVisible(bool isVisible)
    {
        var newVal = isVisible ? 1 : 0;
        if (m_isVisible != -1 && newVal == m_isVisible)
            return;
        m_isVisible = newVal;
        
        if(shellRoot != null)
            shellRoot.SetActive(isVisible);

        if(trailRoot != null)
        {
            if (isVisible)
                StartAllEffects(trailRoot);
            else
                StopAllEffects(trailRoot);
        }

        if (thrustSound && isVisible)
        {
            m_ThrustSoundHandle = Game.SoundSystem.Play(thrustSound, gameObject.transform);
        }
        else if (m_ThrustSoundHandle.IsValid() && !isVisible)
        {
            Game.SoundSystem.Stop(m_ThrustSoundHandle);
        }

        var lights = GetComponentsInChildren<Light>();
        foreach (var light in lights)
            light.enabled = isVisible;
    }

    void StopAllEffects(GameObject root)
    {
        VisualEffect[] effects = root.GetComponentsInChildren<VisualEffect>();
        for (int i = 0; i < effects.Length; i++)
        {
            effects[i].Stop();
        }

        Light[] lights = root.GetComponentsInChildren<Light>();
        foreach (var light in lights)
            light.enabled = false;
    }

    void StartAllEffects(GameObject root)
    {
        //        Game.Log("StartAllEffects:" + root.name);

        if (root == null)
            return;

        VisualEffect[] effects = root.GetComponentsInChildren<VisualEffect>();
        for (int i = 0; i < effects.Length; i++)
        {
            effects[i].Play();
        }
    }

    int m_isVisible = -1;
}
