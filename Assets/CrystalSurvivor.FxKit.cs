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
        public LineRenderer Line, Glow;
        public Transform GlowRoot;
        public Vector3 From, To;
        public float Age, Duration, NextJitter;
    }

    private readonly List<Shockwave> shockwaves = new();
    private readonly List<Lightning> lightnings = new();
    private readonly List<(float At, Action Run)> delayedFx = new();
    private readonly Vector3[] ringPoints = new Vector3[ShockwavePoints];
    private readonly Vector3[] boltPoints = new Vector3[LightningPoints];
    private ParticleSystem flashes, smoke, embers, sparkles, fireballs, coins;
    private Material softAdditive, softAlpha;
    private float fxClock;

    private bool FxReady => flashes;
    private int ActiveFxCount => effects.Count + shockwaves.Count + lightnings.Count + delayedFx.Count;

    private void CreateFxKit()
    {
        if (!additiveParticleMaterial) return;
        Texture2D soft = SoftDot(64);
        softAdditive = Owned(new Material(additiveParticleMaterial) { mainTexture = soft });
        var flashMaterial = Owned(new Material(softAdditive));
        flashMaterial.SetColor("_Color", new Color(1.35f, 1.35f, 1.35f, .72f));
        softAlpha = Owned(new Material(alphaParticleMaterial) { mainTexture = soft });
        softAlpha.SetColor("_Color", Color.white);

        flashes = CreateEmitter("Flashes", 120, flashMaterial, ParticleSystemRenderMode.Billboard, 0f);
        smoke = CreateEmitter("Smoke", 240, softAlpha, ParticleSystemRenderMode.Billboard, -.03f);
        var grow = smoke.sizeOverLifetime;
        grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .55f, 1f, 1.6f));
        var drag = smoke.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.drag = 2.6f;
        ConfigureParticleTurbulence(smoke, .42f, .9f, .35f);
        embers = CreateEmitter("Embers", 400, softAdditive, ParticleSystemRenderMode.Billboard, .35f);
        ConfigureParticleTurbulence(embers, .68f, 1.45f, .6f);
        fireballs = CreateEmitter("Fireballs", 160, softAdditive, ParticleSystemRenderMode.Billboard, -.05f);
        var swell = fireballs.sizeOverLifetime;
        swell.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, .5f), new Keyframe(.35f, 1.1f), new Keyframe(1f, .7f)));
        var cool = fireballs.colorOverLifetime;
        var heat = new Gradient();
        heat.SetKeys(new[] { new GradientColorKey(new Color(1f, .95f, .7f), 0f), new GradientColorKey(new Color(1f, .55f, .2f), .35f),
                new GradientColorKey(new Color(.55f, .12f, .08f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.8f, .5f), new GradientAlphaKey(0f, 1f) });
        cool.color = new ParticleSystem.MinMaxGradient(heat);
        coins = CreateEmitter("Coins", 200, softAdditive, ParticleSystemRenderMode.Billboard, .95f);
        var coinSize = coins.sizeOverLifetime;
        coinSize.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, .4f));
        ConfigureGroundBounce(coins, .48f, .28f);
        sparkles = CreateEmitter("Sparkles", 240, softAdditive, ParticleSystemRenderMode.Billboard, -.08f);
        ConfigureParticleTurbulence(sparkles, .48f, 1.25f, .45f);
        var twinkle = sparkles.sizeOverLifetime;
        twinkle.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, .2f), new Keyframe(.25f, 1f), new Keyframe(.6f, .5f), new Keyframe(1f, 0f)));
    }

    private static Texture2D SoftDot(int size)
    {
        var texture = Owned(new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Soft dot", wrapMode = TextureWrapMode.Clamp });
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
            startSize = size, startColor = Color.Lerp(color, Color.white, .12f)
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
        wave.Line.widthMultiplier = wave.Width * .55f * (1f - t);
        Color color = Hdr(Color.Lerp(Color.white, wave.Color, Mathf.Clamp01(t * 6f + .4f)), 1.15f);
        color.a = (1f - t) * (1f - t) * FxAlphaScale;
        wave.Line.startColor = wave.Line.endColor = color;
    }

    // Dust kicked outward along the ground.
    private void FxDust(Vector3 center, float radius, int count, Color color)
    {
        if (!FxReady) return;
        Color tint = Color.Lerp(color, new Color(.78f, .72f, .64f), .75f);
        for (int i = 0; i < count; i++)
        {
            float angle = (i + Random.value * .5f) * Mathf.PI * 2f / count;
            Vector3 outward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            smoke.Emit(new ParticleSystem.EmitParams
            {
                position = center + outward * (radius * .25f) + Vector3.up * .15f,
                velocity = outward * Random.Range(radius * 2.2f, radius * 3.4f) + Vector3.up * Random.Range(.2f, .8f),
                startLifetime = Random.Range(.35f, .55f), startSize = Random.Range(.45f, .8f),
                startColor = new Color(tint.r, tint.g, tint.b, .7f)
            }, 1);
        }
    }

    // Smoke that hangs where it was emitted, for trails behind fast shots.
    private void FxTrailSmoke(Vector3 position, Color color, float size)
    {
        if (!FxReady) return;
        smoke.Emit(new ParticleSystem.EmitParams
        {
            position = position + Random.insideUnitSphere * size * .15f,
            velocity = Vector3.up * Random.Range(.15f, .4f),
            startLifetime = Random.Range(.5f, .75f), startSize = size * Random.Range(.9f, 1.3f),
            startColor = new Color(color.r, color.g, color.b, .9f)
        }, 1);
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
                startLifetime = Random.Range(.8f, 1.3f), startSize = size * Random.Range(1.1f, 1.7f),
                startColor = new Color(color.r, color.g, color.b, .75f)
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

    // Rolling balls of fire that swell, cool from yellow to red and fade.
    private void FxFireball(Vector3 center, float radius, int count)
    {
        if (!FxReady) return;
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = Random.insideUnitSphere;
            direction.y = Mathf.Abs(direction.y) * .6f;
            fireballs.Emit(new ParticleSystem.EmitParams
            {
                position = center + Vector3.up * .45f + direction * radius * .15f,
                velocity = direction * radius * Random.Range(1.6f, 2.6f) + Vector3.up * .8f,
                startLifetime = Random.Range(.28f, .42f), startSize = radius * Random.Range(.55f, .85f),
                startColor = Color.white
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
                position = start, velocity = (target - start) / duration, startLifetime = duration * .8f,
                startSize = Random.Range(.2f, .34f), startColor = Hdr(color, .9f)
            }, 1);
        }
    }

    // Gold bits thrown out in arcs, for chests.
    private void FxCoins(Vector3 position, int count)
    {
        if (!coins) return;
        for (int i = 0; i < count; i++)
        {
            float angle = Random.Range(0f, 360f);
            Vector3 direction = Quaternion.Euler(0f, angle, 0f) * Quaternion.Euler(Random.Range(20f, 45f), 0f, 0f) * Vector3.up;
            coins.Emit(new ParticleSystem.EmitParams
            {
                position = position + Vector3.up * .5f, velocity = direction * Random.Range(5f, 8.5f),
                startLifetime = Random.Range(.7f, 1f), startSize = Random.Range(.38f, .55f),
                startColor = Hdr(Color.Lerp(Gold, Color.white, Random.value * .35f), 1.2f)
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
        Vector3 a = from + Vector3.up * .55f, b = to + Vector3.up * .55f;
        // A thin hot core wrapped in a soft glow that follows the same zigzag, plus one short fork.
        AddBolt(a, b, width, Hdr(Color.Lerp(color, Color.white, .3f), 1.5f), Hdr(color, 1.3f), .15f, width * 4f, color);
        Vector3 fork = Vector3.Lerp(a, b, Random.Range(.35f, .65f));
        Vector3 side = Vector3.Cross(b - a, Vector3.up).normalized * (Random.value < .5f ? -1f : 1f);
        AddBolt(fork, fork + (b - a) * .25f + side * Mathf.Min(1.2f, (b - a).magnitude * .3f), width * .6f, Hdr(color, 1.2f), Hdr(color, .8f), .1f);
        FxFlash(to, color, 1.1f, .08f);
    }

    private void AddBolt(Vector3 from, Vector3 to, float width, Color start, Color end, float duration, float glowWidth = 0f, Color glowColor = default)
    {
        Transform root = Rent("lightning", () => CreateLightningLine(additiveParticleMaterial));
        var bolt = new Lightning { Root = root, Line = root.GetComponent<LineRenderer>(), From = from, To = to, Duration = duration };
        bolt.Line.widthMultiplier = width;
        bolt.Line.startColor = start;
        bolt.Line.endColor = end;
        if (glowWidth > 0f)
        {
            bolt.GlowRoot = Rent("lightning glow", () => CreateLightningLine(softAdditive));
            bolt.Glow = bolt.GlowRoot.GetComponent<LineRenderer>();
            bolt.Glow.textureMode = LineTextureMode.Stretch;
            bolt.Glow.widthMultiplier = glowWidth;
            Color soft = Hdr(glowColor, 1.2f);
            soft.a = .8f;
            bolt.Glow.startColor = bolt.Glow.endColor = soft;
        }
        JitterLightning(bolt);
        lightnings.Add(bolt);
    }

    private Transform CreateLightningLine(Material material)
    {
        var line = new GameObject("Lightning line").AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = LightningPoints;
        line.sharedMaterial = material;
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
        if (bolt.Glow) bolt.Glow.SetPositions(boltPoints);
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
                if (bolt.GlowRoot) Release("lightning glow", bolt.GlowRoot);
                lightnings.RemoveAt(i);
                continue;
            }
            if (bolt.Age >= bolt.NextJitter) JitterLightning(bolt);
            bolt.Line.widthMultiplier *= 1f - Mathf.Clamp01(dt * 6f);
            if (bolt.Glow) bolt.Glow.widthMultiplier *= 1f - Mathf.Clamp01(dt * 4f);
        }
    }

    private void ClearFxKit()
    {
        foreach (Shockwave wave in shockwaves) Release("shockwave", wave.Root);
        foreach (Lightning bolt in lightnings)
        {
            Release("lightning", bolt.Root);
            if (bolt.GlowRoot) Release("lightning glow", bolt.GlowRoot);
        }
        shockwaves.Clear();
        lightnings.Clear();
        delayedFx.Clear();
        if (flashes) flashes.Clear();
        if (smoke) smoke.Clear();
        if (fireballs) fireballs.Clear();
        if (coins) coins.Clear();
        if (embers) embers.Clear();
        if (sparkles) sparkles.Clear();
    }

    // ---------- Composite effects: one recipe per attack ----------

    private void FxExplosion(Vector3 center, float radius, Color color)
    {
        FxFlash(center, color, radius * .66f, .07f);
        FxFireball(center, radius, 7);
        FxShockwave(center, radius * 1.1f, color, .22f, .22f);
        FxEmbers(center, 12, color, 6f);
        FxLater(.18f, () => FxSmoke(center, 8, new Color(.4f, .4f, .43f), radius * .8f));
        if (hitSparks) EmitHitSparks(center + Vector3.up * .2f, Vector3.zero, true, color);
        Shake(.12f, .1f);
    }

    private void FxPulse(Vector3 center, float radius, Color color)
    {
        FxShockwave(center, radius, color, .24f, .35f);
        FxDust(center, radius * .7f, 14, new Color(.62f, .55f, .48f));
        FxEmbers(center, 8, color, 3.5f, 2f);
        ShudderNearbyCrystals(center, radius);
    }

    private void FxResonance(Vector3 center, float radius, Color color)
    {
        FxImplode(center, radius, 14, color, .18f);
        FxLater(.18f, () =>
        {
            FxFlash(center, color * .7f, radius * .55f, .1f);
            FxShockwave(center, radius, color * .8f, .3f, .18f);
            FxLater(.08f, () => FxShockwave(center, radius * .6f, color * .8f, .24f, .14f));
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
        // #10 6-Layer Boss Slam: flash + double shockwave + bouncing rock chunks + low ground mist + crater decal + nearby crystal shudder
        FxFlash(center, color, radius * .85f, .09f);
        FxShockwave(center, radius, color, .32f, .52f);
        FxLater(.08f, () => FxShockwave(center, radius * 1.18f, Color.Lerp(color, Gold, .4f), .42f, .24f));
        FxDust(center, radius * .85f, 18, new Color(.62f, .52f, .46f));
        SpawnGroundDecal(DecalKind.Crater, center, radius * .95f, new Color(.55f, .48f, .44f, .86f), 4.0f);
        SpawnSlamBoulders(center, radius, 7, color);
        SpawnLowGroundMist(center, radius, new Color(.60f, .54f, .48f));
        ShudderNearbyCrystals(center, radius);
        TriggerShockwaveWarp(center, .36f, .022f);
        TriggerHaptic(42, 225);
        if (killShards) EmitKillShards(center, 0, false);
        Shake(.22f, .19f);
    }

    private void FxChest(Vector3 position)
    {
        FxFlash(position, Gold, 2.6f, .14f);
        FxCoins(position, 18);
        FxSparkle(position, 12, Gold, 1.2f);
        FxShockwave(position, 2.4f, Gold, .4f, .3f);
        FxLater(.1f, () => FxEmbers(position, 10, new Color(1f, .8f, .35f), 4.5f));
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
        if (shockwaves.Count < 2 || lightnings.Count != 2 || flashes.particleCount == 0 || delayedFx.Count == 0)
            throw new Exception("Effect kit primitives did not start");
        for (int i = 0; i < 20; i++) MoveFxKit(.05f);
        if (shockwaves.Count != 0 || lightnings.Count != 0 || delayedFx.Count != 0)
            throw new Exception("Effect kit primitives did not finish");
        FxPulse(origin, 3f, Mint);
        Begin();
        if (shockwaves.Count != 0 || delayedFx.Count != 0) throw new Exception("Effect kit was not cleared between runs");
    }

    // ---------- Effect sounds ----------
    private AudioClip boomSound, zapSound, whooshSound, chimeSound;
    private readonly Dictionary<AudioClip, float> lastSfx = new();

    private void CreateEffectSounds()
    {
        boomSound = Noise("Boom", .32f, .08f, 1.2f);
        whooshSound = Noise("Whoosh", .22f, .35f, .5f);
        zapSound = Tone("Zap", 1500, 420, .07f);
        chimeSound = Tone("Chime", 880, 1760, .22f);
    }

    // Filtered noise with a fast attack: low cut-off for booms, higher for whooshes.
    private static AudioClip Noise(string label, float seconds, float smoothing, float gain)
    {
        const int sampleRate = 22050;
        int samples = Mathf.RoundToInt(sampleRate * seconds);
        var data = new float[samples];
        var random = new System.Random(label.GetHashCode());
        float value = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float noise = (float)random.NextDouble() * 2f - 1f;
            value += (noise - value) * Mathf.Lerp(smoothing, smoothing * .3f, t);
            data[i] = Mathf.Clamp(value * gain * Mathf.Min(1f, t * 60f) * (1f - t) * (1f - t), -1f, 1f) * .6f;
        }
        var clip = Owned(AudioClip.Create(label, samples, 1, sampleRate, false));
        clip.SetData(data, 0);
        return clip;
    }

    private void PlaySfx(AudioClip clip, float volume = .6f, float minGap = .06f)
    {
        if (!audioEnabled || !clip || !sfxSource) return;
        if (lastSfx.TryGetValue(clip, out float last) && Time.unscaledTime - last < minGap) return;
        lastSfx[clip] = Time.unscaledTime;
        sfxSource.pitch = Random.Range(.9f, 1.12f);
        sfxSource.PlayOneShot(clip, volume);
    }
}
