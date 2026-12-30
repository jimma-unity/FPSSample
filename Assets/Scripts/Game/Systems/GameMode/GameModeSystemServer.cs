using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using Unity.Entities;
using UnityEngine.Profiling;

public interface IGameMode
{
    void Initialize(GameWorld world, GameModeSystemServer gameModeSystemServer);
    void Shutdown();

    void Restart();
    void Update();

    // Players are entities with PlayerStateData. Killer is Entity.Null if it wasn't a player
    void OnPlayerJoin(Entity player);
    void OnPlayerRespawn(Entity player, ref Vector3 position, ref Quaternion rotation);
    void OnPlayerKilled(Entity victim, Entity killer);
}

public class NullGameMode : IGameMode
{
    public void Initialize(GameWorld world, GameModeSystemServer gameModeSystemServer) { }
    public void OnPlayerJoin(Entity teamMember) { }
    public void OnPlayerKilled(Entity victim, Entity killer) { }
    public void OnPlayerRespawn(Entity player, ref Vector3 position, ref Quaternion rotation) { }
    public void Restart() { }
    public void Shutdown() { }
    public void Update() { }
}

public class Team
{
    public string name;
    public int score;
}

[DisableAutoCreation]
public partial class GameModeSystemServer : BaseComponentSystem
{
    [ConfigVar(Name = "game.respawndelay", DefaultValue = "10", Description = "Time from death to respawning")]
    public static ConfigVar respawnDelay;
    [ConfigVar(Name = "game.modename", DefaultValue = "assault", Description = "Which gamemode to use")]
    public static ConfigVar modeName;

    public EntityQuery playersComponentGroup;
    EntityQuery m_SpawnPointComponentGroup;
    EntityQuery m_BakedSpawnPointGroup;
    EntityQuery m_PlayersComponentGroup;

    public readonly ChatSystemServer chatSystem;
    public List<Team> teams = new List<Team>();
    public List<TeamBase> teamBases = new List<TeamBase>();

    public GameModeSystemServer(GameWorld world, ChatSystemServer chatSystem, BundledResourceManager resourceSystem) : base(world)
    {
        m_World = world;
        m_ResourceSystem = resourceSystem;
        this.chatSystem = chatSystem;
        m_CurrentGameModeName = "";

        // TODO (petera) Get rid of need for loading these 'settings' and the use of them below.
        // We need a way to spawn a 'naked' replicated entity, i.e. one that is not created from a prefab.
        m_Settings = Resources.Load<GameModeSystemSettings>("GameModeSystemSettings");

        // Create game mode state
        m_GameModeEntity = resourceSystem.CreateEntity(m_Settings.gameModeFactory);
    }

    public void Restart()
    {
        GameDebug.Log("Restarting gamdemode");
        // Team bases are plain scene objects, not entities: their BoxCollider is PhysX level geometry
        // that blocks the enemy team, so they must stay GameObjects
        teamBases.Clear();
        foreach (var teamBase in UnityEngine.Object.FindObjectsByType<TeamBase>(FindObjectsSortMode.None))
        {
            if (teamBase.isActiveAndEnabled)
                teamBases.Add(teamBase);
        }

        for (int i = 0, c = teams.Count; i < c; ++i)
        {
            teams[i].score = -1;
        }

        var players = playersComponentGroup.ToEntityArray(Allocator.Temp);
        for (int i = 0, c = players.Length; i < c; ++i)
        {
            ref var player = ref GetComponentRef<PlayerStateData>(players[i]);
            player.score = 0;
            player.displayGameScore = true;
            player.goalCompletion = -1.0f;
            player.playerAction = PlayerAction.None;
        }

        m_EnableRespawning = true;

        m_GameMode.Restart();

        chatSystem.ResetChatTime();
    }


    public void Shutdown()
    {
        m_GameMode.Shutdown();

        Resources.UnloadAsset(m_Settings);

        m_World.RequestDespawn(m_GameModeEntity);
    }

    protected override void OnCreate()
    {
        base.OnCreate();
        playersComponentGroup = GetEntityQuery(typeof(PlayerStateData));
        m_SpawnPointComponentGroup = GetEntityQuery(typeof(SpawnPoint));
        m_BakedSpawnPointGroup = GetEntityQuery(ComponentType.ReadOnly<SpawnPointData>());
        m_PlayersComponentGroup = GetEntityQuery(typeof(PlayerStateData), typeof(PlayerCharacterControl));
    }

