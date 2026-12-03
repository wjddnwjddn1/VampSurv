using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Ranged wisps: some wisps keep their distance and lob slow, dodgeable orbs at the player.
public sealed partial class CrystalSurvivor
{
    private const float ShooterChance = .15f;
    private float ShooterUnlockTime => endlessMode ? 45f : chapter == 0 ? 150f : 75f;
    private const float ShooterRange = 7f;
    private const float ShooterInterval = 2.8f;
    private const float ShooterWindup = .45f;
    private const float EnemyShotSpeed = 6.2f;
    private const float EnemyShotDamage = 8f;
    private const float EnemyShotLife = 3.2f;
    private const float EnemyShotHitRadius = .55f;
    private const int MaxEnemyShots = 40;

    private sealed class EnemyShot { public Transform Root; public Vector3 Direction; public float Life; }
    private readonly List<EnemyShot> enemyShots = new();

    private bool ShouldSpawnShooter(int kind) =>
        kind == 1 && !spawningTreasure && (DailyWispCrossfire || smokeForceShooter ||
            !BossFight && elapsed >= ShooterUnlockTime && Random.value < ShooterChance);

    private bool smokeForceShooter;

    // A small glowing orb over the wisp's head tells the player which wisps shoot.
    private bool shooterHintShown;

    private void MarkShooter(Enemy enemy)
    {
        enemy.Shooter = true;
        MarkSeen(CollectionKind.Enemy, "shooter");
        if (!shooterHintShown && !smokeTesting && !capturingUi)
        {
            shooterHintShown = true;
            ShowToast("원거리 위습! Space 대시로 탄을 피하세요");
        }
        enemy.ShotCooldown = 1.2f + Random.value * ShooterInterval;
        enemy.Speed *= .82f;
        enemy.Health *= .85f;
        enemy.MaxHealth = enemy.Health;
        Color orbColor = enemy.VariantName == "wisp-red" ? new Color(1f, .38f, .14f) : Coral;
        enemy.ShooterOrb = Shape("Shooter Orb", PrimitiveType.Sphere, Vector3.up * 1.15f, Vector3.one * .2f, orbColor, enemy.Root);
        enemy.ShooterOrb.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        SetShotGlow(enemy.ShooterOrb, orbColor);
    }

    // Steering for shooters: back off when too close, circle at range, close in when far.
    private Vector3 ShooterSteer(Enemy enemy, Vector3 pull, float dt)
    {
        pull.y = 0f;
        float distance = pull.magnitude;
        Vector3 toward = distance > .001f ? pull / distance : Vector3.forward;
        Vector3 side = new(-toward.z, 0f, toward.x);
        if (Mathf.Sin(enemy.Step * .07f + enemy.MaxHealth) < 0f) side = -side;

        enemy.ShotCooldown -= dt;
        bool winding = enemy.ShotCooldown <= ShooterWindup;
        if (enemy.ShooterOrb)
        {
            float charge = winding ? 1f - Mathf.Clamp01(enemy.ShotCooldown / ShooterWindup) : 0f;
            enemy.ShooterOrb.localScale = Vector3.one * (.2f + charge * .22f + Mathf.Sin(enemy.Step * .5f) * .02f);
        }
        if (enemy.ShotCooldown <= 0f)
        {
            enemy.ShotCooldown = ShooterInterval * Random.Range(.85f, 1.15f);
            if (distance < ShooterRange + 4f) FireEnemyShot(enemy, toward);
        }

        if (winding) return Vector3.zero; // hold still while charging so the shot reads clearly
        if (distance < ShooterRange - 1.2f) return -toward * .8f + side * .35f;
        if (distance < ShooterRange + 1.2f) return side * .55f;
        return toward;
    }

    private void FireEnemyShot(Enemy enemy, Vector3 direction)
    {
        if (enemyShots.Count >= MaxEnemyShots) return;
        Color shotTint = enemy.VariantName == "wisp-red" || enemy.BossVariant == 1 ? new Color(1f, .38f, .14f)
            : enemy.BossVariant == 2 ? GravityViolet : Coral;
        Vector3 origin = enemy.Root.position + direction * (enemy.Size + .1f) + Vector3.up * .55f;
        Transform root = PooledShape("shot", "Enemy Shot", PrimitiveType.Sphere, origin, new Vector3(.27f, .27f, .48f), shotTint);
        root.rotation = Quaternion.LookRotation(direction);
        SetupShotTrail(root, shotTint, false);
        SetShotGlow(root, shotTint);
        enemyShots.Add(new EnemyShot { Root = root, Direction = direction, Life = EnemyShotLife });
        PlaySfx(enemyShotSound, .22f, .12f);
        if (enemy.Kind != 2) FxFlash(origin, shotTint, .62f, .07f);
    }

