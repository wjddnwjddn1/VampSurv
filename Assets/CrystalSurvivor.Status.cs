using UnityEngine;
using Random = UnityEngine.Random;

// Status effects on enemies: frost (slow), burn (damage over time) and shock (short stun).
// Each has its own look so the player can read what their build is doing.
public sealed partial class CrystalSurvivor
{
    private static readonly Color FrostBlue = new(.62f, .9f, 1f);
    private static readonly Color BurnOrange = new(1f, .52f, .18f);
    private static readonly Color ShockYellow = new(1f, .95f, .45f);
    private const float BurnTick = .5f;

    private void ApplyBurn(Enemy enemy, float dps, float duration = 2.5f)
    {
        enemy.BurnDps = Mathf.Max(enemy.BurnDps, dps * soulBurnAmp);
        enemy.BurnTime = Mathf.Max(enemy.BurnTime, duration * soulDurationScale);
        CheckElementalReactions(enemy);
    }

    private void AreaBurn(Vector3 center, float range, float dps)
    {
        range *= AreaScale;
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            if ((enemies[i].Root.position - center).sqrMagnitude < range * range) ApplyBurn(enemies[i], dps);
        }
    }

    private void ApplyShock(Enemy enemy, float duration)
    {
        bool fresh = enemy.ShockTime <= 0f;
        float scaled = duration * soulDurationScale;
        enemy.ShockTime = Mathf.Max(enemy.ShockTime, enemy.Kind == 2 ? scaled * .3f : scaled);
        if (fresh && FxReady) FxFlash(enemy.Root.position + Vector3.up * .5f, ShockYellow, enemy.Size * 2.2f, .07f);
        if (fresh) SpreadShockThroughWater(enemy, duration);
    }

    // Speed multiplier from statuses: shocked enemies stop briefly, frozen ones crawl.
    private static float StatusSpeedFactor(Enemy enemy) =>
        enemy.ShockTime > 0f ? (enemy.Kind == 2 ? .5f : 0f) : enemy.SlowTime > 0f ? .58f : 1f;

    // Burn ticks run here, outside the movement loop, so a burning enemy can die safely.
    private void UpdateStatuses(float dt)
    {
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            Enemy enemy = enemies[i];
            enemy.ShockTime = Mathf.Max(0f, enemy.ShockTime - dt);
            StatusVisuals(enemy, dt);
            UpdateStatusTint(enemy);
            if (enemy.BurnTime <= 0f) continue;
            enemy.BurnTime -= dt;
            enemy.BurnClock += dt;
            if (enemy.BurnClock < BurnTick && enemy.BurnTime > 0f) continue;
            float damage = enemy.BurnDps * Mathf.Min(enemy.BurnClock, BurnTick);
            enemy.BurnClock = 0f;
            if (enemy.BurnTime <= 0f) enemy.BurnDps = 0f;
            BurnDamage(enemy, damage);
        }
    }

    private void BurnDamage(Enemy enemy, float damage)
    {
        float dealt = damage * DamageScale * SoulstoneTagMultiplier(SkillTag.Fire | SkillTag.Lasting, enemy);
        if (dealt <= 0f) return;
        string saved = damageSource;
        SkillTag savedTags = currentDamageTags;
        damageSource = "화상";
        currentDamageTags = SkillTag.Fire | SkillTag.Lasting;
        if (enemy.Health - dealt > 0f)
        {
            CountDamage(dealt);
            enemy.Health -= dealt;
            ShowDamage(enemy.Root.position, dealt, false);
        }
        else Hurt(enemy, damage);
        damageSource = saved;
        currentDamageTags = savedTags;
    }

    private void StatusVisuals(Enemy enemy, float dt)
    {
        UpdateEnemyStatusAttachments(enemy, dt);
        if (!FxReady) return;
        Vector3 body = enemy.Root.position + Vector3.up * (enemy.Size * .9f);
        float size = enemy.Size * (enemy.Elite ? 1.6f : 1f);
        if (enemy.BurnTime > 0f)
        {
            // #03 Clean single base flame (BurnRig) + occasional rising ember/smoke instead of noisy body-wide fireballs
            if (Random.value < dt * 8f) FxEmbers(enemy.Root.position + Vector3.up * .35f, 1, BurnOrange, 1.8f, .35f);
            if (Random.value < dt * 5f) FxSmoke(body + Vector3.up * .25f, 1, new Color(.5f, .47f, .45f, .65f), .38f * size + .24f);
        }
        if (enemy.SlowTime > 0f)
        {
            if (Random.value < dt * 10f) FxSparkle(body, 1, FrostBlue, size * 1.1f);
        }
        if (enemy.ShockTime > 0f && Random.value < dt * 14f)
        {
            Vector3 a = body + Random.insideUnitSphere * size * 1.1f;
            Vector3 b = body + Random.insideUnitSphere * size * 1.1f;
            FxLightning(a, b, ShockYellow, .09f);
            if (Random.value < .4f) FxSparkle(body, 2, ShockYellow, size);
        }
    }

    // Tint the whole body by status so it reads at a glance: shock > burn > frost.
    private MaterialPropertyBlock statusBlock;

    private void UpdateStatusTint(Enemy enemy)
    {
        // Shock blinks rapidly; burn flickers warm orange saturation (+0.1 pulse, PDF #03); frost chills to crisp ice-cyan (#04).
        bool shockBlink = enemy.ShockTime > 0f && Mathf.Repeat(Time.time * 14f, 1f) < .5f;
        bool burnGlow = enemy.BurnTime > 0f && Mathf.Repeat(Time.time * 5.5f + enemy.Step * .1f, 1f) < .5f;
        int tint = shockBlink ? 3 : enemy.BurnTime > 0f ? (burnGlow ? 5 : 2) : enemy.SlowTime > 0f ? 1 : enemy.Treasure ? 4 : 0;
        if (tint == enemy.StatusTint) return;
        enemy.StatusTint = tint;
        ApplyEnemyBodyTint(enemy);
    }

    private void ApplyEnemyBodyTint(Enemy enemy)
    {
        EnsureRenderers(enemy);
        Color tint = enemy.StatusTint switch
        {
            5 => new(1.18f, .76f, .52f),
            4 => new(1.45f, 1.2f, .55f),
            3 => new(1.12f, 1.08f, .84f),
            2 => new(.86f, .54f, .40f),
            1 => new(.56f, .86f, 1.08f),
            _ => Color.white
        };
        bool flashing = enemy.Flash > 0f;
        statusBlock ??= new MaterialPropertyBlock();
        for (int i = 0; i < enemy.Renderers.Length; i++)
        {
            Renderer renderer = enemy.Renderers[i];
            if (!renderer) continue;
            for (int j = 0; j < enemy.Materials[i].Length; j++)
            {
                var material = enemy.Materials[i][j];
                if (!material) continue;
                if (!flashing && enemy.StatusTint == 0)
                {
                    renderer.SetPropertyBlock(null, j);
                    continue;
                }
                string property = System.Array.Find(TintProperties, material.HasProperty);
                if (property == null) continue;
                Color body = material.GetColor(property) * tint;
                if (flashing) body = Color.Lerp(body, Color.white, .23f);
                statusBlock.Clear();
                statusBlock.SetColor(property, body);
                renderer.SetPropertyBlock(statusBlock, j);
            }
        }
    }

    private void TestStatuses()
    {
        Begin(true);
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        SpawnEnemy(0, actor.position + Vector3.forward * 6f);
        Enemy target = enemies[^1];
        target.Health = target.MaxHealth = 1000f;
        ApplyBurn(target, 20f);
        UpdateStatuses(.6f);
        if (target.Health >= 1000f) throw new System.Exception("Burn did not damage over time");

        ApplyShock(target, .5f);
        Vector3 before = target.Root.position;
        MoveEnemies(.1f);
        if ((target.Root.position - before).sqrMagnitude > .01f) throw new System.Exception("Shock did not stop the enemy");

        target.Health = 1f;
        target.BurnClock = BurnTick;
        ApplyBurn(target, 50f);
        UpdateStatuses(.01f);
        if (enemies.Contains(target)) throw new System.Exception("Burn did not finish off the enemy");
    }
}
