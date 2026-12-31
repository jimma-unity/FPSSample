using Unity.Entities;
using UnityEngine;

// On the entity of the local player. UpdatePlayerCameras applies it to the PlayerCamera
public struct PlayerCameraSettings : IComponentData
{        
    public bool isEnabled;         
    public Vector3 position;
    public Quaternion rotation;
    public float fieldOfView;
}
