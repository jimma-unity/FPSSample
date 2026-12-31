using Unity.Collections;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Entities;
using System;

public class GameModeAssault : IGameMode
{
    static readonly int s_AttackTeam = 0;
    static readonly int s_DefendTeam = 1;

    [ConfigVar(Name = "game.assault.minplayers", DefaultValue = "2", Description = "Minimum players before match starts")]
    public static ConfigVar minPlayers;
    [ConfigVar(Name = "game.assault.roundlength", DefaultValue = "420", Description = "Round length (seconds)")]
    public static ConfigVar roundLength;
    [ConfigVar(Name = "game.assault.prematchtime", DefaultValue = "10", Description = "Time before match starts")]
    public static ConfigVar preMatchTime;
    [ConfigVar(Name = "game.assault.postmatchtime", DefaultValue = "10", Description = "Time after match ends before new will begin")]
    public static ConfigVar postMatchTime;

    EntityQuery m_PlayersGroup;
    EntityQuery m_CapturePointGroup;

    public void Initialize(GameWorld world, GameModeSystemServer gameModeSystemServer)
    {
        m_World = world;
        m_GameModeSystemServer = gameModeSystemServer;

        m_PlayersGroup = m_GameModeSystemServer.GetEntityQuery(typeof(PlayerStateData));
        m_CapturePointGroup = m_GameModeSystemServer.GetEntityQuery(typeof(CapturePointData));

        // Create teams
        m_GameModeSystemServer.CreateTeam("Attackers");
        m_GameModeSystemServer.CreateTeam("Defenders");

        Console.Write("Assault game mode initialized");
    }

    public void Restart()
    {
        GameDebug.Log("Restarting gamemode...");
        var captures = m_CapturePointGroup.ToEntityArray(Allocator.Temp);
        for (var i = 0; i < captures.Length; i++)
        {
            ref var c = ref GetCapturePoint(captures[i]);
            GameDebug.Log("Capture " + c.objectiveName + " reset");
            c.status = CapturePoint.Status.Locked;
            c.captured = 0;
        }
        m_Phase = Phase.PreGame;
        m_GameModeSystemServer.StartGameTimer(preMatchTime, "PreMatch");
        m_ActiveCapturePoint = Entity.Null;
        SelectNextCapturePoint();
    }

    ref CapturePointData GetCapturePoint(Entity capturePoint)
    {
        return ref m_GameModeSystemServer.GetComponentRef<CapturePointData>(capturePoint);
    }

    string GetCapturePointName(Entity capturePoint)
    {
        return capturePoint == Entity.Null ? "none" : GetCapturePoint(capturePoint).objectiveName.ToString();
    }

    public void Shutdown()
    {
    }

