using System;
using System.Collections;
using System.Globalization;
using UnityEngine;
using Random = UnityEngine.Random;

// --crystal-balance-test runs an endless-mode bot at 4x speed for up to 15 game minutes per hero.
public sealed partial class CrystalSurvivor
{
    private const float BalanceDefaultMinutes = 15f;
    private const float BalanceStep = 1f / 64f;
    private const float BalanceSpeed = 4f;
    private bool balanceTesting, balanceIncludeBenchmark, balanceFastMode;
    private int balanceExitCode;

    private IEnumerator BalanceTest()
    {
        string[] args = Environment.GetCommandLineArgs();
        string heroOption = BalanceOption(args, "--crystal-balance-hero=");
        string minutesOption = BalanceOption(args, "--crystal-balance-minutes=");
        string seedOption = BalanceOption(args, "--crystal-balance-seed=");
        string difficultyOption = BalanceOption(args, "--crystal-balance-difficulty=");
        balanceIncludeBenchmark = BalanceOption(args, "--crystal-balance-benchmark=") == "1";
        balanceFastMode = Array.IndexOf(args, "--crystal-balance-fast") >= 0;
        bool allHeroes = string.Equals(heroOption, "all", StringComparison.OrdinalIgnoreCase);
        int firstHero = allHeroes ? 0 : selection;
        if (heroOption != null && !allHeroes &&
            (!int.TryParse(heroOption, NumberStyles.Integer, CultureInfo.InvariantCulture, out firstHero) ||
             firstHero < 0 || firstHero >= Roster.Length))
        {
            Debug.LogError($"CRYSTAL_BALANCE_ERROR --crystal-balance-hero must be 0..{Roster.Length - 1} or all");
            Application.Quit(1);
            yield break;
        }

        float minutes = BalanceDefaultMinutes;
        if (minutesOption != null &&
            (!float.TryParse(minutesOption, NumberStyles.Float, CultureInfo.InvariantCulture, out minutes) ||
             !(minutes > 0f && minutes <= BalanceDefaultMinutes)))
        {
            Debug.LogError("CRYSTAL_BALANCE_ERROR --crystal-balance-minutes must be greater than 0 and at most 15");
            Application.Quit(1);
            yield break;
        }

        int seed = Environment.TickCount;
        if (seedOption != null &&
            !int.TryParse(seedOption, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed))
        {
            Debug.LogError("CRYSTAL_BALANCE_ERROR --crystal-balance-seed must be a signed 32-bit integer");
            Application.Quit(1);
            yield break;
        }

        Difficulty? difficulty = difficultyOption?.ToLowerInvariant() switch
        {
            null or "hard" => Difficulty.Hard,
            "easy" => Difficulty.Easy,
            "veryhard" => Difficulty.VeryHard,
            "hell1" => Difficulty.Hell1,
            "hell2" => Difficulty.Hell2,
            "hell3" => Difficulty.Hell3,
            "hell4" => Difficulty.Hell4,
            "hell5" => Difficulty.Hell5,
            _ => null
        };
        if (!difficulty.HasValue)
        {
            Debug.LogError("CRYSTAL_BALANCE_ERROR --crystal-balance-difficulty must be easy, hard, veryhard or hell1..hell5");
            Application.Quit(1);
            yield break;
        }

        SetDifficulty(difficulty.Value, false);
        capturingUi = true;
        audioEnabled = false;
        int savedGear = equippedGear;
        int savedSkill0 = equippedSkills[0], savedSkill1 = equippedSkills[1];
        int savedCleared = clearedChapters;
        bool savedDeep = deepGearUnlocked;
        equippedGear = 0;
        equippedSkills[0] = equippedSkills[1] = -1;
        clearedChapters = Chapters.Length;
        deepGearUnlocked = true;
        Time.timeScale = 1f;
        yield return new WaitForSecondsRealtime(.5f);
        int endHero = allHeroes ? Roster.Length : firstHero + 1;
        balanceExitCode = 0;
        for (int hero = firstHero; hero < endHero && balanceExitCode == 0; hero++)
            yield return BalanceRun(hero, minutes * 60f, seed);
        equippedGear = savedGear;
        equippedSkills[0] = savedSkill0;
        equippedSkills[1] = savedSkill1;
        clearedChapters = savedCleared;
        deepGearUnlocked = savedDeep;
        Application.Quit(balanceExitCode);
    }

