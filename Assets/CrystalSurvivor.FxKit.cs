using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

// A small effect vocabulary so each attack reads differently instead of every effect
// being a growing ring: flashes, ground shockwaves, dust, smoke, embers, sparkles,
// jagged lightning, implosions and coin bursts. Each one is cheap (shared emitters,
// pooled lines) and is used from PlayEffect fallbacks, so PixelFX sheets still win.
public sealed partial class CrystalSurvivor
{
    private const int ShockwavePoints = 40;
    private const int LightningPoints = 8;

    private sealed class Shockwave
    {
        public Transform Root;
        public LineRenderer Line;
        public Vector3 Center;
        public Color Color;
        public float Age, Duration, Radius, Width;
    }

    private sealed class Lightning
    {
        public Transform Root;
        public LineRenderer Line;
        public Vector3 From, To;
        public float Age, Duration, NextJitter;
    }

    private readonly List<Shockwave> shockwaves = new();
    private readonly List<Lightning> lightnings = new();
    private readonly List<(float At, Action Run)> delayedFx = new();
    private readonly Vector3[] ringPoints = new Vector3[ShockwavePoints];
    private readonly Vector3[] boltPoints = new Vector3[LightningPoints];
    private ParticleSystem flashes, smoke, embers, sparkles;
    private Material softAdditive, softAlpha;
    private float fxClock;

    private bool FxReady => flashes;
    private int ActiveFxCount => effects.Count + shockwaves.Count + lightnings.Count + delayedFx.Count;