    char[] _msgBuf = new char[256];
    public void Update()
    {
        switch (m_Phase)
        {
            case Phase.PreGame:
                if (m_GameModeSystemServer.GetGameTimer() == 0)
                {
                    if (m_PlayersGroup.CalculateEntityCount() < minPlayers.IntValue)
                    {
                        m_GameModeSystemServer.chatSystem.SendChatAnnouncement("Waiting for more players.");
                        m_GameModeSystemServer.StartGameTimer(preMatchTime, "PreMatch");
                    }
                    else
                    {
                        m_GameModeSystemServer.StartGameTimer(roundLength, "");
                        m_Phase = Phase.Active;
                        var l = StringFormatter.Write(ref _msgBuf, 0, "Match started! {0} is attacking!", m_GameModeSystemServer.teams[s_AttackTeam].name);
                        m_GameModeSystemServer.chatSystem.SendChatAnnouncement(new CharBufView(_msgBuf, l));
                    }
                }
                break;
            case Phase.Active:

                int winTeam = -1;
                if (m_GameModeSystemServer.GetGameTimer() == 0)
                {
                    winTeam = s_DefendTeam;
                }

                if (m_ActiveCapturePoint != Entity.Null)
                {
                    UpdateCurrentCapturePoint();
                    ref readonly var activeCapturePoint = ref GetCapturePoint(m_ActiveCapturePoint);
                    if (activeCapturePoint.status == CapturePoint.Status.Completed)
                    {
                        var l = StringFormatter.Write(ref _msgBuf, 0, "{0} captured {1}. {2}/{3}", m_GameModeSystemServer.teams[s_AttackTeam].name, activeCapturePoint.objectiveName, m_NumCaptured + 1, m_NumCapturePoints);
                        m_GameModeSystemServer.chatSystem.SendChatAnnouncement(new CharBufView(_msgBuf, l));
                        SelectNextCapturePoint();
                        if (m_ActiveCapturePoint == Entity.Null)
                        {
                            winTeam = s_AttackTeam;
                        }
                    }
                }
                if (winTeam > -1)
                {
                    var l = StringFormatter.Write(ref _msgBuf, 0, "Match over! {0} won!", m_GameModeSystemServer.teams[winTeam].name);
                    m_GameModeSystemServer.chatSystem.SendChatAnnouncement(new CharBufView(_msgBuf, l));
                    var players = m_PlayersGroup.ToEntityArray(Allocator.Temp);
                    for (var i = 0; i < players.Length; i++)
                    {
                        ref var p = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(players[i]);
                        p.displayGameResult = true;
                        p.gameResult = p.teamIndex == winTeam ? GameResult.Victory : GameResult.Defeat;
                        p.displayGoal = false;
                        p.goalString = "";
                        p.goalCompletion = -1.0f;

                        if (m_World.GetEntityManager().HasComponent<HealthStateData>(p.controlledEntity))
                        {
                            var healthState = m_World.GetEntityManager()
                                .GetComponentData<HealthStateData>(p.controlledEntity);
                            healthState.health = 0.0f;
                            healthState.deathTick = -1;
                            m_World.GetEntityManager()
                                .SetComponentData(p.controlledEntity,healthState);
                        }
                    }
                    m_Phase = Phase.PostGame;
                    m_GameModeSystemServer.SetRespawnEnabled(false);
                    m_GameModeSystemServer.StartGameTimer(postMatchTime, "PostMatch");
                }
                break;
            case Phase.PostGame:
                if (m_GameModeSystemServer.GetGameTimer() == 0)
                {
                    var players = m_PlayersGroup.ToEntityArray(Allocator.Temp);
                    for (var i = 0; i < players.Length; i++)
                    {
                        ref var playerState = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(players[i]);
                        playerState.displayGameResult = false;
                    }
                    m_GameModeSystemServer.Restart();
                }
                break;
        }

        // Update Scores
        m_GameModeSystemServer.teams[s_AttackTeam].score = m_NumCaptured;
        m_GameModeSystemServer.teams[s_DefendTeam].score = 0;
        
        m_GameModeSystemServer.UpdateTeamScores();
    }

    public void OnPlayerJoin(Entity player)
    {
        m_GameModeSystemServer.GetComponentRef<PlayerStateData>(player).score = 0;
        m_GameModeSystemServer.AssignTeam(player);
    }

    public void OnPlayerKilled(Entity victimEntity, Entity killerEntity)
    {
        if (killerEntity != Entity.Null)
        {
            ref readonly var victim = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(victimEntity);
            ref var killer = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(killerEntity);
            if (killer.teamIndex != victim.teamIndex)
            {
                killer.score++;
            }
        }
    }

    bool InsideCylinder(Vector3 position, Vector3 cylinderBase, float height, float radius)
    {
        if (position.y < cylinderBase.y || position.y > cylinderBase.y + height)
            return false;
        if (new Vector2(position.x - cylinderBase.x, position.z - cylinderBase.z).magnitude > radius)
            return false;
        return true;
    }

