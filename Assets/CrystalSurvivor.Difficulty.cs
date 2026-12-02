using UnityEngine;

// Run difficulty picked on the menu. Hard is the original tuning; Easy softens the endless
// opening (first elite at 42 s, spawns doubling at 60 s, siege at 75 s) for players without gear.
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
}
