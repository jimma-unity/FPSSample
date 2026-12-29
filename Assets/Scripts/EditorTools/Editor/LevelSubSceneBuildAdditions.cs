using System.Collections.Generic;
using System.Linq;
using Unity.Scenes.Editor;
using UnityEditor;
using Hash128 = Unity.Entities.Hash128;

// Levels are built as AssetBundles, so Entities doesn't see their SubScenes when it builds the player. This adds them.
// Not needed for levels that are in the player's own scene list.
public class LevelSubSceneBuildAdditions : IEntitySceneBuildAdditions
{
    public HashSet<Hash128> RegisterAdditionalEntityScenesToBuild()
    {
        var subScenes = new HashSet<Hash128>();
        foreach (var levelInfo in BuildTools.LoadLevelInfos())
        {
            if (!levelInfo.includeInBuild)
                continue;

            var mainScene = AssetDatabase.GetAssetPath(levelInfo.main_scene);
            var scenes = new List<string> { mainScene };
            if (EditorLevelManager.IsLayeredLevel(mainScene))
                scenes.AddRange(EditorLevelManager.GetLevelLayers(mainScene));

            foreach (var scene in scenes)
                subScenes.UnionWith(EditorEntityScenes.GetSubScenes(AssetDatabase.GUIDFromAssetPath(scene)));
        }

        UnityEngine.Debug.Log("Level SubScenes added to build: " +
            string.Join(", ", subScenes.Select(s => AssetDatabase.GUIDToAssetPath(s.ToString()))));
        return subScenes;
    }
}