    void UpdateCurrentCapturePoint()
    {
        // Count attackers and defenders in capture zone
        var attacking = 0;
        var defending = 0;

        ref var activeCapturePoint = ref GetCapturePoint(m_ActiveCapturePoint);
        var capturePosition = activeCapturePoint.position;
        var defendersBasePoint = m_DefendersBasePoint == Entity.Null ? default : GetCapturePoint(m_DefendersBasePoint);
        var attackersBasePoint = m_AttackersBasePoint == Entity.Null ? default : GetCapturePoint(m_AttackersBasePoint);

        var players = m_PlayersGroup.ToEntityArray(Allocator.Temp);

        for (int i = 0; i < players.Length; i++)
        {
            ref var player = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(players[i]);
            // Skip players without a character, e.g. spectators
            if (!m_World.GetEntityManager().HasComponent<HealthStateData>(player.controlledEntity))
                continue;

            var healthState = m_World.GetEntityManager().GetComponentData<HealthStateData>(player.controlledEntity);

            // Skip dead
            if (healthState.health <= 0)
                continue;

            var charPredictedState = m_World.GetEntityManager().GetComponentData<CharacterPredictedData>(player.controlledEntity);
            var position = charPredictedState.position;

            bool insideActive = InsideCylinder(position, capturePosition, activeCapturePoint.height, activeCapturePoint.radius);

            if (insideActive)
            {
                if (player.teamIndex == s_DefendTeam)
                    ++defending;
                else
                    ++attacking;
            }

            // Is char switch allowed?
            bool switchOk = false;
            if(player.teamIndex == s_DefendTeam && m_DefendersBasePoint != Entity.Null && InsideCylinder(position, defendersBasePoint.position, defendersBasePoint.height, defendersBasePoint.radius))
                switchOk = true;

            if (player.teamIndex == s_AttackTeam && m_AttackersBasePoint != Entity.Null && InsideCylinder(position, attackersBasePoint.position, attackersBasePoint.height, attackersBasePoint.radius))
                switchOk = true;

            foreach(var b in m_GameModeSystemServer.teamBases)
            {
                if (b.teamIndex == player.teamIndex)
                {
                    var inside = (b.boxCollider.transform.InverseTransformPoint(position) - b.boxCollider.center);
                    if (Mathf.Abs(inside.x) < b.boxCollider.size.x * 0.5f && Mathf.Abs(inside.y) < b.boxCollider.size.y * 0.5f && Mathf.Abs(inside.z) < b.boxCollider.size.z * 0.5f)
                    {
                        switchOk = true;
                    }
                }
            }
            player.enableCharacterSwitch = switchOk;
        }

        for (int i = 0; i < players.Length; i++)
        {
            ref var player = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(players[i]);

            // TODO (petera) ok to brute force settings every frame?
            player.displayGoal = true;
            player.goalPosition = capturePosition;
            player.goalString = player.teamIndex == s_AttackTeam ? m_ActiveCaptureMessage : m_ActiveDefendMessage;
            player.goalCompletion = activeCapturePoint.captured;
            player.goalDefendersColor = player.teamIndex == s_AttackTeam ? (uint)Game.GameColor.Enemy : (uint)Game.GameColor.Friend;
            player.goalAttackersColor = player.teamIndex == s_AttackTeam ? (uint)Game.GameColor.Friend : (uint)Game.GameColor.Enemy;
            player.goalAttackers = (uint)attacking;
            player.goalDefenders = (uint)defending;
        }

        var status = CapturePoint.Status.Active;
        if (defending > 0 && attacking > 0)
            status = CapturePoint.Status.Contested;
        else
        {
            if (attacking > 0)
            {
                float attackMultiplier = Mathf.Sqrt(attacking); // Somewhat random sub-linear scale
                activeCapturePoint.captured = Mathf.Clamp01(activeCapturePoint.captured + m_World.worldTime.tickInterval * attackMultiplier / activeCapturePoint.captureTime);
                if (activeCapturePoint.captured == 1.0f)
                    status = CapturePoint.Status.Completed;
                else
                    status = CapturePoint.Status.Capturing;
            }
            else if (defending > 0)
            {
                float defendMultiplier = Mathf.Sqrt(defending); // Somewhat random sub-linear scale
                activeCapturePoint.captured = Mathf.Clamp01(activeCapturePoint.captured - m_World.worldTime.tickInterval * defendMultiplier / activeCapturePoint.captureTime);
                status = CapturePoint.Status.Healing;
            }
            else
                status = CapturePoint.Status.Active;
        }
        if (status != activeCapturePoint.status)
        {
            GameDebug.Log(string.Format("Capture Point {0} switched from {1} to {2}", activeCapturePoint.objectiveName, activeCapturePoint.status.ToString(), status.ToString()));
            activeCapturePoint.status = status;
        }
    }

