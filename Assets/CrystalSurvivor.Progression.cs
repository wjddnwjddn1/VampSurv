using UnityEngine;

// Roguelite progression on top of the permanent upgrades in Meta.cs:
//  - Only a few starter heroes are open. Others are bought with crystal shards or earned through achievements
//    (a hero's weapon only appears in level-up offers once that hero is unlocked, see IsWeaponUnlocked).
//  - Achievements pay one-time shard rewards and give long-term goals (survival times, kills, Hell tiers...).
//  - Test builds (scripting define CRYSTAL_TEST_BUILD, set by the *Test build menu items) open every hero.
public sealed partial class CrystalSurvivor
{
#if CRYSTAL_TEST_BUILD
    private const bool TestBuild = true;
#else
    private const bool TestBuild = false;
#endif

    private const string HeroUnlockPrefix = "crystal-hero-unlocked-";
    private const string AchievementPrefix = "crystal-achievement-";

    // How each hero opens. Starter heroes are always open; Shards > 0 means it can be bought.
    // Heroes with MapsRequired / NeedsDeepMedal keep their story unlocks; Achievement >= 0 means an achievement opens it.
    private readonly struct HeroUnlock
    {
        public readonly bool Starter;
        public readonly int Shards;
        public readonly int Achievement;
        public HeroUnlock(bool starter, int shards = 0, int achievement = -1)
        {
            Starter = starter; Shards = shards; Achievement = achievement;
        }
    }

    // Indexed like Roster.
    private static readonly HeroUnlock[] HeroUnlocks =
    {
        new(true),                 // 0 정찰 광부
        new(true),                 // 1 수정술사
        new(true),                 // 2 동굴 수호자
        new(false, 150),           // 3 전류 기술자
        new(false, 200),           // 4 화로 대장장이
        new(false),                // 5 수정 사수 (2맵 클리어)
        new(false),                // 6 공방 공병 (4맵 클리어)
        new(false),                // 7 균열 감시자 (무한 골렘 3마리)
        new(true),                 // 8 꼬마 광부
        new(false, 300),           // 9 드워프 기술자
        new(false, 400),           // 10 동굴 사냥꾼
        new(false, 500),           // 11 수정 드루이드
        new(false, 0, (int)AchievementId.HellInitiate), // 12 수정 드워프
        new(false, 600)            // 13 모모
    };

    private enum AchievementId
    {
        FirstSteps, GolemHunter, Slayer, Massacre, Survivor5, Survivor10, Legend15, Evolution, LevelThirty,
        Collector, FullParty, MineConquered, VeryHardLegend, HellInitiate, HellConqueror, EndlessHell, Count
    }

    private readonly struct Achievement
    {
        public readonly string Name, Goal;
        public readonly int Reward;
        public Achievement(string name, string goal, int reward)
        {
            Name = name; Goal = goal; Reward = reward;
        }
    }

    private static readonly Achievement[] Achievements =
    {
        new("첫 걸음", "아무 런이나 한 번 마치기", 20),
        new("골렘 사냥꾼", "보스 골렘 처치", 50),
        new("학살자", "한 판에 적 500마리 처치", 60),
        new("대학살", "한 판에 적 2000마리 처치", 150),
        new("생존자", "무한 생존 5분 버티기", 60),
        new("베테랑", "무한 생존 10분 버티기", 120),
        new("전설", "무한 생존 15분 버티기", 250),
        new("진화의 힘", "무기 하나를 진화시키기", 80),
        new("만렙 광부", "한 판에 레벨 30 달성", 100),
        new("수집가", "영웅 6명 해금", 100),
        new("완전한 원정대", "모든 영웅 해금", 300),
        new("광산 정복", "스토리 6맵 모두 클리어", 200),
        new("극한의 광부", "매우 어려움에서 무한 생존 15분", 300),
        new("지옥 입문", "지옥 1 이상에서 무한 생존 10분 (수정 드워프 해금)", 300),
        new("지옥 정복자", "지옥 3 이상에서 무한 생존 15분", 600),
        new("끝없는 지옥", "지옥 5에서 무한 생존 15분", 1500)
    };

    private readonly bool[] achievementCache = new bool[(int)AchievementId.Count];
    private bool achievementsLoaded;
    private float nextAchievementCheck;
    // Achievements finished this session, newest last, for the toast and the achievements screen.
    private readonly System.Collections.Generic.List<int> recentAchievements = new();

    // Tests never touch saved progress.
    private bool ProgressFrozen => smokeTesting || balanceTesting || capturingUi;

    private bool HasAchievement(AchievementId id)
    {
        LoadAchievements();
        return achievementCache[(int)id];
    }

    private void LoadAchievements()
    {
        if (achievementsLoaded) return;
        achievementsLoaded = true;
        for (int i = 0; i < achievementCache.Length; i++)
            achievementCache[i] = PlayerPrefs.GetInt(AchievementPrefix + i, 0) == 1;
    }

    private int AchievementCount
    {
        get
        {
            LoadAchievements();
            int count = 0;
            foreach (bool done in achievementCache) if (done) count++;
            return count;
        }
    }

