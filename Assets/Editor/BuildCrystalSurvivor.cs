using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build;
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
        var cartoon = toon.Concat(new[] { "toon-hunter", "toon-druid", "toon-mushroom", "toon-lizard", "toon-ghost-miner", "toon-momo" }).ToArray();
        var heroModels = names.Select(name => Model($"toon-{name}") != null ? $"toon-{name}" : name).ToArray();
        foreach (string name in names.Concat(names.Select(name => $"actions-{name}")).Append("golem").Append("crystal-dwarf").Concat(carbon).Concat(cartoon))
            ImportLegacyAnimation(name);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var game = new GameObject("Crystal Survivor").AddComponent<CrystalSurvivor>();
        var config = new SerializedObject(game);
        config.FindProperty("propShader").objectReferenceValue = Shader.Find("Standard");
        SetModels(config, "heroes", heroModels.Concat(new[] { "miner-hero", "dwarf-engineer", "toon-hunter", "toon-druid", "crystal-dwarf", "toon-momo" }).ToArray());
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
            Debug.Log($"[CRYSTAL_ASSET] {heroModels[i]} locomotion {Model(heroModels[i])?.GetComponentInChildren<Animation>(true) != null} actions {clips.Length}");
        }
        config.FindProperty("depositModel").objectReferenceValue = Model("deposit");
        config.FindProperty("lanternModel").objectReferenceValue = Model("lantern");
        config.FindProperty("chestModel").objectReferenceValue = Model("chest");
        config.FindProperty("supplyFoxModel").objectReferenceValue = Model("low_poly_fox");
        config.FindProperty("supplyCartModel").objectReferenceValue = Model("offroad_car");
        config.FindProperty("riftIslandModel").objectReferenceValue = Model("floating_island");
        config.FindProperty("rammerModel").objectReferenceValue = Model("rammer");
        config.FindProperty("sentinelModel").objectReferenceValue = Model("sentinel");
        config.FindProperty("turretModel").objectReferenceValue = Model("turret");
        config.FindProperty("mineChargeModel").objectReferenceValue = Model("mine-charge");
        config.FindProperty("whirlwindBladeModel").objectReferenceValue = Model("whirlwind-blade");
        config.FindProperty("relayTowerModel").objectReferenceValue = Model("relay-tower");
        config.FindProperty("rescueLiftModel").objectReferenceValue = Model("rescue-lift");
        config.FindProperty("pumpStationModel").objectReferenceValue = Model("landmark-pump-station");
        config.FindProperty("surveyBeaconModel").objectReferenceValue = Model("landmark-survey-beacon");
        config.FindProperty("breakableClusterModel").objectReferenceValue = Model("breakable-cluster");
        config.FindProperty("floodgateValveModel").objectReferenceValue = Model("floodgate-valve");
        config.FindProperty("magmaBossModel").objectReferenceValue = Model("boss-magma-colossus");
        config.FindProperty("riftBossModel").objectReferenceValue = Model("boss-rift-archon");
        config.FindProperty("cursedShrineModel").objectReferenceValue = Model("cursed-shrine");
        config.FindProperty("supplyDrillPodModel").objectReferenceValue = Model("supply-drill-pod");
        config.FindProperty("goldShardVeinModel").objectReferenceValue = Model("gold-shard-vein");
        config.FindProperty("volatileShockNodeModel").objectReferenceValue = Model("volatile-shock-node");
        SetWindowsIcon(config);
        SetIndexedSceneryModels(config);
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
        EnsureRequiredShaders();
        EnsurePixelFxTextureSettings();
        AssetDatabase.SaveAssets();
    }

    private static void EnsurePixelFxTextureSettings()
    {
        const string dir = "Assets/Resources/Effects";
        if (!Directory.Exists(dir)) return;
        AssetDatabase.Refresh();
        foreach (string file in Directory.GetFiles(dir, "*.png"))
        {
            string assetPath = file.Replace('\\', '/');
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) continue;
            bool ok = importer.textureType == TextureImporterType.Default
                && importer.alphaIsTransparency
                && !importer.mipmapEnabled
                && importer.npotScale == TextureImporterNPOTScale.None
                && importer.filterMode == FilterMode.Point
                && importer.wrapMode == TextureWrapMode.Clamp
                && importer.textureCompression == TextureImporterCompression.Uncompressed;
            if (ok) continue;
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }
    }

    private static void EnsureRequiredShaders()
    {
        var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
        if (assets == null || assets.Length == 0) return;
        var graphics = new SerializedObject(assets[0]);
        var included = graphics.FindProperty("m_AlwaysIncludedShaders");
        if (included == null) return;
        foreach (string shaderName in new[]
        {
            "Standard",
            "Unlit/Texture",
            "Sprites/Default",
            "Crystal/Bloom",
            "Crystal/Particle",
            "Crystal/Toon",
            "Crystal/PixelFxSprite"
        })
        {
            var shader = Shader.Find(shaderName);
            if (!shader) continue;
            bool exists = false;
            for (int i = 0; i < included.arraySize; i++)
            {
                if (included.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                {
                    exists = true;
                    break;
                }
            }
            if (!exists)
            {
                included.InsertArrayElementAtIndex(included.arraySize);
                included.GetArrayElementAtIndex(included.arraySize - 1).objectReferenceValue = shader;
            }
        }
        graphics.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetWindowsIcon(SerializedObject config)
    {
        const string iconPath = "Assets/Branding/CrystalSurvivorIcon.png";
        var importer = AssetImporter.GetAtPath(iconPath) as TextureImporter;
        if (importer != null)
        {
            bool dirty = false;
            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            if (dirty) importer.SaveAndReimport();
        }
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(iconPath);
        if (icon == null) return;
        config.FindProperty("menuLogo").objectReferenceValue = icon;
        var namedTarget = UnityEditor.Build.NamedBuildTarget.Standalone;
        int[] sizes = PlayerSettings.GetIconSizes(namedTarget, IconKind.Any);
        if (sizes != null && sizes.Length > 0)
        {
            var icons = Enumerable.Repeat(icon, sizes.Length).ToArray();
            PlayerSettings.SetIcons(namedTarget, icons, IconKind.Any);
        }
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

    private static void SetIndexedSceneryModels(SerializedObject config)
    {
        var field = config.FindProperty("sceneryModels");
        if (!Directory.Exists("Assets/Models"))
        {
            field.arraySize = 0;
            return;
        }
        var entries = Directory.GetFiles("Assets/Models", "scene-*.glb")
            .Select(Path.GetFileNameWithoutExtension)
            .Select(name =>
            {
                string[] parts = name.Split('-');
                int slot = parts.Length >= 2 && int.TryParse(parts[1], out int num) && num > 0 ? num - 1 : -1;
                return (Slot: slot, Name: name);
            })
            .Where(item => item.Slot >= 0)
            .OrderBy(item => item.Slot)
            .ToArray();
        int count = entries.Length > 0 ? entries[^1].Slot + 1 : 0;
        field.arraySize = count;
        for (int i = 0; i < count; i++) field.GetArrayElementAtIndex(i).objectReferenceValue = null;
        foreach (var item in entries)
            field.GetArrayElementAtIndex(item.Slot).objectReferenceValue = Model(item.Name);
    }

    private static void SetModels(SerializedObject config, string key, params string[] names)
    {
        var field = config.FindProperty(key);
        // Hero slots are fixed indices (Roster.SourceModel), so a missing hero would shift every later hero.
        if (key == "heroes")
        {
            for (int i = 0; i < names.Length; i++)
                if (Model(names[i]) == null)
                    throw new System.InvalidOperationException($"Hero model slot {i} '{names[i]}' is missing (expected Assets/Models/{names[i]}.glb)");
        }
        names = names.Where(name => Model(name) != null).ToArray();
        if (key.EndsWith("Variants") || key == "sceneryModels" || key == "heroes") field.arraySize = names.Length;
        for (int i = 0; i < names.Length; i++)
            field.GetArrayElementAtIndex(i).objectReferenceValue = Model(names[i]);
    }

    [MenuItem("Crystal Survivor/Build Windows player")]
    public static void Windows()
    {
        EnsureBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);
        Prepare();
        Directory.CreateDirectory("Build");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Build/CrystalSurvivor.exe",
            target = BuildTarget.StandaloneWindows64,
            extraScriptingDefines = TestBuildDefines(TestBuildRequested()),
            options = BuildOptions.CompressWithLz4HC
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException($"Windows build failed: {report.summary.result}");
        Debug.Log($"CRYSTAL_BUILD_PASS {report.summary.totalSize} bytes");
    }

    [MenuItem("Crystal Survivor/Build WebGL player")]
    public static void WebGL()
    {
        EnsureBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
        Prepare();
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = false;
        PlayerSettings.WebGL.dataCaching = true;
        PlayerSettings.WebGL.template = "APPLICATION:Default";
        if (Directory.Exists("Build/Web/Build"))
            Directory.Delete("Build/Web/Build", true);
        Directory.CreateDirectory("Build/Web");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Build/Web",
            target = BuildTarget.WebGL,
            extraScriptingDefines = TestBuildDefines(TestBuildRequested()),
            options = BuildOptions.None
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException($"WebGL build failed: {report.summary.result}");
        Debug.Log($"CRYSTAL_WEBGL_BUILD_PASS {report.summary.totalSize} bytes");
    }

    [MenuItem("Crystal Survivor/Build macOS player")]
    public static void MacOS()
    {
        EnsureBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX);
        Prepare();
        Directory.CreateDirectory("Build");
        EditorUserBuildSettings.SetPlatformSettings(
            BuildPipeline.GetBuildTargetName(BuildTarget.StandaloneOSX),
            "Architecture",
            System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64
                ? "ARM64"
                : "x64");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = "Build/CrystalSurvivor.app",
            target = BuildTarget.StandaloneOSX,
            extraScriptingDefines = TestBuildDefines(TestBuildRequested()),
            options = BuildOptions.CompressWithLz4HC
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException($"macOS build failed: {report.summary.result}");
        Debug.Log($"CRYSTAL_BUILD_PASS {report.summary.totalSize} bytes");
    }

    private const string TestDefine = "CRYSTAL_TEST_BUILD";

    private static string[] TestBuildDefines(bool test) => test ? new[] { TestDefine } : Array.Empty<string>();

    private static string[] WithoutLegacyTestDefine(string[] defines) =>
        defines.Where(define => !string.Equals(define.Trim(), TestDefine, StringComparison.Ordinal)).ToArray();

    private static void EnsureBuildTarget(BuildTargetGroup group, BuildTarget target)
    {
        if (!CanBuildTargetInSession(Application.isBatchMode, EditorUserBuildSettings.activeBuildTarget, target))
            throw new InvalidOperationException($"Start a separate Unity batch process with -buildTarget {BuildTargetArgument(target)}.");

        bool removed = false;
        foreach (var named in new[] { NamedBuildTarget.Standalone, NamedBuildTarget.WebGL, NamedBuildTarget.Android })
        {
            string[] defines = (PlayerSettings.GetScriptingDefineSymbols(named) ?? "").Split(';');
            string[] cleaned = WithoutLegacyTestDefine(defines);
            if (cleaned.Length == defines.Length) continue;
            PlayerSettings.SetScriptingDefineSymbols(named, string.Join(";", cleaned));
            removed = true;
        }
        if (removed)
        {
            AssetDatabase.SaveAssets();
            throw new InvalidOperationException($"Removed the legacy {TestDefine} PlayerSettings symbol. Run the build again after Unity recompiles.");
        }

        if (EditorUserBuildSettings.activeBuildTarget != target &&
            (!EditorUserBuildSettings.SwitchActiveBuildTarget(group, target) || EditorUserBuildSettings.activeBuildTarget != target))
            throw new InvalidOperationException($"Could not switch the active Unity build target to {target}.");
    }

    private static bool CanBuildTargetInSession(bool batch, BuildTarget active, BuildTarget requested) =>
        !batch || active == requested;

    private static string BuildTargetArgument(BuildTarget target) => target switch
    {
        BuildTarget.StandaloneWindows64 => "Win64",
        BuildTarget.StandaloneOSX => "OSXUniversal",
        _ => target.ToString()
    };

    private static bool TestBuildRequested() =>
        Array.IndexOf(Environment.GetCommandLineArgs(), "--crystal-test-build") >= 0;

    private static (string Version, int? Code) AndroidVersionOverrides(string version, string code)
    {
        version = version?.Trim();
        if (version != null && !Regex.IsMatch(version, @"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z"))
            throw new ArgumentException("CRYSTAL_ANDROID_VERSION must use major.minor.patch.");
        if (code == null) return (version, null);
        if (!int.TryParse(code.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) || parsed <= 0)
            throw new ArgumentException("CRYSTAL_ANDROID_VERSION_CODE must be a positive integer.");
        return (version, parsed);
    }

    private static bool RequireAndroidSigning(bool test, bool hasKeystore, string password, string alias, string aliasPassword)
    {
        bool complete = hasKeystore && !string.IsNullOrWhiteSpace(password) &&
            !string.IsNullOrWhiteSpace(alias) && !string.IsNullOrWhiteSpace(aliasPassword);
        if (!complete && !test)
            throw new InvalidOperationException("Android release signing requires an existing CRYSTAL_ANDROID_KEYSTORE and CRYSTAL_ANDROID_KEYSTORE_PASS, CRYSTAL_ANDROID_KEYALIAS, CRYSTAL_ANDROID_KEYALIAS_PASS.");
        return complete;
    }

    public static void SmokeBuildOptions()
    {
        static void ExpectFailure<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException($"Expected {typeof(T).Name}.");
        }

        if (AndroidVersionOverrides(null, null) != (null, (int?)null) ||
            AndroidVersionOverrides(" 1.2.3 ", "4") != ("1.2.3", (int?)4) ||
            AndroidVersionOverrides(null, "5") != (null, (int?)5))
            throw new InvalidOperationException("Android version settings should be overridden only when supplied.");
        ExpectFailure<ArgumentException>(() => AndroidVersionOverrides("1.2", null));
        ExpectFailure<ArgumentException>(() => AndroidVersionOverrides("1.02.3", null));
        ExpectFailure<ArgumentException>(() => AndroidVersionOverrides(null, "0"));
        ExpectFailure<ArgumentException>(() => AndroidVersionOverrides(null, "2147483648"));

        if (TestBuildDefines(false).Length != 0 ||
            !TestBuildDefines(true).SequenceEqual(new[] { TestDefine }) ||
            !WithoutLegacyTestDefine(new[] { "CUSTOM", TestDefine, " " + TestDefine }).SequenceEqual(new[] { "CUSTOM" }))
            throw new InvalidOperationException("Player build defines leaked into the project symbol list.");

        if (!CanBuildTargetInSession(true, BuildTarget.Android, BuildTarget.Android) ||
            CanBuildTargetInSession(true, BuildTarget.Android, BuildTarget.WebGL) ||
            !CanBuildTargetInSession(false, BuildTarget.Android, BuildTarget.WebGL))
            throw new InvalidOperationException("A batch session must build only its active target.");

        if (RequireAndroidSigning(true, false, null, null, null) ||
            !RequireAndroidSigning(false, true, "test", "test", "test"))
            throw new InvalidOperationException("Android test and release builds have different signing requirements.");
        ExpectFailure<InvalidOperationException>(() => RequireAndroidSigning(false, true, "test", "test", null));
        ExpectFailure<InvalidOperationException>(() => RequireAndroidSigning(false, false, "test", "test", "test"));
        Debug.Log("CRYSTAL_BUILD_OPTIONS_SMOKE_PASS");
    }

    [MenuItem("Crystal Survivor/Build Android APK")]
    public static void Android()
    {
        EnsureBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        bool test = TestBuildRequested();
        var version = AndroidVersionOverrides(Environment.GetEnvironmentVariable("CRYSTAL_ANDROID_VERSION"),
            Environment.GetEnvironmentVariable("CRYSTAL_ANDROID_VERSION_CODE"));
        string keystore = Environment.GetEnvironmentVariable("CRYSTAL_ANDROID_KEYSTORE")?.Trim();
        string password = Environment.GetEnvironmentVariable("CRYSTAL_ANDROID_KEYSTORE_PASS");
        string alias = Environment.GetEnvironmentVariable("CRYSTAL_ANDROID_KEYALIAS")?.Trim();
        string aliasPassword = Environment.GetEnvironmentVariable("CRYSTAL_ANDROID_KEYALIAS_PASS");
        bool signed = RequireAndroidSigning(test, File.Exists(keystore), password, alias, aliasPassword);
        Prepare();
        Directory.CreateDirectory("Build");
        EditorUserBuildSettings.buildAppBundle = false;
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.crystalcavern.crystalsurvivor");
        PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)26;
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;

        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Branding/CrystalSurvivorIcon.png");
        if (icon != null)
        {
            var androidTarget = UnityEditor.Build.NamedBuildTarget.Android;
            int[] sizes = PlayerSettings.GetIconSizes(androidTarget, IconKind.Any);
            if (sizes != null && sizes.Length > 0)
                PlayerSettings.SetIcons(androidTarget, Enumerable.Repeat(icon, sizes.Length).ToArray(), IconKind.Any);

            // Populate Android 8+ Adaptive Icon foreground & background layers via reflection so compilation
            // still succeeds on machines without the Android Build Support module installed.
            var kindType = Type.GetType("UnityEditor.Android.AndroidPlatformIconKind, UnityEditor.Android.Extensions");
            object adaptiveObj =
                kindType?.GetField("Adaptive", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null)
                ?? kindType?.GetProperty("Adaptive", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.GetValue(null);
            if (adaptiveObj is PlatformIconKind adaptiveKind)
            {
                PlatformIcon[] adaptiveIcons = PlayerSettings.GetPlatformIcons(androidTarget, adaptiveKind);
                if (adaptiveIcons != null && adaptiveIcons.Length > 0)
                {
                    foreach (PlatformIcon slot in adaptiveIcons)
                        slot.SetTextures(icon, icon);
                    PlayerSettings.SetPlatformIcons(androidTarget, adaptiveKind, adaptiveIcons);
                }
            }
            AssetDatabase.SaveAssets();
        }

        var previousVersion = (PlayerSettings.bundleVersion, PlayerSettings.Android.bundleVersionCode);
        var previousSigning = (PlayerSettings.Android.useCustomKeystore, PlayerSettings.Android.keystoreName,
            PlayerSettings.Android.keystorePass, PlayerSettings.Android.keyaliasName, PlayerSettings.Android.keyaliasPass);
        BuildReport report;
        try
        {
            if (version.Version != null) PlayerSettings.bundleVersion = version.Version;
            if (version.Code.HasValue) PlayerSettings.Android.bundleVersionCode = version.Code.Value;
            PlayerSettings.Android.useCustomKeystore = signed;
            if (signed)
            {
                PlayerSettings.Android.keystoreName = keystore;
                PlayerSettings.Android.keystorePass = password;
                PlayerSettings.Android.keyaliasName = alias;
                PlayerSettings.Android.keyaliasPass = aliasPassword;
            }
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Build/CrystalSurvivor.apk",
                target = BuildTarget.Android,
                extraScriptingDefines = TestBuildDefines(test),
                options = BuildOptions.CompressWithLz4HC
            });
        }
        finally
        {
            (PlayerSettings.bundleVersion, PlayerSettings.Android.bundleVersionCode) = previousVersion;
            (PlayerSettings.Android.useCustomKeystore, PlayerSettings.Android.keystoreName,
                PlayerSettings.Android.keystorePass, PlayerSettings.Android.keyaliasName,
                PlayerSettings.Android.keyaliasPass) = previousSigning;
        }
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException($"Android build failed: {report.summary.result}");
        Debug.Log($"CRYSTAL_ANDROID_BUILD_PASS {report.summary.totalSize} bytes");
    }

    [MenuItem("Crystal Survivor/Build Web + Android + Windows")]
    public static void ReleaseAll()
    {
        var builds = new (BuildTarget Target, Action Build)[]
        {
            (BuildTarget.WebGL, WebGL), (BuildTarget.Android, Android), (BuildTarget.StandaloneWindows64, Windows)
        };
        bool batch = Application.isBatchMode;
        BuildTarget active = EditorUserBuildSettings.activeBuildTarget;
        foreach (var build in builds)
        {
            if (!CanBuildTargetInSession(batch, active, build.Target))
                Debug.Log($"Skipping {build.Target}. Run a separate batch with -buildTarget {BuildTargetArgument(build.Target)} -executeMethod BuildCrystalSurvivor.{build.Build.Method.Name}.");
        }
        if (batch && !builds.Any(build => build.Target == active))
            throw new InvalidOperationException($"ReleaseAll does not include the active batch build target {active}.");
        foreach (var build in builds)
            if (CanBuildTargetInSession(batch, active, build.Target)) build.Build();
    }
}
