using System.Collections;
using UnityEngine;

// --crystal-skill-capture <SkillId>: cast one skill among a ring of enemies and save frames
// (Build/Captures/CrystalSurvivor-skill-<id>-<n>.png) so an effect can be reviewed frame by frame.
public sealed partial class CrystalSurvivor
{
    private IEnumerator CaptureSkill()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        int at = System.Array.IndexOf(args, "--crystal-skill-capture");
        string name = at >= 0 && at + 1 < args.Length ? args[at + 1] : nameof(SkillId.MagmaEruption);
        if (!System.Enum.TryParse(name, out SkillId skill))
        {
            Debug.LogError($"CRYSTAL_SKILL_CAPTURE unknown skill {name}");
            Application.Quit(1);
            yield break;
        }
        capturingUi = true;
        audioEnabled = false;
        yield return new WaitForSecondsRealtime(.6f);
        Begin(true);
        nextBossTime = nextTreasureTime = nextRockfall = float.MaxValue;
        spawnTimer = 1000f;
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        for (int i = 0; i < 9; i++)
        {
            float angle = i * .7f;
            SpawnEnemy(i % 3 == 0 ? 1 : 0, actor.position + new Vector3(Mathf.Sin(angle) * (3.4f + i % 3), 0, Mathf.Cos(angle) * (3f + i % 2)));
        }
        foreach (Enemy enemy in enemies) enemy.Health = enemy.MaxHealth = 5000f;
        phase = Phase.Playing;
        float[] shots = { .05f, .25f, .6f, 1.5f, 3f };
        int next = 0;
        bool cast = false;
        for (int frame = 0; frame < 260 && next < shots.Length; frame++)
        {
            if (!cast && frame == 3)
            {
                weaponTimer = 1000f;
                cast = TryCastSkill(skill);
                Debug.Log($"CRYSTAL_SKILL_CAPTURE cast {skill} -> {cast}");
            }
            Tick(1f / 60f, Vector3.zero);
            weaponTimer = 1000f;
            yield return null;
            if (cast && elapsed >= shots[next] + 3f / 60f)
            {
                yield return new WaitForEndOfFrame();
                SavePreview($"CrystalSurvivor-skill-{skill}-{next}.png");
                next++;
            }
        }
        Debug.Log("CRYSTAL_SKILL_CAPTURE_DONE");
        Application.Quit(0);
    }
}
