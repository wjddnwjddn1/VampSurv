using System.Collections;
using UnityEngine;

// Run the player with --crystal-balance-test to let a simple bot play a 15 minute endless run at 4x speed.
// Logs CRYSTAL_BALANCE lines every game minute and one CRYSTAL_BALANCE_END line, then quits.
public sealed partial class CrystalSurvivor
{
    private bool botActive;

    private IEnumerator BalanceTest()
    {
        capturingUi = true;
        audioEnabled = false;
        yield return new WaitForSecondsRealtime(.5f);
        Begin(true);
        botActive = true;
        int nextLog = 60;
        float realStart = Time.realtimeSinceStartup;
        while (true)
        {
            if (phase == Phase.Upgrade)
            {
                ChooseUpgrade(BotPick());
            }
            if (phase == Phase.Paused) phase = Phase.Playing;
            if (phase is Phase.Defeat or Phase.Victory) break;
            if (elapsed >= nextLog)
            {
                LogBalance("CRYSTAL_BALANCE");
                nextLog += 60;
            }
            if (Time.realtimeSinceStartup - realStart > 600f) break;
            yield return null;
        }
        botActive = false;
        LogBalance($"CRYSTAL_BALANCE_END result={(phase == Phase.Victory ? "victory" : phase == Phase.Defeat ? "defeat" : "timeout")}");
        Application.Quit(0);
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
