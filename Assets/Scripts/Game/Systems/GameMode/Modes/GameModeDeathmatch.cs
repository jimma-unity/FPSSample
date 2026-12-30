using Unity.Collections;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Entities;

// Simple, team based deathmatch mode

public class GameModeDeathmatch : IGameMode
{
    [ConfigVar(Name = "game.dm.minplayers", DefaultValue = "2", Description = "Minimum players before match starts")]
    public static ConfigVar minPlayers;
    [ConfigVar(Name = "game.dm.prematchtime", DefaultValue = "20", Description = "Time before match starts")]
    public static ConfigVar preMatchTime;
    [ConfigVar(Name = "game.dm.postmatchtime", DefaultValue = "10", Description = "Time after match ends before new will begin")]
    public static ConfigVar postMatchTime;
    [ConfigVar(Name = "game.dm.roundlength", DefaultValue = "420", Description = "Deathmatch round length (seconds)")]
    public static ConfigVar roundLength;

    public void Initialize(GameWorld world, GameModeSystemServer gameModeSystemServer)
    {
        m_world = world;
        m_GameModeSystemServer = gameModeSystemServer;

        // Create teams
        m_GameModeSystemServer.CreateTeam("Team 1");
        m_GameModeSystemServer.CreateTeam("Team 2");

        Console.Write("Deathmatch game mode initialized");
    }

    public void Restart()
    {
        foreach (var t in m_GameModeSystemServer.teams)
            t.score = 0;
        m_Phase = Phase.Countdown;
        m_GameModeSystemServer.StartGameTimer(preMatchTime, "PreMatch");
    }

    public void Shutdown()
    {
    }

    char[] _msgBuf = new char[256];
    public void Update()
    {
        var players = m_GameModeSystemServer.playersComponentGroup.ToEntityArray(Allocator.Temp);

        switch (m_Phase)
        {
            case Phase.Countdown:
                if (m_GameModeSystemServer.GetGameTimer() == 0)
                {
                    if (players.Length < minPlayers.IntValue)
                    {
                        m_GameModeSystemServer.chatSystem.SendChatAnnouncement("Waiting for more players.");
                        m_GameModeSystemServer.StartGameTimer(preMatchTime, "PreMatch");
                    }
                    else
                    {
                        m_GameModeSystemServer.StartGameTimer(roundLength, "");
                        m_Phase = Phase.Active;
                        m_GameModeSystemServer.chatSystem.SendChatAnnouncement("Match started!");
                    }
                }
                break;
            case Phase.Active:
                if (m_GameModeSystemServer.GetGameTimer() == 0)
                {
                    // Find winner team
                    var winTeam = -1;
                    var teams = m_GameModeSystemServer.teams;
                    // TODO (petera) Get rid of teams list and hardcode for teamsize 2 as all ui etc assumes it anyways.
                    if (teams.Count == 2)
                    {
                        winTeam = teams[0].score > teams[1].score ? 0 : teams[0].score < teams[1].score ? 1 : -1;
                    }

                    // TODO : For now we just kill all players when we restart 
                    // but we should change it to something less dramatic like taking
                    // control away from the player or something
                    for (int i = 0, c = players.Length; i < c; i++)
                    {
                        ref var playerState = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(players[i]);
                        if (m_world.GetEntityManager().HasComponent<HealthStateData>(playerState.controlledEntity))
                        {
                            var healthState = m_world.GetEntityManager()
                                .GetComponentData<HealthStateData>(playerState.controlledEntity);
                            healthState.health = 0.0f;
                            healthState.deathTick = -1;
                            m_world.GetEntityManager()
                                .SetComponentData(playerState.controlledEntity, healthState);
                        }
                        playerState.displayGameResult = true;
                        if (winTeam == -1)
                            playerState.gameResult = GameResult.Tie;
                        else
                            playerState.gameResult = (playerState.teamIndex == winTeam) ? GameResult.Victory : GameResult.Defeat;
                        playerState.displayScoreBoard = false;
                        playerState.displayGoal = false;
                    }

                    m_Phase = Phase.Ended;
                    m_GameModeSystemServer.SetRespawnEnabled(false);
                    m_GameModeSystemServer.StartGameTimer(postMatchTime, "PostMatch");
                    var l = 0;
                    if (winTeam > -1)
                        l = StringFormatter.Write(ref _msgBuf, 0, "Match over. {0} wins!", m_GameModeSystemServer.teams[winTeam].name);
                    else
                        l = StringFormatter.Write(ref _msgBuf, 0, "Match over. Its a tie!");
                    m_GameModeSystemServer.chatSystem.SendChatAnnouncement(new CharBufView(_msgBuf, l));
                }
                break;
            case Phase.Ended:
                if (m_GameModeSystemServer.GetGameTimer() == 0)
                {
                    for (int i = 0, c = players.Length; i < c; i++)
                    {
                        ref var playerState = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(players[i]);
                        playerState.displayGameResult = false;
                    }
                    m_GameModeSystemServer.Restart();
                }
                break;
        }

        for(int i = 0; i < players.Length; i++)
        {
            ref var player = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(players[i]);
            // Skip players without a character, e.g. spectators
            if (!m_world.GetEntityManager().HasComponent<CharacterPredictedData>(player.controlledEntity))
                continue;
            var charPredictedState = m_world.GetEntityManager().GetComponentData<CharacterPredictedData>(player.controlledEntity);
            var position = charPredictedState.position;
            player.enableCharacterSwitch = false;
            foreach(var b in m_GameModeSystemServer.teamBases)
            {
                if (b.teamIndex == player.teamIndex)
                {
                    var inside = (b.boxCollider.transform.InverseTransformPoint(position) - b.boxCollider.center);
                    if (Mathf.Abs(inside.x) < b.boxCollider.size.x * 0.5f && Mathf.Abs(inside.y) < b.boxCollider.size.y * 0.5f && Mathf.Abs(inside.z) < b.boxCollider.size.z * 0.5f)
                    {
                        player.enableCharacterSwitch = true;
                        break;
                    }
                }
            }
        }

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
                m_GameModeSystemServer.teams[killer.teamIndex].score++;
            }
        }
    }

    public void OnPlayerRespawn(Entity playerEntity, ref Vector3 position, ref Quaternion rotation)
    {
        ref readonly var player = ref m_GameModeSystemServer.GetComponentRef<PlayerStateData>(playerEntity);
        m_GameModeSystemServer.GetRandomSpawnTransform(player.teamIndex, ref position, ref rotation);
    }

    enum Phase
    {
        Undefined,
        Countdown,
        Active,
        Ended,
    }
    Phase m_Phase;

    GameWorld m_world;
    GameModeSystemServer m_GameModeSystemServer;
}
