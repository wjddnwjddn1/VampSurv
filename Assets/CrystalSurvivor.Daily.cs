using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;

public sealed partial class CrystalSurvivor
{
    private const float DailySurvivalGoal = 600f;
    private const int DailyBaseReward = 100;
    private const string DailyProgressKey = "crystal-daily-expedition";

    private enum DailyRule { Tailwind, ElitePatrol, NarrowDeck, LoadedWeapon, WispCrossfire, LightFooted }

    private static readonly string[] DailyRuleText =
    {
        "질주하는 갱도 · 적 이동 +20%, 경험치 +30%",
        "정예 순찰 · 정예 2배, 런 정산 조각 +50%",
        "압축 덱 · 레벨업 카드 2장, 다시 뽑기 +2",
        "선제 무장 · 시작 무기 Lv.3, 최대 체력 -30%",
        "위습 포화 · 일반 적이 원거리 위습으로 등장",
        "가벼운 발걸음 · 이동 +25%, 받는 피해 +20%"
    };

    private readonly struct DailyChallenge
    {
        public readonly DateTime Date;
        public readonly int Hero, Chapter;
        public readonly DailyRule Rule;

        public DailyChallenge(DateTime date, int hero, int chapter, DailyRule rule)
        {
            Date = date.Date;
            Hero = hero;
            Chapter = chapter;
            Rule = rule;
        }

        public bool Endless => Chapter < 0;
        public string Map => Endless ? "무한 생존" : Chapters[Chapter].Map;
        public string Goal => Endless ? "10분 생존" : "스토리 클리어";
    }

    [Serializable]
    private sealed class DailyProgress
    {
        public List<int> CompletedDates = new();
        public int LastDate, Streak;

        public bool Completed(DateTime date) => CompletedDates.Contains(DailyDateId(date));

        public int StreakFor(DateTime date) =>
            date > DateTime.MinValue && DailyDateId(date.AddDays(-1)) == LastDate ? Streak + 1 : 1;

        public int Complete(DateTime date)
        {
            int id = DailyDateId(date);
            if (CompletedDates.Contains(id)) return 0;
            int streak = StreakFor(date);
            CompletedDates.Add(id);
            // A clock rollback may claim an unplayed day, but can't move the saved streak backwards.
            if (id > LastDate)
            {
                LastDate = id;
                Streak = streak;
            }
            return DailyRewardFor(streak);
        }
    }

    private DailyProgress dailyProgress;
    private DailyChallenge? dailyRun;
    private (int Hero, int Chapter, int Preview, Difficulty Difficulty) dailyReturnSelection;
    private int dailyExperienceRemainder, dailyReward;
    private bool dailyCleared;

    private DailyProgress ExpeditionProgress
    {
        get
        {
            if (dailyProgress != null) return dailyProgress;
            string json = PlayerPrefs.GetString(DailyProgressKey, "");
            dailyProgress = (string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<DailyProgress>(json)) ?? new DailyProgress();
            dailyProgress.CompletedDates ??= new List<int>();
            return dailyProgress;
        }
    }