    private void MoveEnemyShots(float dt)
    {
        for (int i = enemyShots.Count - 1; i >= 0; i--)
        {
            EnemyShot shot = enemyShots[i];
            Vector3 from = shot.Root.position;
            Vector3 travel = shot.Direction * (EnemyShotSpeed * Mathf.Min(dt, shot.Life));
            shot.Life -= dt;
            Vector3 toward = actor.position - from;
            toward.y = 0f;
            float along = Vector3.Dot(toward, shot.Direction);
            float closest = Mathf.Clamp(along, 0f, travel.magnitude);
            bool hit = (toward - shot.Direction * closest).sqrMagnitude <= EnemyShotHitRadius * EnemyShotHitRadius;
            Vector3 end = from + travel;
            shot.Root.position = end;
            if (!hit && shot.Life > 0f) continue;

            // A lethal hit can revive the player and clear the remaining enemy shots.
            enemyShots.RemoveAt(i);
            ReleaseShot(shot.Root);
            if (hit)
            {
                Vector3 at = from + shot.Direction * closest;
                DamagePlayer(EnemyShotDamage);
                PlayEffect("enemy_hit", at, 1.2f, () =>
                {
                    if (!FxReady) return;
                    FxFlash(at, Coral, .72f, .065f);
                    FxEmbers(at, 5, Coral, 2.6f);
                });
            }
            else if (FxReady) FxSparkle(end, 3, Coral, .3f);
            if (phase != Phase.Playing || enemyShots.Count == 0) return;
        }
    }

    // Bosses also throw a ring of orbs now and then, so keeping your distance is not free.
    private const float VolleyInterval = 6.5f;
    private const float VolleyWindup = .7f;

    private bool BossVolleys => endlessMode || chapter >= 2;

    private bool UpdateBossVolley(Enemy enemy, float dt)
    {
        if (!BossVolleys || enemy.Windup > 0f) return false;
        if (enemy.ShotCooldown == 0f) enemy.ShotCooldown = 4f;
        if (!enemy.Enraged && enemy.Health < enemy.MaxHealth * .5f) Enrage(enemy);
        if (enemy.VolleyWindup > 0f)
        {
            enemy.VolleyWindup -= dt;
            if (enemy.VolleyWindup > 0f) return true;
            int count = enemy == finalBoss ? 16 : 10 + Mathf.Min(4, bossesDefeated * 2);
            float offset = Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
                FireEnemyShot(enemy, Quaternion.Euler(0f, offset + i * 360f / count, 0f) * Vector3.forward);
            Vector3 center = enemy.Root.position;
            PlayEffect("volley", center, 3.6f, () => { if (FxReady) FxShockwave(center, 1.8f, Coral, .3f, .25f); });
            PlaySfx(whooshSound, .55f, .2f);
            return true;
        }
        enemy.ShotCooldown -= dt;
        if (enemy.ShotCooldown > 0f) return false;
        enemy.ShotCooldown = VolleyInterval * (enemy.Enraged ? .6f : 1f);
        enemy.VolleyWindup = VolleyWindup;
        PlaySfx(volleyChargeSound, .4f, .5f);
        if (FxReady)
        {
            FxImplode(enemy.Root.position + Vector3.up * .8f, 2.2f, 14, Coral, VolleyWindup);
            FxFlash(enemy.Root.position + Vector3.up * .8f, Coral, 1.6f, .2f);
        }
        PlayAction(enemy.Motion, "slash");
        return true;
    }

    // Below half health a boss gets angry: faster, and its volleys come more often.
    private void Enrage(Enemy enemy)
    {
        enemy.Enraged = true;
        enemy.Speed *= 1.3f;
        enemy.ShotCooldown = Mathf.Min(enemy.ShotCooldown, 1.2f);
        ShowBanner("보스 분노!", "더 빨라지고 탄막이 잦아집니다", Warning);
        PlaySfx(enrageSound, .65f, 0f);
        Shake(.2f, .18f);
        Vector3 at = enemy.Root.position;
        PlayEffect("enrage", at, 6.4f, () =>
        {
            if (!FxReady) return;
            FxFlash(at + Vector3.up * .8f, Warning, 3f, .14f);
            FxShockwave(at, 3.2f, Warning, .4f, .35f);
            FxEmbers(at + Vector3.up * .6f, 18, Warning, 4f);
        });
    }