    new public EntityQuery GetEntityQuery(params ComponentType[] componentTypes)
    {
        return base.GetEntityQuery(componentTypes);
    }

    // Direct access to the data of an entity. Don't use the reference after a structural change (creating or destroying
    // entities, adding or removing components), as that can move the data
    public ref T GetComponentRef<T>(Entity entity) where T : unmanaged, IComponentData
    {
        return ref GetComponentLookup<T>().GetRefRW(entity).ValueRW;
    }

    float m_TimerStart;
    ConfigVar m_TimerLength;
    public void StartGameTimer(ConfigVar seconds, string message)
    {
        m_TimerStart = (float)SystemAPI.Time.ElapsedTime;
        m_TimerLength = seconds;

        var state = gameModeState;
        state.gameTimerMessage = message;
        gameModeState = state;
    }

    public int GetGameTimer()
    {
        return Mathf.Max(0, Mathf.FloorToInt(m_TimerStart + m_TimerLength.FloatValue - (float)SystemAPI.Time.ElapsedTime));
    }

    public void SetRespawnEnabled(bool enable)
    {
        m_EnableRespawning = enable;
    }

    char[] _msgBuf = new char[256];
    protected override void OnUpdate()
    {
        // Handle change of game mode
        if (m_CurrentGameModeName != modeName.Value)
        {
            m_CurrentGameModeName = modeName.Value;

            switch (m_CurrentGameModeName)
            {
                case "deathmatch":
                    m_GameMode = new GameModeDeathmatch();
                    break;
                case "assault":
                    m_GameMode = new GameModeAssault();
                    break;
                default:
                    m_GameMode = new NullGameMode();
                    break;
            }
            m_GameMode.Initialize(m_World, this);
            GameDebug.Log("New gamemode : '" + m_GameMode.GetType().ToString() + "'");
            Restart();
            return;
        }

        // Handle joining players
        var playerEntities = m_PlayersComponentGroup.ToEntityArray(Allocator.Temp);
        for (int i = 0, c = playerEntities.Length; i < c; ++i)
        {
            ref var player = ref GetComponentRef<PlayerStateData>(playerEntities[i]);
            if (!player.gameModeSystemInitialized)
            {
                player.score = 0;
                player.displayGameScore = true;
                player.goalCompletion = -1.0f;
                m_GameMode.OnPlayerJoin(playerEntities[i]);
                player.gameModeSystemInitialized = true;
            }
        }

        m_GameMode.Update();

        // General rules
        var state = gameModeState;
        state.gameTimerSeconds = GetGameTimer();
        gameModeState = state;

        var ecb = new EntityCommandBuffer(Allocator.TempJob);
        for (int i = 0, c = playerEntities.Length; i < c; ++i)
        {
            var playerEntity = playerEntities[i];
            ref var player = ref GetComponentRef<PlayerStateData>(playerEntity);
            var controlledEntity = player.controlledEntity;

            
            player.playerAction = player.enableCharacterSwitch ? PlayerAction.ChangeCharacter : PlayerAction.None;

            ref var charControl = ref GetComponentRef<PlayerCharacterControl>(playerEntity);

            // Spawn contolled entity (character) any missing
            if (controlledEntity == Entity.Null)
            {
                var position = new Vector3(0.0f, 0.2f, 0.0f);
                var rotation = Quaternion.identity;
                GetRandomSpawnTransform(player.teamIndex, ref position, ref rotation);
                
                m_GameMode.OnPlayerRespawn(playerEntity, ref position, ref rotation);

                if (charControl.characterType == -1)
                {
                    charControl.characterType = Game.characterType.IntValue;
                    if (Game.allowCharChange.IntValue == 1)
                    {
                        charControl.characterType = player.teamIndex;
                    }
                }

                if (charControl.characterType == 1000)
                    SpectatorCamSpawnRequest.Create(ecb, position, rotation, playerEntity);
                else
                    CharacterSpawnRequest.Create(ecb, charControl.characterType, position, rotation, playerEntity);

                continue;
            }

            // Has new new entity been requested
            if (charControl.requestedCharacterType != -1)
            {
                if (charControl.requestedCharacterType != charControl.characterType)
                {
                    charControl.characterType = charControl.requestedCharacterType;
                    if (player.controlledEntity != Entity.Null)
                    {

                        // Despawn current controlled entity. New entity will be created later
                        if (EntityManager.HasComponent<Character>(controlledEntity))
                        {
                            var predictedState = EntityManager.GetComponentData<CharacterPredictedData>(controlledEntity);
                            var rotation = predictedState.velocity.magnitude > 0.01f ? Quaternion.LookRotation(predictedState.velocity.normalized) : Quaternion.identity;

                            CharacterDespawnRequest.Create(ecb, controlledEntity);
                            if (charControl.characterType == 1000)
                                SpectatorCamSpawnRequest.Create(ecb, predictedState.position, rotation, playerEntity);
                            else
                                CharacterSpawnRequest.Create(ecb, charControl.characterType, predictedState.position, rotation, playerEntity);
                        }
                        else
                            SpectatorCam.RequestDespawn(m_World, ecb, controlledEntity);
                        player.controlledEntity = Entity.Null;
                    }
                }
                charControl.requestedCharacterType = -1;
                continue;
            }

            if (EntityManager.HasComponent<HealthStateData>(controlledEntity))
            {
                // Is character dead ?
                var healthState = EntityManager.GetComponentData<HealthStateData>(controlledEntity);
                if (healthState.health == 0)
                {
                    // Send kill msg
                    if (healthState.deathTick == m_World.worldTime.tick)
                    {
                        var killerEntity = healthState.killedBy;
                        var killerPlayerEntity = FindPlayerControlling(playerEntities, killerEntity);
                        if (killerPlayerEntity != Entity.Null)
                        {
                            ref readonly var killerPlayer = ref GetComponentRef<PlayerStateData>(killerPlayerEntity);
                            var format = s_KillMessages[Random.Range(0, s_KillMessages.Length)];
                            var l = StringFormatter.Write(ref _msgBuf, 0, format, killerPlayer.playerName, player.playerName, m_TeamColors[killerPlayer.teamIndex], m_TeamColors[player.teamIndex]);
                            chatSystem.SendChatAnnouncement(new CharBufView(_msgBuf, l));
                        }
                        else
                        {
                            var format = s_SuicideMessages[Random.Range(0, s_SuicideMessages.Length)];
                            var l = StringFormatter.Write(ref _msgBuf, 0, format, player.playerName, m_TeamColors[player.teamIndex]);
                            chatSystem.SendChatAnnouncement(new CharBufView(_msgBuf, l));
                        }
                        m_GameMode.OnPlayerKilled(playerEntity, killerPlayerEntity);
                    }

                    // Respawn dead players except if in ended mode
                    if (m_EnableRespawning && (m_World.worldTime.tick - healthState.deathTick) *
                        m_World.worldTime.tickInterval > respawnDelay.IntValue)
                    {
                        // Despawn current controlled entity. New entity will be created later
                        if (EntityManager.HasComponent<Character>(controlledEntity))
                            CharacterDespawnRequest.Create(ecb, controlledEntity);
                        player.controlledEntity = Entity.Null;
                    }
                }
            }
        }

        ecb.Playback(EntityManager);
        ecb.Dispose();
    }

