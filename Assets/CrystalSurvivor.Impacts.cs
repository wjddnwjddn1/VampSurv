using System.Collections.Generic;
using UnityEngine;

public sealed partial class CrystalSurvivor
{
    private enum ImpactStyle { Ember, Frost, Rift }
    private sealed class CombatImpact
    {
        public Transform Root;
        public Transform[] Shards;
        public ImpactStyle Style;
        public float Age, Duration, Radius;
    }
    private readonly List<CombatImpact> combatImpacts = new();

    private void SpawnImpact(Vector3 origin, ImpactStyle style, float radius)
    {
        var root = new GameObject(style.ToString() + " impact").transform;
        root.position = origin;
        int count = style == ImpactStyle.Frost ? 14 : 9;
        var impact = new CombatImpact
        {
            Root = root, Style = style, Radius = radius, Shards = new Transform[count],
            Duration = style switch { ImpactStyle.Ember => .52f, ImpactStyle.Frost => .9f, _ => .68f }
        };
        Color primary = style switch
        {
            ImpactStyle.Ember => new(1f, .35f, .08f),
            ImpactStyle.Frost => new(.40f, .81f, 1f),
            _ => new(.72f, .26f, .98f)
        };
        for (int i = 0; i < count; i++)
        {
            Color color = i % 3 == 0 ? Color.Lerp(primary, Color.white, .55f) : primary;
            var shard = new GameObject("Impact crystal");
            shard.transform.SetParent(root, false);
            shard.AddComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
            shard.AddComponent<MeshRenderer>().sharedMaterial = Paint(color);
            impact.Shards[i] = shard.transform;
        }
        combatImpacts.Add(impact);
        PoseImpact(impact);
    }

    private static void PoseImpact(CombatImpact impact)
    {
        float t = Mathf.Clamp01(impact.Age / impact.Duration);
        for (int i = 0; i < impact.Shards.Length; i++)
        {
            float angle = i * Mathf.PI * 2f / impact.Shards.Length;
            float stagger = (i % 3) * .055f;
            float f = Mathf.Clamp01((t - stagger) / (1f - stagger));
            float size = .82f + (i % 4) * .12f;
            float fade = Mathf.Clamp01((1f - f) * 4f);
            float distance, elevation, height, width;
            switch (impact.Style)
            {
                case ImpactStyle.Ember:
                    distance = impact.Radius * (.10f + .9f * f) * size;
                    elevation = .12f + Mathf.Sin(f * Mathf.PI) * (.56f + .1f * (i % 3));
                    height = .54f * fade;
                    width = .24f * fade;
                    angle += f * .13f;
                    break;
                case ImpactStyle.Frost:
                    distance = impact.Radius * (.47f + (i % 4) * .14f);
                    elevation = .04f;
                    height = Mathf.Clamp01(f * 7f) * fade * .94f * size;
                    width = height * .33f;
                    break;
                default:
                    distance = impact.Radius * Mathf.Lerp(1f, .23f, f * f);
                    elevation = .08f + f * .46f;
                    height = .20f * fade;
                    width = .75f * fade * size;
                    angle -= f * .8f;
                    break;
            }
            Transform shard = impact.Shards[i];
            shard.localPosition = new Vector3(Mathf.Cos(angle) * distance, elevation + height * .37f, Mathf.Sin(angle) * distance);
            shard.localScale = new Vector3(width, height, impact.Style == ImpactStyle.Rift ? .15f * fade : width);
            shard.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, impact.Style == ImpactStyle.Ember ? 22f + f * 65f : -8f);
        }
    }

    private void MoveImpacts(float dt)
    {
        for (int i = combatImpacts.Count - 1; i >= 0; i--)
        {
            CombatImpact impact = combatImpacts[i];
            impact.Age += dt;
            if (impact.Age < impact.Duration)
            {
                PoseImpact(impact);
                continue;
            }
            Remove(impact.Root);
            combatImpacts.RemoveAt(i);
        }
    }

    private void ClearImpacts()
    {
        foreach (CombatImpact impact in combatImpacts) Remove(impact.Root);
        combatImpacts.Clear();
    }

    private void TestCombatImpacts(bool capture)
    {
        Begin();
        Vector3 origin = actor.position;
        for (int i = 1; i <= 3; i++)
        {
            Vector3 target = origin + Vector3.right * i * 3f;
            SpawnEnemy(0, target);
        }
        if (!TryCastSkill(SkillId.FrostCloud) || combatImpacts[^1].Style != ImpactStyle.Frost)
            throw new System.Exception("Frost impact was not created");
        if (!TryCastSkill(SkillId.RiftBurst) || combatImpacts[^1].Style != ImpactStyle.Rift)
            throw new System.Exception("Rift impact was not created");
        Vector3 shotTarget = origin + Vector3.right * 2f;
        SpawnEnemy(0, shotTarget);
        Shoot(Vector3.right, 20f, true);
        MoveShots(.15f);
        if (combatImpacts[^1].Style != ImpactStyle.Ember)
            throw new System.Exception("Explosive projectile did not create an ember impact");
        Vector3 first = combatImpacts[^1].Shards[0].localPosition;
        MoveImpacts(.22f);
        if (combatImpacts.Count != 3 || (combatImpacts[^1].Shards[0].localPosition - first).sqrMagnitude < .01f)
            throw new System.Exception("Impact animation did not move");
        if (capture) SavePreview("CrystalSurvivor-combat-impacts.png");
        MoveImpacts(1f);
        if (combatImpacts.Count != 0) throw new System.Exception("Combat impacts did not expire");
    }
}
