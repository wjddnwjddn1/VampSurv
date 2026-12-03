using UnityEngine;

// Per-hero challenge sets ("영웅 도전"): three goals for every hero, so each one is worth playing.
//  1. Defeat a boss golem with this hero                     -> 40 shards
//  2. Survive 15 min endless (or clear a story map) on Very Hard or above -> 100 shards
//  3. Survive 15 min endless (or clear a story map) on Hell 3 or above    -> 200 shards
// All three make the hero "숙련": +5% damage for that hero from then on, and a gold star row on its card.
// Daily expeditions borrow heroes, so they never count.
public sealed partial class CrystalSurvivor
{
    private const string HeroFeatPrefix = "crystal-hero-feats-";
    private const int HeroFeatCount = 3;
    private static readonly string[] HeroFeatNames = { "보스 처치", "매우 어려움 클리어", "지옥 3 클리어" };
    private static readonly int[] HeroFeatRewards = { 40, 100, 200 };
    private const float MasteryDamageBonus = .05f;

    private int HeroFeatMask(int hero) => PlayerPrefs.GetInt(HeroFeatPrefix + hero, 0);
    private static int FeatCount(int mask) => (mask & 1) + (mask >> 1 & 1) + (mask >> 2 & 1);
    private bool IsHeroMastered(int hero) => !smokeTesting && !balanceTesting && FeatCount(HeroFeatMask(hero)) == HeroFeatCount;

    private bool CountsForHeroFeats => !ProgressFrozen && !dailyRun.HasValue;

    // Once a second while playing (from CheckAchievements).
    private void CheckHeroFeats(bool endlessRun)
    {
        if (!CountsForHeroFeats) return;
        if (bossesDefeated >= 1) AwardHeroFeat(selection, 0);
        if (endlessRun && elapsed >= 900f && gameDifficulty >= Difficulty.VeryHard) AwardHeroFeat(selection, 1);
        if (endlessRun && elapsed >= 900f && HellTier >= 3) AwardHeroFeat(selection, 2);
    }

    // A cleared run (story map exit or 15-minute endless win).
    private void CheckHeroFeatsOnClear()
    {
        if (!CountsForHeroFeats) return;
        if (gameDifficulty >= Difficulty.VeryHard) AwardHeroFeat(selection, 1);
        if (HellTier >= 3) AwardHeroFeat(selection, 2);
    }

    private void AwardHeroFeat(int hero, int feat)
    {
        int mask = HeroFeatMask(hero);
        if ((mask & (1 << feat)) != 0) return;
        mask |= 1 << feat;
        PlayerPrefs.SetInt(HeroFeatPrefix + hero, mask);
        shardBank = ShardBank + HeroFeatRewards[feat];
        PlayerPrefs.SetInt(ShardKey, shardBank);
        PlayerPrefs.Save();
        bool mastered = FeatCount(mask) == HeroFeatCount;
        ShowBanner(mastered ? $"{Roster[hero].Name} 숙련!" : "영웅 도전 달성!",
            mastered ? $"이 영웅의 피해 +{Mathf.RoundToInt(MasteryDamageBonus * 100)}% (영구)  ·  수정 조각 +{HeroFeatRewards[feat]}"
                     : $"{Roster[hero].Name} · {HeroFeatNames[feat]}   수정 조각 +{HeroFeatRewards[feat]}", Gold);
    }

    private static string FeatStars(int mask) =>
        ((mask & 1) != 0 ? "★" : "☆") + ((mask & 2) != 0 ? "★" : "☆") + ((mask & 4) != 0 ? "★" : "☆");

    // Stars under the clear stamp on the hero card (nothing until the first feat).
    private void DrawHeroFeatStars(Rect row, int hero)
    {
        int mask = HeroFeatMask(hero);
        if (mask == 0) return;
        Label(new(row.xMax - 52, row.y + 20, 46, 15), FeatStars(mask), 11, Gold, true, TextAnchor.MiddleCenter);
    }

    private string HeroFeatLine(int hero)
    {
        int mask = HeroFeatMask(hero);
        var parts = new string[HeroFeatCount];
        for (int i = 0; i < HeroFeatCount; i++)
            parts[i] = ((mask & (1 << i)) != 0 ? "★ " : "☆ ") + HeroFeatNames[i];
        string line = $"영웅 도전  {string.Join("  ·  ", parts)}";
        return FeatCount(mask) == HeroFeatCount ? line + "  ·  숙련 피해 +5%" : line;
    }

    private void TestHeroFeats()
    {
        if (FeatStars(0b101) != "★☆★" || FeatCount(0b111) != 3 || FeatCount(0b010) != 1)
            throw new System.Exception("Hero feat stars or count are wrong");
        if (IsHeroMastered(0)) throw new System.Exception("Tests must not apply hero mastery");
        if (HeroFeatNames.Length != HeroFeatCount || HeroFeatRewards.Length != HeroFeatCount)
            throw new System.Exception("Hero feat tables do not match");
    }
}
