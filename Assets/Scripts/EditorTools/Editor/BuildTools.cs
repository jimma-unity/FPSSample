using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using System.Threading;
using UnityEditor.Build;

public class BuildTools
{
    public static void CopyDirectory(string SourcePath, string DestinationPath)
    {
        //Create all of the directories
        foreach (string dirPath in Directory.GetDirectories(SourcePath, "*",
            SearchOption.AllDirectories))
            Directory.CreateDirectory(dirPath.Replace(SourcePath, DestinationPath));

        //Copy all the files & Replaces any files with the same name
        foreach (string newPath in Directory.GetFiles(SourcePath, "*.*",
            SearchOption.AllDirectories))
            File.Copy(newPath, newPath.Replace(SourcePath, DestinationPath), true);
    }

    // The file or folder (on Mac) that BuildGame writes
    public static string GetGamePath(string buildPath, string exeName)
    {
#if !UNITY_PS5
        return buildPath + "/" + exeName;
#else
        return buildPath;
#endif
    }

    public static UnityEditor.Build.Reporting.BuildReport BuildGame(string buildPath, string exeName, BuildTarget target,
        BuildOptions opts, string buildId, bool il2cpp)
    {
        var levels = new string[]
        {
            "Assets/Scenes/bootstrapper.unity",
            "Assets/Scenes/empty.unity"
        };

        var exePathName = GetGamePath(buildPath, exeName);

        Debug.Log("Building: " + exePathName);
        Directory.CreateDirectory(buildPath);
        
        string bundlePath = Path.Combine(Application.streamingAssetsPath, SimpleBundleManager.assetBundleFolder);
        if (target == BuildTarget.PS5)
        {
            if (!Directory.Exists(bundlePath))
            {
                EditorUtility.DisplayDialog("No bundles found", "No Asset Bundles found. Please build them first", "Ok");
                return null;
            }

            //CopyDirectory(Application.streamingAssetsPath, bundlePathDst);
        }

        var monoDirs = Directory.GetDirectories(buildPath).Where(s => s.Contains("MonoBleedingEdge"));
        var il2cppDirs = Directory.GetDirectories(buildPath).Where(s => s.Contains("BackUpThisFolder_ButDontShipItWithYourGame"));
        var clearFolder = (il2cpp && monoDirs.Count() > 0) || (!il2cpp && il2cppDirs.Count() > 0);
        if (clearFolder)
        {
            Debug.Log(" deleting old folders ..");
            foreach(var file in Directory.GetFiles(buildPath))
                File.Delete(file);
            foreach(var dir in monoDirs)
                Directory.Delete(dir,true);
            foreach(var dir in il2cppDirs)
                Directory.Delete(dir,true);
            foreach(var dir in Directory.GetDirectories(buildPath).Where(s => s.EndsWith("_Data")))
                Directory.Delete(dir,true);
        }

        if (il2cpp)
        {
            UnityEditor.PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.IL2CPP);
            UnityEditor.PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Standalone, Il2CppCompilerConfiguration.Release);
        }
        else
        {
            UnityEditor.PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        }
        Debug.Log("Done.");
        
        Environment.SetEnvironmentVariable("BUILD_ID", buildId, EnvironmentVariableTarget.Process);
        var result = BuildPipeline.BuildPlayer(levels, exePathName, target, opts);
        Environment.SetEnvironmentVariable("BUILD_ID", "", EnvironmentVariableTarget.Process);

        if (target == BuildTarget.PS5)
        {
            Directory.Delete(bundlePath, true);
        }


        Debug.Log(" ==== Build Done =====");

        // Set write time so tools can show time since build. The build doesn't always change it
        if (result.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
        {
            if (Directory.Exists(exePathName))
                Directory.SetLastWriteTime(exePathName, DateTime.Now);
            else if (File.Exists(exePathName))
                File.SetLastWriteTime(exePathName, DateTime.Now);
        }

        var stepCount = result.steps.Count();
        Debug.Log(" Steps:"+ stepCount);
        for(var i=0;i<stepCount;i++)
        {
            var step = result.steps[i];
            Debug.Log("-- " + (i+1) + "/" + stepCount + " " + step.name + " " + step.duration.Seconds + "s --");
            foreach (var msg in step.messages)
                Debug.Log(msg.content);
        }

        return result;
    }

    public static List<LevelInfo> LoadLevelInfos()
    {
        return LoadAssetsOfType<LevelInfo>();
    }

    static void AddKeys(Dictionary<string, int> dictionary, string[] keys)
    {
        foreach (var key in keys)
        {
            if (dictionary.ContainsKey(key))
            {
                dictionary[key]++;
            }
            else
            {
                dictionary[key] = 1;
            }
        }
    }

    public static List<T> LoadAssetsOfType<T>() where T : UnityEngine.Object
    {
        var result = new List<T>();
        var assets = AssetDatabase.FindAssets("t:" + typeof(T).Name);
        foreach (var a in assets)
        {
            var path = AssetDatabase.GUIDToAssetPath(a);
            result.Add(AssetDatabase.LoadAssetAtPath<T>(path));
        }
        return result;
    }

    static AssetBundleBuild MakeSceneBundleBuild(UnityEngine.Object mainScene, string name)
    {
        var build = new AssetBundleBuild();
        build.assetBundleName = name;
        build.assetBundleVariant = "";

        var path = AssetDatabase.GetAssetPath(mainScene);
        var scenes = new List<string>();
        scenes.Add(path.ToLower());

        if (EditorLevelManager.IsLayeredLevel(path))
        {
            foreach (var l in EditorLevelManager.GetLevelLayers(path))
            {
                scenes.Add(l.ToLower());
            }
        }

        build.assetNames = scenes.ToArray();
        return build;
    }

    static AssetBundleBuild MakeAssetBundleBuild(List<string> assets, string name)
    {
        var build = new AssetBundleBuild();
        build.assetBundleName = name;
        build.assetBundleVariant = "";
        build.assetNames = assets.ToArray();
        return build;
    }

    static List<string> FindSharedDependencies(List<AssetBundleBuild> builds)
    {
        var dependenciesCount = new Dictionary<string, int>();

        foreach (var build in builds)
        {
            foreach (var asset in build.assetNames)
            {
                var dependencies = AssetDatabase.GetDependencies(asset, true);
                AddKeys(dependenciesCount, dependencies);
            }
        }

        var shared = new List<string>();
        foreach (var dependency in dependenciesCount)
        {
            if (dependency.Key.EndsWith(".unity"))
                continue;
            if (dependency.Key.EndsWith(".cs"))
                continue;

            if (dependency.Value > 1)
                shared.Add(dependency.Key);
        }
        return shared;
    }

    // Returns false if not everything was built
    public static bool BuildBundles(string bundlePath, BuildTarget target, bool buildBundledAssets, bool buildBundledLevels, bool force = false, List<LevelInfo> buildOnlyLevels = null)
    {
        DateTime startTime = DateTime.Now;
        Debug.Log($"AssetBundle build started - {startTime:yyyy-MM-dd HH:mm:ss.fff}");

        var path = bundlePath + "/" + SimpleBundleManager.assetBundleFolder;

        if (!Directory.Exists(path))
            Directory.CreateDirectory(path);
        var lastWriteTime = Directory.GetLastWriteTime(path);

        BuildAssetBundleOptions assetBundleOptions = BuildAssetBundleOptions.UncompressedAssetBundle;
        if (force)
        {
            Debug.Log("Forcing rebuild");
            assetBundleOptions |= BuildAssetBundleOptions.ForceRebuildAssetBundle;
        }

        var ok = true;
        try
        {
            if (buildBundledLevels)
                ok &= BuildLevelBundles(path, target, assetBundleOptions, buildOnlyLevels);

            if (buildBundledAssets)
                ok &= BundledResourceBuilder.BuildBundles(path, target, assetBundleOptions);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            ok = false;
        }

        DateTime endTime = DateTime.Now;

        // Set write time so tools can show time since the last successful build
        Directory.SetLastWriteTime(path, ok ? endTime : lastWriteTime);

        if (ok)
            Debug.Log($"AssetBundle build finished - {endTime:yyyy-MM-dd HH:mm:ss.fff}");
        else
            Debug.LogError($"AssetBundle build failed - {endTime:yyyy-MM-dd HH:mm:ss.fff}");
        Debug.Log($"Duration: {endTime - startTime}");
        return ok;
    }

    static bool BuildLevelBundles(string path, BuildTarget target, BuildAssetBundleOptions assetBundleOptions, List<LevelInfo> buildOnlyLevels = null)
    {
        var builds = new List<AssetBundleBuild>();
        foreach (var levelInfo in LoadLevelInfos())
        {
            if (buildOnlyLevels != null && !buildOnlyLevels.Contains(levelInfo))
                continue;
            if (!levelInfo.includeInBuild)
                continue;
            Debug.Log(" - adding level: " + AssetDatabase.GetAssetPath(levelInfo.main_scene));
            var build = MakeSceneBundleBuild(levelInfo.main_scene, levelInfo.name);
            builds.Add(build);
        }

        // TODO (petera) enable once we've done proper shared assets support
        //var dependencies = FindSharedDependencies(builds);
        //var sharedbuild = MakeAssetBundleBuild(dependencies, "shared_assets");
        //builds.Add(sharedbuild);

        // TODO (mogensh) Settle on what buildpipeline to use. LegacyBuildPipeline uses SBP internally and is faster.      
        //        LegacyBuildPipeline.BuildAssetBundles(path, builds.ToArray(), assetBundleOptions, EditorUserBuildSettings.activeBuildTarget);
        var manifest = BuildPipeline.BuildAssetBundles(path, builds.ToArray(), assetBundleOptions, EditorUserBuildSettings.activeBuildTarget);
        if (manifest == null)
        {
            Debug.LogError("Building the level bundles failed");
            return false;
        }

        var ok = true;
        foreach (var build in builds)
            ok &= CheckSubScenes(path + "/" + build.assetBundleName.ToLower(), build.assetNames);
        if (!ok)
            return false;

        Debug.Log("Scene cooking done");
        return true;
    }

    // Temporary: remove this and HasPlayerLayout when Unity fixes the bug below, see Documentation/FollowUps.md.
    // If a bundle is loaded in the Editor before the first build after a code reload, Unity (seen in 6000.7 and 7000.0.0b2)
    // writes the editor-only fields of its scripts into new bundles until the next code reload. Players then read the wrong
    // SubScene id, so the level has no ground.
    static bool CheckSubScenes(string bundlePath, string[] scenes)
    {
        var ok = true;
        foreach (var subScene in scenes.SelectMany(s => AssetDatabase.GetDependencies(s, false)).Where(d => d.EndsWith(".unity")).Distinct())
        {
            if (HasPlayerLayout(bundlePath, AssetDatabase.AssetPathToGUID(subScene)))
                continue;
            Debug.LogError("Level bundle " + bundlePath + " is faulty, players cannot load its SubScene " + subScene
                + ". Restart the Editor or recompile a script, then build again with Force rebuild on before entering Play mode");
            ok = false;
        }
        return ok;
    }

    // Looks for a SubScene component with this scene id in an uncompressed bundle. In the player it is stored as
    // script reference (ends with 8 bytes that are not 0), empty name (4), AutoLoadScene (4), scene id (16)
    static bool HasPlayerLayout(string bundlePath, string guid)
    {
        const int before = 16;
        var id = new byte[16];
        for (var i = 0; i < id.Length; i++)
            id[i] = Convert.ToByte(new string(new[] { guid[i * 2 + 1], guid[i * 2] }), 16);

        var buffer = new byte[16 * 1024 * 1024];
        var overlap = before + id.Length - 1;
        using (var stream = File.OpenRead(bundlePath))
        {
            int read, kept = 0;
            while ((read = stream.Read(buffer, kept, buffer.Length - kept)) > 0)
            {
                var count = kept + read;
                for (var start = before; start < count; start++)
                {
                    var found = new ReadOnlySpan<byte>(buffer, start, count - start).IndexOf(id);
                    if (found < 0)
                        break;
                    start += found;
                    if (BitConverter.ToInt64(buffer, start - 16) != 0 && BitConverter.ToInt32(buffer, start - 8) == 0)
                        return true;
                }
                kept = Math.Min(overlap, count);
                Buffer.BlockCopy(buffer, count - kept, buffer, 0, kept);
            }
        }
        return false;
    }

    static string GetBuildName()
    {
        var buildNumber = System.Environment.GetEnvironmentVariable("BUILD_NUMBER");
        if (buildNumber == null)
        {
            buildNumber = "Dev";
        }

        var changeSet = System.Environment.GetEnvironmentVariable("P4_CHANGELIST");
        if (changeSet == null)
        {
            changeSet = "0";
        }

        var now = System.DateTime.Now;
        var name = now.ToString("yyyyMMdd") + "." + buildNumber + "." + changeSet;
        return name;
    }

    static string GetLongBuildName(BuildTarget target, string buildName)
    {
        return Application.productName + "_" + target.ToString() + "_" + buildName;
    }

    static string GetProjectRoot()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
    }

    static string GetBuildPath(BuildTarget target, string buildName)
    {
        return Path.Combine(GetProjectRoot(), "Builds", target.ToString(), GetLongBuildName(target, buildName));
    }

    static string GetBundlePath(BuildTarget target, string buildPath)
    {
        if (target == BuildTarget.StandaloneOSX)
            return buildPath + "/" + GetAppNameWithExtension(target) + "/Contents/";
        if (target == BuildTarget.PS5)
            return Application.streamingAssetsPath; //dataPath + "/StreamingAssets";
        if (target == BuildTarget.GameCoreXboxSeries)
            return buildPath + "/" + Application.productName + "/Loose/Data/StreamingAssets";
        return buildPath + "/" + Application.productName + "_data";
    }

    static string GetAppNameWithExtension(BuildTarget target)
    {
        if (target == BuildTarget.StandaloneOSX)
            return Application.productName + ".app";
        if (target == BuildTarget.StandaloneWindows64)
            return Application.productName + ".exe";
        Debug.LogError("Unsupported Platform");
        return "";
    }

    static string GetBuildFolderPath(BuildTarget target)
    {
        return "Builds/" + target.ToString();
    }

    [MenuItem("Assets/ResirializeAssets")]
    public static void ReserializeProject()
    {
        if (Selection.assetGUIDs.Length == 0)
            return;

        List<string> paths = new List<string>();
        foreach (var g in Selection.assetGUIDs)
            paths.Add(AssetDatabase.GUIDToAssetPath(g));

        if (EditorUtility.DisplayDialog("Reserialize " + paths.Count + " assets", "Do you want to reserialize " + paths.Count + " assets?", "Yes, I do!"))
        {
            foreach(var p in paths)
            {
                var a = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(p);
                EditorUtility.SetDirty(a);
            }
            AssetDatabase.SaveAssets();
        }
    }

    [MenuItem("FPS Sample/BuildSystem/Win64/OpenBuildFolder")]
    public static void OpenBuildFolder()
    {
        var target = BuildTarget.StandaloneWindows64;
        var buildPath = GetBuildFolderPath(target);
        if (Directory.Exists(buildPath))
        {
            Debug.Log("Opening " + buildPath);
            var p = new System.Diagnostics.Process();
            p.StartInfo = new System.Diagnostics.ProcessStartInfo("explorer.exe", Path.GetFullPath(buildPath));
            p.Start();
        }
        else
        {
            Debug.LogWarning("No build folder found here: " + buildPath);
        }
    }

    [MenuItem("FPS Sample/BuildSystem/Win64/Deploy")]
    public static void Deploy()
    {
        Debug.Log("Window64 Deploying...");
        var target = BuildTarget.StandaloneWindows64;
        var buildName = GetBuildName();
        var buildPath = GetBuildPath(target, buildName);
        //string executableName = Application.productName + ".exe";

        var platform = target.ToString();
        var clientApi = "b5176262e35ba4aa8280a68aae7b0492";

        // TODO: Figure out if it's possible to initialize cloud / unityconnect here instead
        var projectId = CloudProjectSettings.projectId;
        var orgId = CloudProjectSettings.organizationId;
        var projectName = CloudProjectSettings.projectId;
        var accessToken = CloudProjectSettings.accessToken;

        var deploy = new ConnectedGames.Build.DeployTools(OnProgressUpdate, clientApi, projectId, orgId, projectName, accessToken);

        var dstPath = buildName + ".zip";

        Debug.Log("Starting upload src=" + buildPath + " platform=" + platform + " isClient=N/A" +
            " clientApi=" + clientApi + " projectId=" + projectId + " orgId=" + orgId +
            " projectName=" + projectName + " accessToken=" + accessToken);

        deploy.CompressAndUpload(buildPath, buildPath+"/"+dstPath, platform, buildName);
        while (!deploy.Done)
        {
            deploy.UpdateLoop();
            Thread.Sleep(100);
        }
    }

    private static void OnProgressUpdate(string fileName, double progress)
    {
        Debug.Log(fileName + ":" + progress);
        return;
    }

    [MenuItem("FPS Sample/BuildSystem/Win64/PostProcess")]
    public static void PostProcessWindows64()
    {
        Debug.Log("Window64 build postprocessing...");
        var target = BuildTarget.StandaloneWindows64;
        var buildName = GetBuildName();
        var zipName = GetLongBuildName(target, buildName) + ".zip";
        var buildPath = GetBuildPath(target, buildName);
        string executableName = GetAppNameWithExtension(target);

        if (!Directory.Exists(buildPath) || !File.Exists(buildPath + "/" + executableName))
        {
            Debug.Log("No build here: " + buildPath);
            return;
        }

        Debug.Log("Writing config files");
        // Build server bat
        var serverBat = new string[]
        {
            "REM start game server on level_01",
            executableName + " -nographics -batchmode -noboot +serve level_01 +game.modename assault"
        };
        File.WriteAllLines(buildPath + "/server.bat", serverBat);
        Debug.Log("  server.bat");

        // Build empty user.cfg
        File.WriteAllLines(buildPath + "/user.cfg", new string[] { });
        Debug.Log("  user.cfg");

        // Build boot.cfg
        var bootCfg = new string[]
        {
           "client",
           "load level_menu"
        };
        File.WriteAllLines(buildPath + "/" + Game.k_BootConfigFilename, bootCfg);
        Debug.Log("  " + Game.k_BootConfigFilename);

        Debug.Log("Writing steam upload bat file.");
        var steamBat = new string[]
        {
@"@echo off",
@"color",
@"echo Verifying Steam SDK...",
@"if not exist c:\steam\sdk\tools\ContentBuilder (",
@"    echo Failed. Steam SDK must be installed at c:\steam",
@"    goto :err",
@")",
@"echo OK. Found SDK at c:\steam",
@"echo Looking for zipped game...",
@"if not exist " + zipName + " (",
@"    echo Failed. Did not locate zip: " + zipName,
@"    goto :err",
@")",
@"echo OK. Found game at "+zipName,
@"echo Removing old stage area",
@"rmdir /s /q c:\steam\stage",
@"echo Extracting build to staging area",
@"""c:\Program Files\7-Zip\7z.exe"" x "+zipName + @" -oc:\steam\stage",
@" cd c:\steam\sdk\tools\ContentBuilder",
@"set /p steamuser=""Enter steam user:""",
@"builder\steamcmd.exe +login %steamuser% +run_app_build_http ..\scripts\app_build_962460.vdf +quit",
@"echo All done!",
@"goto :ok",
@":err",
@"color 4f",
@"goto :done",
@":ok",
@"color 2f",
@":done",
@"pause"
        };
        var steamBatName = "steam_upload_" + buildName + ".bat";
        File.WriteAllLines(buildPath + "/../" + steamBatName, steamBat);
        Debug.Log("  " + steamBatName);


        Debug.Log("Window64 build postprocessing done.");
    }

    [MenuItem("FPS Sample/BuildSystem/Win64/CreateBuildWindows64")]
    public static void CreateBuildWindows64()
    {
        CreateBuildWindows64(false);
    }

    [MenuItem("FPS Sample/BuildSystem/Win64/CreateBuildWindows64-IL2CPP")]
    public static void CreateBuildWindows64IL2CPP()
    {
        CreateBuildWindows64(true);
    }

    static void CreateBuildWindows64(bool useIL2CPP)
    {
        Debug.Log("Window64 build started. (" + (useIL2CPP ? "IL2CPP" : "Mono") + ")");
        var target = BuildTarget.StandaloneWindows64;
        var buildName = GetBuildName();
        var buildPath = GetBuildPath(target, buildName);
        var bundlePath = GetBundlePath(target, buildPath);
        string executableName = GetAppNameWithExtension(target);

        Directory.CreateDirectory(buildPath);

        if (!BuildBundles(bundlePath, target, true, true, true))
            throw new Exception("BuildBundles failed");
        var res = BuildGame(buildPath, executableName, target, BuildOptions.None, buildName, useIL2CPP);

        if (!res)
            throw new Exception("BuildPipeline.BuildPlayer failed");
        if (res.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new Exception("BuildPipeline.BuildPlayer failed: " + res.ToString());

        Debug.Log("Window64 build completed...");
        PostProcessWindows64();
    }

    static void WriteShellScriptAndMakeExecutable(string fullPath, string[] script)
    {
        File.WriteAllLines(fullPath, script);

        // chmod +x
        var chmod = new System.Diagnostics.ProcessStartInfo
        {
            FileName = "/bin/chmod",
            Arguments = $"+x \"{fullPath}\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var p = System.Diagnostics.Process.Start(chmod);
        p!.WaitForExit();
        if (p.ExitCode != 0)
            Debug.LogError("chmod failed: " + p.StandardError.ReadToEnd());
    }

    [MenuItem("FPS Sample/BuildSystem/macOS/PostProcess")]
    public static void PostProcessMacOs()
    {
        Debug.Log("macOS build postprocessing...");
        var target = BuildTarget.StandaloneOSX;
        var buildName = GetBuildName();
        //var zipName = GetLongBuildName(target, buildName) + ".zip";
        var buildPath = GetBuildPath(target, buildName);
        string executableName = GetAppNameWithExtension(target);
        var exePath = buildPath + "/" + executableName;

        if (!Directory.Exists(buildPath) || !Directory.Exists(exePath))
        {
            Debug.Log("No build here: " + buildPath);
            return;
        }

        Debug.Log("Writing config files");
        // Build server sh
        var serverSh = new[]
        {
            "#!/bin/zsh",
            "# start game server on level_01",
            "open " + "./" + executableName + " " + "-n " + "--args " + "-nographics -batchmode -noboot +serve level_01 +game.modename assault"
        };
        var serverScriptPath = buildPath + "/server.sh";
        WriteShellScriptAndMakeExecutable(serverScriptPath, serverSh);
        Debug.Log("  server.sh");

        // Build client sh
        var clientSh = new[]
        {
            "#!/bin/zsh",
            "# start game client",
            "open " + "./" + executableName + " " + "-n "
        };
        var clientScriptPath = buildPath + "/client.sh";
        WriteShellScriptAndMakeExecutable(clientScriptPath, clientSh);
        Debug.Log("  client.sh");

        // Build boot.cfg
        var bootCfg = new[]
        {
           "client",
           "load level_menu"
        };
        File.WriteAllLines(buildPath + "/" + Game.k_BootConfigFilename, bootCfg);
        Debug.Log("  " + Game.k_BootConfigFilename);
    }
    
    [MenuItem("FPS Sample/BuildSystem/macOS/CreateBuildMacOS")]
    public static void CreateBuildMacOs()
    {
        CreateBuildMacOs(false);
    }

    [MenuItem("FPS Sample/BuildSystem/macOS/CreateBuildMacOS-IL2CPP")]
    public static void CreateBuildMacOsIL2CPP()
    {
        CreateBuildMacOs(true);
    }
    static void CreateBuildMacOs(bool useIL2CPP)
    {
        Debug.Log("macOS build started. (" + (useIL2CPP ? "IL2CPP" : "Mono") + ")");
        var target = BuildTarget.StandaloneOSX;
        var buildName = GetBuildName();
        var buildPath = GetBuildPath(target, buildName);
        var bundlePath = GetBundlePath(target, buildPath);
        string executableName = GetAppNameWithExtension(target);

        Directory.CreateDirectory(buildPath);

        if (!BuildBundles(bundlePath, target, true, true, true))
            throw new Exception("BuildBundles failed");
        var res = BuildGame(buildPath, executableName, target, BuildOptions.None, buildName, useIL2CPP);

        if (!res)
            throw new Exception("BuildPipeline.BuildPlayer failed");
        if (res.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new Exception("BuildPipeline.BuildPlayer failed: " + res.ToString());

        Debug.Log("macOS build completed...");
        PostProcessMacOs();
    }

    [MenuItem("FPS Sample/BuildSystem/PS5/CreateBuildPS5")]
    public static void CreateBuildPS5()
    {
        var target = BuildTarget.PS5;
        var buildName = GetBuildName();
        var buildPath = GetBuildPath(target, buildName);
        var bundlePath = GetBundlePath(target, buildPath);
        string executableName = Application.productName;

        Directory.CreateDirectory(buildPath);
        if (!BuildBundles(bundlePath, target, true, true, true))
            throw new Exception("BuildBundles failed");
        var res = BuildGame(buildPath, executableName, target, BuildOptions.None, buildName, true);

        if (!res)
            throw new Exception("BuildPipeline.BuildPlayer failed");
        if (res.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new Exception("BuildPipeline.BuildPlayer failed: " + res.ToString());

        PostProcessBuildPS5();
    }

    [MenuItem("FPS Sample/BuildSystem/PS5/PostProcessBuildPS5")]
    public static void PostProcessBuildPS5()
    {
        var target = BuildTarget.PS5;
        var buildName = GetBuildName();
        var buildPath = GetBuildPath(target, buildName);
        var bootcfgPath = buildPath + "/Build/Media/StreamingAssets/" + Game.k_BootConfigFilename;
        
        // Build boot.cfg
        var bootCfg = new[]
        {
            "client 10.33.32.73"
        };
        
        File.WriteAllLines(bootcfgPath, bootCfg);
        Debug.Log("  " + Game.k_BootConfigFilename);
    }
    
    [MenuItem("FPS Sample/BuildSystem/Xbox/CreateBuildXbox")]
    public static void CreateBuildXbox()
    {
        var target = BuildTarget.GameCoreXboxSeries;
        var buildName = GetBuildName();
        var buildPath = GetBuildPath(target, buildName);
        var bundlePath = GetBundlePath(target, buildPath);
        string executableName = Application.productName;

        Directory.CreateDirectory(buildPath);
        if (!BuildBundles(bundlePath, target, true, true, true))
            throw new Exception("BuildBundles failed");
        var res = BuildGame(buildPath, executableName, target, BuildOptions.None, buildName, true);

        if (!res)
            throw new Exception("BuildPipeline.BuildPlayer failed");
        if (res.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new Exception("BuildPipeline.BuildPlayer failed: " + res.ToString());

        PostProcessBuildXbox();
    }

    [MenuItem("FPS Sample/BuildSystem/Xbox/PostProcessBuildXbox")]
    public static void PostProcessBuildXbox()
    {
        var target = BuildTarget.GameCoreXboxSeries;
        var buildName = GetBuildName();
        var buildPath = GetBuildPath(target, buildName);
        var bootcfgPath = GetBundlePath(target, buildPath) + "/" + Game.k_BootConfigFilename;
        
        // Build boot.cfg
        //"client 10.33.32.14"
        var bootCfg = new[]
        {
            "client 10.33.32.14",
            //"load level_menu"
        };
        
        File.WriteAllLines(bootcfgPath, bootCfg);
        Debug.Log("  " + "Writing "  + bootcfgPath);
    }

    [MenuItem("FPS Sample/BuildSystem/Linux64/PostProcess")]
    public static void PostProcessLinux()
    {
        Debug.Log("Linux build postprocessing...");
        var target = BuildTarget.StandaloneLinux64;
        var buildName = GetBuildName();
        var buildPath = GetBuildPath(target, buildName);
        string executableName = "server-linux.x86_64";


        if (!Directory.Exists(buildPath) || !File.Exists(buildPath + "/" + executableName))
        {
            Debug.Log("No build here: " + buildPath);
            return;
        }

        Debug.Log("Writing config files");

        // Build empty user.cfg
        File.WriteAllLines(buildPath + "/user.cfg", new string[] { });
        Debug.Log("  user.cfg");

        // Build boot.cfg
        var bootCfg = new string[]
        {
           "game.modename assault",
           "serve level_01"
        };
        File.WriteAllLines(buildPath + "/" + Game.k_BootConfigFilename, bootCfg);
        Debug.Log("  " + Game.k_BootConfigFilename);

        Debug.Log("Linux build postprocessing done.");
    }

    [MenuItem("FPS Sample/BuildSystem/Linux64/CreateBuildLinux64")]
    public static void CreateBuildLinux64()
    {
        var target = BuildTarget.StandaloneLinux64;
        var buildName = GetBuildName();
        var buildPath = GetBuildPath(target, buildName);
        string executableName = "server-linux.x86_64";

        Directory.CreateDirectory(buildPath);
        if (!BuildBundles(buildPath, target, true, true, true))
            throw new Exception("BuildBundles failed");
        var res = BuildGame(buildPath, executableName, target, BuildOptions.EnableHeadlessMode, buildName, false);

        if (!res)
            throw new Exception("BuildPipeline.BuildPlayer failed");
        if (res.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new Exception("BuildPipeline.BuildPlayer failed: " + res.ToString());

        GameDebug.Log("Linux build completed...");
        PostProcessLinux();
    }

    // This is just a little convenience for when iterating on Linux specific code
    // Build a full build and then use this to just build the executable into the same build folder.
    [MenuItem("FPS Sample/BuildSystem/Linux64/CreateBuildLinux64_OnlyExecutable")]
    public static void CreateBuildLinux64_OnlyExecutable()
    {
        var target = BuildTarget.StandaloneLinux64;
        var buildName = GetBuildName();
        var buildPath = GetBuildPath(target, buildName);
        string executableName = "server-linux.x86_64";

        Directory.CreateDirectory(buildPath);
        var res = BuildGame(buildPath, executableName, target, BuildOptions.EnableHeadlessMode, buildName, false);

        if (!res)
            throw new Exception("BuildPipeline.BuildPlayer failed");
        if (res.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            throw new Exception("BuildPipeline.BuildPlayer failed: " + res.ToString());

        GameDebug.Log("Linux build completed...");
    }
}
