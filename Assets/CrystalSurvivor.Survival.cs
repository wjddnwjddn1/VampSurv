using UnityEngine;

// The endless map as a 15-minute survival run: bosses at 5, 10 and 15 minutes, each fought
// inside a crystal ring after the regular enemies are cleared. Beating the 15-minute boss wins
// the run; the player can then keep going with a boss every 5 minutes.
public sealed partial class CrystalSurvivor
{
    private const float SurvivalBossSpacing = 300f;
    private const int SurvivalBossCount = 3;
    private const float ArenaRadius = 12f;
    private const int ArenaEnemyLimit = 30;
    private const float FinalBossHealth = 2f;

    private bool survivalWon;
    private Transform arenaRoot;
    private Vector3 arenaCenter;
    private Enemy finalBoss;
    private float bossWarnedFor = -1f;
    private const string BestSurvivalKey = "crystal-best-survival";
    private readonly float[] bestSurvivalTimes = { -1f, -1f, -1f, -1f, -1f, -1f, -1f, -1f };
    private string CurrentBestSurvivalKey => gameDifficulty == Difficulty.Hard
        ? BestSurvivalKey : $"{BestSurvivalKey}-{DifficultyId}";

    private float BestSurvival
    {
        get
        {
            int index = (int)gameDifficulty;
            if (bestSurvivalTimes[index] < 0f)
                bestSurvivalTimes[index] = PlayerPrefs.GetFloat(CurrentBestSurvivalKey, 0f);
            return bestSurvivalTimes[index];
        }
    }

    private static string Clock(float seconds)
    {
        int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return $"{total / 60:00}:{total % 60:00}";
    }

    // Keeps the longest endless run so the defeat and victory screens can show a record to beat.
    private void RecordSurvivalTime()
    {
        RecordHeroTime();
        if (balanceTesting || !endlessMode || elapsed <= BestSurvival) return;
        bestSurvivalTimes[(int)gameDifficulty] = elapsed;
        if (smokeTesting || capturingUi) return;
        PlayerPrefs.SetFloat(CurrentBestSurvivalKey, elapsed);
        PlayerPrefs.Save();
    }

    private void ResetSurvival()
    {
        survivalWon = false;
        finalBoss = null;
        bossWarnedFor = -1f;
        EndArena();
        if (endlessMode) nextBossTime = SurvivalBossSpacing;
    }

    private bool BossFight => arenaRoot;

    private void UpdateSurvival()
    {
        if (!BossFight && !bossWarnedFor.Equals(nextBossTime) && elapsed >= nextBossTime - 6f && elapsed < nextBossTime)
        {
            bossWarnedFor = nextBossTime;
            bool final = !survivalWon && bossesDefeated == SurvivalBossCount - 1;
            ShowBanner(final ? "최종 보스 접근 중" : "보스 접근 중", "곧 주변 적이 물러나고 결투장이 열립니다");
        }
        if (BossFight || elapsed < nextBossTime || enemies.Exists(e => e.Kind == 2)) return;
        StartBossFight();
    }

    private void StartBossFight()
    {
        bool final = !survivalWon && bossesDefeated == SurvivalBossCount - 1;
        nextBossTime = elapsed + SurvivalBossSpacing;

        // Clear the field so the fight reads clearly; every cleared enemy leaves a little experience.
        int sparks = 0;
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            Enemy enemy = enemies[i];
            if (enemy.Kind == 2) continue;
            if (sparks++ < 30) Spark(enemy.Root.position, Mint);
            DropExperience(enemy.Root.position, 1);
            Remove(enemy.WarningRing);
            Remove(enemy.Root);
            enemies.RemoveAt(i);
        }

        arenaCenter = actor.position;
        arenaCenter.y = 0f;
        arenaRoot = new GameObject("Boss arena").transform;
        arenaRoot.position = arenaCenter;
        const int pillars = 36;
        for (int i = 0; i < pillars; i++)
        {
            float angle = i * Mathf.PI * 2f / pillars;
            var pillar = Shape("Arena crystal", PrimitiveType.Cube,
                new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * ArenaRadius + Vector3.up * .45f,
                new Vector3(.38f, .9f + (i % 3) * .25f, .38f), i % 2 == 0 ? Warning : new Color(.95f, .55f, .3f), arenaRoot);
            pillar.localRotation = Quaternion.Euler(0f, i * 360f / pillars + 45f, 12f * Mathf.Sin(i));
            if (pillar.TryGetComponent<Renderer>(out var renderer))
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        PlayEffect("arena", arenaCenter, ArenaRadius * 2f, () =>
        {
            if (FxReady) FxArena(arenaCenter, ArenaRadius, Warning);
            else Ring(arenaCenter, ArenaRadius, Warning);
        });
        Shake(.35f, .25f);

        Vector3 entry = arenaCenter + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * (ArenaRadius - 3f);
        SpawnEnemy(2, entry);
        Enemy boss = enemies[^1];
        if (final)
        {
            boss.Health = boss.MaxHealth *= FinalBossHealth;
            boss.Root.localScale *= 1.3f;
            finalBoss = boss;
            ShowBanner("최종 보스!", "15분을 버텨냈다면 이것만 쓰러뜨리면 됩니다");
        }
    }