    internal void RequestNextChar(Entity playerEntity)
    {
        ref readonly var player = ref GetComponentRef<PlayerStateData>(playerEntity);
        if (!player.enableCharacterSwitch)
            return;

        var heroTypeRegistry = m_ResourceSystem.GetResourceRegistry<HeroTypeRegistry>();
        ref var c = ref GetComponentRef<PlayerCharacterControl>(playerEntity);
        c.requestedCharacterType = (c.characterType + 1) % heroTypeRegistry.entries.Count;

        chatSystem.SendChatMessage(player.playerId, "Switched to: " + heroTypeRegistry.entries[c.requestedCharacterType].name);
    }

    public void CreateTeam(string name)
    {
        var team = new Team();
        team.name = name;
        teams.Add(team);

        // Update clients
        var idx = teams.Count - 1;
        var state = gameModeState;
        if (idx == 0) state.teamName0 = name;
        if (idx == 1) state.teamName1 = name;
        gameModeState = state;
    }

    // Push scores to the game mode state that is synchronized to clients
    public void UpdateTeamScores()
    {
        var state = gameModeState;
        state.teamScore0 = teams[0].score;
        state.teamScore1 = teams[1].score;
        gameModeState = state;
    }

    // Assign to team with fewest members
    public void AssignTeam(Entity playerEntity)
    {
        // Count team sizes
        var players = playersComponentGroup.ToComponentDataArray<PlayerStateData>(Allocator.Temp);
        int[] teamCount = new int[teams.Count];
        for (int i = 0, c = players.Length; i < c; ++i)
        {
            var idx = players[i].teamIndex;
            if (idx < teamCount.Length)
                teamCount[idx]++;
        }

        // Pick smallest
        int joinIndex = -1;
        int smallestTeamSize = 1000;
        for (int i = 0, c = teams.Count; i < c; i++)
        {
            if (teamCount[i] < smallestTeamSize)
            {
                smallestTeamSize = teamCount[i];
                joinIndex = i;
            }
        }

        // Join 
        ref var player = ref GetComponentRef<PlayerStateData>(playerEntity);
        player.teamIndex = joinIndex < 0 ? 0 : joinIndex;
        GameDebug.Log("Assigned team " + joinIndex + " to player " + player.playerId);
    }