    private void CreateFxKit()
    {
        if (!additiveParticleMaterial) return;
        Texture2D soft = SoftDot(64);
        softAdditive = new Material(additiveParticleMaterial) { mainTexture = soft };
        softAlpha = new Material(alphaParticleMaterial) { mainTexture = soft };
        softAlpha.SetColor("_Color", Color.white);

        flashes = CreateEmitter("Flashes", 120, softAdditive, ParticleSystemRenderMode.Billboard, 0f);
        smoke = CreateEmitter("Smoke", 240, softAlpha, ParticleSystemRenderMode.Billboard, -.03f);
        var grow = smoke.sizeOverLifetime;
        grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .55f, 1f, 1.6f));
        var drag = smoke.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.drag = 2.6f;
        embers = CreateEmitter("Embers", 400, softAdditive, ParticleSystemRenderMode.Billboard, .35f);
        sparkles = CreateEmitter("Sparkles", 240, softAdditive, ParticleSystemRenderMode.Billboard, -.08f);
        var twinkle = sparkles.sizeOverLifetime;
        twinkle.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, .2f), new Keyframe(.25f, 1f), new Keyframe(.6f, .5f), new Keyframe(1f, 0f)));
    }

    private static Texture2D SoftDot(int size)
    {
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Soft dot", wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        float half = (size - 1) * .5f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float distance = Mathf.Sqrt((x - half) * (x - half) + (y - half) * (y - half)) / half;
                float alpha = Mathf.Clamp01(1f - distance);
                alpha = alpha * alpha * (3f - 2f * alpha);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private static Color Hdr(Color color, float intensity) =>
        new(color.r * intensity, color.g * intensity, color.b * intensity, color.a);

    // ---------- Primitives ----------

    private void FxFlash(Vector3 position, Color color, float size, float life = .09f)
    {
        if (!FxReady) return;
        flashes.Emit(new ParticleSystem.EmitParams
        {
            position = position + Vector3.up * .45f, velocity = Vector3.zero, startLifetime = life,
            startSize = size, startColor = Color.Lerp(color, Color.white, .55f)
        }, 1);
    }

    private void FxShockwave(Vector3 center, float radius, Color color, float duration = .32f, float width = .3f)
    {
        if (!FxReady) return;
        Transform root = Rent("shockwave", CreateShockwaveLine);
        var wave = new Shockwave
        {
            Root = root, Line = root.GetComponent<LineRenderer>(), Center = new Vector3(center.x, .06f, center.z),
            Color = color, Duration = duration, Radius = radius, Width = width
        };
        root.rotation = Quaternion.Euler(90f, 0f, 0f);
        DrawShockwave(wave);
        shockwaves.Add(wave);
    }

    private Transform CreateShockwaveLine()
    {
        var line = new GameObject("Shockwave line").AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.loop = true;
        line.positionCount = ShockwavePoints;
        line.alignment = LineAlignment.TransformZ;
        line.sharedMaterial = additiveParticleMaterial;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line.transform;
    }

    private void DrawShockwave(Shockwave wave)
    {
        float t = Mathf.Clamp01(wave.Age / wave.Duration);
        float eased = 1f - (1f - t) * (1f - t) * (1f - t);
        float radius = Mathf.Lerp(wave.Radius * .15f, wave.Radius, eased);
        for (int i = 0; i < ShockwavePoints; i++)
        {
            float angle = i * Mathf.PI * 2f / ShockwavePoints;
            ringPoints[i] = wave.Center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
        }
        wave.Line.SetPositions(ringPoints);
        wave.Line.widthMultiplier = wave.Width * (1f - t * .85f);
        Color color = Hdr(Color.Lerp(Color.white, wave.Color, Mathf.Clamp01(t * 3f)), 1.6f);
        color.a = 1f - t;
        wave.Line.startColor = wave.Line.endColor = color;
    }

    // Dust kicked outward along the ground.
    private void FxDust(Vector3 center, float radius, int count, Color color)
    {
        if (!FxReady) return;
        Color tint = Color.Lerp(color, new Color(.75f, .72f, .7f), .6f);
        for (int i = 0; i < count; i++)
        {
            float angle = (i + Random.value * .5f) * Mathf.PI * 2f / count;
            Vector3 outward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            smoke.Emit(new ParticleSystem.EmitParams
            {
                position = center + outward * (radius * .25f) + Vector3.up * .15f,
                velocity = outward * Random.Range(radius * 2.2f, radius * 3.4f) + Vector3.up * Random.Range(.2f, .8f),
                startLifetime = Random.Range(.35f, .55f), startSize = Random.Range(.45f, .8f),
                startColor = new Color(tint.r, tint.g, tint.b, .55f)
            }, 1);
        }
    }

    private void FxSmoke(Vector3 position, int count, Color color, float size = .7f)
    {
        if (!FxReady) return;
        for (int i = 0; i < count; i++)
        {
            Vector2 offset = Random.insideUnitCircle * size * .4f;
            smoke.Emit(new ParticleSystem.EmitParams
            {
                position = position + new Vector3(offset.x, .35f, offset.y),
                velocity = new Vector3(offset.x, Random.Range(.9f, 1.8f), offset.y),
                startLifetime = Random.Range(.5f, .8f), startSize = size * Random.Range(.7f, 1.2f),
                startColor = new Color(color.r, color.g, color.b, .5f)
            }, 1);
        }
    }

    private void FxEmbers(Vector3 position, int count, Color color, float speed, float spread = 1f)
    {
        if (!FxReady) return;
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = Random.onUnitSphere;
            direction.y = Mathf.Abs(direction.y) * .9f + .25f;
            embers.Emit(new ParticleSystem.EmitParams
            {
                position = position + Vector3.up * .4f + Random.insideUnitSphere * .2f * spread,
                velocity = direction.normalized * speed * Random.Range(.5f, 1.1f),
                startLifetime = Random.Range(.35f, .7f), startSize = Random.Range(.08f, .18f),
                startColor = Hdr(Color.Lerp(color, Color.white, Random.value * .45f), 1.4f)
            }, 1);
        }
    }

    // Slow twinkling motes rising around a point (heals, shields, pickups).
    private void FxSparkle(Vector3 position, int count, Color color, float radius)
    {
        if (!FxReady) return;
        for (int i = 0; i < count; i++)
        {
            Vector2 offset = Random.insideUnitCircle * radius;
            sparkles.Emit(new ParticleSystem.EmitParams
            {
                position = position + new Vector3(offset.x, Random.Range(.1f, 1.2f), offset.y),
                velocity = new Vector3(-offset.y, Random.Range(.6f, 1.6f), offset.x) * .8f,
                startLifetime = Random.Range(.5f, .9f), startSize = Random.Range(.12f, .24f),
                startColor = Hdr(Color.Lerp(color, Color.white, .35f), 1.5f)
            }, 1);
        }
    }

    // Particles that start on a circle and rush to the centre.
    private void FxImplode(Vector3 center, float radius, int count, Color color, float duration = .2f)
    {
        if (!FxReady) return;
        for (int i = 0; i < count; i++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            Vector3 start = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius * Random.Range(.8f, 1.05f) + Vector3.up * .45f;
            Vector3 target = center + Vector3.up * .5f;
            embers.Emit(new ParticleSystem.EmitParams
            {
                position = start, velocity = (target - start) / duration, startLifetime = duration,
                startSize = Random.Range(.1f, .2f), startColor = Hdr(color, 1.6f)
            }, 1);
        }
    }

    // Gold bits thrown out in arcs, for chests.
    private void FxCoins(Vector3 position, int count)
    {
        if (!killShards) return;
        for (int i = 0; i < count; i++)
        {
            float angle = Random.Range(0f, 360f);
            Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Quaternion.Euler(Random.Range(20f, 45f), 0f, 0f) * Vector3.up;
            killShards.Emit(new ParticleSystem.EmitParams
            {
                position = position + Vector3.up * .5f, velocity = direction * Random.Range(5f, 8.5f),
                startLifetime = Random.Range(.6f, .9f), startSize = Random.Range(.14f, .22f),
                startColor = Color.Lerp(Gold, Color.white, Random.value * .4f)
            }, 1);
        }
    }

    private void FxLightning(Vector3 from, Vector3 to, Color color, float width = .14f)
    {
        if (!FxReady)
        {
            Beam(from, to, color);
            return;
        }
        Transform root = Rent("lightning", CreateLightningLine);
        var bolt = new Lightning
        {
            Root = root, Line = root.GetComponent<LineRenderer>(),
            From = from + Vector3.up * .55f, To = to + Vector3.up * .55f, Duration = .14f
        };
        bolt.Line.widthMultiplier = width;
        Color hot = Hdr(Color.Lerp(color, Color.white, .45f), 2.2f);
        bolt.Line.startColor = hot;
        bolt.Line.endColor = Hdr(color, 2f);
        JitterLightning(bolt);
        lightnings.Add(bolt);
        FxFlash(to, color, .9f, .07f);
    }

    private Transform CreateLightningLine()
    {
        var line = new GameObject("Lightning line").AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = LightningPoints;
        line.sharedMaterial = additiveParticleMaterial;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line.transform;
    }

    private void JitterLightning(Lightning bolt)
    {
        Vector3 delta = bolt.To - bolt.From;
        Vector3 side = Vector3.Cross(delta, Vector3.up).normalized;
        float amplitude = Mathf.Min(.45f, delta.magnitude * .12f);
        for (int i = 0; i < LightningPoints; i++)
        {
            float t = i / (float)(LightningPoints - 1);
            float jitter = i == 0 || i == LightningPoints - 1 ? 0f : Random.Range(-amplitude, amplitude);
            boltPoints[i] = bolt.From + delta * t + side * jitter + Vector3.up * (jitter * .4f);
        }
        bolt.Line.SetPositions(boltPoints);
        bolt.NextJitter = bolt.Age + .035f;
    }

    private void FxLater(float delay, Action run) => delayedFx.Add((fxClock + delay, run));

    private void MoveFxKit(float dt)
    {
        fxClock += dt;
        for (int i = delayedFx.Count - 1; i >= 0; i--)
        {
            if (fxClock < delayedFx[i].At) continue;
            Action run = delayedFx[i].Run;
            delayedFx.RemoveAt(i);
            run();
        }
        for (int i = shockwaves.Count - 1; i >= 0; i--)
        {
            Shockwave wave = shockwaves[i];
            wave.Age += dt;
            if (wave.Age >= wave.Duration)
            {
                Release("shockwave", wave.Root);
                shockwaves.RemoveAt(i);
                continue;
            }
            DrawShockwave(wave);
        }
        for (int i = lightnings.Count - 1; i >= 0; i--)
        {
            Lightning bolt = lightnings[i];
            bolt.Age += dt;
            if (bolt.Age >= bolt.Duration)
            {
                Release("lightning", bolt.Root);
                lightnings.RemoveAt(i);
                continue;
            }
            if (bolt.Age >= bolt.NextJitter) JitterLightning(bolt);
            bolt.Line.widthMultiplier *= 1f - Mathf.Clamp01(dt * 6f);
        }
    }

    private void ClearFxKit()
    {
        foreach (Shockwave wave in shockwaves) Release("shockwave", wave.Root);
        foreach (Lightning bolt in lightnings) Release("lightning", bolt.Root);
        shockwaves.Clear();
        lightnings.Clear();
        delayedFx.Clear();
        if (flashes) flashes.Clear();
        if (smoke) smoke.Clear();
        if (embers) embers.Clear();
        if (sparkles) sparkles.Clear();
    }

    // ---------- Composite effects: one recipe per attack ----------

    private void FxExplosion(Vector3 center, float radius, Color color)
    {
        FxFlash(center, color, radius * 1.3f, .1f);
        FxShockwave(center, radius, color, .3f, .35f);
        FxEmbers(center, 14, color, 6f);
        FxLater(.05f, () => FxSmoke(center, 5, new Color(.3f, .27f, .3f), radius * .55f));
        if (hitSparks) EmitHitSparks(center + Vector3.up * .2f, Vector3.zero, true, color);
        Shake(.12f, .1f);
    }

    private void FxPulse(Vector3 center, float radius, Color color)
    {
        FxShockwave(center, radius, color, .26f, .42f);
        FxLater(.06f, () => FxShockwave(center, radius * .7f, Color.white, .2f, .18f));
        FxDust(center, radius * .7f, 12, color);
    }

    private void FxResonance(Vector3 center, float radius, Color color)
    {
        FxImplode(center, radius, 14, color, .18f);
        FxLater(.18f, () =>
        {
            FxFlash(center, color, radius, .12f);
            FxShockwave(center, radius, color, .3f, .3f);
            FxLater(.08f, () => FxShockwave(center, radius * .6f, color, .24f, .2f));
        });
    }

    private void FxHeal(Vector3 position, Color color)
    {
        FxSparkle(position, 16, color, .8f);
        FxFlash(position, color, 1.6f, .14f);
        FxShockwave(position, 1.4f, color, .3f, .16f);
    }

    private void FxShield(Vector3 position, Color color)
    {
        FxSparkle(position, 10, color, 1.2f);
        FxShockwave(position, 1.5f, color, .25f, .2f);
        FxLater(.12f, () => FxShockwave(position, 1.5f, color, .35f, .12f));
    }

    private void FxRift(Vector3 center, float radius, Color color)
    {
        SpawnImpact(center, ImpactStyle.Rift, radius);
        FxImplode(center, radius, 20, color, .22f);
        FxLater(.22f, () =>
        {
            FxFlash(center, color, radius * 1.1f, .12f);
            FxEmbers(center, 10, color, 5f);
        });
    }

    private void FxFrost(Vector3 center, float radius, Color color)
    {
        SpawnImpact(center, ImpactStyle.Frost, radius);
        FxDust(center, radius * .8f, 16, Color.Lerp(color, Color.white, .6f));
        FxShockwave(center, radius, color, .4f, .25f);
    }

    private void FxSlam(Vector3 center, float radius, Color color)
    {
        FxShockwave(center, radius, color, .3f, .5f);
        FxDust(center, radius * .8f, 16, new Color(.6f, .5f, .45f));
        if (killShards) EmitKillShards(center, 0, false);
        Shake(.2f, .18f);
    }

    private void FxChest(Vector3 position)
    {
        FxFlash(position, Gold, 2.6f, .14f);
        FxCoins(position, 22);
        FxSparkle(position, 14, Gold, 1f);
        FxShockwave(position, 2.2f, Gold, .35f, .3f);
    }

    private void FxDash(Vector3 position, Vector3 direction, Color color)
    {
        FxDust(position, .5f, 6, color);
        if (hitSparks) EmitHitSparks(position + Vector3.up * .2f, -direction, false, color);
    }

    private void FxArena(Vector3 center, float radius, Color color)
    {
        FxShockwave(center, radius, color, .55f, .6f);
        for (int i = 0; i < 18; i++)
        {
            float angle = i * Mathf.PI * 2f / 18f;
            Vector3 edge = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            FxLater(.2f + i * .01f, () => FxEmbers(edge, 2, color, 3f));
        }
        FxDust(center, 2.5f, 14, color);
    }

    private void FxKill(Vector3 origin, int kind, bool elite, Color color)
    {
        FxFlash(origin, color, kind == 2 ? 3.2f : elite ? 1.6f : .9f, .08f);
        if (kind == 2 || elite) FxSmoke(origin, kind == 2 ? 6 : 2, new Color(.35f, .3f, .35f), kind == 2 ? 1.4f : .8f);
        if (kind == 2) FxShockwave(origin, 4f, Gold, .45f, .5f);
    }

    private void TestFxKit()
    {
        if (!FxReady || !softAdditive) throw new Exception("The effect kit did not initialize");
        Begin();
        Vector3 origin = actor.position;
        FxShockwave(origin, 3f, Mint);
        FxLightning(origin, origin + Vector3.right * 4f, Sky);
        FxExplosion(origin, 2f, Coral);
        FxResonance(origin, 2f, Sky);
        FxChest(origin);
        if (shockwaves.Count < 2 || lightnings.Count != 1 || flashes.particleCount == 0 || delayedFx.Count == 0)
            throw new Exception("Effect kit primitives did not start");
        for (int i = 0; i < 20; i++) MoveFxKit(.05f);
        if (shockwaves.Count != 0 || lightnings.Count != 0 || delayedFx.Count != 0)
            throw new Exception("Effect kit primitives did not finish");
        FxPulse(origin, 3f, Mint);
        Begin();
        if (shockwaves.Count != 0 || delayedFx.Count != 0) throw new Exception("Effect kit was not cleared between runs");
    }
}
