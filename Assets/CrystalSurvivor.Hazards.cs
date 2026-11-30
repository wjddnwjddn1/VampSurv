using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Stage hazard: in the deeper maps (and endless after two minutes) the ceiling sheds rocks.
// A shadow grows on the ground first, then the rock lands and hurts the player and enemies alike,
// so the player can steer enemies under it or has to move out of the way.
public sealed partial class CrystalSurvivor
{
    private const float RockWarn = 1.35f;
    private const float RockRadius = 1.25f;
    private const float RockPlayerDamage = 14f;
    private const float RockEnemyDamage = 70f;

    private sealed class FallingRock { public Transform Shadow, Body; public Vector3 At; public float Left; }
    private readonly List<FallingRock> rocks = new();
    private float nextRockfall;
    private bool rockHintShown;

    private bool RockfallActive => !BossFight && (endlessMode ? elapsed >= 120f : chapter >= 2 && elapsed >= 45f);

    private void ResetHazards()
    {
        foreach (FallingRock rock in rocks) ReleaseRock(rock);
        rocks.Clear();
        nextRockfall = endlessMode ? 120f : 45f;
        rockHintShown = false;
    }

    private void UpdateHazards(float dt)
    {
        if (RockfallActive && elapsed >= nextRockfall)
        {
            // Busier later on: more rocks per wave and shorter gaps.
            float minutes = elapsed / 60f;
            nextRockfall = elapsed + Mathf.Lerp(13f, 7f, Mathf.Clamp01(minutes / 12f)) * Random.Range(.85f, 1.15f);
            int count = 2 + Mathf.Min(4, Mathf.FloorToInt(minutes / 3f));
            for (int i = 0; i < count; i++)
            {
                Vector2 spread = Random.insideUnitCircle * 4.5f;
                // The first rock aims at where the player is heading so standing still is not safe.
                Vector3 at = actor.position + (i == 0 ? lastMovement * 1.2f : new Vector3(spread.x, 0f, spread.y));
                at.y = 0f;
                DropRock(at, RockWarn + i * .12f);
            }
            if (!rockHintShown && !smokeTesting && !capturingUi)
            {
                rockHintShown = true;
                ShowToast("낙석 주의! 그림자를 피하고, 적을 그 아래로 유인하세요");
            }
            PlaySfx(rumbleSound, .5f, .5f);
            StressMark("rockfall");
            Shake(.12f, .5f);
        }

        for (int i = rocks.Count - 1; i >= 0; i--)
        {
            FallingRock rock = rocks[i];
            rock.Left -= dt;
            float t = 1f - Mathf.Clamp01(rock.Left / RockWarn);
            rock.Shadow.localScale = new Vector3(RockRadius * 2f * (.3f + .7f * t), .02f, RockRadius * 2f * (.3f + .7f * t));
            rock.Body.position = rock.At + Vector3.up * (.4f + 9f * (1f - t * t));
            rock.Body.Rotate(90f * dt, 140f * dt, 0f);
            if (rock.Left > 0f) continue;
            rocks.RemoveAt(i);
            LandRock(rock);
            ReleaseRock(rock);
            if (phase != Phase.Playing) return;
        }
    }

    private void DropRock(Vector3 at, float warn)
    {
        var rock = new FallingRock { At = at, Left = warn };
        rock.Shadow = PooledShape("rock_shadow", "Rock shadow", PrimitiveType.Cylinder, at + Vector3.up * .03f,
            new Vector3(.8f, .02f, .8f), new Color(.08f, .03f, .04f));
        rock.Shadow.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rock.Body = PooledShape("rock", "Falling rock", PrimitiveType.Cube, at + Vector3.up * 9f,
            new Vector3(.9f, .75f, .85f), new Color(.36f, .33f, .38f));
        rock.Body.rotation = Random.rotation;
        rocks.Add(rock);
    }

    private void LandRock(FallingRock rock)
    {
        Vector3 at = rock.At;
        StressMark("rockland");
        PlaySfx(boomSound, .45f, .08f);
        PlayEffect("rockfall", at, RockRadius * 2.4f, () =>
        {
            if (!FxReady) return;
            FxDust(at, RockRadius * 1.3f, 10, new Color(.55f, .5f, .45f));
            FxShockwave(at, RockRadius * 1.15f, new Color(.85f, .75f, .6f), .3f, .22f);
            FxEmbers(at + Vector3.up * .3f, 6, new Color(.6f, .55f, .5f), 3f);
        });
        Shake(.1f, .12f);
        string saved = damageSource;
        damageSource = "낙석";
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            Enemy enemy = enemies[i];
            Vector3 d = enemy.Root.position - at;
            d.y = 0f;
            if (d.sqrMagnitude < (RockRadius + enemy.Size * .5f) * (RockRadius + enemy.Size * .5f))
                Hurt(enemy, enemy.Kind == 2 ? RockEnemyDamage * 2f : RockEnemyDamage);
        }
        damageSource = saved;
        Vector3 toPlayer = actor.position - at;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < RockRadius * RockRadius) DamagePlayer(RockPlayerDamage);
    }

    private void ReleaseRock(FallingRock rock)
    {
        Release("rock_shadow", rock.Shadow);
        Release("rock", rock.Body);
    }

    private void TestHazards()
    {
        Begin(true);
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        elapsed = 130f;
        nextRockfall = elapsed;
        UpdateHazards(.01f);
        if (rocks.Count < 2) throw new System.Exception("Rockfall did not start in endless");
        foreach (FallingRock r in rocks) ReleaseRock(r);
        rocks.Clear();

        SpawnEnemy(0, actor.position + Vector3.forward * 4f);
        Enemy target = enemies[^1];
        target.Health = target.MaxHealth = 10f;
        nextRockfall = float.MaxValue;
        DropRock(target.Root.position, .05f);
        float health = hp;
        hitFlash = 0f;
        UpdateHazards(.1f);
        if (enemies.Contains(target)) throw new System.Exception("Rock did not crush the enemy");
        if (hp != health) throw new System.Exception("Rock hurt the player from far away");

        DropRock(actor.position, .05f);
        hitFlash = 0f;
        UpdateHazards(.1f);
        if (hp >= health) throw new System.Exception("Rock did not hurt the player under it");
        ResetHazards();
    }
}
