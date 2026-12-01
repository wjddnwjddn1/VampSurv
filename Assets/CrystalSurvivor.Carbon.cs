using System;
using System.Collections;
using UnityEngine;

// Low-poly models made with Gemini (Carbon mode), mixed in beside the Tripo models:
// a playable miner, two enemy variants (cave bat, crystal beetle) and three props.
public sealed partial class CrystalSurvivor
{
    private const string CarbonHero = "miner-hero";
    private GameObject enemyPrefabOverride;

    // The Carbon files face +Z; Tripo humanoid models face -X.
    // Heroes get a +90 turn on actorVisual, so only CarbonHero needs -90 to cancel it.
    // Tripo humanoid enemies have no actorVisual turn, so they get +90 to face +Z.
    private static float CarbonYaw(string model) => model switch
    {
        CarbonHero => -90f,
        "golem" or "crystal-golem" or "toon-mushroom" or "toon-ghost-miner" => 90f,
        _ => 0f
    };

    // Tripo MCP rigs report skinned bounds far larger than the mesh, which shrank them on screen,
    // so those models are sized from their mesh instead.
    private static bool UsesMeshBounds(string model) =>
        model is "dwarf-engineer" or "crystal-golem" or "crystal-spider" or "crystal-boar" || model.StartsWith("toon-");

    // The golem minion should read as the heavy one among the small enemies.
    private static float ModelHeightScale(string model) => model == "crystal-golem" ? 1.65f : 1f;

    private static Bounds ModelBounds(Renderer renderer, bool fromMesh)
    {
        if (!fromMesh || renderer is not SkinnedMeshRenderer skinned || !skinned.sharedMesh) return renderer.bounds;
        Bounds local = skinned.sharedMesh.bounds;
        Transform space = skinned.transform;
        var world = new Bounds(space.TransformPoint(local.center), Vector3.zero);
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 offset = Vector3.Scale(local.extents,
                new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
            world.Encapsulate(space.TransformPoint(local.center + offset));
        }
        return world;
    }

    // The Carbon clips are named "Idle", "Run", "Fly"…; the game asks for "idle", "run", "walk", "shoot", "hurt".
    private static readonly (string From, string To)[] CarbonClipAliases =
    {
        ("Idle", "idle"), ("Run", "run"), ("Walk", "walk"), ("Fly", "walk"),
        ("Mine_Swing", "shoot"), ("Mine_Swing", "hurt"),
        ("Attack_Swoop", "attack"), ("Horn_Charge", "attack"), ("Lantern_Sway", "idle"),
        // Tripo MCP clips
        ("Slash", "shoot"), ("Slash", "attack"), ("Slash", "slash"), ("Idle", "hurt"),
        ("Attack", "shoot"), ("Attack", "slash"), ("Attack", "attack"), ("Cast", "shoot"), ("Cast", "slash")
    };

    private static void AliasCarbonClips(Animation motion)
    {
        if (!motion) return;
        foreach (var (from, to) in CarbonClipAliases)
        {
            AnimationClip clip = motion.GetClip(from);
            if (clip && !motion.GetClip(to)) motion.AddClip(clip, to);
        }
    }

    private GameObject FindModel(GameObject[] models, string name) =>
        Array.Find(models, model => model && model.name == name);

