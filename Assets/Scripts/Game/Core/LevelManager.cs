using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Scenes;
using UnityEngine;
using UnityEngine.SceneManagement;


public enum LevelState
{
    Loading,
    Loaded,
}

public struct LevelLayer
{
    public AsyncOperation loadOperation;
}

public class Level
{
    public LevelState state;
    public string name;
    public List<LevelLayer> layers = new List<LevelLayer>(10);
}

public class LevelManager
{
    public static readonly string[] layerNames = new string[]
    {
        "background",
        "gameplay",
    };

    public Level currentLevel { get; private set; }

    public void Init()
    {
    }

    public bool IsCurrentLevelLoaded()
    {
        return currentLevel != null && currentLevel.state == LevelState.Loaded;
    }

    public bool IsLoadingLevel()
    {
        return currentLevel != null && currentLevel.state == LevelState.Loading;
    }

    public bool CanLoadLevel(string name)
    {
        // TODO (petera). We can't really promise you can load a level before trying.
        // Refactor to handle errors during load.
        var bundle = SimpleBundleManager.LoadLevelAssetBundle(name);
        return bundle != null;
    }

    public bool LoadLevel(string name)
    {
        if (currentLevel != null)
            UnloadLevel();

        var newLevel = new Level();
        newLevel.name = name;

        // TODO (petera) Use async? Seem to be not needed here.
        var bundle = SimpleBundleManager.LoadLevelAssetBundle(name);
        if (bundle == null)
        {
            GameDebug.Log("Could not load asset bundle for scene " + name);
            return false;
        }

        // Load using the name found in GetAllScenePaths because SceneManager.LoadSceneAsync is case sensitive
        // yet name may not have correct casing as file system may be case insensitive 

        var scenePaths = new List<string>(bundle.GetAllScenePaths());
        if (scenePaths.Count < 1)
        {
            GameDebug.Log("No scenes in asset bundle " + name);
            return false;
        }

        // If there is a main scene, load that first
        // TODO (petera) switch to LevelInfo based layers
        var mainScenePath = scenePaths.Find(x => x.ToLower().EndsWith("_main.unity"));
        var useLayers = true;
        if (mainScenePath == null)
        {
            useLayers = false;
            mainScenePath = scenePaths[0];
        }

        GameDebug.Log("Loading " + mainScenePath);
        var mainLoadOperation = SceneManager.LoadSceneAsync(mainScenePath, LoadSceneMode.Single);
        if (mainLoadOperation == null)
        {
            GameDebug.Log("Failed to load level : " + name);
            return false;
        }
        
        Game.game.BlackFade(true, true);

        currentLevel = newLevel;
        currentLevel.layers.Add(new LevelLayer { loadOperation = mainLoadOperation });

        if (!useLayers)
            return true;

        // Now load all additional layers that may be here
        foreach (var l in layerNames)
        {
            var layerScenePath = scenePaths.Find(x => x.ToLower().EndsWith(l + ".unity"));
            if (layerScenePath == null)
                continue;

            // TODO : Are we guaranteed that the scenes are initialized in order without setting allowactivation = false?
            GameDebug.Log("+Loading " + layerScenePath);
            var layerLoadOperation = SceneManager.LoadSceneAsync(layerScenePath, LoadSceneMode.Additive);
            if (layerLoadOperation != null)
            {
                currentLevel.layers.Add(new LevelLayer { loadOperation = layerLoadOperation });
            }
            else
            {
                GameDebug.Log("Warning : Unable to load level layer : " + layerScenePath);
            }
        }

        return true;
    }

    public void UnloadLevel()
    {
        if (currentLevel == null)
            return;

        // LevelManager.Update won't get to fade back in for a level that hasn't finished loading
        if (currentLevel.state == LevelState.Loading)
            Game.game.BlackFade(false);

        // TODO : Load empty scene for now
        // If the level is still loading, Unity finishes that first and then replaces it
        SceneManager.LoadScene(1);

        SimpleBundleManager.ReleaseLevelAssetBundle(currentLevel.name);
        currentLevel = null;
    }

    public void Update()
    {
        if (currentLevel != null && currentLevel.state == LevelState.Loading)
        {
            var done = currentLevel.layers.All(l => l.loadOperation.isDone) && AreSubScenesLoaded();
            if (done)
            {
                // Do activation here?
                currentLevel.state = LevelState.Loaded;

                if (Game.GameLoopCount == 1)
                {
                    if (Game.GetGameLoop<ServerGameLoop>() != null)
                        StripCode(BuildType.Server, true);
                    else if (Game.GetGameLoop<ClientGameLoop>() != null)
                        StripCode(BuildType.Client, true);  
                    else
                        StripCode(BuildType.Default, true);
                }
                else
                    StripCode(BuildType.Default, true);
                
                GameDebug.Log("Scene " + currentLevel.name + " loaded");
                
                Game.game.BlackFade(false);
            }
        }
    }


