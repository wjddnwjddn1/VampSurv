using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class CrystalSurvivor
{
    private const float PierceTrailDuration = .10f;
    private sealed class PierceTrail
    {
        public Transform Root;
        public LineRenderer Line;
        public float TimeLeft;
    }
    private readonly List<PierceTrail> pierceTrails = new();
    private MaterialPropertyBlock shotGlowBlock;

    private void SetShotGlow(Transform shot, Color color)
    {
        if (!additiveParticleMaterial) return;
        var renderer = shot.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = additiveParticleMaterial;
        shotGlowBlock ??= new MaterialPropertyBlock();
        shotGlowBlock.SetFloat("_UseVertexTint", 0f);
        shotGlowBlock.SetColor("_Color", new Color(color.r * 2.3f, color.g * 2.3f, color.b * 2.3f, 1f));
        renderer.SetPropertyBlock(shotGlowBlock);
    }

    private void SetupShotTrail(Transform root, Color color, bool explosive)
    {
        if (!additiveParticleMaterial) return;
        if (!root.TryGetComponent<TrailRenderer>(out var trail))
        {
            trail = root.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = additiveParticleMaterial;
            trail.minVertexDistance = .10f;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
        }
        trail.Clear();
        trail.time = explosive ? .18f : .12f;
        trail.startWidth = explosive ? .26f : .18f;
        trail.endWidth = 0f;
        trail.startColor = new Color(color.r, color.g, color.b, .9f);
        trail.endColor = new Color(color.r, color.g, color.b, 0f);
        trail.emitting = true;
    }

    private void ReleaseShot(Transform root, string tag = "shot")
    {
        if (root.TryGetComponent<TrailRenderer>(out var trail))
        {
            trail.emitting = false;
            trail.Clear();
        }
        Release(tag, root);
    }

    private void ShowPierceTrail(Vector3 origin, Vector3 end, Color color)
    {
        if (!additiveParticleMaterial)
        {
            Beam(origin, end, color);
            return;
        }
        Transform root = Rent("pierce trail", CreatePierceLine);
        var line = root.GetComponent<LineRenderer>();
        Vector3 height = Vector3.up * .48f;
        line.SetPosition(0, origin + height);
        line.SetPosition(1, end + height);
        line.widthMultiplier = .19f;
        line.startColor = Color.Lerp(color, Color.white, .32f);
        line.endColor = color;
        pierceTrails.Add(new PierceTrail { Root = root, Line = line, TimeLeft = PierceTrailDuration });
    }

    private Transform CreatePierceLine()
    {
        var line = new GameObject("Pierce trail").AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = 2;
        line.sharedMaterial = additiveParticleMaterial;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line.transform;
    }

    private void MoveWeaponTrails(float dt)
    {
        for (int i = pierceTrails.Count - 1; i >= 0; i--)
        {
            PierceTrail trail = pierceTrails[i];
            trail.TimeLeft -= dt;
            if (trail.TimeLeft <= 0f)
            {
                Release("pierce trail", trail.Root);
                pierceTrails.RemoveAt(i);
                continue;
            }
            trail.Line.widthMultiplier = .19f * (trail.TimeLeft / PierceTrailDuration);
        }
    }

    private void ClearWeaponTrails()
    {
        foreach (PierceTrail trail in pierceTrails) Release("pierce trail", trail.Root);
        pierceTrails.Clear();
    }
}