    private static string BalanceOption(string[] args, string prefix)
    {
        string arg = Array.Find(args, value => value.StartsWith(prefix, StringComparison.Ordinal));
        return arg?.Substring(prefix.Length);
    }

    private IEnumerator BalanceRun(int hero, float duration, int seed)
    {
        // Select directly so a locked hero can be tested without changing unlock progress.
        selection = hero;
        int savedShardBank = shardBank;
        view.orthographicSize = Mathf.Max(9.9f, 14.6f / view.aspect);
        shakeTime = shakeDuration = shakeStrength = 0f;
        hitStopUntil = 0f;
        fxClock = 0f;

        Random.State outsideRandom = Random.state;
        Random.InitState(seed);
        Begin(true);
        Random.State runRandom = Random.state;
        Random.state = outsideRandom;

        // Some pooled visuals roll random values when created. Start every run with a cold pool.
        foreach (var stack in pool.Values)
            foreach (Transform item in stack) Remove(item);
        pool.Clear();
        yield return null;

        Debug.Log($"CRYSTAL_BALANCE_START heroIndex={hero} seed={seed} gear={equippedGear} initialHp={maxHp:F0}");
        int nextLog = 60;
        float realStart = Time.realtimeSinceStartup;
        float budget = 0f;
        int preBossEnemies = -1;
        int peakEnemies = enemies.Count;
        double enemySeconds = 0;
        Attack primaryAttack = Roster[hero].Attack;
        while ((phase is Phase.Playing or Phase.Upgrade) && elapsed < duration &&
               Time.realtimeSinceStartup - realStart <= 600f)
        {
            // Pace the bot with real time and cap work per frame. Combat uses the same steps at any FPS.
            float speed = balanceFastMode ? 64f : BalanceSpeed;
            float maxSlice = balanceFastMode ? 4f : .25f;
            budget += Mathf.Min(Time.unscaledDeltaTime * speed, maxSlice);
            outsideRandom = Random.state;
            Random.state = runRandom;
            while ((phase is Phase.Playing or Phase.Upgrade) && elapsed < duration)
            {
                float dt = Mathf.Min(BalanceStep, duration - elapsed);
                if (budget < dt) break;
                budget -= dt;

                while (phase == Phase.Upgrade) ChooseUpgrade(BotPick());
                if (phase != Phase.Playing) break;
                if (!BossFight && elapsed < nextBossTime && elapsed + dt >= nextBossTime)
                    preBossEnemies = enemies.Count;
                enemySeconds += enemies.Count * (double)dt;
                Vector3 movement = BotSteer(primaryAttack);
                if (BotWantsDash(primaryAttack, movement)) TryDash(movement);
                Tick(dt, movement);
                peakEnemies = Mathf.Max(peakEnemies, enemies.Count);
                if (elapsed >= nextLog)
                {
                    LogBalance("CRYSTAL_BALANCE", peakEnemies, enemySeconds, preBossEnemies);
                    nextLog += 60;
                }
            }
            runRandom = Random.state;
            Random.state = outsideRandom;
            yield return null;
        }
        var (result, exitCode) = BalanceOutcome(phase, elapsed, duration);
        balanceExitCode = exitCode;
        float damage = 0f;
        foreach (float amount in damageBySource.Values) damage += amount;
        float dps = elapsed > 0f ? damage / elapsed : 0f;
        LogBalance($"CRYSTAL_BALANCE_END result={result} heroIndex={hero} hero=\"{Roster[hero].Name}\" " +
                   $"dps={dps.ToString("F2", CultureInfo.InvariantCulture)}",
                   peakEnemies, enemySeconds, preBossEnemies, $" seed={seed} difficulty={DifficultyId}");
        shardBank = savedShardBank;
        phase = Phase.Paused;
    }

