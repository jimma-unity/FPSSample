using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using Unity.Entities;
using UnityEngine.UI;

[DisableAutoCreation]
public partial class GameModeSystemClient : SystemBase
{
    EntityQuery PlayersGroup;
    EntityQuery GameModesGroup;

    public GameModeSystemClient(GameWorld world)
    {
        if (Game.game.clientFrontend != null)
        {
            Game.game.clientFrontend.scoreboardPanel.uiBinding.Clear(); ;
            Game.game.clientFrontend.gameScorePanel.Clear();
        }
    }

    protected override void OnCreate()
    {
        base.OnCreate();
        PlayersGroup = GetEntityQuery(ComponentType.ReadOnly<PlayerStateData>());
        GameModesGroup = GetEntityQuery(ComponentType.ReadOnly<GameModeData>());
    }

    protected override void OnDestroy()
    {
        if (Game.game.clientFrontend != null)
        {
            Game.game.clientFrontend.scoreboardPanel.uiBinding.Clear(); ;
            Game.game.clientFrontend.gameScorePanel.Clear();
        }
    }

    // TODO : We need to fix up these dependencies
    public void SetLocalPlayerId(int playerId)
    {
        m_LocalPlayerId = playerId;
    }

    protected override void OnUpdate()
    {
        if (Game.game.clientFrontend == null)
            return;

        var scoreboardUI = Game.game.clientFrontend.scoreboardPanel.uiBinding;
        var overlayUI = Game.game.clientFrontend.gameScorePanel;

        var playerStateArray = PlayersGroup.ToComponentDataArray<PlayerStateData>(Allocator.Temp);

        var hasLocalPlayer = false;
        PlayerStateData localPlayer = default;
        foreach (var player in playerStateArray)
        {
            // TODO (petera) this feels kind of hacky
            if (player.playerId == m_LocalPlayerId)
            {
                localPlayer = player;
                hasLocalPlayer = true;
            }
        }
        
        // Update individual player stats

        // Use these indexes to fill up each of the team lists
        var scoreBoardPlayerIndexes = new int[scoreboardUI.teams.Length];

        for(int i = 0, c = playerStateArray.Length; i < c; ++i)
        {
            var player = playerStateArray[i];
            var teamIndex = player.teamIndex;

            var teamColor = Color.white;
            int scoreBoardColumn = 0;
            if(hasLocalPlayer)
            {
                bool friendly = teamIndex == localPlayer.teamIndex;
                teamColor = friendly ? Game.game.gameColors[(int)Game.GameColor.Friend]: Game.game.gameColors[(int)Game.GameColor.Enemy];
                scoreBoardColumn = friendly ? 0 : 1;
            }

            var idx = scoreBoardPlayerIndexes[scoreBoardColumn]++;

            var column = scoreboardUI.teams[scoreBoardColumn];

            // If too few, 
            while(idx >= column.playerScores.Count)
            {
                var entry = GameObject.Instantiate<TMPro.TextMeshProUGUI>(column.playerScoreTemplate, column.playerScoreTemplate.transform.parent);
                entry.gameObject.SetActive(true);
                var trans = (RectTransform)entry.transform;
                var tempTrans = ((RectTransform)column.playerScoreTemplate.transform);
                trans.localPosition = tempTrans.localPosition - new Vector3(0, tempTrans.rect.height * idx, 0);
                column.playerScores.Add(entry);
            }

            if (player.score != -1)
                column.playerScores[idx].Format("{0} : {1}", player.playerName, player.score);
            else
                column.playerScores[idx].Format("{0}", player.playerName);

            column.playerScores[idx].color = teamColor;

            if (player.controlledEntity != Entity.Null)
            {
                if (EntityManager.HasComponent<CharacterData>(player.controlledEntity))
                {
                    var character = EntityManager.GetComponentData<CharacterData>(player.controlledEntity);
                    character.teamId = player.teamIndex;
                    EntityManager.SetComponentData(player.controlledEntity, character);
                }
            } 
        }

        
        // Clear all member text fields that was not used
        for (var teamIndex = 0; teamIndex < scoreboardUI.teams.Length; teamIndex++)
        {
            var numPlayers = scoreBoardPlayerIndexes[teamIndex];
            var column = scoreboardUI.teams[teamIndex];
            for(var i = column.playerScores.Count - 1; i >= numPlayers; --i)
            {
                GameObject.Destroy(column.playerScores[i].gameObject);
                column.playerScores.RemoveAt(i);
            }
        }

        if (!hasLocalPlayer)
            return;
        
        // Update gamemode overlay
        GameDebug.Assert(GameModesGroup.CalculateEntityCount() < 2);
        var hasGameMode = GameModesGroup.TryGetSingleton<GameModeData>(out var gameMode);
        if(hasGameMode)
        {
            if (localPlayer.displayGameResult)
            {
                overlayUI.message.text = localPlayer.gameResult.ToConstantString();
            }
            else
                overlayUI.message.text = "";

            var timeLeft = System.TimeSpan.FromSeconds(gameMode.gameTimerSeconds);

            overlayUI.timer.Format("{0}:{1:00}", timeLeft.Minutes, timeLeft.Seconds);
            overlayUI.timerMessage.Set(gameMode.gameTimerMessage);
            overlayUI.objective.Set(localPlayer.goalString);
            overlayUI.SetObjectiveProgress(localPlayer.goalCompletion, (int)localPlayer.goalAttackers, (int)localPlayer.goalDefenders, Game.game.gameColors[localPlayer.goalDefendersColor], Game.game.gameColors[localPlayer.goalAttackersColor]);
        }

        overlayUI.action.text = localPlayer.playerAction.ToConstantString();

        if (!hasGameMode)
            return;

        if(gameMode.teamScore0 >= 0 && gameMode.teamScore1 >= 0)
        {
            var friendColor = Game.game.gameColors[(int)Game.GameColor.Friend];
            var enemyColor = Game.game.gameColors[(int)Game.GameColor.Enemy];
            overlayUI.team1Score.Format("{0}", localPlayer.teamIndex == 0 ? gameMode.teamScore0 : gameMode.teamScore1);
            overlayUI.team1Score.color = friendColor;
            overlayUI.team2Score.Format("{0}", localPlayer.teamIndex == 0 ? gameMode.teamScore1 :  gameMode.teamScore0);
            overlayUI.team2Score.color = enemyColor;
        }
        scoreboardUI.teams[0].score.Format("{0}", localPlayer.teamIndex == 0 ? gameMode.teamScore0 : gameMode.teamScore1);
        scoreboardUI.teams[1].score.Format("{0}", localPlayer.teamIndex == 0 ? gameMode.teamScore1 : gameMode.teamScore0);
        scoreboardUI.teams[0].name.Set(localPlayer.teamIndex == 0 ? gameMode.teamName0 : gameMode.teamName1);
        scoreboardUI.teams[1].name.Set(localPlayer.teamIndex == 0 ? gameMode.teamName1 : gameMode.teamName0);
    }

    int m_LocalPlayerId;
}