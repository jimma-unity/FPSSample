using System;
using UnityEngine;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Profiling;
using System.Collections.Generic;

public struct NamePlateData : IComponentData
{
	public UnityObjectRef<NamePlate> namePlatePrefab;
	public UnityObjectRef<Transform> namePlateTransform;
	public UnityObjectRef<NamePlate> namePlate;
	public bool visible;
	public FixedString64Bytes text;
	public int team;
}

[DisallowMultipleComponent]
public class NamePlateOwner : MonoBehaviour, IEntitySetup
{
	public NamePlate namePlatePrefab;		
	public Transform namePlateTransform;

	public void SetupEntity(EntityManager entityManager, Entity entity)
	{
		entityManager.AddComponentData(entity, new NamePlateData
		{
			namePlatePrefab = namePlatePrefab,
			namePlateTransform = namePlateTransform,
			visible = true,
		});
	}
}

[DisableAutoCreation]
public partial class HandleNamePlateSpawn : InitializeComponentDataSystem<NamePlateData, HandleNamePlateSpawn.Initialized>
{
	public struct Initialized : IComponentData {}

	public HandleNamePlateSpawn(GameWorld world) : base(world) {}

	protected override void Initialize(Entity entity, NamePlateData component)
	{
		component.namePlate = GameObject.Instantiate(component.namePlatePrefab.Value);
		EntityManager.SetComponentData(entity, component);
	}
}

[DisableAutoCreation]
public partial class HandleNamePlateDespawn : BaseComponentSystem
{
	public HandleNamePlateDespawn(GameWorld world) : base(world) {}

	protected override void OnUpdate()
	{
		foreach (var plateOwnerRW in
				SystemAPI.Query<RefRW<NamePlateData>>()
				    .WithAll<DespawningEntity>())
		{
			GameObject.Destroy(plateOwnerRW.ValueRO.namePlate.Value.gameObject);
			plateOwnerRW.ValueRW.namePlate = default;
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

		foreach (var (plateOwnerRO, charPresentationRO) in
				SystemAPI.Query<RefRO<NamePlateData>, RefRO<CharacterPresentationData>>())
		{
			var plateOwner = plateOwnerRO.ValueRO;
			var namePlate = plateOwner.namePlate.Value;
			if (namePlate == null)
			{
				GameDebug.LogError("namePlateOwner.namePlate == null");
				continue;
			}

			var root = namePlate.namePlateRoot.gameObject;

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
			var charPresentation = charPresentationRO.ValueRO;
			var character = charPresentation.character;
			if (character == playerState.controlledEntity)
			{
				SetActiveIfNeeded(root, false);
				continue;
			}

            // Dont show nameplate behinds
            var camera = Game.game.TopCamera();// Camera.allCameras[0];
			var platePosWorld = plateOwner.namePlateTransform.Value.position;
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
				
			namePlate.namePlateRoot.transform.position = screenPos;

			// Update icon
			var showIcon = friendly;
			SetActiveIfNeeded(namePlate.icon.gameObject,showIcon);
			if (showIcon)
			{
				namePlate.icon.color = color;
			}

			// Update name text
			var inNameTextDist = distance <= namePlate.maxNameDistance;
			var showNameText = !occluded && inNameTextDist;
			SetActiveIfNeeded(namePlate.nameText.gameObject,showNameText);
			if (showNameText)
			{
				namePlate.nameText.Set(plateOwner.text);
				namePlate.nameText.color = color;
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