    private static (string Result, int ExitCode) BalanceOutcome(Phase state, float time, float duration) =>
        state switch
        {
            Phase.Victory => ("victory", 0),
            Phase.Defeat => ("defeat", 0),
            _ => time >= duration ? ("completed", 0) : ("timeout", 1)
        };

    private void LogBalance(string tag, int peakEnemies, double enemySeconds, int preBossEnemies, string suffix = "")
    {
        var build = new System.Text.StringBuilder();
        foreach (Weapon weapon in weapons) build.Append(weapon.Attack).Append(weapon.Evolved ? "*" : weapon.Level.ToString()).Append(' ');
        var cores = new System.Text.StringBuilder();
        foreach (CoreRelic relic in ownedCoreRelics) cores.Append(relic).Append(' ');
        double averageEnemies = elapsed > 0f ? enemySeconds / elapsed : 0;
        Debug.Log($"{tag} t={Clock(elapsed)} lv={level} hp={hp:F0}/{maxHp:F0} kills={kills} enemies={enemies.Count} " +
                  $"bosses={bossesDefeated} weapons=[{build.ToString().Trim()}] cores=[{cores.ToString().Trim()}] passives={OwnedPassives} " +
                  $"avgEnemies={averageEnemies.ToString("F2", CultureInfo.InvariantCulture)} peakEnemies={peakEnemies} " +
                  $"preBossEnemies={preBossEnemies} bossArena={(BossFight ? 1 : 0)}{suffix}");
    }

    // Prefer evolutions, then new weapons, then weapon levels; otherwise the first card.
    private int BotPick()
    {
        int best = 0, bestScore = -1;
        for (int i = 0; i < offers.Count; i++)
        {
            int score = offers[i].Kind switch
            {
                OfferKind.Evolve => 50,
                OfferKind.CoreRelic => 45,
                OfferKind.NewWeapon => 30,
                OfferKind.WeaponLevel => 20,
                OfferKind.Heal => hp < maxHp * .5f ? 40 : 1,
                OfferKind.Soulstone => UnpackSoulstoneOffer(offers[i].Index).Rarity switch
                {
                    SoulstoneRarity.Legendary => 34,
                    SoulstoneRarity.Epic => 24,
                    SoulstoneRarity.Rare => 17,
                    _ => 12
                },
                OfferKind.Skill => offers[i].Index == (int)CurrentClassSpec.ExclusiveSkill ? 22 : 14,
                OfferKind.NewPassive => 15,
                OfferKind.PassiveLevel => 10,
                _ => 5
            };
            if (score > bestScore) { best = i; bestScore = score; }
        }
        return best;
    }

    private static bool BotUsesMeleeSpacing(Attack attack) => attack is Attack.Pulse or Attack.Whip;

