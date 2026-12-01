using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildCrystalSurvivor
{
    private const string ScenePath = "Assets/CrystalCavern.unity";

    [MenuItem("Crystal Survivor/Prepare scene")]
    public static void Prepare()
    {
        var names = new[] { "scout", "mage", "warden", "spark", "ember" };
        var carbon = new[] { "miner-hero", "cave-bat", "crystal-beetle", "scene-33-mine-lantern-post",
            "dwarf-engineer", "crystal-golem", "crystal-spider", "crystal-boar" };
        // Cartoon remakes (Tripo MCP) replace the original five heroes when present.
        var toon = names.Select(name => $"toon-{name}").ToArray();
        var cartoon = toon.Concat(new[] { "toon-hunter", "toon-druid", "toon-mushroom", "toon-lizard", "toon-ghost-miner" }).ToArray();
        var heroModels = names.Select(name => Model($"toon-{name}") != null ? $"toon-{name}" : name).ToArray();
        foreach (string name in names.Concat(names.Select(name => $"actions-{name}")).Append("golem").Append("crystal-dwarf").Concat(carbon).Concat(cartoon))
            ImportLegacyAnimation(name);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var game = new GameObject("Crystal Survivor").AddComponent<CrystalSurvivor>();
        var config = new SerializedObject(game);
        config.FindProperty("propShader").objectReferenceValue = Shader.Find("Standard");
        SetModels(config, "heroes", heroModels.Concat(new[] { "miner-hero", "dwarf-engineer", "toon-hunter", "toon-druid", "crystal-dwarf" }).ToArray());
        SetModels(config, "enemyModels", "mite", "wisp", "golem");
        SetModels(config, "miteVariants", "mite-amber", "mite-ice", "mite-jade", "crystal-beetle",
            "crystal-golem", "crystal-spider", "crystal-boar", "toon-mushroom", "toon-lizard");
        SetModels(config, "wispVariants", "wisp-gold", "wisp-red", "cave-bat", "toon-ghost-miner");
        var motions = config.FindProperty("actionClips");
        motions.arraySize = names.Length;
        for (int i = 0; i < names.Length; i++)
        {
            // A cartoon remake has its own skeleton and clips; the old action clips would not bind to it.
            var clips = heroModels[i] != names[i] ? Array.Empty<AnimationClip>()
                : AssetDatabase.LoadAllAssetsAtPath($"Assets/Models/actions-{names[i]}.glb").OfType<AnimationClip>().ToArray();
            var field = motions.GetArrayElementAtIndex(i).FindPropertyRelative("clips");
            field.arraySize = clips.Length;
            for (int j = 0; j < clips.Length; j++)
                field.GetArrayElementAtIndex(j).objectReferenceValue = clips[j];
            Debug.Log($"[CRYSTAL_ASSET] {names[i]} locomotion {Model(names[i])?.GetComponentInChildren<Animation>(true) != null} actions {clips.Length}");
        }
        config.FindProperty("depositModel").objectReferenceValue = Model("deposit");
        config.FindProperty("lanternModel").objectReferenceValue = Model("lantern");
        config.FindProperty("chestModel").objectReferenceValue = Model("chest");
        config.FindProperty("supplyFoxModel").objectReferenceValue = Model("low_poly_fox");
        config.FindProperty("supplyCartModel").objectReferenceValue = Model("offroad_car");
        config.FindProperty("riftIslandModel").objectReferenceValue = Model("floating_island");
        var props = Directory.Exists("Assets/Models")
            ? Directory.GetFiles("Assets/Models", "scene-*.glb").OrderBy(path => path).Select(Path.GetFileNameWithoutExtension).ToArray()
            : Array.Empty<string>();
        SetModels(config, "sceneryModels", props);
        config.ApplyModifiedPropertiesWithoutUndo();
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        PlayerSettings.productName = "Crystal Survivor";
        PlayerSettings.companyName = "Crystal Cavern";
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.colorSpace = ColorSpace.Linear;
        AssetDatabase.SaveAssets();
    }

    private static GameObject Model(string name)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/{name}.glb");
    }

    private static void ImportLegacyAnimation(string name)
    {
        var importer = AssetImporter.GetAtPath($"Assets/Models/{name}.glb");
        if (importer == null) return;
        var settings = new SerializedObject(importer);
        var mode = settings.FindProperty("importSettings.animationMethod");
        if (mode == null) throw new InvalidOperationException($"Missing animation import setting for {name}");
        int legacy = (int)GLTFast.AnimationMethod.Legacy;
        if (mode.intValue == legacy) return;
        mode.intValue = legacy;
        settings.ApplyModifiedPropertiesWithoutUndo();
        importer.SaveAndReimport();
    }

    private static void SetModels(SerializedObject config, string key, params string[] names)
    {
        var field = config.FindProperty(key);
        names = names.Where(name => Model(name) != null).ToArray();
        if (key.EndsWith("Variants") || key == "sceneryModels" || key == "heroes") field.arraySize = names.Length;
        for (int i = 0; i < names.Length; i++)
            field.GetArrayElementAtIndex(i).objectReferenceValue = Model(names[i]);
    }

    [MenuItem("Crystal Survivor/Build Windows player")]
    public static void Windows()
    {
        Prepare();
        Directory.CreateDirectory("Build");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Build/CrystalSurvivor.exe",
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.CompressWithLz4HC
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException($"Windows build failed: {report.summary.result}");
        Debug.Log($"CRYSTAL_BUILD_PASS {report.summary.totalSize} bytes");
    }
}