    // Keeps the player inside the crystal ring while a boss fight is on.
    private void KeepInsideArena()
    {
        if (!BossFight) return;
        Vector3 offset = actor.position - arenaCenter;
        offset.y = 0f;
        float limit = ArenaRadius - .6f;
        if (offset.sqrMagnitude <= limit * limit) return;
        Vector3 inside = arenaCenter + offset.normalized * limit;
        actor.position = new Vector3(inside.x, actor.position.y, inside.z);
    }

    private void EndArena()
    {
        if (arenaRoot) Destroy(arenaRoot.gameObject);
        arenaRoot = null;
    }

    private void OnBossDefeated(Enemy boss)
    {
        if (!endlessMode) return;
        EndArena();
        if (boss != finalBoss) return;
        finalBoss = null;
        survivalWon = true;
        phase = Phase.Victory;
        RecordSurvivalTime();
        PayShards(true);
        Sound(upgradeSound);
        PlaySfx(victorySound, .6f, 0f);
    }

    private void ContinueAfterVictory()
    {
        if (phase != Phase.Victory) return;
        phase = Phase.Playing;
        nextBossTime = elapsed + SurvivalBossSpacing;
        ShowToast("무한 모드  ·  5분마다 보스가 옵니다");
    }

    private string SurvivalLabel()
    {
        if (BossFight) return "보스전!";
        if (survivalWon) return $"무한 · 보스 {bossesDefeated + 1}";
        int left = Mathf.Max(0, Mathf.CeilToInt(nextBossTime - elapsed));
        bool final = bossesDefeated == SurvivalBossCount - 1;
        return $"{(final ? "최종 보스" : "보스")}까지 {left / 60}:{left % 60:00}";
    }

    private void DrawVictory()
    {
        Panel("15분 생존 성공!", $"처치 {kills}    레벨 {level}    보스 {bossesDefeated}");
        Label(new(426, 334, 428, 22), ShardLine, 15, Gold, true, TextAnchor.MiddleCenter);
        Label(new(426, 420, 428, 22), DifficultyName, 14, Mint, true, TextAnchor.MiddleCenter);
        if (Button(new(444, 364, 192, 52), "계속 싸우기", Mint, Ink)) ContinueAfterVictory();
        if (Button(new(644, 364, 192, 52), "캐릭터 선택", new(.19f, .24f, .33f), Text)) ShowMenu();
        DrawDamageReport();
    }

    private void TestSurvival()
    {
        Begin(true);
        if (nextBossTime != SurvivalBossSpacing) throw new System.Exception("Survival bosses were not scheduled at 5 minutes");
        for (int i = 0; i < 8; i++) SpawnEnemy(0, actor.position + Vector3.right * (3f + i));
        elapsed = nextBossTime - 3f;
        Tick(.01f, Vector3.zero);
        if (!BannerVisible) throw new System.Exception("Boss warning did not show");
        elapsed = nextBossTime;
        Tick(.01f, Vector3.zero);
        if (!BossFight || enemies.FindAll(e => e.Kind != 2).Count > 1 || !enemies.Exists(e => e.Kind == 2)) throw new System.Exception("Boss arena did not clear the field");
        actor.position = arenaCenter + Vector3.right * (ArenaRadius + 5f);
        Tick(.01f, Vector3.zero);
        if ((actor.position - arenaCenter).magnitude > ArenaRadius) throw new System.Exception("Player left the boss arena");
        for (int boss = 0; boss < SurvivalBossCount; boss++)
        {
            if (boss > 0)
            {
                elapsed = nextBossTime;
                Tick(.01f, Vector3.zero);
            }
            Enemy target = enemies.Find(e => e.Kind == 2);
            if (target == null) throw new System.Exception($"Survival boss {boss + 1} did not spawn");
            if (boss == SurvivalBossCount - 1 && target != finalBoss) throw new System.Exception("Final boss was not marked");
            Hurt(target, 100000f);
            if (BossFight) throw new System.Exception("Boss arena did not close");
        }
        if (phase != Phase.Victory || !survivalWon) throw new System.Exception("Beating the 15-minute boss did not win the run");
        ContinueAfterVictory();
        if (phase != Phase.Playing || nextBossTime <= elapsed) throw new System.Exception("Continuing after the win failed");
    }
}