    // SubScenes load asynchronously after the scene that contains them. Failed ones count as done (with an error), so
    // that a missing or broken SubScene can't block level loading.
    public static bool AreSubScenesLoaded()
    {
        var world = World.DefaultGameObjectInjectionWorld;
        var failed = new List<string>();
        foreach (var subScene in UnityEngine.Object.FindObjectsByType<SubScene>(FindObjectsSortMode.None))
        {
            if (!subScene.AutoLoadScene)
                continue;
#if UNITY_EDITOR
            if (!subScene.SceneGUID.IsValid)
                RestoreSubSceneReference(subScene);
#endif
            // SubScenes add themselves to the ECS world in OnEnable. If the world was cleaned while the scene stayed open
            // (see GameWorld.CleanECSWorld), they are disabled and have to be loaded again.
            if (subScene.SceneGUID.IsValid && SceneSystem.GetSceneEntity(world.Unmanaged, subScene.SceneGUID) == Entity.Null)
            {
                subScene.enabled = false;
                subScene.enabled = true;
            }
#if UNITY_EDITOR
            // A SubScene that is open for editing is baked live and never reports as loaded, but gets its section when it's
            // ready. Unity always bakes open SubScenes in Play mode
            if (subScene.IsLoaded)
            {
                if (!world.EntityManager.HasBuffer<ResolvedSectionEntity>(SceneSystem.GetSceneEntity(world.Unmanaged, subScene.SceneGUID)))
                    return false;
                continue;
            }
#endif
            var sceneEntity = SceneSystem.GetSceneEntity(world.Unmanaged, subScene.SceneGUID);
            var state = SceneSystem.GetSceneStreamingState(world.Unmanaged, sceneEntity);
            if (state == SceneSystem.SceneStreamingState.Loading)
                return false;
            if (state != SceneSystem.SceneStreamingState.LoadedSuccessfully)
                failed.Add(subScene.name + " (" + subScene.SceneGUID + "): " + state);
        }

        foreach (var message in failed)
            GameDebug.LogError("SubScene failed to load. Its replicated entities are missing, so network ids will not match between server and client: " + message);
        return true;
    }

#if UNITY_EDITOR
    // In the Editor, SubScene.OnValidate derives the GUID from the SceneAsset reference. That reference is editor-only, so
    // it's missing (and the GUID gets cleared) when the level comes from an AssetBundle. Setting it again loads the SubScene.
    // The SubScene's GameObject must have the same name as its scene, which is what Unity does by default.
    static void RestoreSubSceneReference(SubScene subScene)
    {
        foreach (var path in UnityEditor.AssetDatabase.GetDependencies(subScene.gameObject.scene.path, false))
        {
            if (System.IO.Path.GetFileName(path) == subScene.name + ".unity")
                subScene.SceneAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(path);
        }
    }
#endif

    // TODO (petera) this code was moved here to make it available outside of editor - until we start cooking for client/server
    public enum BuildType
    {
        Default,
        Client,
        Server,
    }

    public static void StripCode(BuildType buildType, bool isDevelopmentBuild)
    {
        GameDebug.Log("Stripping code for " + buildType.ToString() + " (" + (isDevelopmentBuild ? "DevBuild" : "NonDevBuild") + ")");
        var deleteBehaviors = new List<MonoBehaviour>();
        var deleteGameObjects = new List<GameObject>();

        foreach (var behavior in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
        {
            if (behavior.GetType().GetCustomAttributes(typeof(EditorOnlyComponentAttribute), false).Length > 0)
                deleteBehaviors.Add(behavior);
            else if (behavior.GetType().GetCustomAttributes(typeof(EditorOnlyGameObjectAttribute), false).Length > 0)
                deleteGameObjects.Add(behavior.gameObject);
            else if (buildType == BuildType.Server && behavior.GetType().GetCustomAttributes(typeof(ClientOnlyComponentAttribute), false).Length > 0)
                deleteBehaviors.Add(behavior);
            else if (buildType == BuildType.Client && behavior.GetType().GetCustomAttributes(typeof(ServerOnlyComponentAttribute), false).Length > 0)
                deleteBehaviors.Add(behavior);
            else if (!isDevelopmentBuild && behavior.GetType().GetCustomAttributes(typeof(DevelopmentOnlyComponentAttribute), false).Length > 0)
                deleteBehaviors.Add(behavior);
        }

        GameDebug.Log(string.Format("Stripping {0} game object(s) and {1} behavior(s)", deleteGameObjects.Count, deleteBehaviors.Count));

        foreach (var gameObject in deleteGameObjects)
            UnityEngine.Object.DestroyImmediate(gameObject);

        foreach (var behavior in deleteBehaviors)
            UnityEngine.Object.DestroyImmediate(behavior);
    }
}
