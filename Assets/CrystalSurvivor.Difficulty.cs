using UnityEngine;

// Shared story and endless difficulty. Hard keeps the original tuning.
public sealed partial class CrystalSurvivor
{
    private enum Difficulty { Easy, Hard, VeryHard }

    private const string DifficultyKey = "crystal-difficulty";
    private static readonly string[] DifficultyNames = { "쉬움", "어려움", "매우 어려움" };
    private Difficulty gameDifficulty = Difficulty.Hard;

    // Enemy health and contact/projectile damage.
    private float EnemyHealthScale => gameDifficulty switch { Difficulty.Easy => .8f, Difficulty.VeryHard => 1.3f, _ => 1f };
    private float EnemyDamageScale => gameDifficulty switch { Difficulty.Easy => .7f, Difficulty.VeryHard => 1.3f, _ => 1f };
    // Multiplies the gap between regular spawns.
    private float SpawnIntervalScale => gameDifficulty switch { Difficulty.Easy => 1.25f, Difficulty.VeryHard => .85f, _ => 1f };
    // Multiplies when the first elite, siege ring and swarm arrive, and how often they repeat.
    private float EventDelayScale => gameDifficulty switch { Difficulty.Easy => 1.5f, Difficulty.VeryHard => .8f, _ => 1f };
    // Seconds per extra enemy in each spawn group (60 s originally).
    private float GroupGrowthSeconds => gameDifficulty switch { Difficulty.Easy => 90f, Difficulty.VeryHard => 50f, _ => 60f };
    // Added to every regular enemy's move speed.
    private float EnemySpeedBonus => gameDifficulty == Difficulty.VeryHard ? .25f : 0f;

    private string DifficultyName => DifficultyNames[(int)gameDifficulty];
    private string DifficultyId => gameDifficulty switch
    {
        Difficulty.Easy => "easy",
        Difficulty.VeryHard => "veryhard",
        _ => "hard"
    };

    private void CycleDifficulty() =>
        SetDifficulty((Difficulty)(((int)gameDifficulty + 1) % DifficultyNames.Length));

    private void LoadDifficulty()
    {
        int saved = PlayerPrefs.GetInt(DifficultyKey, (int)Difficulty.Hard);
        gameDifficulty = saved is >= 0 and <= (int)Difficulty.VeryHard ? (Difficulty)saved : Difficulty.Hard;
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
