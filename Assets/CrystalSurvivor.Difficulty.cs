using UnityEngine;

// Shared story and endless difficulty. Hard keeps the original tuning.
// Hell 1-5 sit above Very Hard: each tier multiplies Very Hard's enemy health by 1.35
// and adds damage, spawn pressure and speed on top, and pays more crystal shards.
public sealed partial class CrystalSurvivor
{
    private enum Difficulty { Easy, Hard, VeryHard, Hell1, Hell2, Hell3, Hell4, Hell5 }

    private const string DifficultyKey = "crystal-difficulty";
    private const int HellTiers = 5;
    private static readonly string[] DifficultyNames =
        { "쉬움", "어려움", "매우 어려움", "지옥 1", "지옥 2", "지옥 3", "지옥 4", "지옥 5" };
    private Difficulty gameDifficulty = Difficulty.Hard;

    // 0 below Hell, 1..5 for Hell 1..5.
    private int HellTier => Mathf.Max(0, (int)gameDifficulty - (int)Difficulty.VeryHard);
    private bool IsHell => HellTier > 0;

    // Enemy health and contact/projectile damage.
    private float EnemyHealthScale => gameDifficulty switch
    {
        Difficulty.Easy => .8f, Difficulty.Hard => 1f, Difficulty.VeryHard => 1.3f,
        _ => 1.3f * Mathf.Pow(1.35f, HellTier) // Hell 1: 1.76x ... Hell 5: 5.83x
    };
    private float EnemyDamageScale => gameDifficulty switch
    {
        Difficulty.Easy => .7f, Difficulty.Hard => 1f, Difficulty.VeryHard => 1.3f,
        _ => 1.3f + .2f * HellTier // Hell 1: 1.5x ... Hell 5: 2.3x
    };
    // Multiplies the gap between regular spawns.
    private float SpawnIntervalScale => gameDifficulty switch
    {
        Difficulty.Easy => 1.25f, Difficulty.Hard => 1f, Difficulty.VeryHard => .85f,
        _ => Mathf.Max(.6f, .85f - .05f * HellTier)
    };
    // Multiplies when the first elite, siege ring and swarm arrive, and how often they repeat.
    private float EventDelayScale => gameDifficulty switch
    {
        Difficulty.Easy => 1.5f, Difficulty.Hard => 1f, Difficulty.VeryHard => .8f,
        _ => Mathf.Max(.55f, .8f - .05f * HellTier)
    };
    // Seconds per extra enemy in each spawn group (60 s originally).
    private float GroupGrowthSeconds => gameDifficulty switch
    {
        Difficulty.Easy => 90f, Difficulty.Hard => 60f, Difficulty.VeryHard => 50f,
        _ => Mathf.Max(30f, 50f - 4f * HellTier)
    };
    // Added to every regular enemy's move speed.
    private float EnemySpeedBonus => gameDifficulty == Difficulty.VeryHard ? .25f : IsHell ? .25f + .1f * HellTier : 0f;
    // Crystal shard payout: Hell pays +40% per tier so the harder runs are worth it.
    private float ShardRewardScale => 1f + .4f * HellTier;

    private string DifficultyName => DifficultyNames[(int)gameDifficulty];
    private string DifficultyId => gameDifficulty switch
    {
        Difficulty.Easy => "easy",
        Difficulty.VeryHard => "veryhard",
        Difficulty.Hard => "hard",
        _ => $"hell{HellTier}"
    };

    // D cycles through the difficulties that are open (locked Hell tiers are skipped).
    private void CycleDifficulty()
    {
        var next = (Difficulty)(((int)gameDifficulty + 1) % DifficultyNames.Length);
        if (!IsDifficultyUnlocked(next)) next = Difficulty.Easy;
        SetDifficulty(next);
    }

    private void LoadDifficulty()
    {
        int saved = PlayerPrefs.GetInt(DifficultyKey, (int)Difficulty.Hard);
        gameDifficulty = saved is >= 0 and <= (int)Difficulty.Hell5 ? (Difficulty)saved : Difficulty.Hard;
        if (!IsDifficultyUnlocked(gameDifficulty)) gameDifficulty = Difficulty.VeryHard;
    }

    private void SetDifficulty(Difficulty value, bool save = true)
    {
        gameDifficulty = value;
        if (!save) return;
        PlayerPrefs.SetInt(DifficultyKey, (int)value);
        PlayerPrefs.Save();
    }

    private void TestDifficulty()
    {
        Random.State randomState = Random.state;
        try
        {
            CheckDifficulty(Difficulty.Easy, false, .8f, .7f);
            CheckDifficulty(Difficulty.Hard, false, 1f, 1f);
            CheckDifficulty(Difficulty.VeryHard, true, 1.3f, 1.3f);
            CheckDifficulty(Difficulty.Hell1, true, 1.3f * 1.35f, 1.5f);
            CheckDifficulty(Difficulty.Hell5, true, 1.3f * Mathf.Pow(1.35f, 5), 2.3f);
            SetDifficulty(Difficulty.Hell3, false);
            if (DifficultyName != "지옥 3" || DifficultyId != "hell3" || !Mathf.Approximately(ShardRewardScale, 2.2f))
                throw new System.Exception("Hell 3 name, id or shard reward is wrong");
        }
        finally
        {
            SetDifficulty(Difficulty.Hard, false);
            Random.state = randomState;
        }
    }

    private void CheckDifficulty(Difficulty difficulty, bool endless, float healthScale, float damageScale)
    {
        SetDifficulty(difficulty, false);
        Begin(endless);
        Vector3 spawnAt = actor.position + Vector3.forward * 8f;
        SpawnEnemy(2, spawnAt);
        Enemy boss = enemies[^1];
        SpawnEnemy(RammerKind, spawnAt);
        Enemy rammer = enemies[^1];
        SpawnTreasure(spawnAt);
        if (!Mathf.Approximately(enemies[0].Health, 22f * healthScale) ||
            !Mathf.Approximately(boss.Health, (endless ? 225f : 165f + chapter * 25f) * healthScale) ||
            !Mathf.Approximately(rammer.Health, 49f * healthScale) ||
            !Mathf.Approximately(enemies[^1].Health, 60f * healthScale))
            throw new System.Exception($"{difficulty}: mite, boss, rammer or treasure wisp health was not scaled");

        const float incomingDamage = 20f;
        float healthBefore = hp;
        DamagePlayer(incomingDamage);
        if (!Mathf.Approximately(hp, healthBefore - incomingDamage * damageScale))
            throw new System.Exception($"{difficulty}: player damage was not scaled");
    }
}
