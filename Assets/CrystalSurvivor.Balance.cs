using System;
using System.Collections;
using System.Globalization;
using UnityEngine;

// --crystal-balance-test runs an endless-mode bot at 4x speed for up to 15 game minutes per hero.
public sealed partial class CrystalSurvivor
{
    private const float BalanceDefaultMinutes = 15f;
    private bool botActive;

    private IEnumerator BalanceTest()
    {
        string[] args = Environment.GetCommandLineArgs();
        string heroOption = BalanceOption(args, "--crystal-balance-hero=");
        string minutesOption = BalanceOption(args, "--crystal-balance-minutes=");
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

        capturingUi = true;
        audioEnabled = false;
        yield return new WaitForSecondsRealtime(.5f);
        int endHero = allHeroes ? Roster.Length : firstHero + 1;
        for (int hero = firstHero; hero < endHero; hero++)
            yield return BalanceRun(hero, minutes * 60f);
        Application.Quit(0);
    }

    private static string BalanceOption(string[] args, string prefix)
    {
        string arg = Array.Find(args, value => value.StartsWith(prefix, StringComparison.Ordinal));
        return arg?.Substring(prefix.Length);
    }

    private IEnumerator BalanceRun(int hero, float duration)
    {
        // Select directly so a locked hero can be tested without changing unlock progress.
        selection = hero;
        Begin(true);
        hitStopUntil = 0f;
        botActive = true;
        int nextLog = 60;
        float realStart = Time.realtimeSinceStartup;
        while (phase is not (Phase.Defeat or Phase.Victory))
        {
            if (elapsed >= nextLog)
            {
                LogBalance("CRYSTAL_BALANCE");
                nextLog += 60;
            }
            if (elapsed >= duration) break;
            if (Time.realtimeSinceStartup - realStart > 600f) break;
            if (phase == Phase.Upgrade) ChooseUpgrade(BotPick());
            if (phase == Phase.Paused) phase = Phase.Playing;
            yield return null;
        }
        botActive = false;
        string result = phase switch
        {
            Phase.Victory => "victory",
            Phase.Defeat => "defeat",
            _ => elapsed >= duration ? "completed" : "timeout"
        };
        float damage = 0f;
        foreach (float amount in damageBySource.Values) damage += amount;
        float dps = elapsed > 0f ? damage / elapsed : 0f;
        LogBalance($"CRYSTAL_BALANCE_END result={result} heroIndex={hero} hero=\"{Roster[hero].Name}\" " +
                   $"dps={dps.ToString("F2", CultureInfo.InvariantCulture)}");
        phase = Phase.Paused;
    }

    private void LogBalance(string tag)
    {
        var build = new System.Text.StringBuilder();
        foreach (Weapon weapon in weapons) build.Append(weapon.Attack).Append(weapon.Evolved ? "*" : weapon.Level.ToString()).Append(' ');
        Debug.Log($"{tag} t={Clock(elapsed)} lv={level} hp={hp:F0}/{maxHp:F0} kills={kills} enemies={enemies.Count} " +
                  $"bosses={bossesDefeated} weapons=[{build.ToString().Trim()}] passives={OwnedPassives}");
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
                OfferKind.NewWeapon => 30,
                OfferKind.WeaponLevel => 20,
                OfferKind.Heal => hp < maxHp * .5f ? 40 : 1,
                OfferKind.NewPassive => 15,
                OfferKind.PassiveLevel => 10,
                _ => 5
            };
            if (score > bestScore) { best = i; bestScore = score; }
        }
        return best;
    }

    // Run from nearby enemies, sidestep orbs, drift toward gems when it is safe.
    private Vector3 BotSteer()
    {
        Vector3 away = Vector3.zero;
        foreach (Enemy enemy in enemies)
        {
            Vector3 d = actor.position - enemy.Root.position;
            d.y = 0f;
            float distance = d.magnitude;
            float reach = enemy.Kind == 2 ? 9f : 5f;
            if (distance > reach || distance < .01f) continue;
            away += d / distance * ((reach - distance) / reach) * (enemy.Kind == 2 ? 3f : 1f);
        }
        foreach (EnemyShot shot in enemyShots)
        {
            Vector3 d = actor.position - shot.Root.position;
            d.y = 0f;
            if (d.sqrMagnitude > 9f || Vector3.Dot(d, shot.Direction) < 0f) continue;
            away += Vector3.Cross(Vector3.up, shot.Direction) * Mathf.Sign(Vector3.Dot(Vector3.Cross(Vector3.up, shot.Direction), d) + .01f) * 1.5f;
        }
        Pickup gem = null;
        float best = 14f * 14f;
        foreach (Pickup pickup in pickups)
        {
            float distance = (pickup.Root.position - actor.position).sqrMagnitude;
            if (distance < best) { best = distance; gem = pickup; }
        }
        Vector3 toward = gem != null ? (gem.Root.position - actor.position).normalized * .7f : Vector3.zero;
        toward.y = 0f;
        Vector3 steer = away.sqrMagnitude > .04f ? away + toward * .3f : toward;
        if (steer.sqrMagnitude < .01f) steer = new Vector3(Mathf.Cos(elapsed * .3f), 0f, Mathf.Sin(elapsed * .3f));
        return steer.normalized;
    }

    private bool BotWantsDash()
    {
        foreach (EnemyShot shot in enemyShots)
            if ((shot.Root.position - actor.position).sqrMagnitude < 1.4f * 1.4f) return true;
        int close = 0;
        foreach (Enemy enemy in enemies)
            if ((enemy.Root.position - actor.position).sqrMagnitude < 1.3f * 1.3f) close++;
        return close >= 3;
    }
}