    // JsonUtility accepts missing and unknown fields. A save record must contain exactly these three fields.
    private const string JsonSpace = @"[ \t\r\n]*";
    private const string DailyNumber = @"(?:0|[1-9][0-9]{0,7})";
    private const string DailySeparator = JsonSpace + "," + JsonSpace;
    private const string DailyField = @"(?:""CompletedDates""" + JsonSpace + ":" + JsonSpace + @"\[" + JsonSpace +
        "(?<dates>(?:" + DailyNumber + "(?:" + DailySeparator + DailyNumber + @")*)?)" + JsonSpace + @"\]" +
        @"|""LastDate""" + JsonSpace + ":" + JsonSpace + "(?<last>" + DailyNumber + ")" +
        @"|""Streak""" + JsonSpace + ":" + JsonSpace + "(?<streak>" + DailyNumber + "))";
    private static readonly Regex DailySaveShape = new(@"\A" + JsonSpace + @"\{" + JsonSpace +
        "(?:" + DailyField + DailySeparator + "){2}" + DailyField + JsonSpace + @"\}" + JsonSpace + @"\z",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

    private static bool TryReadDailyProgress(string json, out DailyProgress progress)
    {
        progress = null;
        // JsonUtility writes ordinary JSON whitespace and canonical decimal integers.
        if (string.IsNullOrEmpty(json) || json.Length > MaxSavePayloadBytes) return false;
        Match match;
        try { match = DailySaveShape.Match(json); }
        catch (RegexMatchTimeoutException) { return false; }
        if (!match.Success || match.Groups["dates"].Captures.Count != 1 ||
            match.Groups["last"].Captures.Count != 1 || match.Groups["streak"].Captures.Count != 1)
            return false;
        var saved = new DailyProgress
        {
            LastDate = int.Parse(match.Groups["last"].Value, CultureInfo.InvariantCulture),
            Streak = int.Parse(match.Groups["streak"].Value, CultureInfo.InvariantCulture)
        };
        string dates = match.Groups["dates"].Value;
        var completed = new HashSet<int>();
        int latest = 0;
        if (dates.Length > 0)
        {
            foreach (string token in dates.Split(','))
            {
                int id = int.Parse(token, CultureInfo.InvariantCulture);
                if (!TryDailyDate(id, out _) || !completed.Add(id)) return false;
                saved.CompletedDates.Add(id);
                latest = Math.Max(latest, id);
            }
        }
        if (saved.LastDate != latest || (latest == 0 ? saved.Streak != 0 : saved.Streak < 1) ||
            saved.Streak > completed.Count)
            return false;
        if (saved.Streak > 0)
        {
            TryDailyDate(latest, out DateTime day);
            for (int i = 1; i < saved.Streak; i++)
            {
                if (day == DateTime.MinValue) return false;
                day = day.AddDays(-1);
                if (!completed.Contains(DailyDateId(day))) return false;
            }
        }
        progress = saved;
        return true;
    }

    private static bool TryDailyDate(int id, out DateTime date) =>
        DateTime.TryParseExact(id.ToString("D8", CultureInfo.InvariantCulture), "yyyyMMdd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private static int DailyDateId(DateTime date) => date.Year * 10000 + date.Month * 100 + date.Day;

    private static int DailyRewardFor(int streak) => DailyBaseReward + Mathf.Clamp(streak - 1, 0, 7) * 10;

    private static DailyChallenge GetDailyChallenge(DateTime date)
    {
        uint seed = (uint)DailyDateId(date);
        uint map = MixDailySeed(seed);
        uint hero = MixDailySeed(seed ^ 0x9e3779b9u);
        int mapIndex = map % 4 == 0 ? (int)((map >> 2) % (uint)Chapters.Length) : -1;
        // Rotate rules by calendar day so adjacent dates always have different combinations.
        int day = (int)(date.Date.Ticks / TimeSpan.TicksPerDay);
        return new DailyChallenge(date, (int)(hero % (uint)Roster.Length), mapIndex,
            (DailyRule)(day % DailyRuleText.Length));
    }

    private static uint MixDailySeed(uint value)
    {
        unchecked
        {
            value = (value ^ (value >> 16)) * 0x7feb352du;
            value = (value ^ (value >> 15)) * 0x846ca68bu;
            return value ^ (value >> 16);
        }
    }

    private bool TryDailyShortcut()
    {
        if (!Input.GetKeyDown(KeyCode.O)) return false;
        BeginDaily(GetDailyChallenge(DateTime.Today));
        return true;
    }

    private void BeginDaily(DailyChallenge challenge) => Begin(challenge.Endless, challenge);

    private void EnterDailyRun(DailyChallenge? challenge)
    {
        LeaveDailyRun();
        if (challenge is not DailyChallenge today) return;
        dailyReturnSelection = (selection, chapter, lockedHeroPreview, gameDifficulty);
        dailyRun = today;
        selection = today.Hero;
        if (!today.Endless) chapter = today.Chapter;
        gameDifficulty = Difficulty.Hard;
        dailyExperienceRemainder = dailyReward = 0;
        dailyCleared = false;
    }

    private void LeaveDailyRun()
    {
        if (!dailyRun.HasValue) return;
        (selection, chapter, lockedHeroPreview, gameDifficulty) = dailyReturnSelection;
        dailyRun = null;
    }

    // Begin resets the normal run first, including permanent upgrades and equipped gear.
    private void ApplyDailyStart()
    {
        switch (dailyRun?.Rule)
        {
            case DailyRule.NarrowDeck:
                rerollsLeft += 2;
                break;
            case DailyRule.LoadedWeapon:
                weapons[0].Level = 3;
                hp = maxHp *= .7f;
                break;
        }
    }

    private bool HasDailyRule(DailyRule rule) => phase != Phase.DailyResult && dailyRun?.Rule == rule;
    private float DailyEnemySpeedScale => HasDailyRule(DailyRule.Tailwind) ? 1.2f : 1f;
    private float DailyMoveScale => HasDailyRule(DailyRule.LightFooted) ? 1.25f : 1f;
    private float DailyDamageTakenScale => HasDailyRule(DailyRule.LightFooted) ? 1.2f : 1f;
    private float DailyRunShardScale => HasDailyRule(DailyRule.ElitePatrol) ? 1.5f : 1f;
    private int DailyEliteCount => HasDailyRule(DailyRule.ElitePatrol) ? 2 : 1;
    private bool DailyWispCrossfire => HasDailyRule(DailyRule.WispCrossfire);
    private int DailyOfferCount(int normal) => HasDailyRule(DailyRule.NarrowDeck) ? 2 : normal;

    private int DailyExperience(int value)
    {
        if (!HasDailyRule(DailyRule.Tailwind)) return value;
        // Keep fractional XP across pickups so small gems contribute to the bonus.
        int tenths = value * 3 + dailyExperienceRemainder;
        dailyExperienceRemainder = tenths % 10;
        return value + tenths / 10;
    }

    private bool CheckDailySurvival() =>
        elapsed >= DailySurvivalGoal && dailyRun is DailyChallenge challenge && challenge.Endless && FinishDailyRun(true);

    private bool FinishDailyRun(bool cleared)
    {
        if (dailyRun is not DailyChallenge challenge || phase != Phase.Playing) return false;
        PayShards(cleared);
        dailyCleared = cleared;
        if (cleared)
        {
            dailyReward = ExpeditionProgress.Complete(challenge.Date);
            if (dailyReward > 0)
            {
                shardBank = ShardBank + dailyReward;
                if (!smokeTesting && !balanceTesting && !capturingUi)
                {
                    PlayerPrefs.SetInt(ShardKey, shardBank);
                    PlayerPrefs.SetString(DailyProgressKey, JsonUtility.ToJson(ExpeditionProgress));
                    PlayerPrefs.Save();
                }
            }
            PlaySfx(victorySound, .6f, 0f);
        }
        phase = Phase.DailyResult;
        return true;
    }

    private void UpdateDailyResult()
    {
        if (Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed()) ShowMenu();
        else if (Input.GetKeyDown(KeyCode.Return) || GamepadConfirmPressed()) BeginDaily(GetDailyChallenge(DateTime.Today));
    }

    private void DrawDailyButton(Rect rect)
    {
        DailyChallenge today = GetDailyChallenge(DateTime.Today);
        DailyProgress progress = ExpeditionProgress;
        bool completed = progress.Completed(today.Date);
        int streak = progress.StreakFor(today.Date);
        string status = completed ? "오늘 달성 완료" : "오늘 미달성";
        if (completed && progress.LastDate == DailyDateId(today.Date) && progress.Streak > 1)
            status = $"달성 완료 · {progress.Streak}일 연속";
        bool clicked = Button(rect, "", PanelColor, Text);
        Label(new(rect.x + 20, rect.y + 11, 265, 25), "오늘의 변칙 원정", 22, Mint, true);
        Label(new(rect.x + 280, rect.y + 12, rect.width - 300, 23), status,
            14, completed ? Mint : Muted, true, TextAnchor.MiddleRight);
        Label(new(rect.x + 20, rect.y + 39, rect.width - 40, 20),
            $"{today.Map} · {today.Goal} · 어려움 · {Roster[today.Hero].Name} (대여)", 14, Text, true);
        Label(new(rect.x + 20, rect.y + 60, rect.width - 40, 20), DailyRuleText[(int)today.Rule], 14, Text);
        string reward = completed
            ? "오늘의 보너스 수령 완료 · 다시 도전 가능"
            : $"첫 달성 보너스 · 수정 조각 +{DailyRewardFor(streak)}";
        if (!completed && streak > 1) reward += $" · 달성 시 {streak}일 연속";
        Label(new(rect.x + 20, rect.y + 81, rect.width - 40, 20), reward, 14, Gold, true);
        if (clicked) BeginDaily(today);
    }

    private void DrawDailyHud()
    {
        if (dailyRun is not DailyChallenge challenge || phase == Phase.DailyResult) return;
        Rect rect = new(guiSafeBounds.xMin + 16, ArsenalHudBottom + 8f, 360, 28);
        Card(rect, PanelColor, 14);
        Label(new(rect.x + 10f, rect.y, rect.width - 20f, rect.height),
            $"원정 · {DailyRuleText[(int)challenge.Rule]}", 13, Mint, true);
    }

    private void DrawDailyResult()
    {
        DailyChallenge challenge = dailyRun.Value;
        Panel(dailyCleared ? "오늘의 원정 달성" : "오늘의 원정 미달성",
            $"{challenge.Map} · {challenge.Goal}   |   {Clock(elapsed)} · 처치 {kills}");
        Label(new(426, 334, 428, 22), ShardLine, 15, Gold, true, TextAnchor.MiddleCenter);
        bool alreadyClaimed = ExpeditionProgress.Completed(challenge.Date);
        string reward = dailyReward > 0 ? $"일일 보너스 · 수정 조각 +{dailyReward}"
            : alreadyClaimed ? "이 원정의 첫 달성 보너스는 이미 받았습니다" : "목표를 달성하면 첫 달성 보너스를 받습니다";
        Label(new(426, 420, 428, 22), reward, 14, dailyCleared ? Mint : Muted, true, TextAnchor.MiddleCenter);
        if (Button(new(394, 364, 156, 52), "다시 도전", Mint, Ink))
        {
            BeginDaily(GetDailyChallenge(DateTime.Today));
            return;
        }
        if (Button(new(562, 364, 156, 52), "일일 랭킹", Gold, Ink))
        {
            OpenLeaderboard(Phase.DailyResult, true, true);
            return;
        }
        DrawDamageReport();
        if (Button(new(730, 364, 156, 52), "본부로 귀환", PanelLightColor, Text)) ShowMenu();
    }

    private System.Collections.IEnumerator CaptureDailyUi()
    {
        dailyProgress = new DailyProgress();
        DailyChallenge today = GetDailyChallenge(DateTime.Today);
        BeginDaily(today);
        yield return new WaitForSecondsRealtime(.25f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-daily-hud.png");
        yield return new WaitForSecondsRealtime(.25f);

        phase = Phase.Playing;
        FinishDailyRun(false);
        yield return new WaitForSecondsRealtime(.25f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-daily-failed.png");
        yield return new WaitForSecondsRealtime(.25f);

        BeginDaily(today);
        if (today.Endless) elapsed = DailySurvivalGoal;
        FinishDailyRun(true);
        yield return new WaitForSecondsRealtime(.25f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-daily-cleared.png");
        yield return new WaitForSecondsRealtime(.25f);

        ShowMenu();
        yield return new WaitForSecondsRealtime(.25f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-daily-menu-cleared.png");
        yield return new WaitForSecondsRealtime(.25f);
    }

    private void TestDailyExpedition()
    {
        var date = new DateTime(2028, 2, 25);
        var combinations = new HashSet<(int, int, DailyRule)>();
        int endless = 0;
        for (int i = 0; i < DailyRuleText.Length; i++)
        {
            DateTime day = date.AddDays(i);
            DailyChallenge first = GetDailyChallenge(day);
            DailyChallenge same = GetDailyChallenge(day.AddHours(23));
            if (first.Date != same.Date || first.Hero != same.Hero || first.Chapter != same.Chapter || first.Rule != same.Rule ||
                !combinations.Add((first.Hero, first.Chapter, first.Rule)))
                throw new Exception("Daily rotation was not stable or repeated across the sample days");
        }
        for (int i = 0; i < 60; i++)
            if (GetDailyChallenge(date.AddDays(i)).Endless) endless++;
        if (endless <= 30 || endless == 60) throw new Exception("Daily rotation must favor endless with some story maps");

        DailyProgress savedProgress = dailyProgress;
        int savedBank = shardBank, savedClears = clearedChapters;
        Difficulty savedDifficulty = gameDifficulty;
        dailyProgress = new DailyProgress();
        shardBank = 200;
        clearedChapters = 0;
        gameDifficulty = Difficulty.Easy;
        try
        {
            TestDailyModifiers(date);
            if (dailyProgress.CompletedDates.Count != 0 || shardBank != 200)
                throw new Exception("Failed daily attempts changed completion or awarded a daily bonus");

            // A locked hero and map remain playable in the expedition and locked in the menu.
            const int borrowedHero = 5, borrowedChapter = 3;
            int menuHero = selection, menuChapter = chapter;
            var story = new DailyChallenge(date, borrowedHero, borrowedChapter, DailyRule.Tailwind);
            if (IsHeroAvailable(borrowedHero) || IsChapterAvailable(borrowedChapter))
                throw new Exception("Daily loan test requires a locked hero and story map");
            BeginDaily(story);
            elapsed = DailySurvivalGoal;
            if (selection != borrowedHero || chapter != borrowedChapter || endlessMode ||
                gameDifficulty != Difficulty.Hard || CheckDailySurvival())
                throw new Exception("Daily story did not start with its assigned hero and map");
            OpenRescueLift();
            actor.position = rescueLift.position;
            if (!AdvanceRescue(.1f) || phase != Phase.DailyResult || !dailyCleared || dailyReward != 100 ||
                shardBank != 300 || clearedChapters != 0 || !dailyProgress.Completed(date))
                throw new Exception("Daily story clear did not pay exactly once without changing campaign progress");
            ShowMenu();
            if (selection != menuHero || chapter != menuChapter || gameDifficulty != Difficulty.Easy ||
                IsHeroAvailable(borrowedHero) || IsChapterAvailable(borrowedChapter))
                throw new Exception("Daily loan persisted outside its run");

            var survival = new DailyChallenge(date, borrowedHero, -1, DailyRule.Tailwind);
            BeginDaily(survival);
            elapsed = DailySurvivalGoal - .25f;
            if (CheckDailySurvival()) throw new Exception("Daily survival ended before ten minutes");
            Tick(.25f, Vector3.zero);
            if (phase != Phase.DailyResult || !dailyCleared || dailyReward != 0 || shardBank != 300)
                throw new Exception("Daily survival goal or same-date reward guard failed");

            BeginDaily(new DailyChallenge(date.AddDays(1), borrowedHero, -1, DailyRule.NarrowDeck));
            elapsed = DailySurvivalGoal;
            if (!CheckDailySurvival() || dailyReward != 110 || shardBank != 410 || dailyProgress.Streak != 2)
                throw new Exception("Consecutive daily clear did not increase the bonus");

            DailyProgress restored = JsonUtility.FromJson<DailyProgress>(JsonUtility.ToJson(dailyProgress));
            if (!restored.Completed(date) || restored.Complete(date) != 0 || restored.Streak != 2)
                throw new Exception("Daily save did not preserve completed dates and streak");
            for (int i = 2; i <= 8; i++)
                if (restored.Complete(date.AddDays(i)) != 100 + Mathf.Min(70, i * 10))
                    throw new Exception("Daily streak reward did not grow or cap correctly");
            if (restored.Complete(date.AddDays(10)) != 100 || restored.Streak != 1 ||
                restored.Complete(date.AddDays(9)) != 100 || restored.LastDate != DailyDateId(date.AddDays(10)) ||
                restored.Complete(date.AddDays(11)) != 110)
                throw new Exception("A missed or backdated day changed the daily streak incorrectly");
        }
        finally
        {
            clearedChapters = savedClears;
            dailyProgress = savedProgress;
            shardBank = savedBank;
            ShowMenu();
            gameDifficulty = savedDifficulty;
        }
    }

    private void TestDailyModifiers(DateTime date)
    {
        foreach (DailyRule rule in Enum.GetValues(typeof(DailyRule)))
        {
            BeginDaily(new DailyChallenge(date, selection, -1, rule));
            switch (rule)
            {
                case DailyRule.Tailwind:
                    int xp = 0;
                    for (int i = 0; i < 10; i++) xp += DailyExperience(1);
                    if (xp != 13 || !Mathf.Approximately(DailyEnemySpeedScale, 1.2f))
                        throw new Exception("Daily speed and experience modifiers were not applied");
                    break;
                case DailyRule.ElitePatrol:
                    elapsed = nextEliteTime;
                    UpdateWaves(0f);
                    elapsed = 0f;
                    kills = 120;
                    if (enemies.FindAll(enemy => enemy.Elite).Count != 2 || ShardsEarned(false) != 15)
                        throw new Exception("Daily elite count or shard modifier was not applied");
                    break;
                case DailyRule.NarrowDeck:
                    RollOffers();
                    if (offers.Count != 2 || rerollsLeft != RerollsPerRun + 2)
                        throw new Exception("Daily card count or rerolls were not applied");
                    break;
                case DailyRule.LoadedWeapon:
                    float unmodifiedHp = Roster[selection].Health + (equippedGear == 1 ? 24f : equippedGear == 6 ? 12f : 0f);
                    if (weapons[0].Level != 3 || !Mathf.Approximately(maxHp, unmodifiedHp * .7f) || hp != maxHp)
                        throw new Exception("Daily starting weapon or health was not applied");
                    break;
                case DailyRule.WispCrossfire:
                    if (enemies.Count != 2 || enemies.Exists(enemy => enemy.Kind != 1 || !enemy.Shooter))
                        throw new Exception("Daily starting enemies were not ranged wisps");
                    SpawnEnemy(2, actor.position + Vector3.forward * 8f);
                    if (enemies[^1].Kind != 2 || enemies[^1].Shooter)
                        throw new Exception("Daily ranged conversion changed a boss");
                    break;
                case DailyRule.LightFooted:
                    float before = hp;
                    elapsed = 1f;
                    DamagePlayer(10f);
                    if (!Mathf.Approximately(DailyMoveScale, 1.25f) || !Mathf.Approximately(before - hp, 12f))
                        throw new Exception("Daily player movement or damage taken was not applied");
                    break;
            }

            elapsed = Mathf.Max(elapsed, 2f);
            hitFlash = 0f;
            DamagePlayer(100000f);
            if (phase != Phase.DailyResult || dailyCleared || HasDailyRule(rule))
                throw new Exception($"Daily {rule} did not end cleanly after defeat");

            Begin(true);
            RollOffers();
            float normalHp = Roster[selection].Health + (equippedGear == 1 ? 24f : equippedGear == 6 ? 12f : 0f);
            if (dailyRun.HasValue || DailyExperience(10) != 10 || DailyEnemySpeedScale != 1f || DailyMoveScale != 1f ||
                DailyDamageTakenScale != 1f || DailyRunShardScale != 1f || DailyEliteCount != 1 ||
                !Mathf.Approximately(maxHp, normalHp) || weapons[0].Level != 1 || rerollsLeft != RerollsPerRun ||
                offers.Count != 3 || enemies.Exists(enemy => enemy.Kind != 0 || enemy.Shooter))
                throw new Exception($"Daily {rule} leaked into the next normal run");
        }
    }
}
