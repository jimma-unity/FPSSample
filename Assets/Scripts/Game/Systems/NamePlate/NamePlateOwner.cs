using System;
using UnityEngine;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Profiling;
using System.Collections.Generic;

[DisallowMultipleComponent]
public class NamePlateOwner : MonoBehaviour
{
	public NamePlate namePlatePrefab;		
	public Transform namePlateTransform;

	[NonSerialized] public bool visible = true;
	[NonSerialized] public FixedString64Bytes text;
	[NonSerialized] public int team;
	[NonSerialized] public float health;
	[NonSerialized] public NamePlate namePlate;
}

[DisableAutoCreation]
public partial class HandleNamePlateSpawn : InitializeComponentSystem<NamePlateOwner>
{
	public HandleNamePlateSpawn(GameWorld world) : base(world) {}

	protected override void Initialize(Entity entity, NamePlateOwner component)
	{
		component.namePlate = GameObject.Instantiate(component.namePlatePrefab);
	}
}

[DisableAutoCreation]
public partial class HandleNamePlateDespawn : BaseComponentSystem
{
	public HandleNamePlateDespawn(GameWorld world) : base(world) {}

	protected override void OnUpdate()
	{
		foreach (var componentC in
				SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<NamePlateOwner>>()
				    .WithAll<DespawningEntity>())
		{
			var component = componentC.Value;
			GameObject.Destroy(component.namePlate.gameObject);
			component.namePlate = null;
		}
	}
}


[DisableAutoCreation]
public partial class UpdateNamePlates : BaseComponentSystem
{
	public UpdateNamePlates(GameWorld world) : base(world) {}

	protected override void OnUpdate()
	{
		// Without a local player this is the default, which has no player state
		LocalPlayerData localPlayer = default;
		foreach (var localPlayerRO in SystemAPI.Query<RefRO<LocalPlayerData>>())
		{
			localPlayer = localPlayerRO.ValueRO;
			break;
		}

		if (!localPlayer.TryGetPlayerState(EntityManager, out var playerState))
			return;

		foreach (var (plateOwnerC, charPresentationC) in
				SystemAPI.Query<SystemAPI.ManagedAPI.UnityEngineComponent<NamePlateOwner>, SystemAPI.ManagedAPI.UnityEngineComponent<CharacterPresentationSetup>>())
		{
			var plateOwner = plateOwnerC.Value;
			if (plateOwner.namePlate == null)
			{
				GameDebug.LogError("namePlateOwner.namePlate == null");
				continue;
			}

			var root = plateOwner.namePlate.namePlateRoot.gameObject;

            if (IngameHUD.showHud.IntValue == 0)
            {
                SetActiveIfNeeded(root, false);
                continue;
            }

			if (!plateOwner.visible)
			{
				SetActiveIfNeeded(root, false);
				continue;
			}

			// Dont show our own
			var charPresentation = charPresentationC.Value;
			var character = charPresentation.character;
			if (character == playerState.controlledEntity)
			{
				SetActiveIfNeeded(root, false);
				continue;
			}

            // Dont show nameplate behinds
            var camera = Game.game.TopCamera();// Camera.allCameras[0];
			var platePosWorld = plateOwner.namePlateTransform.position;
			var screenPos = camera.WorldToScreenPoint(platePosWorld);
			if (screenPos.z < 0)	
			{
				SetActiveIfNeeded(root,false);
				continue;
			}
			
			// Test occlusion
			var rayStart = camera.ScreenToWorldPoint(new Vector3(screenPos.x,screenPos.y,0));
			var v = platePosWorld - rayStart;
			var distance = v.magnitude;
			const int defaultLayerMask = 1 << 0;
			var occluded = Physics.Raycast(rayStart, v.normalized, distance, defaultLayerMask);
			
			var friendly = plateOwner.team == playerState.teamIndex;
            var color = friendly ? Game.game.gameColors[(int)Game.GameColor.Friend] : Game.game.gameColors[(int)Game.GameColor.Enemy];

			var showPlate = friendly || !occluded;

			// Update plate
			if (!showPlate)
			{
				SetActiveIfNeeded(root,false);
				continue;
			}
				
			plateOwner.namePlate.namePlateRoot.transform.position = screenPos;

			// Update icon
			var showIcon = friendly;
			SetActiveIfNeeded(plateOwner.namePlate.icon.gameObject,showIcon);
			if (showIcon)
			{
				plateOwner.namePlate.icon.color = color;
			}

			// Update name text
			var inNameTextDist = distance <= plateOwner.namePlate.maxNameDistance;
			var showNameText = !occluded && inNameTextDist;
			SetActiveIfNeeded(plateOwner.namePlate.nameText.gameObject,showNameText);
			if (showNameText)
			{
				plateOwner.namePlate.nameText.Set(plateOwner.text);
				plateOwner.namePlate.nameText.color = color;
			}
			
			SetActiveIfNeeded(root,true);
		}
    }

	// Set settings active on UI Text creates garbage we check for whether active state has changed 
	void SetActiveIfNeeded(GameObject go, bool active)
	{
		if (go.activeSelf != active)
		{
			go.SetActive(active);
		}
	}
}