    Entity FindPlayerControlling(NativeArray<Entity> players, Entity entity)
    {
        if (entity == Entity.Null)
            return Entity.Null;

        for (int i = 0, c = players.Length; i < c; ++i)
        {
            if (GetComponentRef<PlayerStateData>(players[i]).controlledEntity == entity)
                return players[i];
        }
        return Entity.Null;
    }

    public bool GetRandomSpawnTransform(int teamIndex, ref Vector3 pos, ref Quaternion rot)
    {
        // Make list of spawnpoints for team 
        var teamSpawns = new List<Pose>();
        var spawnPoints = m_SpawnPointComponentGroup.ToComponentArray<SpawnPoint>();
        for (var i = 0; i < spawnPoints.Length; i++)
        {
            var spawnPoint = spawnPoints[i];
            if (spawnPoint.teamIndex == teamIndex)
                teamSpawns.Add(new Pose(spawnPoint.transform.position, spawnPoint.transform.rotation));
        }

        // Levels that have been moved to a SubScene have baked spawnpoints instead
        using (var bakedSpawnPoints = m_BakedSpawnPointGroup.ToComponentDataArray<SpawnPointData>(Allocator.Temp))
        {
            foreach (var spawnPoint in bakedSpawnPoints)
            {
                if (spawnPoint.teamIndex == teamIndex)
                    teamSpawns.Add(new Pose(spawnPoint.position, spawnPoint.rotation));
            }
        }

        if (teamSpawns.Count == 0)
            return false;

        var index = (m_prevTeamSpawnPointIndex[teamIndex] + 1) % teamSpawns.Count;
        m_prevTeamSpawnPointIndex[teamIndex] = index;
        pos = teamSpawns[index].position;
        rot = teamSpawns[index].rotation;

        GameDebug.Log("spawning team " + teamIndex + " at " + pos);

        return true;
    }

    static string[] s_KillMessages = new string[]
    {
        "<color={2}>{0}</color> killed <color={3}>{1}</color>",
        "<color={2}>{0}</color> terminated <color={3}>{1}</color>",
        "<color={2}>{0}</color> ended <color={3}>{1}</color>",
        "<color={2}>{0}</color> owned <color={3}>{1}</color>",
    };

    static string[] s_SuicideMessages = new string[]
    {
        "<color={1}>{0}</color> rebooted",
        "<color={1}>{0}</color> gave up",
        "<color={1}>{0}</color> slipped and accidently killed himself",
        "<color={1}>{0}</color> wanted to give the enemy team an edge",
    };

    static string[] m_TeamColors = new string[]
    {
        "#1EA00000", //"#FF19E3FF",
        "#1EA00001", //"#00FFEAFF",
    };

    GameModeData gameModeState
    {
        get { return m_World.GetEntityManager().GetComponentData<GameModeData>(m_GameModeEntity); }
        set { m_World.GetEntityManager().SetComponentData(m_GameModeEntity, value); }
    }

    readonly Entity m_GameModeEntity;
    readonly GameWorld m_World;
    readonly BundledResourceManager m_ResourceSystem;
    readonly GameModeSystemSettings m_Settings;
    int[] m_prevTeamSpawnPointIndex = new int[2];
    IGameMode m_GameMode;
    bool m_EnableRespawning = true;
    string m_CurrentGameModeName;
}