    // --crystal-carbon-capture: a gameplay shot with the Carbon miner, bats, beetles and props,
    // then a close lineup of all six. Both are saved next to the player.
    private IEnumerator CaptureCarbon()
    {
        capturingUi = true;
        audioEnabled = false;
        int heroIndex = Array.FindIndex(Roster, hero => hero.SourceModel == 5);
        GameObject bat = FindModel(wispVariants, "cave-bat");
        GameObject beetle = FindModel(miteVariants, "crystal-beetle");
        Debug.Log($"[CRYSTAL_CARBON] hero {heroes.Length > 5 && heroes[5]} bat {bat != null} beetle {beetle != null}");
        yield return new WaitForSecondsRealtime(.6f);

        if (heroIndex >= 0) selection = heroIndex;
        Begin();
        nextBossTime = nextTreasureTime = nextRockfall = float.MaxValue;
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        for (int i = 0; i < 8; i++)
        {
            float angle = i * .79f;
            enemyPrefabOverride = i % 2 == 0 ? bat : beetle;
            SpawnEnemy(i % 2 == 0 ? 1 : 0, new Vector3(Mathf.Sin(angle) * 6.4f, 0, Mathf.Cos(angle) * 4.6f));
        }
        enemyPrefabOverride = null;
        var stage = new GameObject("Carbon props").transform;
        stage.position = actor.position;
        string[] props = { "scene-31-crystal-cluster", "scene-32-dynamite-crate", "scene-33-mine-lantern-post" };
        for (int i = 0; i < props.Length; i++)
        {
            Transform prop = SpawnModel(FindModel(sceneryModels, props[i]), new Vector3(-4.2f + i * 4.2f, 0f, -3.4f),
                i == 2 ? 1.9f : 1.1f, stage, Mint, false);
            PlayLoop(prop.GetComponentInChildren<Animation>(), "idle");
        }
        phase = Phase.Playing;
        for (int i = 0; i < 40; i++)
        {
            Tick(.016f, i < 20 ? Vector3.right * .4f : Vector3.zero);
            yield return null;
        }
        phase = Phase.Paused;
        yield return new WaitForEndOfFrame();
        SavePreview("CrystalSurvivor-carbon-play.png");

        // Close lineup: hero, bat, beetle, then the three props.
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        Destroy(stage.gameObject);
        var lineup = new GameObject("Carbon lineup").transform;
        lineup.position = actor.position;
        actorVisual.gameObject.SetActive(false);
        (GameObject Model, float Height, string Clip)[] row =
        {
            (heroes.Length > 5 ? heroes[5] : null, 1.6f, "run"), (bat, 1.1f, "walk"), (beetle, 1f, "walk"),
            (FindModel(sceneryModels, props[0]), 1.3f, "idle"), (FindModel(sceneryModels, props[1]), 1f, "idle"),
            (FindModel(sceneryModels, props[2]), 2.1f, "idle"),
            (heroes.Length > 6 ? heroes[6] : null, 1.6f, "run"), (FindModel(miteVariants, "crystal-golem"), 1.2f, "walk"),
            (FindModel(miteVariants, "crystal-spider"), .9f, "walk"), (FindModel(miteVariants, "crystal-boar"), 1f, "walk"),
            (FindModel(sceneryModels, "scene-34-crystal-obelisk"), 1.8f, "idle"),
            (FindModel(sceneryModels, "scene-35-crystal-crate"), 1f, "idle")
        };
        for (int i = 0; i < row.Length; i++)
        {
            bool hero = i == 0 || i == 6;
            Vector3 slot = new(-5f + i % 6 * 2f, 0f, i < 6 ? 1.4f : -1.4f);
            Transform model = SpawnModel(row[i].Model, slot, row[i].Height, lineup, Mint, hero);
            model.localRotation = Quaternion.Euler(0f, hero ? 90f : 0f, 0f) * Quaternion.Euler(0f, -25f, 0f);
            PlayLoop(model.GetComponentInChildren<Animation>(), row[i].Clip);
        }
        modelShowcase = true; // keeps Update from resetting the zoom
        float savedSize = view.orthographicSize;
        Vector3 savedCamera = view.transform.position;
        view.orthographicSize = 5.2f;
        view.transform.position = actor.position + CameraOffset * .6f + new Vector3(0f, .4f, 1.3f);
        yield return new WaitForSecondsRealtime(.5f);
        yield return new WaitForEndOfFrame();
        SavePreview("CrystalSurvivor-carbon-lineup.png");
        Debug.Log("CRYSTAL_CARBON_PASS");
        modelShowcase = false;
        view.orthographicSize = savedSize;
        view.transform.position = savedCamera;
        Application.Quit(0);
    }
}
