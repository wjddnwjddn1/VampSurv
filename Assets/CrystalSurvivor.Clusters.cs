using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Breakable crystal clusters: they appear around the player now and then and drop a treat when broken.
public sealed partial class CrystalSurvivor
{
    private const int MaxClusters = 3;
    private const float ClusterRadius = .8f;
    private const float ClusterScale = 1.7f;
    private static readonly Color ClusterColor = new(1f, .8f, .4f);

    private sealed class Cluster { public Transform Root, Core; public float Age; }
    private readonly List<Cluster> clusters = new();
    private float nextClusterTime = 25f;
    private bool clusterHintShown;

    private void UpdateClusters(float dt)
    {
        if (!smokeTesting && !BossFight && elapsed >= nextClusterTime)
        {
            nextClusterTime = elapsed + Random.Range(35f, 50f);
            if (clusters.Count < MaxClusters)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                Vector3 spot = actor.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(8f, 12f);
                SpawnCluster(FindObjectiveSpace(spot));
                if (!clusterHintShown) ShowToast("수정 덩어리 발견! 깨면 보상이 나와요");
                clusterHintShown = true;
            }
        }
        for (int i = clusters.Count - 1; i >= 0; i--)
        {
            Cluster cluster = clusters[i];
            Vector3 offset = cluster.Root.position - actor.position;
            offset.y = 0f;
            if (offset.sqrMagnitude > 48f * 48f)
            {
                Remove(cluster.Root);
                clusters.RemoveAt(i);
                continue;
            }
            cluster.Age += dt;
            if (cluster.Core)
            {
                float glow = 1f + Mathf.Sin(cluster.Age * 3f) * .08f;
                cluster.Core.localScale = new Vector3(.34f, .62f, .34f) * glow;
            }
            if (offset.sqrMagnitude < (ClusterRadius + .45f) * (ClusterRadius + .45f)) BreakCluster(i);
        }
    }

    private void SpawnCluster(Vector3 position)
    {
        StressMark("cluster");
        position.y = 0f;
        var root = new GameObject("Crystal cluster").transform;
        root.position = position;
        root.localScale = Vector3.one * ClusterScale;
        if (breakableClusterModel)
        {
            SpawnModel(breakableClusterModel, Vector3.zero, .72f, root, Gold, false);
        }
        else
        {
            Color dark = new(.12f, .22f, .52f);
            Transform pad = Shape("Cluster base", PrimitiveType.Cylinder, new Vector3(0f, .01f, 0f), new Vector3(1.05f, .01f, 1.05f), new Color(.07f, .09f, .16f), root);
            pad.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 72f + Random.Range(-18f, 18f);
                Transform shard = Shape("Cluster shard", PrimitiveType.Cube,
                    Quaternion.Euler(0f, angle, 0f) * new Vector3(.24f, .22f, 0f),
                    new Vector3(.22f, .5f + Random.value * .25f, .22f), dark, root);
                shard.localRotation = Quaternion.Euler(Random.Range(-25f, 25f), angle, Random.Range(15f, 35f));
                shard.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (experienceCrystalMesh) shard.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
            }
        }
        Transform core = Shape("Cluster core", PrimitiveType.Sphere, new Vector3(0f, .48f, 0f), new Vector3(.28f, .52f, .28f), Gold, root);
        if (experienceCrystalMesh) core.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
        core.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        SetShotGlow(core, Gold * .55f);
        clusters.Add(new Cluster { Root = root, Core = core });
    }

    // Any weapon area or shot that reaches a cluster breaks it.
    private void HitClusters(Vector3 center, float range)
    {
        for (int i = clusters.Count - 1; i >= 0; i--)
        {
            Vector3 offset = clusters[i].Root.position - center;
            offset.y = 0f;
            float reach = range + ClusterRadius;
            if (offset.sqrMagnitude < reach * reach) BreakCluster(i);
        }
        HitBenchmarkVeins(center, range);
    }

    private bool HitClusterByShot(Vector3 position)
    {
        int before = clusters.Count + activeFieldVeins.Count;
        HitClusters(position, .15f);
        return clusters.Count + activeFieldVeins.Count != before;
    }

    private void BreakCluster(int index)
    {
        StressMark("break");
        Cluster cluster = clusters[index];
        clusters.RemoveAt(index);
        Vector3 origin = cluster.Root.position;
        Remove(cluster.Root);
        float roll = Random.value;
        if (roll < .45f) DropSpecial(PickupKind.Heal, origin);
        else if (roll < .7f) DropSpecial(PickupKind.Magnet, origin);
        else for (int i = 0; i < 6; i++) DropExperience(origin, 2);
        PlaySfx(shatterSound, .55f, .1f);
        PlayEffect("cluster", origin, 2.4f, () =>
        {
            if (!FxReady) return;
            FxFlash(origin + Vector3.up * .4f, ClusterColor, 1.4f, .1f);
            FxSparkle(origin + Vector3.up * .4f, 10, ClusterColor, .7f);
            EmitKillShards(origin, 1, false);
            FxShockwave(origin, 1.2f, ClusterColor, .25f, .2f);
        });
    }

    private void ClearClusters()
    {
        foreach (Cluster cluster in clusters) Remove(cluster.Root);
        clusters.Clear();
        nextClusterTime = 25f;
        clusterHintShown = false;
    }

    private void TestClusters()
    {
        Begin(true);
        SpawnCluster(actor.position + Vector3.right * 6f);
        if (clusters.Count != 1) throw new System.Exception("Crystal cluster did not spawn");
        int drops = pickups.Count;
        AreaHit(actor.position + Vector3.right * 5f, 1f, 1f, Mint, showRing: false);
        if (clusters.Count != 0 || pickups.Count <= drops) throw new System.Exception("Crystal cluster did not break into a drop");
        SpawnCluster(actor.position + Vector3.forward * .3f);
        Tick(.01f, Vector3.zero);
        if (clusters.Count != 0) throw new System.Exception("Walking into a crystal cluster did not break it");
        ClearClusters();
    }
}