    List<Entity> sortedCapturePoints = new List<Entity>();
    void SelectNextCapturePoint()
    {
        var capturePoints = m_CapturePointGroup.ToEntityArray(Allocator.Temp);
        sortedCapturePoints.Clear();
        for (var i = 0; i < capturePoints.Length; i++)
            sortedCapturePoints.Add(capturePoints[i]);
        sortedCapturePoints.Sort(CapturePointComparer);

        m_NumCapturePoints = capturePoints.Length;

        // Count captured
        m_NumCaptured = 0;
        m_DefendersBasePoint = Entity.Null;
        m_ActiveCapturePoint = Entity.Null;
        m_AttackersBasePoint = Entity.Null;
        foreach (var c in sortedCapturePoints)
        {
            if (GetCapturePoint(c).status == CapturePoint.Status.Completed)
            {
                m_NumCaptured++;
                m_AttackersBasePoint = c;
            }
            else
            {
                if (m_ActiveCapturePoint == Entity.Null)
                    m_ActiveCapturePoint = c;
                else if (m_DefendersBasePoint == Entity.Null)
                    m_DefendersBasePoint = c;
            }
        }

        if (m_ActiveCapturePoint != Entity.Null)
        {
            ref var activeCapturePoint = ref GetCapturePoint(m_ActiveCapturePoint);
            activeCapturePoint.status = CapturePoint.Status.Active;
            m_ActiveCaptureMessage = "Attack '" + activeCapturePoint.objectiveName + "'";
            m_ActiveDefendMessage = "Defend '" + activeCapturePoint.objectiveName + "'";
        }

        GameDebug.Log("Updated capture points. Active: " + GetCapturePointName(m_ActiveCapturePoint) + ", defenders spawn at: " + GetCapturePointName(m_DefendersBasePoint) + ", attackers spawn at: " + GetCapturePointName(m_AttackersBasePoint));
    }

    int CapturePointComparer(Entity x, Entity y)
    {
        return GetCapturePoint(x).captureIndex.CompareTo(GetCapturePoint(y).captureIndex);
    }

    int m_LastSpawnIdx = 0;
    public void OnPlayerRespawn(Entity playerEntity, ref Vector3 position, ref Quaternion rotation)
    {
        ref readonly var player = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(playerEntity);
        var basePoint = Entity.Null;
        if (player.teamIndex == s_AttackTeam)
            basePoint = m_AttackersBasePoint;
        else if (player.teamIndex == s_DefendTeam)
            basePoint = m_DefendersBasePoint;

        DynamicBuffer<CapturePointSpawn> spawns = default;
        if (basePoint != Entity.Null)
            spawns = m_World.GetEntityManager().GetBuffer<CapturePointSpawn>(basePoint, true);

        // Spawn at capture point if possible
        if (spawns.IsCreated && spawns.Length > 0)
        {
            int l = spawns.Length;
            m_LastSpawnIdx = (m_LastSpawnIdx + 1) % l;
            var spawn = spawns[m_LastSpawnIdx];
            position = spawn.position;
            rotation = spawn.rotation;
        }
        else
        {
            GameDebug.Log("Spawning at home base");
            // Spawn at home base
            m_GameModeSystemServer.GetRandomSpawnTransform(player.teamIndex, ref position, ref rotation);
        }
    }

    enum Phase
    {
        Undefined,
        PreGame,
        Active,
        PostGame,
    }

    Phase m_Phase;
    Entity m_ActiveCapturePoint;       // These have CapturePointData
    Entity m_AttackersBasePoint;
    Entity m_DefendersBasePoint;
    string m_ActiveCaptureMessage;
    string m_ActiveDefendMessage;
    int m_NumCaptured;
    int m_NumCapturePoints;
    GameWorld m_World;
    GameModeSystemServer m_GameModeSystemServer;
}
