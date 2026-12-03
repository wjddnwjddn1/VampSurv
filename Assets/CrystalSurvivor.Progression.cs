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
    // Heroes without a shard price or achievement use their existing story unlocks.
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
        new(false, 150, (int)AchievementId.Slayer),      // 3 전류 기술자
        new(false, 200, (int)AchievementId.Survivor5),   // 4 화로 대장장이
        new(false),                // 5 수정 사수 (2맵 클리어)
        new(false),                // 6 공방 공병 (4맵 클리어)
        new(false),                // 7 균열 감시자 (무한 골렘 3마리)
        new(true),                 // 8 꼬마 광부
        new(false, 300, (int)AchievementId.GolemHunter), // 9 드워프 기술자
        new(false, 400, (int)AchievementId.Massacre),    // 10 동굴 사냥꾼
        new(false, 500, (int)AchievementId.Survivor10),  // 11 수정 드루이드
        new(false, 0, (int)AchievementId.HellInitiate),  // 12 수정 드워프
        new(false, 600, (int)AchievementId.LevelThirty)  // 13 모모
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
        new("지옥 입문", "지옥 1 이상에서 무한 생존 10분", 300),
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
        // Most heroes open either way: buy them with shards, or earn them through their achievement.
        if (unlock.Achievement >= 0 && HasAchievement((AchievementId)unlock.Achievement)) return true;
        if (unlock.Shards > 0) return PlayerPrefs.GetInt(HeroUnlockPrefix + index, 0) == 1;
        if (unlock.Achievement >= 0) return false;
        return true; // story-unlocked heroes: MapsRequired / NeedsDeepMedal decide
    }

    // A smoke run supplies its own ownership and balance while sharing the purchase checks.
    private sealed class HeroPurchaseTestState
    {
        public int Balance;
        public readonly bool[] Owned = new bool[HeroUnlocks.Length];
    }

    private bool CanBuyHero(int index, HeroPurchaseTestState testState = null) =>
        index >= 0 && index < HeroUnlocks.Length && HeroUnlocks[index].Shards > 0 &&
        !(testState?.Owned[index] ?? IsHeroOwned(index));

    private bool BuyHero(int index, HeroPurchaseTestState testState = null)
    {
        if ((testState == null && ProgressFrozen) || !CanBuyHero(index, testState)) return false;
        int balance = testState?.Balance ?? ShardBank;
        int cost = HeroUnlocks[index].Shards;
        if (balance < cost) return false;
        balance -= cost;
        if (testState != null)
        {
            testState.Balance = balance;
            testState.Owned[index] = true;
            return true;
        }
        shardBank = balance;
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
        if (unlock.Achievement >= 0 && unlock.Shards > 0)
            return $"조각 {unlock.Shards} · 업적 {Achievements[unlock.Achievement].Name}";
        if (unlock.Achievement >= 0)
            return $"업적: {Achievements[unlock.Achievement].Name}";
        if (unlock.Shards > 0) return $"수정 조각 {unlock.Shards}";
        Hero hero = Roster[index];
        return hero.NeedsDeepMedal ? "무한 골렘 3마리" : $"{hero.MapsRequired}맵 클리어";
    }

    private void DrawMenuHeroDetails(int index)
    {
        Hero hero = Roster[index];
        HeroClassSpec spec = HeroClassSpecs[index];
        var skill = SkillCatalog[(int)spec.ExclusiveSkill];
        Rect frame = new(766, 309, 52, 52);
        RoundFill(new(frame.x - 2, frame.y - 2, frame.width + 4, frame.height + 4), Fade(hero.Color, .75f), 14f);
        RoundFill(frame, new Color(.08f, .12f, .20f), 12f);
        if (!DrawIcon($"portrait_{index}", new Rect(frame.x + 2, frame.y + 2, 48, 48), IsHeroAvailable(index) ? 1f : .55f))
        {
            Texture2D fallback = GetHeroGlyphIcon(index);
            if (fallback) GUI.DrawTexture(new Rect(frame.x + 6, frame.y + 6, 40, 40), fallback, ScaleMode.ScaleToFit, true);
        }
        Label(new(828, 309, 374, 22), $"{hero.Name}  ·  {spec.Archetype}", 15, Mint, true);
        Label(new(828, 331, 374, 32), hero.Power, 25, hero.Color, true);
        Label(new(766, 365, 436, 22), hero.Description, 14, Text);
        Label(new(766, 385, 436, 20), $"고유 특성: {spec.Trait}", 12, Sky, true);
        Label(new(766, 405, 436, 20), $"전용 스킬: {skill.Name} — {skill.Effect}", 12, Gold, true);
        if (IsHeroAvailable(index))
        {
            int best = HeroBestDifficulty(index);
            Label(new(766, 429, 436, 22), HeroRecordLine(index), 14, best >= 0 ? DifficultyColor(best) : Muted, true);
            Label(new(766, 451, 436, 20), HeroFeatLine(index), 12, IsHeroMastered(index) ? Gold : Muted, true);
            return;
        }

        HeroUnlock unlock = HeroUnlocks[index];
        if (CanBuyHero(index))
        {
            bool affordable = ShardBank >= unlock.Shards;
            if (Button(new(766, 429, 264, 44), $"수정 조각 {unlock.Shards}으로 해금", Gold, Ink, affordable) &&
                BuyHero(index))
                Select(index);
            Label(new(1042, 429, 160, 44), $"보유 {ShardBank:N0}개", 17, affordable ? Gold : Muted, true,
                TextAnchor.MiddleRight);
        }
        else
        {
            string condition = unlock.Achievement >= 0
                ? $"‘{Achievements[unlock.Achievement].Name}’ 업적 달성 · {Achievements[unlock.Achievement].Goal}"
                : HeroLockText(index);
            Label(new(766, 429, 436, 44), $"해금 조건  ·  {condition}", 14, Muted, true, wrap: true);
        }
    }

    private static readonly Rect AchievementViewport = new(250, 156, 780, 418);
    private const float AchievementRowStep = 84f;
    private const float AchievementRowHeight = 76f;
    private static float AchievementListHeight => ((Achievements.Length + 1) / 2 - 1) * AchievementRowStep + AchievementRowHeight;
    private static float AchievementScrollMax => Mathf.Max(0f, AchievementListHeight - AchievementViewport.height);
    private float achievementScroll;
    private int achievementFinger = -1;

    private void OpenAchievements()
    {
        achievementScroll = 0f;
        achievementFinger = -1;
        phase = Phase.Achievements;
    }

    private void ScrollAchievements(float delta) =>
        achievementScroll = Mathf.Clamp(achievementScroll + delta, 0f, AchievementScrollMax);

    private void UpdateAchievementScroll()
    {
        if (Input.GetKeyDown(KeyCode.DownArrow)) ScrollAchievements(AchievementRowStep);
        if (Input.GetKeyDown(KeyCode.UpArrow)) ScrollAchievements(-AchievementRowStep);
        if (Input.touchCount > 0)
        {
            GetGuiLayout(out float scale, out Vector2 offset, out _);
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.fingerId == achievementFinger)
                {
                    if (touch.phase == TouchPhase.Moved) ScrollAchievements(touch.deltaPosition.y / scale);
                    if (touch.phase is TouchPhase.Ended or TouchPhase.Canceled) achievementFinger = -1;
                    return;
                }
                if (achievementFinger == -1 && touch.phase == TouchPhase.Began &&
                    AchievementViewport.Contains((new Vector2(touch.position.x, Screen.height - touch.position.y) - offset) / scale))
                {
                    achievementFinger = touch.fingerId;
                    return;
                }
            }
        }
        achievementFinger = -1;
    }

    private void DrawAchievements()
    {
        Fill(guiScreenBounds, new(.018f, .027f, .049f, .86f));
        RoundFill(new(213, 60, 854, 604), new(.06f, .104f, .15f), 22f);
        Label(new(248, 82, 500, 52), "업적", 38, Text, true);
        Rect countBadge = new(842, 94, 188, 40);
        RoundFill(countBadge, new(.13f, .2f, .27f), 20f);
        Label(countBadge, $"달성 {AchievementCount} / {Achievements.Length}", 18, Mint, true, TextAnchor.MiddleCenter);

        Event input = Event.current;
        if (input.type == EventType.ScrollWheel && AchievementViewport.Contains(input.mousePosition))
        {
            ScrollAchievements(input.delta.y * 28f);
            input.Use();
        }

        int heroes = UnlockedHeroCount;
        GUI.BeginGroup(AchievementViewport);
        for (int i = 0; i < Achievements.Length; i++)
        {
            float y = i / 2 * AchievementRowStep - achievementScroll;
            if (y + AchievementRowHeight <= 0f || y >= AchievementViewport.height) continue;
            Achievement item = Achievements[i];
            AchievementId id = (AchievementId)i;
            bool done = HasAchievement(id);
            float x = i % 2 * 386f;
            RoundFill(new(x, y, 374, AchievementRowHeight), new(.10f, .15f, .23f), 14f);
            Label(new(x + 14, y + 6, 194, 22), item.Name, 17, Text, true);
            string status = done ? "달성" : id switch
            {
                AchievementId.Collector => $"미달성  {Mathf.Min(heroes, 6)}/6",
                AchievementId.FullParty => $"미달성  {heroes}/{Roster.Length}",
                AchievementId.MineConquered => $"미달성  {clearedChapters}/{Chapters.Length}",
                _ => "미달성"
            };
            Label(new(x + 214, y + 6, 146, 22), status, 14, done ? Mint : Muted, true, TextAnchor.MiddleRight);
            Label(new(x + 14, y + 28, 346, 21), item.Goal, 14, Muted);
            string unlocks = AchievementUnlockText(i);
            Label(new(x + 14, y + 49, 346, 20), unlocks.Length > 0 ? $"보상  조각 +{item.Reward:N0}  ·  {unlocks}" : $"보상  수정 조각 +{item.Reward:N0}", 14, Gold);
        }
        GUI.EndGroup();

        if (AchievementScrollMax > 0f)
        {
            Rect track = new(1020, AchievementViewport.y, 8, AchievementViewport.height);
            RoundFill(track, new(.10f, .15f, .23f), 4f);
            float thumbHeight = track.height * AchievementViewport.height / AchievementListHeight;
            float thumbY = track.y + (track.height - thumbHeight) * achievementScroll / AchievementScrollMax;
            RoundFill(new(track.x, thumbY, track.width, thumbHeight), Muted, 4f);
        }
        if (Button(new(250, 594, 177, 48), "돌아가기   A", Mint, Ink)) phase = Phase.Menu;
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
        CheckLadder(endlessRun);
        CheckHeroFeats(endlessRun);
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

    // What an achievement opens besides its shards ("해금: 전류 기술자", "다시 뽑기 +1 (영구)").
    private string AchievementUnlockText(int achievement)
    {
        if (achievement == (int)AchievementId.Evolution) return "다시 뽑기 +1 (영구)";
        for (int hero = 0; hero < HeroUnlocks.Length; hero++)
            if (HeroUnlocks[hero].Achievement == achievement) return $"해금: {Roster[hero].Name}";
        return "";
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
        string unlocks = AchievementUnlockText(index);
        ShowBanner($"업적 달성! {Achievements[index].Name}",
            unlocks.Length > 0 ? $"수정 조각 +{Achievements[index].Reward}  ·  {unlocks}" : $"수정 조각 +{Achievements[index].Reward}", Gold);
        PlayJingle(levelUpJingle, .4f);
    }

    private void TestRoguelikeUnlocks()
    {
        if (!HeroUnlocks[0].Starter || HeroUnlocks.Length != Roster.Length)
            throw new System.Exception("Hero unlock table does not match the roster");
        if (Achievements.Length != (int)AchievementId.Count)
            throw new System.Exception("Achievement table does not match its ids");
        if (HeroLockText(3) != "조각 150 · 업적 학살자" || !HeroLockText(12).StartsWith("업적") ||
            AchievementUnlockText((int)AchievementId.Slayer) != "해금: 전류 기술자" ||
            AchievementUnlockText((int)AchievementId.Evolution) != "다시 뽑기 +1 (영구)")
            throw new System.Exception("Hero lock text is wrong");
        if (!IsHeroOwned(3)) throw new System.Exception("Tests must see every hero");

        int savedBank = shardBank;
        const int hero = 3;
        int cost = HeroUnlocks[hero].Shards;
        var purchase = new HeroPurchaseTestState { Balance = cost - 1 };
        if (!CanBuyHero(hero, purchase) || BuyHero(hero, purchase) || purchase.Owned[hero] || purchase.Balance != cost - 1)
            throw new System.Exception("An unaffordable hero purchase changed progress");

        purchase.Balance = cost * 2;
        if (!BuyHero(hero, purchase) || !purchase.Owned[hero] || purchase.Balance != cost)
            throw new System.Exception("Hero purchase did not unlock and deduct the cost");

        if (BuyHero(hero, purchase) || BuyHero(0, purchase) || BuyHero(5, purchase) ||
            BuyHero(12, purchase) || BuyHero(-1, purchase) || BuyHero(Roster.Length, purchase) ||
            purchase.Balance != cost || shardBank != savedBank)
            throw new System.Exception("An invalid or repeated hero purchase changed progress");
    }
}