    private void ClearEnemyShots(bool resetHint = true)
    {
        if (resetHint) shooterHintShown = false;
        foreach (EnemyShot shot in enemyShots) ReleaseShot(shot.Root);
        enemyShots.Clear();
    }

    private void TestEnemyShotRevive()
    {
        Begin();
        revivesLeft = 1;
        hp = 1f;

        Enemy enemy = enemies[0];
        FireEnemyShot(enemy, Vector3.forward);
        FireEnemyShot(enemy, Vector3.forward);
        Transform otherShot = enemyShots[0].Root;
        Transform lethalShot = enemyShots[1].Root;
        lethalShot.position = actor.position;

        MoveEnemyShots(.01f);

        if (phase != Phase.Playing || hp != maxHp * .5f || revivesLeft != 0 || graceUntil <= elapsed)
            throw new System.Exception("Lethal enemy shot did not trigger revive");
        if (enemyShots.Count != 0)
            throw new System.Exception("Enemy shots remained after revive");

        int lethalReturns = 0, otherReturns = 0;
        if (pool.TryGetValue("shot", out var returnedShots))
        {
            foreach (Transform root in returnedShots)
            {
                if (root == lethalShot) lethalReturns++;
                if (root == otherShot) otherReturns++;
            }
        }
        if (lethalReturns != 1 || otherReturns != 1)
            throw new System.Exception("Enemy shots were not returned to the pool exactly once after revive");
    }

    private void TestRanged()
    {
        Begin();
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        smokeForceShooter = true;
        SpawnEnemy(1, actor.position + Vector3.forward * 5f);
        smokeForceShooter = false;
        Enemy shooter = enemies[enemies.Count - 1];
        if (!shooter.Shooter || !shooter.ShooterOrb) throw new System.Exception("Shooter wisp did not spawn");
        Vector3 before = shooter.Root.position;
        shooter.ShotCooldown = 2f;
        MoveEnemies(.2f);
        if ((shooter.Root.position - actor.position).sqrMagnitude <= (before - actor.position).sqrMagnitude)
            throw new System.Exception("Shooter did not keep its distance");
        shooter.ShotCooldown = .01f;
        MoveEnemies(.05f);
        if (enemyShots.Count != 1) throw new System.Exception("Shooter did not fire");
        float health = hp;
        hitFlash = 0f;
        enemyShots[0].Root.position = actor.position - enemyShots[0].Direction;
        MoveEnemyShots(.35f);
        if (enemyShots.Count != 0 || hp >= health) throw new System.Exception("Enemy shot did not hit the player");
        shooter.ShotCooldown = .01f;
        MoveEnemies(.05f);
        hitFlash = 0f;
        TryDash(Vector3.right);
        health = hp;
        enemyShots[0].Root.position = actor.position;
        MoveEnemyShots(.01f);
        if (hp != health) throw new System.Exception("Dash did not dodge the enemy shot");
        ClearEnemyShots();

        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        endlessMode = true;
        SpawnEnemy(2, actor.position + Vector3.forward * 9f);
        Enemy boss = enemies[enemies.Count - 1];
        boss.ShotCooldown = .01f;
        MoveEnemies(.05f);
        if (boss.VolleyWindup <= 0f) throw new System.Exception("Boss volley did not wind up");
        MoveEnemies(VolleyWindup + .05f);
        if (enemyShots.Count < 10) throw new System.Exception("Boss volley did not fire a ring");
        ClearEnemyShots();
        boss.Health = boss.MaxHealth * .4f;
        boss.VolleyWindup = 0f;
        MoveEnemies(.01f);
        if (!boss.Enraged) throw new System.Exception("Boss did not enrage below half health");
        ClearEnemyShots();
        shooter = boss;

        damageBySource.Clear();
        damageSource = "시험";
        Hurt(shooter, 3f);
        damageSource = null;
        if (!damageBySource.TryGetValue("시험", out float counted) || counted <= 0f)
            throw new System.Exception("Damage report did not count a hit");
    }
}