    private Vector3 BotSteer(Attack primaryAttack)
    {
        bool melee = BotUsesMeleeSpacing(primaryAttack);
        bool orbitOpening = primaryAttack == Attack.Orbit && weapons.Count == 1;
        bool closeSpacing = melee || orbitOpening;
        Vector3 away = Vector3.zero;
        Enemy nearest = null;
        Vector3 fromNearest = Vector3.zero;
        float nearestDistance = float.PositiveInfinity;
        foreach (Enemy enemy in enemies)
        {
            Vector3 d = actor.position - enemy.Root.position;
            d.y = 0f;
            float distance = d.magnitude;
            if (distance < nearestDistance && (melee ||
                orbitOpening && distance >= .01f && enemy.Kind < 2 && !enemy.Shooter && !enemy.Treasure))
            {
                nearest = enemy;
                fromNearest = d;
                nearestDistance = distance;
            }
            float reach = melee ? enemy.Size + .65f : enemy.Kind == 2 ? 9f : 5f;
            // The usual 5-unit retreat starts outside Orbit's 3.2-unit opening ring.
            if (orbitOpening && enemy.Kind != 2) reach = enemy.Size + 1.25f;
            if (distance > reach || distance < .01f) continue;
            away += d / distance * ((reach - distance) / reach) * (enemy.Kind == 2 ? 3f : 1f);
        }
        Vector3 dodge = Vector3.zero;
        foreach (EnemyShot shot in enemyShots)
        {
            Vector3 d = actor.position - shot.Root.position;
            d.y = 0f;
            if (d.sqrMagnitude > 9f || Vector3.Dot(d, shot.Direction) < 0f) continue;
            Vector3 side = Vector3.Cross(Vector3.up, shot.Direction);
            Vector3 sidestep = side * Mathf.Sign(Vector3.Dot(side, d) + .01f) * 1.5f;
            if (closeSpacing) dodge += sidestep;
            else away += sidestep;
        }
        if (closeSpacing)
        {
            if (dodge.sqrMagnitude > .01f) return dodge.normalized;
            if (away.sqrMagnitude > .0001f) return away.normalized;
            if (melee && nearest != null) return BotHoldMeleeRange(primaryAttack, fromNearest, nearestDistance);
        }
        Pickup gem = null;
        float best = 14f * 14f;
        foreach (Pickup pickup in pickups)
        {
            if (orbitOpening && pickup.Pulling) continue;
            float distance = (pickup.Root.position - actor.position).sqrMagnitude;
            if (distance < best) { best = distance; gem = pickup; }
        }
        if (orbitOpening && gem == null && nearest != null)
        {
            // Keep moving around pursuing enemies. Pickups take priority because they can land outside magnet range.
            OrbitRing ring = orbitRings.Find(candidate => candidate.Weapon);
            float radius = ring?.Radius ?? collectionRange * MagnetScale;
            Vector3 outward = fromNearest.normalized;
            Vector3 tangent = Vector3.Cross(Vector3.up, outward);
            float correction = Mathf.Clamp((radius - nearestDistance) * 2f, -2f, 2f);
            return (tangent + outward * correction).normalized;
        }
        Vector3 toward = gem != null ? (gem.Root.position - actor.position).normalized * .7f : Vector3.zero;
        if (balanceIncludeBenchmark && hp > maxHp * .55f)
        {
            if (activeDrillDrop != null && activeDrillDrop.Landed && !activeDrillDrop.Claimed)
                toward = (activeDrillDrop.Position - actor.position).normalized * .95f;
            else if (activeShrine != null && (activeShrine.Position - actor.position).sqrMagnitude < 20f * 20f)
                toward = (activeShrine.Position - actor.position).normalized * .90f;
            else if (activeFieldVeins.Count > 0 && (activeFieldVeins[0].Root.position - actor.position).sqrMagnitude < 16f * 16f)
                toward = (activeFieldVeins[0].Root.position - actor.position).normalized * .85f;
        }
        toward.y = 0f;
        Vector3 steer = away.sqrMagnitude > .04f ? away + toward * .3f : toward;
        if (steer.sqrMagnitude < .01f) steer = new Vector3(Mathf.Cos(elapsed * .3f), 0f, Mathf.Sin(elapsed * .3f));
        return steer.normalized;
    }

    private Vector3 BotHoldMeleeRange(Attack attack, Vector3 fromTarget, float distance)
    {
        // Whip can acquire a target beyond the sweep. Keep kills close enough to pull in XP.
        float reach = attack == Attack.Whip ? 3.7f : WeaponRange(attack);
        float upper = Mathf.Min(reach * .8f, collectionRange * MagnetScale - .25f);
        return distance > upper ? -fromTarget.normalized : Vector3.zero;
    }

    private bool BotWantsDash(Attack primaryAttack, Vector3 movement)
    {
        bool melee = BotUsesMeleeSpacing(primaryAttack);
        foreach (EnemyShot shot in enemyShots)
        {
            Vector3 relative = actor.position - shot.Root.position;
            if (relative.sqrMagnitude >= 1.4f * 1.4f) continue;
            if (!melee) return true;
            relative.y = 0f;
            Vector3 side = Vector3.Cross(Vector3.up, shot.Direction);
            if (Vector3.Dot(relative, shot.Direction) >= 0f &&
                Vector3.Dot(movement, side) * Mathf.Sign(Vector3.Dot(side, relative) + .01f) > .5f)
                return true;
        }
        if (melee) return false;
        int close = 0;
        foreach (Enemy enemy in enemies)
            if ((enemy.Root.position - actor.position).sqrMagnitude < 1.3f * 1.3f) close++;
        return close >= 3;
    }
}
