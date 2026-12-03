using UnityEngine;

// Difficulty ladder and per-hero records (the "clear stamp" idea from the meta benchmark):
//  - Hell 1 opens after 10 minutes of endless survival on Very Hard (or clearing the last story map on Very Hard).
//    Hell N+1 opens after surviving 15 minutes on Hell N (or clearing the last story map on Hell N).
//  - Every hero remembers the highest difficulty it has cleared (a 15-minute endless win or any story map clear)
//    and its best endless survival time. The menu shows that as a coloured stamp on the hero card.
//  - The first clear of each hero x difficulty pays a shard bonus (30 x step). Clearing a high step at once also
//    pays every lower step that hero had not cleared yet.
public sealed partial class CrystalSurvivor
{
    private const string HellUnlockedKey = "crystal-hell-unlocked";
    private const string HeroBestPrefix = "crystal-hero-best-";
    private const string HeroClearMaskPrefix = "crystal-hero-clears-";
    private const string HeroTimePrefix = "crystal-hero-time-";
    private const int FirstClearShardStep = 30;

    private int hellUnlocked = -1;

    private int HellUnlocked
    {
        get
        {
            if (hellUnlocked < 0) hellUnlocked = Mathf.Clamp(PlayerPrefs.GetInt(HellUnlockedKey, 0), 0, HellTiers);
            return hellUnlocked;
        }
    }

    private bool IsDifficultyUnlocked(Difficulty difficulty) =>
        difficulty <= Difficulty.VeryHard || TestBuild || smokeTesting || balanceTesting ||
        (int)difficulty - (int)Difficulty.VeryHard <= HellUnlocked;

    private static string HellUnlockCondition(int tier) => tier <= 1
        ? "매우 어려움 무한 생존 10분"
        : $"지옥 {tier - 1} 무한 생존 15분";

    private void UnlockHellTier(int tier)
    {
        tier = Mathf.Min(tier, HellTiers);
        if (ProgressFrozen || tier <= HellUnlocked) return;
        hellUnlocked = tier;
        PlayerPrefs.SetInt(HellUnlockedKey, tier);
        PlayerPrefs.Save();
        ShowBanner($"지옥 {tier} 개방!", "메뉴의 지옥 버튼으로 도전할 수 있습니다", new Color(1f, .32f, .30f));
    }

    // Called from CheckAchievements once a second while playing.
    private void CheckLadder(bool endlessRun)
    {
        if (!endlessRun) return;
        if (gameDifficulty == Difficulty.VeryHard && elapsed >= 600f) UnlockHellTier(1);
        if (IsHell && elapsed >= 900f) UnlockHellTier(HellTier + 1);
    }

    // A cleared run: a 15-minute endless win or a story map clear.
    private void OnRunCleared()
    {
        if (ProgressFrozen) return;
        RecordHeroClear(selection, (int)gameDifficulty);
        CheckHeroFeatsOnClear();
        bool finalMap = !endlessMode && chapter == Chapters.Length - 1;
        if (finalMap && gameDifficulty == Difficulty.VeryHard) UnlockHellTier(1);
        if (finalMap && IsHell) UnlockHellTier(HellTier + 1);
    }

    private int HeroBestDifficulty(int hero) => PlayerPrefs.GetInt(HeroBestPrefix + hero, 0) - 1;
    private float HeroBestTime(int hero) => PlayerPrefs.GetFloat(HeroTimePrefix + hero, 0f);

    // Pays the first-clear bonus for every step up to `difficulty` this hero had not cleared. Returns the shards paid.
    private int FirstClearReward(ref int mask, int difficulty)
    {
        int paid = 0;
        for (int step = 0; step <= difficulty; step++)
        {
            if ((mask & (1 << step)) != 0) continue;
            mask |= 1 << step;
            paid += FirstClearShardStep * (step + 1);
        }
        return paid;
    }

    private void RecordHeroClear(int hero, int difficulty)
    {
        if (HeroBestDifficulty(hero) < difficulty) PlayerPrefs.SetInt(HeroBestPrefix + hero, difficulty + 1);
        int mask = PlayerPrefs.GetInt(HeroClearMaskPrefix + hero, 0);
        int paid = FirstClearReward(ref mask, difficulty);
        PlayerPrefs.SetInt(HeroClearMaskPrefix + hero, mask);
        if (paid > 0)
        {
            shardBank = ShardBank + paid;
            PlayerPrefs.SetInt(ShardKey, shardBank);
            ShowBanner("첫 클리어 보상!", $"{Roster[hero].Name} · {DifficultyNames[difficulty]}   수정 조각 +{paid}", Gold);
        }
        PlayerPrefs.Save();
    }

    private void RecordHeroTime()
    {
        if (ProgressFrozen || !endlessMode || elapsed <= HeroBestTime(selection)) return;
        PlayerPrefs.SetFloat(HeroTimePrefix + selection, elapsed);
        PlayerPrefs.Save();
    }

    private static string DifficultyStamp(int difficulty) => difficulty switch
    {
        0 => "쉬움",
        1 => "어려움",
        2 => "매우",
        _ => $"지옥{difficulty - 2}"
    };

    private static Color DifficultyColor(int difficulty) => difficulty switch
    {
        0 => new Color(.45f, .86f, .55f),
        1 => new Color(.40f, .72f, 1f),
        2 => new Color(.78f, .52f, 1f),
        _ => Color.Lerp(new Color(1f, .55f, .30f), new Color(1f, .18f, .22f), (difficulty - 3) / 4f)
    };

    // Small stamp in the hero card's top-right corner: the highest difficulty this hero has cleared.
    private void DrawHeroStamp(Rect row, int hero)
    {
        int best = HeroBestDifficulty(hero);
        if (best < 0) return;
        Rect stamp = new(row.xMax - 52, row.y + 4, 46, 15);
        RoundFill(stamp, DifficultyColor(best), 7f);
        Label(stamp, DifficultyStamp(best), 10, Ink, true, TextAnchor.MiddleCenter);
    }

    private string HeroRecordLine(int hero)
    {
        int best = HeroBestDifficulty(hero);
        float time = HeroBestTime(hero);
        string clear = best >= 0 ? $"최고 클리어 {DifficultyNames[best]}" : "아직 클리어 기록 없음";
        return time > 0f ? $"{clear}  ·  무한 최고 {Clock(time)}" : clear;
    }

    private void TestLadder()
    {
        int mask = 0;
        if (FirstClearReward(ref mask, 3) != 30 + 60 + 90 + 120 || mask != 0b1111)
            throw new System.Exception("First clear reward did not pay every lower step once");
        if (FirstClearReward(ref mask, 2) != 0 || FirstClearReward(ref mask, 4) != 150)
            throw new System.Exception("First clear reward paid a step twice or skipped one");
        if (HellUnlockCondition(1) != "매우 어려움 무한 생존 10분" || HellUnlockCondition(3) != "지옥 2 무한 생존 15분")
            throw new System.Exception("Hell unlock condition text is wrong");
        if (DifficultyStamp(2) != "매우" || DifficultyStamp(7) != "지옥5")
            throw new System.Exception("Difficulty stamp text is wrong");
        if (!IsDifficultyUnlocked(Difficulty.Hell5)) throw new System.Exception("Tests must see every difficulty");
    }
}
