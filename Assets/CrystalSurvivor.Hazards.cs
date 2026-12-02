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

    private sealed class FallingRock { public Transform Shadow, Body; public Vector3 At; public float Left, Warn, Up; public bool Spike; }
    private static readonly Color SpikePurple = new(.78f, .45f, 1f);
    private const float SpikeWarn = .95f;
    private const float SpikeRadius = 1.05f;
    private readonly List<FallingRock> rocks = new();
    private float nextRockfall;
    private bool rockHintShown;

    private bool RockfallActive => !BossFight && CurrentHazard is StageHazard.Rockfall or StageHazard.Spikes && elapsed >= (endlessMode ? 120f : 45f);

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
            bool spike = CurrentHazard == StageHazard.Spikes;
            int count = (spike ? 3 : 2) + Mathf.Min(4, Mathf.FloorToInt(minutes / 3f));
            for (int i = 0; i < count; i++)
            {
                Vector2 spread = Random.insideUnitCircle * 4.5f;
                // The first one aims at where the player is heading so standing still is not safe.
                Vector3 at = actor.position + (i == 0 ? lastMovement * 1.2f : new Vector3(spread.x, 0f, spread.y));
                at.y = 0f;
                DropRock(at, (spike ? SpikeWarn : RockWarn) + i * .12f, spike);
            }
            if (!rockHintShown && !smokeTesting && !capturingUi)
            {
                rockHintShown = true;
                ShowToast(spike ? "수정 가시! 보랏빛 바닥에서 벗어나세요" : "낙석 주의! 그림자를 피하고, 적을 그 아래로 유인하세요");
            }
            PlaySfx(spike ? volleyChargeSound : rumbleSound, .45f, .5f);
            StressMark("rockfall");
            Shake(.5f, .12f);
        }

        for (int i = rocks.Count - 1; i >= 0; i--)
        {
            FallingRock rock = rocks[i];
            if (rock.Up > 0f)
            {
                // A spike that already burst: stand for a moment, then sink back.
                rock.Up -= dt;
                rock.Body.position = rock.At + Vector3.up * Mathf.Lerp(-1.4f, .5f, Mathf.Clamp01(rock.Up / .25f));
                if (rock.Up > 0f) continue;
                rocks.RemoveAt(i);
                ReleaseRock(rock);
                continue;
            }
            rock.Left -= dt;
            float t = 1f - Mathf.Clamp01(rock.Left / rock.Warn);
            float radius = rock.Spike ? SpikeRadius : RockRadius;
            float grow = rock.Spike ? .55f + .45f * t + Mathf.Sin(t * 40f) * .05f : .3f + .7f * t;
            rock.Shadow.localScale = new Vector3(radius * 2f * grow, .02f, radius * 2f * grow);
            if (rock.Spike)
            {
                if (FxReady && Random.value < dt * 10f) FxSparkle(rock.At + Vector3.up * .1f, 1, SpikePurple, radius * .7f);
            }
            else
            {
                rock.Body.position = rock.At + Vector3.up * (.4f + 9f * (1f - t * t));
                rock.Body.Rotate(90f * dt, 140f * dt, 0f);
            }
            if (rock.Left > 0f) continue;
            LandRock(rock);
            if (rock.Spike)
            {
                rock.Up = .6f;
                rock.Shadow.gameObject.SetActive(false);
            }
            else
            {
                rocks.RemoveAt(i);
                ReleaseRock(rock);
            }
            if (phase != Phase.Playing) return;
        }
    }

    private void DropRock(Vector3 at, float warn, bool spike = false)
    {
        var rock = new FallingRock { At = at, Left = warn, Warn = warn, Spike = spike };
        rock.Shadow = PooledShape("rock_shadow", "Rock shadow", PrimitiveType.Cylinder, at + Vector3.up * .03f,
            new Vector3(.8f, .02f, .8f), spike ? new Color(.36f, .12f, .5f) : new Color(.08f, .03f, .04f));
        rock.Shadow.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (rock.Shadow.TryGetComponent<Collider>(out var collider)) collider.enabled = false;
        if (spike)
        {
            rock.Body = PooledShape("spike", "Crystal spike", PrimitiveType.Sphere, at + Vector3.down * 1.4f,
                new Vector3(.55f, 1.7f, .55f), SpikePurple);
            if (experienceCrystalMesh) rock.Body.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
            rock.Body.rotation = Quaternion.Euler(Random.Range(-12f, 12f), Random.Range(0f, 360f), Random.Range(-12f, 12f));
            SetShotGlow(rock.Body, SpikePurple);
        }
        else
        {
            rock.Body = Rent("rock_lp", () => BuildLowPolyRock(null, Vector3.zero, 1f, new Color(.4f, .36f, .4f), Random.Range(0, 9999)));
            rock.Body.position = at + Vector3.up * 9f;
            rock.Body.rotation = Random.rotation;
        }
        rocks.Add(rock);
    }

    private void LandRock(FallingRock rock)
    {
        Vector3 at = rock.At;
        bool spike = rock.Spike;
        float radius = spike ? SpikeRadius : RockRadius;
        StressMark("rockland");
        if (spike)
        {
            PlaySfx(shatterSound, .45f, .08f);
            PlayEffect("spike", at, radius * 2.4f, () =>
            {
                if (!FxReady) return;
                FxFlash(at + Vector3.up * .5f, SpikePurple, 1.6f, .1f);
                FxSparkle(at + Vector3.up * .5f, 8, SpikePurple, .7f);
                FxShockwave(at, radius * 1.1f, SpikePurple, .25f, .18f);
            });
        }
        else
        {
            PlaySfx(boomSound, .45f, .08f);
            PlayEffect("rockfall", at, RockRadius * 2.4f, () =>
            {
                if (!FxReady) return;
                FxDust(at, RockRadius * 1.3f, 10, new Color(.55f, .5f, .45f));
                FxShockwave(at, RockRadius * 1.15f, new Color(.85f, .75f, .6f), .3f, .22f);
                FxEmbers(at + Vector3.up * .3f, 6, new Color(.6f, .55f, .5f), 3f);
            });
        }
        Shake(.1f, .12f);
        float playerDamage = spike ? 12f : RockPlayerDamage;
        float enemyDamage = spike ? 60f : RockEnemyDamage;
        string saved = damageSource;
        damageSource = spike ? "수정 가시" : "낙석";
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            Enemy enemy = enemies[i];
            Vector3 d = enemy.Root.position - at;
            d.y = 0f;
            if (d.sqrMagnitude < (radius + enemy.Size * .5f) * (radius + enemy.Size * .5f))
                Hurt(enemy, enemy.Kind == 2 ? enemyDamage * 2f : enemyDamage);
        }
        damageSource = saved;
        Vector3 toPlayer = actor.position - at;
        toPlayer.y = 0f;
        if (toPlayer.sqrMagnitude < radius * radius) DamagePlayer(playerDamage);
    }

    private void ReleaseRock(FallingRock rock)
    {
        Release("rock_shadow", rock.Shadow);
        Release(rock.Spike ? "spike" : "rock_lp", rock.Body);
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