    // True when a hero is unlocked by progression (starter, bought, or achievement). Story unlocks are checked separately.
    private bool IsHeroOwned(int index)
    {
        if (TestBuild || smokeTesting || balanceTesting) return true;
        HeroUnlock unlock = HeroUnlocks[index];
        if (unlock.Starter) return true;
        if (unlock.Achievement >= 0) return HasAchievement((AchievementId)unlock.Achievement);
        if (unlock.Shards > 0) return PlayerPrefs.GetInt(HeroUnlockPrefix + index, 0) == 1;
        return true; // story-unlocked heroes: MapsRequired / NeedsDeepMedal decide
    }

    private bool CanBuyHero(int index) =>
        index >= 0 && index < HeroUnlocks.Length && HeroUnlocks[index].Shards > 0 && !IsHeroOwned(index);

    private bool BuyHero(int index)
    {
        if (!CanBuyHero(index) || ShardBank < HeroUnlocks[index].Shards) return false;
        shardBank = ShardBank - HeroUnlocks[index].Shards;
        PlayerPrefs.SetInt(ShardKey, shardBank);
        PlayerPrefs.SetInt(HeroUnlockPrefix + index, 1);
        PlayerPrefs.Save();
        PlaySfx(buySound, .6f, 0f);
        ShowBanner("영웅 해금!", Roster[index].Name, Roster[index].Color);
        CheckAchievements();
        return true;
    }

    // What the menu shows under a locked hero.
    private string HeroLockText(int index)
    {
        HeroUnlock unlock = HeroUnlocks[index];
        if (unlock.Achievement >= 0 && !HasAchievement((AchievementId)unlock.Achievement))
            return $"업적: {Achievements[unlock.Achievement].Name}";
        if (unlock.Shards > 0) return $"수정 조각 {unlock.Shards}";
        Hero hero = Roster[index];
        return hero.NeedsDeepMedal ? "무한 골렘 3마리" : $"{hero.MapsRequired}맵 클리어";
    }

    private int UnlockedHeroCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < Roster.Length; i++) if (IsHeroAvailable(i)) count++;
            return count;
        }
    }

    // Called once a second while playing and whenever a run pays out.
    private void CheckAchievements()
    {
        if (ProgressFrozen) return;
        LoadAchievements();
        bool endlessRun = endlessMode && phase != Phase.Menu;
        int hell = HellTier;
        TryAward(AchievementId.GolemHunter, bossesDefeated >= 1);
        TryAward(AchievementId.Slayer, kills >= 500);
        TryAward(AchievementId.Massacre, kills >= 2000);
        TryAward(AchievementId.Survivor5, endlessRun && elapsed >= 300f);
        TryAward(AchievementId.Survivor10, endlessRun && elapsed >= 600f);
        TryAward(AchievementId.Legend15, endlessRun && elapsed >= 900f);
        TryAward(AchievementId.Evolution, weapons.Exists(w => w.Evolved));
        TryAward(AchievementId.LevelThirty, level >= 30);
        int heroes = UnlockedHeroCount;
        TryAward(AchievementId.Collector, heroes >= 6);
        TryAward(AchievementId.FullParty, heroes >= Roster.Length);
        TryAward(AchievementId.MineConquered, clearedChapters >= Chapters.Length);
        TryAward(AchievementId.VeryHardLegend, endlessRun && gameDifficulty >= Difficulty.VeryHard && elapsed >= 900f);
        TryAward(AchievementId.HellInitiate, endlessRun && hell >= 1 && elapsed >= 600f);
        TryAward(AchievementId.HellConqueror, endlessRun && hell >= 3 && elapsed >= 900f);
        TryAward(AchievementId.EndlessHell, endlessRun && hell >= 5 && elapsed >= 900f);
    }

    // Called when a run ends (defeat, victory, map clear or quitting to the menu).
    private void OnRunFinished()
    {
        if (ProgressFrozen) return;
        TryAward(AchievementId.FirstSteps, true);
        CheckAchievements();
    }

    private void UpdateAchievementClock()
    {
        if (elapsed < nextAchievementCheck) return;
        nextAchievementCheck = elapsed + 1f;
        CheckAchievements();
    }

    private void TryAward(AchievementId id, bool condition)
    {
        int index = (int)id;
        if (!condition || achievementCache[index]) return;
        achievementCache[index] = true;
        PlayerPrefs.SetInt(AchievementPrefix + index, 1);
        shardBank = ShardBank + Achievements[index].Reward;
        PlayerPrefs.SetInt(ShardKey, shardBank);
        PlayerPrefs.Save();
        recentAchievements.Add(index);
        ShowBanner($"업적 달성! {Achievements[index].Name}", $"수정 조각 +{Achievements[index].Reward}", Gold);
        PlayJingle(levelUpJingle, .4f);
    }

    private void TestRoguelikeUnlocks()
    {
        // Starter heroes are open; a shard hero and the achievement hero are not (outside tests).
        if (!HeroUnlocks[0].Starter || HeroUnlocks.Length != Roster.Length)
            throw new System.Exception("Hero unlock table does not match the roster");
        if (Achievements.Length != (int)AchievementId.Count)
            throw new System.Exception("Achievement table does not match its ids");
        if (HeroLockText(3) != "수정 조각 150" || !HeroLockText(12).StartsWith("업적"))
            throw new System.Exception("Hero lock text is wrong");
        if (!IsHeroOwned(3)) throw new System.Exception("Tests must see every hero");
    }
}
