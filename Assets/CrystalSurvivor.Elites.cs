using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Elite traits: after a few minutes elites roll one trait, shown over their health bar.
public sealed partial class CrystalSurvivor
{
    private const float EliteTraitTime = 150f;
    private enum EliteTrait { None, Rush, Split, Regen }
    private static readonly string[] EliteTraitNames = { "", "질주", "분열", "재생" };
    private static readonly Color RegenGreen = new(.45f, 1f, .55f);
    private readonly List<Vector3> pendingSplits = new();

    private void RollEliteTrait(Enemy elite, EliteTrait? forced = null)
    {
        elite.Trait = forced ?? (elapsed < EliteTraitTime ? EliteTrait.None : (EliteTrait)Random.Range(1, 4));
        MarkSeen(CollectionKind.Enemy, $"elite-{elite.Trait}");
        elite.TraitTimer = 2.5f;
    }

    // Rush elites charge in short bursts.
    private float EliteSpeedFactor(Enemy enemy, float dt)
    {
        if (enemy.Trait != EliteTrait.Rush) return 1f;
        enemy.TraitTimer -= dt;
        if (enemy.TraitTimer > .6f) return 1f;
        if (enemy.TraitTimer <= 0f) enemy.TraitTimer = 3.6f;
        if (FxReady && Random.value < dt * 20f) FxEmbers(enemy.Root.position + Vector3.up * .3f, 1, Coral, 1.5f);
        return 2.6f;
    }

    private void OnEliteKilled(Enemy enemy, Vector3 origin)
    {
        if (enemy.Trait == EliteTrait.Split) pendingSplits.Add(origin);
    }

    private void UpdateEliteTraits(float dt)
    {
        foreach (Enemy enemy in enemies)
        {
            if (enemy.Trait != EliteTrait.Regen || enemy.Health >= enemy.MaxHealth) continue;
            enemy.Health = Mathf.Min(enemy.MaxHealth, enemy.Health + enemy.MaxHealth * .03f * dt);
            if (FxReady && Random.value < dt * 5f) FxSparkle(enemy.Root.position + Vector3.up * .5f, 1, RegenGreen, enemy.Size);
        }
        if (pendingSplits.Count == 0) return;
        foreach (Vector3 origin in pendingSplits)
            for (int i = 0; i < 4 && enemies.Count < EnemyLimit; i++)
            {
                float angle = i * Mathf.PI * .5f + .4f;
                SpawnEnemy(0, origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * .9f);
            }
        pendingSplits.Clear();
    }

    // Small health bar (and trait tag) over each elite on screen.
    private void DrawEliteBars()
    {
        foreach (Enemy enemy in enemies)
        {
            if (!enemy.Elite) continue;
            Vector2 point = WorldToGui(enemy.Root.position + Vector3.up * (enemy.Size * 2.4f + .6f), out bool visible);
            if (!visible || point.x < guiSafeBounds.xMin || point.x > guiSafeBounds.xMax ||
                point.y < guiSafeBounds.yMin + 110f || point.y > guiSafeBounds.yMax) continue;
            float ratio = Mathf.Clamp01(enemy.Health / Mathf.Max(1f, enemy.MaxHealth));
            Rect bar = new(point.x - 32f, point.y, 64f, 7f);
            RoundFill(new Rect(bar.x - 2f, bar.y - 2f, bar.width + 4f, bar.height + 4f), new Color(0f, 0f, 0f, .55f), 5f);
            RoundFill(new Rect(bar.x, bar.y, bar.width * ratio, bar.height), enemy.Trait == EliteTrait.Regen ? RegenGreen : Gold, 3.5f);
            if (enemy.Trait == EliteTrait.None) continue;
            Rect tag = new(point.x - 26f, point.y - 22f, 52f, 18f);
            Color traitColor = enemy.Trait == EliteTrait.Rush ? Coral : enemy.Trait == EliteTrait.Regen ? RegenGreen : Gold;
            Card(tag, traitColor, 9f);
            Label(tag, EliteTraitNames[(int)enemy.Trait], 12, Ink, true, TextAnchor.MiddleCenter);
        }
    }

    private void TestEliteTraits()
    {
        Begin(true);
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        SpawnElite(actor.position + Vector3.forward * 8f);
        Enemy elite = enemies[^1];
        RollEliteTrait(elite, EliteTrait.Split);
        int before = enemies.Count;
        Hurt(elite, 100000f);
        UpdateEliteTraits(.01f);
        if (enemies.Count != before - 1 + 4) throw new System.Exception("Split elite did not split");

        SpawnElite(actor.position + Vector3.forward * 8f);
        elite = enemies[^1];
        RollEliteTrait(elite, EliteTrait.Regen);
        elite.Health = elite.MaxHealth * .5f;
        UpdateEliteTraits(1f);
        if (elite.Health <= elite.MaxHealth * .5f) throw new System.Exception("Regen elite did not heal");

        RollEliteTrait(elite, EliteTrait.Rush);
        elite.TraitTimer = .5f;
        if (EliteSpeedFactor(elite, .01f) <= 1f) throw new System.Exception("Rush elite did not charge");
        pendingSplits.Clear();
    }
}
