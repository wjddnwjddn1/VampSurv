using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

// Cartoon pass: toon materials with an ink outline for the Tripo characters, a soft blob
// shadow under the hero, two new hero attacks (Whip, Orbit) and four new common skills
// (spinning pickaxes, crystal storm, lava trail, gravity crystal).
public sealed partial class CrystalSurvivor
{
    private const float HeroHeight = 2.6f;
    private static readonly Color Lava = new(1f, .42f, .12f);
    private static readonly Color StormBlue = new(.62f, .86f, 1f);
    private static readonly Color GravityViolet = new(.74f, .45f, 1f);

    // ---------- Toon materials ----------

    private static readonly string[] AlbedoProperties = { "baseColorTexture", "_BaseMap", "_MainTex" };
    private static readonly string[] ColorProperties = { "baseColorFactor", "_BaseColor", "_Color" };
    private readonly Dictionary<Material, Material> toonMaterials = new();
    private Shader toonShader;
    private bool toonSearched;

    // Swap the textured glTF materials of a character for the cartoon shader.
    // Untextured (vertex or flat colour) models keep their own materials.
    private void ApplyToon(Transform root)
    {
        if (!toonSearched)
        {
            toonSearched = true;
            toonShader = Shader.Find("Crystal/Toon");
            if (toonShader && !toonShader.isSupported) toonShader = null;
        }
        if (!toonShader || !root) return;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer is not (SkinnedMeshRenderer or MeshRenderer)) continue;
            Material[] slots = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                Material source = slots[i];
                if (!source) continue;
                if (!toonMaterials.TryGetValue(source, out Material toon))
                {
                    toon = MakeToon(source);
                    toonMaterials[source] = toon;
                }
                if (!toon) continue;
                slots[i] = toon;
                changed = true;
            }
            if (changed) renderer.sharedMaterials = slots;
        }
    }

    private Material MakeToon(Material source)
    {
        Texture albedo = null;
        foreach (string property in AlbedoProperties)
            if (source.HasProperty(property) && source.GetTexture(property) is Texture texture)
            {
                albedo = texture;
                break;
            }
        if (!albedo) return null;
        var toon = Owned(new Material(toonShader) { name = source.name + " (toon)", mainTexture = albedo });
        foreach (string property in ColorProperties)
            if (source.HasProperty(property))
            {
                Color tint = source.GetColor(property);
                tint.a = 1f;
                toon.SetColor("_Color", tint);
                break;
            }
        return toon;
    }

    // ---------- Blob shadow ----------

    private Material blobMaterial;

    private void AddBlobShadow(Transform parent, float height, float yOffset = .025f)
    {
        if (!alphaParticleMaterial) return;
        if (!blobMaterial)
        {
            blobMaterial = Owned(new Material(alphaParticleMaterial) { mainTexture = SoftDot(64), name = "Blob shadow" });
            blobMaterial.SetColor("_Color", new Color(0f, 0f, 0f, .5f));
        }
        var blob = GameObject.CreatePrimitive(PrimitiveType.Quad);
        blob.name = "Blob shadow";
        Destroy(blob.GetComponent<Collider>());
        var renderer = blob.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = blobMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        blob.transform.SetParent(parent, false);
        blob.transform.localPosition = Vector3.up * yOffset;
        blob.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        blob.transform.localScale = Vector3.one * height * .62f;
    }

    // ---------- Whip: a wide horizontal sweep in front of the hero ----------

    private sealed class SlashArc
    {
        public LineRenderer Line, Core;
        public Vector3 Center, Direction;
        public float Radius, Half, Age, Duration, Width;
        public Color Color;
    }

    private const int SlashPoints = 18;
    private static readonly AnimationCurve SlashWidthCurve = new(new Keyframe(0f, .1f), new Keyframe(.7f, 1f), new Keyframe(1f, .35f));
    private readonly List<SlashArc> slashArcs = new();
    private readonly Vector3[] slashPoints = new Vector3[SlashPoints];

    private void FireWhip(Vector3 direction, int level, bool evolved, float power, float reach, Color color)
    {
        float radius = 3.7f * reach;
        float half = evolved ? 180f : 72f;
        float damage = 33f * power;
        SweepHit(actor.position, direction, radius, half, damage);
        SpawnSlash(actor.position, direction, radius * AreaScale, half, color, evolved ? .3f : .2f);
        if (level >= 3 && !evolved)
        {
            SweepHit(actor.position, -direction, radius * .85f, half, damage * .8f);
            SpawnSlash(actor.position, -direction, radius * .85f * AreaScale, half, color, .2f);
        }
        if (FxReady)
        {
            FxSparkle(actor.position + direction * radius * .8f, level >= 5 ? 10 : 6, color, .6f);
            // #01 Blade edge embers peeling along whip arc
            for (int i = -2; i <= 2; i++)
            {
                Vector3 arcDir = Quaternion.Euler(0f, i * (half * .38f), 0f) * direction;
                FxEmbers(actor.position + arcDir * (radius * AreaScale * .82f) + Vector3.up * .5f, 2, color, 2.8f, .35f);
            }
        }
        PlaySfx(whooshSound, .45f, .12f);
    }

    private void SweepHit(Vector3 origin, Vector3 direction, float radius, float halfAngle, float damage)
    {
        radius *= AreaScale;
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            Enemy enemy = enemies[i];
            Vector3 delta = enemy.Root.position - origin;
            delta.y = 0f;
            float reach = radius + enemy.Size * .45f;
            if (delta.sqrMagnitude > reach * reach) continue;
            if (delta.sqrMagnitude > .04f && Vector3.Angle(direction, delta) > halfAngle) continue;
            if (enemy.Kind != 2 && delta.sqrMagnitude > .0001f)
                enemy.Knock = Vector3.ClampMagnitude(enemy.Knock + delta.normalized * 3.2f, 7f);
            Hurt(enemy, damage);
        }
        HitClusters(origin + direction * radius * .5f, radius * .6f);
    }

    private void SpawnSlash(Vector3 center, Vector3 direction, float radius, float half, Color color, float duration)
    {
        var arc = new SlashArc
        {
            Line = CreateSlashLine("Whip slash"), Core = CreateSlashLine("Whip core"),
            Center = new Vector3(center.x, .75f, center.z), Direction = direction, Radius = radius * .86f,
            Half = half, Duration = duration, Width = .55f, Color = color
        };
        DrawSlash(arc);
        slashArcs.Add(arc);
    }

    private LineRenderer CreateSlashLine(string name)
    {
        var line = new GameObject(name).AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.positionCount = SlashPoints;
        line.alignment = LineAlignment.TransformZ;
        line.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        line.sharedMaterial = additiveParticleMaterial ? additiveParticleMaterial : Paint(Color.white);
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.numCapVertices = 2;
        return line;
    }

    private void DrawSlash(SlashArc arc)
    {
        float t = Mathf.Clamp01(arc.Age / arc.Duration);
        float sweep = Mathf.Clamp01(t * 2.4f);
        float baseAngle = Mathf.Atan2(arc.Direction.z, arc.Direction.x) * Mathf.Rad2Deg;
        float from = baseAngle + arc.Half;
        float to = baseAngle + arc.Half - arc.Half * 2f * sweep;
        for (int i = 0; i < SlashPoints; i++)
        {
            float angle = Mathf.Lerp(from, to, i / (SlashPoints - 1f)) * Mathf.Deg2Rad;
            slashPoints[i] = arc.Center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * arc.Radius;
        }
        float fade = 1f - Mathf.Clamp01((t - .35f) / .65f);
        arc.Line.SetPositions(slashPoints);
        arc.Line.widthCurve = SlashWidthCurve;
        arc.Core.SetPositions(slashPoints);
        arc.Core.widthCurve = SlashWidthCurve;
        arc.Line.widthMultiplier = arc.Width * fade;
        arc.Core.widthMultiplier = arc.Width * .35f * fade;
        Color glow = Hdr(arc.Color, 1.6f);
        glow.a = fade;
        arc.Line.startColor = new Color(glow.r, glow.g, glow.b, 0f);
        arc.Line.endColor = glow;
        Color core = Hdr(Color.white, 1.8f);
        core.a = fade;
        arc.Core.startColor = new Color(1f, 1f, 1f, 0f);
        arc.Core.endColor = core;
    }

    // ---------- Orbiting crystals and pickaxes ----------

    private sealed class OrbitRing
    {
        public Transform Root;
        public Transform[] Items;
        public float Until, Angle, Radius, Damage, Speed, Spin;
        public Color Color;
        public bool Weapon;
        public readonly Dictionary<Enemy, float> NextHit = new();
    }

    private readonly List<OrbitRing> orbitRings = new();

    private void FireOrbit(int level, bool evolved, float power, float reach, Color color)
    {
        orbitRings.RemoveAll(ring =>
        {
            if (!ring.Weapon) return false;
            Remove(ring.Root);
            return true;
        });
        int count = 2 + (level >= 2 ? 1 : 0) + (level >= 4 ? 1 : 0) + (evolved ? 2 : 0) + soulBonusProjectiles;
        // Strong opening ring that grows monotonically with each level and with AreaScale.
        // Restore the evolved ring's original 1.3x radius multiplier (lost when reach stopped being used here).
        float life = (evolved ? WeaponInterval(Attack.Orbit) + .4f : 4.2f + .2f * (level - 1)) * soulDurationScale;
        float radius = (3.2f + .1f * (level - 1)) * (evolved ? 1.3f : 1f) * AreaScale;
        float damage = 27f * power;
        StartOrbit(count, radius, damage, life, 210f, color, true);
        PlaySfx(chimeSound, .32f, .25f);
    }

    private OrbitRing StartOrbit(int count, float radius, float damage, float life, float speed, Color color, bool weapon)
    {
        var root = new GameObject(weapon ? "Orbit crystals" : "Spinning pickaxes").transform;
        float scaledLife = weapon ? life : life * soulDurationScale;
        var ring = new OrbitRing
        {
            Root = root, Items = new Transform[count], Until = elapsed + scaledLife, Radius = radius, Damage = damage,
            Speed = speed, Color = color, Weapon = weapon, Angle = Random.Range(0f, 360f)
        };
        for (int i = 0; i < count; i++)
        {
            Transform item = weapon ? MakeOrbitCrystal(color, root) : MakePickaxe(root);
            ring.Items[i] = item;
        }
        orbitRings.Add(ring);
        PoseOrbit(ring, 0f);
        if (FxReady) FxFlash(actor.position, color, 2f, .1f);
        return ring;
    }

    private Transform MakeOrbitCrystal(Color color, Transform parent)
    {
        var gem = new GameObject("Orbit crystal");
        gem.transform.SetParent(parent, false);
        gem.AddComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
        var renderer = gem.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = Paint(Color.Lerp(color, Color.white, .25f));
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        gem.transform.localScale = new Vector3(.36f, .62f, .36f);
        return gem.transform;
    }

    private Transform MakePickaxe(Transform parent)
    {
        var pick = new GameObject("Pickaxe").transform;
        pick.SetParent(parent, false);
        Shape("Handle", PrimitiveType.Cube, new(0f, 0f, 0f), new(.11f, .95f, .11f), new Color(.55f, .34f, .18f), pick);
        Shape("Head", PrimitiveType.Cube, new(0f, .45f, 0f), new(.78f, .14f, .16f), new Color(.78f, .84f, .92f), pick);
        Shape("Tip", PrimitiveType.Cube, new(.42f, .42f, 0f), new(.14f, .1f, .12f), new Color(.55f, .9f, 1f), pick);
        return pick;
    }

    private void PoseOrbit(OrbitRing ring, float dt)
    {
        ring.Angle += ring.Speed * dt;
        ring.Spin += 540f * dt;
        Vector3 center = actor.position + Vector3.up * .8f;
        for (int i = 0; i < ring.Items.Length; i++)
        {
            float angle = (ring.Angle + i * 360f / ring.Items.Length) * Mathf.Deg2Rad;
            Transform item = ring.Items[i];
            item.position = center + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle * 2f + ring.Angle * .01f) * .08f, Mathf.Sin(angle)) * ring.Radius;
            item.rotation = ring.Weapon
                ? Quaternion.Euler(0f, ring.Spin, 18f)
                : Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 0f) * Quaternion.Euler(0f, 0f, ring.Spin);
        }
    }

    private void UpdateOrbits(float dt)
    {
        for (int r = orbitRings.Count - 1; r >= 0; r--)
        {
            OrbitRing ring = orbitRings[r];
            if (elapsed >= ring.Until || !actor)
            {
                if (FxReady)
                    foreach (Transform item in ring.Items) FxSparkle(item.position, 3, ring.Color, .25f);
                Remove(ring.Root);
                orbitRings.RemoveAt(r);
                continue;
            }
            PoseOrbit(ring, dt);
            string source = damageSource;
            SkillTag prevTags = currentDamageTags;
            damageSource = ring.Weapon ? (WeaponOwned(Attack.Orbit, out Weapon w) && w.Evolved ? Evolutions[(int)Attack.Orbit].Name : WeaponName(Attack.Orbit)) : SkillCatalog[(int)SkillId.SpinningPicks].Name;
            currentDamageTags = ring.Weapon ? AttackTags(Attack.Orbit) : SkillTagsFor(SkillId.SpinningPicks);
            foreach (Transform item in ring.Items)
            {
                Vector3 position = item.position;
                for (int i = enemies.Count - 1; i >= 0; i--)
                {
                    Enemy enemy = enemies[i];
                    Vector3 delta = enemy.Root.position - position;
                    delta.y = 0f;
                    float reach = .62f + enemy.Size * .45f;
                    if (delta.sqrMagnitude > reach * reach) continue;
                    if (ring.NextHit.TryGetValue(enemy, out float ready) && elapsed < ready) continue;
                    ring.NextHit[enemy] = elapsed + .42f;
                    if (enemy.Kind != 2 && delta.sqrMagnitude > .0001f)
                        enemy.Knock = Vector3.ClampMagnitude(enemy.Knock + delta.normalized * 2.4f, 7f);
                    if (FxReady) FxFlash(position, ring.Color, .9f, .06f);
                    Hurt(enemy, ring.Damage);
                }
            }
            damageSource = source;
            currentDamageTags = prevTags;
        }
    }

    private bool WeaponOwned(Attack attack, out Weapon weapon)
    {
        weapon = weapons.Find(w => w.Attack == attack);
        return weapon != null;
    }

    // ---------- Lava trail ----------

    private sealed class LavaPatch { public Transform Root; public float Age, Life, NextTick; }
    private readonly List<LavaPatch> lavaPatches = new();
    private float lavaUntil, nextLavaDrop;
    private Material lavaMaterial;

    private Material LavaGlowMaterial()
    {
        if (!lavaMaterial)
        {
            Material source = additiveParticleMaterial ? additiveParticleMaterial : Paint(Lava);
            lavaMaterial = Owned(new Material(source) { mainTexture = SoftDot(64), name = "Lava glow" });
            if (lavaMaterial.HasProperty("_Color")) lavaMaterial.SetColor("_Color", Hdr(Lava, 1.6f));
        }
        return lavaMaterial;
    }

    // Flat additive lava glow lying on the ground under parent. Brightness scales the vertex colour.
    private Transform LavaGlowQuad(Transform parent, float size, float height, float brightness)
    {
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Lava glow";
        Destroy(quad.GetComponent<Collider>());
        var renderer = quad.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = LavaGlowMaterial();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        if (brightness < .99f)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor("_Color", Hdr(Lava, 1.6f * brightness));
            renderer.SetPropertyBlock(block);
        }
        Transform t = quad.transform;
        t.SetParent(parent, false);
        t.localPosition = Vector3.up * height;
        t.localRotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
        t.localScale = Vector3.one * size;
        return t;
    }

    // Lava droplets thrown straight up from a geyser.
    private void FxLavaSpout(Vector3 position)
    {
        if (!FxReady) return;
        for (int i = 0; i < 18; i++)
        {
            Vector2 side = Random.insideUnitCircle * 1.6f;
            embers.Emit(new ParticleSystem.EmitParams
            {
                position = position + Vector3.up * .3f + new Vector3(side.x, 0f, side.y) * .15f,
                velocity = new Vector3(side.x, Random.Range(7f, 11f), side.y),
                startLifetime = Random.Range(.45f, .8f), startSize = Random.Range(.14f, .28f),
                startColor = Hdr(Color.Lerp(Lava, new Color(1f, .85f, .35f), Random.value * .6f), 1.6f)
            }, 1);
        }
    }

    // Hits scheduled a little later in the fight. They run on combat time, so a level-up screen pauses
    // them instead of dropping them (FxLater keeps running in menus and is only for visuals).
    private readonly List<(float At, System.Action Run)> combatLater = new();
    private readonly List<Transform> lavaColumns = new();

    private void CombatLater(float delay, System.Action run) => combatLater.Add((elapsed + delay, run));

    private void UpdateCombatLater()
    {
        for (int i = combatLater.Count - 1; i >= 0; i--)
        {
            if (i >= combatLater.Count || elapsed < combatLater[i].At) continue;
            System.Action run = combatLater[i].Run;
            combatLater.RemoveAt(i);
            run();
            if (phase != Phase.Playing) return;
        }
    }

    // A glowing column that shoots up out of the ground and sinks back (about 0.5 s, real time).
    private System.Collections.IEnumerator LavaColumn(Vector3 position, float radius)
    {
        var column = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        column.name = "Lava column";
        lavaColumns.Add(column.transform);
        Destroy(column.GetComponent<Collider>());
        var renderer = column.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = LavaGlowMaterial();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        Transform t = column.transform;
        t.position = new Vector3(position.x, 0f, position.z);
        float width = Mathf.Clamp(radius * .42f, .7f, 1.4f);
        const float rise = .12f, hold = .1f, fall = .32f, top = 3.4f;
        float start = Time.unscaledTime;
        while (t)
        {
            float time = Time.unscaledTime - start;
            float k = time < rise ? Mathf.SmoothStep(0f, 1f, time / rise)
                : time < rise + hold ? 1f
                : 1f - Mathf.Clamp01((time - rise - hold) / fall);
            float h = top * k;
            t.position = new Vector3(position.x, h * .5f, position.z);
            t.localScale = new Vector3(width * (.6f + .4f * k), h * .5f + .01f, width * (.6f + .4f * k));
            if (time >= rise + hold + fall) break;
            yield return null;
        }
        lavaColumns.Remove(t);
        if (t) Destroy(t.gameObject);
    }

    private void DropLava(Vector3 position)
    {
        LavaGlowMaterial();
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Lava patch";
        Destroy(quad.GetComponent<Collider>());
        var renderer = quad.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = lavaMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        Transform root = quad.transform;
        root.SetPositionAndRotation(new Vector3(position.x, .04f, position.z), Quaternion.Euler(90f, Random.Range(0f, 360f), 0f));
        root.localScale = Vector3.one * .1f;
        lavaPatches.Add(new LavaPatch { Root = root, Life = 2.6f * soulDurationScale });
        if (FxReady) FxEmbers(position, 4, Lava, 1.6f, .5f);
    }

    private void UpdateLava(float dt)
    {
        if (elapsed < lavaUntil && elapsed >= nextLavaDrop)
        {
            nextLavaDrop = elapsed + .28f;
            DropLava(actor.position);
        }
        string source = damageSource;
        SkillTag prevTags = currentDamageTags;
        damageSource = SkillCatalog[(int)SkillId.LavaTrail].Name;
        currentDamageTags = SkillTagsFor(SkillId.LavaTrail);
        for (int p = lavaPatches.Count - 1; p >= 0; p--)
        {
            LavaPatch patch = lavaPatches[p];
            patch.Age += dt;
            if (patch.Age >= patch.Life)
            {
                Remove(patch.Root);
                lavaPatches.RemoveAt(p);
                continue;
            }
            float t = patch.Age / patch.Life;
            float size = 2.3f * (t < .1f ? t / .1f : 1f - Mathf.Max(0f, t - .7f) / .3f) * (1f + Mathf.Sin(patch.Age * 9f) * .05f);
            patch.Root.localScale = Vector3.one * Mathf.Max(.05f, size);
            if (patch.Age < patch.NextTick) continue;
            patch.NextTick = patch.Age + .5f;
            Vector3 center = patch.Root.position;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                Enemy enemy = enemies[i];
                Vector3 delta = enemy.Root.position - center;
                delta.y = 0f;
                float reach = .8f + enemy.Size * .4f;
                if (delta.sqrMagnitude > reach * reach) continue;
                ApplyBurn(enemy, 7f);
                Hurt(enemy, 6f);
            }
            if (FxReady && Random.value < .5f) FxEmbers(center, 2, Lava, 1.2f, .4f);
        }
        damageSource = source;
        currentDamageTags = prevTags;
    }

    // ---------- Gravity crystal ----------

    private sealed class GravityWell { public Transform Root; public Vector3 Center; public float Age, Duration, Radius, Damage; }
    private readonly List<GravityWell> gravityWells = new();

    private void StartGravityWell(Vector3 center)
    {
        var root = new GameObject("Gravity crystal").transform;
        root.position = center + Vector3.up * 1f;
        var gem = new GameObject("Core");
        gem.transform.SetParent(root, false);
        gem.AddComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
        gem.AddComponent<MeshRenderer>().sharedMaterial = Paint(GravityViolet);
        gem.transform.localScale = new Vector3(.7f, 1.1f, .7f);
        gravityWells.Add(new GravityWell { Root = root, Center = center, Duration = 1.15f, Radius = 4.6f, Damage = 55f });
        if (FxReady) FxImplode(center, 4.6f, 22, GravityViolet, .5f);
        FxShockwave(center, 4.6f, GravityViolet, .5f, .25f);
    }

    private void UpdateGravityWells(float dt)
    {
        for (int w = gravityWells.Count - 1; w >= 0; w--)
        {
            GravityWell well = gravityWells[w];
            well.Age += dt;
            well.Root.Rotate(0f, 520f * dt, 0f);
            float grow = Mathf.Clamp01(well.Age / well.Duration);
            well.Root.localScale = Vector3.one * (.6f + grow * .7f);
            foreach (Enemy enemy in enemies)
            {
                Vector3 delta = well.Center - enemy.Root.position;
                delta.y = 0f;
                if (delta.sqrMagnitude > well.Radius * well.Radius || delta.sqrMagnitude < .09f) continue;
                float pull = (enemy.Kind == 2 ? 1.2f : 5.5f) * dt;
                enemy.Root.position = MoveAroundProps(enemy.Root.position, Vector3.ClampMagnitude(delta, pull), enemy.Size * .68f);
            }
            if (FxReady && Random.value < .35f) FxImplode(well.Center, 3f, 3, GravityViolet, .3f);
            if (well.Age < well.Duration) continue;
            string source = damageSource;
            damageSource = SkillCatalog[(int)SkillId.GravityCrystal].Name;
            AreaHit(well.Center, 2.9f, well.Damage, GravityViolet, showRing: !FxReady);
            damageSource = source;
            if (FxReady)
            {
                FxFlash(well.Center, GravityViolet, 4f, .14f);
                FxShockwave(well.Center, 3.4f, GravityViolet, .35f, .45f);
                FxSparkle(well.Center + Vector3.up * .6f, 14, GravityViolet, 1.4f);
            }
            SpawnImpact(well.Center, ImpactStyle.Rift, 2.9f);
            Shake(.14f, .14f);
            Remove(well.Root);
            gravityWells.RemoveAt(w);
        }
    }

    // ---------- Crystal storm ----------

    private readonly List<Enemy> stormTargets = new();

    private int CastCrystalStorm(Vector3 origin, int strikes, float damage = 30f, string sourceName = null, SkillTag tags = SkillTag.Beam | SkillTag.Area | SkillTag.Shock)
    {
        stormTargets.Clear();
        foreach (Enemy enemy in enemies)
            if ((enemy.Root.position - origin).sqrMagnitude < 11f * 11f) stormTargets.Add(enemy);
        if (stormTargets.Count == 0) return 0;
        string resolvedSource = sourceName ?? SkillCatalog[(int)SkillId.CrystalStorm].Name;
        for (int i = 0; i < strikes; i++)
        {
            Enemy pick = stormTargets[Random.Range(0, stormTargets.Count)];
            Vector3 spot = pick.Root.position + new Vector3(Random.Range(-.4f, .4f), 0f, Random.Range(-.4f, .4f));
            if (i == 0) StormStrike(spot, damage, resolvedSource, tags);
            else CombatLater(i * .13f, () => StormStrike(spot, damage, resolvedSource, tags));
        }
        return strikes;
    }

    private void StormStrike(Vector3 spot, float damage = 30f, string sourceName = null, SkillTag tags = SkillTag.Beam | SkillTag.Area | SkillTag.Shock)
    {
        if (phase != Phase.Playing) return;
        string source = damageSource;
        SkillTag prevTags = currentDamageTags;
        damageSource = sourceName ?? SkillCatalog[(int)SkillId.CrystalStorm].Name;
        currentDamageTags = tags;
        FxLightning(spot + new Vector3(Random.Range(-1.2f, 1.2f), 9f, -2.5f), spot, StormBlue, .26f);
        AreaHit(spot, 1.45f, damage, StormBlue, showRing: false);
        float shockRadius = 1.45f * AreaScale;
        for (int i = 0; i < enemies.Count; i++)
            if ((enemies[i].Root.position - spot).sqrMagnitude < shockRadius * shockRadius) ApplyShock(enemies[i], .5f);
        if (FxReady)
        {
            FxFlash(spot, StormBlue, 2.6f, .1f);
            FxShockwave(spot, 1.6f, StormBlue, .25f, .3f);
            EmitHitSparks(spot + Vector3.up * .3f, Vector3.up, true, StormBlue);
        }
        PlaySfx(zapSound, .4f, .05f);
        damageSource = source;
        currentDamageTags = prevTags;
    }

    // ---------- Per-frame update and reset ----------

    private void UpdateCartoon(float dt)
    {
        for (int i = slashArcs.Count - 1; i >= 0; i--)
        {
            SlashArc arc = slashArcs[i];
            arc.Age += dt;
            if (arc.Age >= arc.Duration)
            {
                Destroy(arc.Line.gameObject);
                Destroy(arc.Core.gameObject);
                slashArcs.RemoveAt(i);
                continue;
            }
            DrawSlash(arc);
        }
        if (phase != Phase.Playing) return;
        UpdateCombatLater();
        UpdateOrbits(dt);
        UpdateLava(dt);
        UpdateGravityWells(dt);
    }

    private void ClearCartoon()
    {
        foreach (SlashArc arc in slashArcs)
        {
            if (arc.Line) Destroy(arc.Line.gameObject);
            if (arc.Core) Destroy(arc.Core.gameObject);
        }
        slashArcs.Clear();
        foreach (OrbitRing ring in orbitRings) Remove(ring.Root);
        orbitRings.Clear();
        foreach (LavaPatch patch in lavaPatches) Remove(patch.Root);
        lavaPatches.Clear();
        combatLater.Clear();
        foreach (Transform column in lavaColumns) if (column) Destroy(column.gameObject);
        lavaColumns.Clear();
        foreach (GravityWell well in gravityWells) Remove(well.Root);
        gravityWells.Clear();
        lavaUntil = nextLavaDrop = 0f;
    }

    // ---------- Self test (--crystal-smoke) ----------

    private void TestCartoonContent()
    {
        Begin();
        Vector3 origin = actor.position;
        weapons.Add(new Weapon { Attack = Attack.Whip });
        SpawnEnemy(0, origin + Vector3.right * 2f);
        Enemy front = enemies[^1];
        SpawnEnemy(0, origin + Vector3.left * 2.2f);
        Enemy back = enemies[^1];
        float backHealth = back.Health, frontHealth = front.Health;
        FireWeapon(weapons[^1], front);
        if (enemies.Contains(front) && front.Health >= frontHealth || slashArcs.Count == 0)
            throw new System.Exception("Whip did not sweep the enemy in front");
        if (back.Health < backHealth) throw new System.Exception("Level 1 whip hit behind the hero");

        weapons.Add(new Weapon { Attack = Attack.Orbit });
        SpawnEnemy(0, origin + Vector3.forward * 3.2f);
        Enemy orbitTarget = enemies[^1];
        FireWeapon(weapons[^1], orbitTarget);
        if (orbitRings.Count != 1 || orbitRings[0].Items.Length != 2) throw new System.Exception("Orbit did not create two crystals");
        float before = orbitTarget.Health;
        for (int i = 0; i < 40 && enemies.Contains(orbitTarget) && orbitTarget.Health >= before; i++) UpdateOrbits(.02f);
        if (enemies.Contains(orbitTarget) && orbitTarget.Health >= before) throw new System.Exception("Orbit crystals did not hit");

        if (!TryCastSkill(SkillId.SpinningPicks) || orbitRings.Count != 2) throw new System.Exception("Spinning picks did not start");
        if (!TryCastSkill(SkillId.LavaTrail) || lavaUntil <= elapsed) throw new System.Exception("Lava trail did not start");
        UpdateLava(.02f);
        if (lavaPatches.Count == 0) throw new System.Exception("Lava trail dropped no patch");
        SpawnEnemy(0, origin + Vector3.right * 5f);
        if (!TryCastSkill(SkillId.CrystalStorm)) throw new System.Exception("Crystal storm did not cast");
        SpawnEnemy(1, origin + Vector3.right * 6f);
        if (!TryCastSkill(SkillId.GravityCrystal) || gravityWells.Count != 1) throw new System.Exception("Gravity crystal did not start");
        for (int i = 0; i < 70 && gravityWells.Count > 0; i++) UpdateGravityWells(.02f);
        if (gravityWells.Count != 0) throw new System.Exception("Gravity crystal did not burst");
        ClearCartoon();
        Debug.Log("[CRYSTAL_CARTOON] whip, orbit and four new skills PASS");
    }

    // --crystal-cartoon-capture: a fight with the cartoon hunter, new enemies and new skills,
    // then a close lineup of the ten cartoon models. Both PNGs are saved next to the player.
    private IEnumerator CaptureCartoon()
    {
        capturingUi = true;
        audioEnabled = false;
        yield return new WaitForSecondsRealtime(.6f);
        selection = System.Array.FindIndex(Roster, hero => hero.Attack == Attack.Whip);
        Begin();
        nextBossTime = nextTreasureTime = nextRockfall = float.MaxValue;
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        string[] foes = { "toon-mushroom", "toon-lizard", "toon-ghost-miner" };
        for (int i = 0; i < 10; i++)
        {
            float angle = i * .63f;
            string name = foes[i % 3];
            enemyPrefabOverride = FindModel(name == "toon-ghost-miner" ? wispVariants : miteVariants, name);
            SpawnEnemy(name == "toon-ghost-miner" ? 1 : 0, new Vector3(Mathf.Sin(angle) * (3.2f + i % 3), 0, Mathf.Cos(angle) * (2.6f + i % 2)));
        }
        enemyPrefabOverride = null;
        weapons.Add(new Weapon { Attack = Attack.Orbit, Level = 3 });
        phase = Phase.Playing;
        for (int i = 0; i < 36; i++)
        {
            if (i == 4) TryCastSkill(SkillId.LavaTrail);
            if (i == 10) TryCastSkill(SkillId.SpinningPicks);
            if (i == 22) TryCastSkill(SkillId.CrystalStorm);
            if (i == 26) TryCastSkill(SkillId.GravityCrystal);
            Tick(.016f, i < 24 ? new Vector3(.5f, 0f, .2f) : Vector3.zero);
            yield return null;
        }
        phase = Phase.Paused;
        yield return new WaitForEndOfFrame();
        SavePreview("CrystalSurvivor-cartoon-play.png");

        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        ClearCartoon();
        ClearFxKit();
        ClearImpacts();
        var lineup = new GameObject("Cartoon lineup").transform;
        lineup.position = actor.position;
        actorVisual.gameObject.SetActive(false);
        string[] names = { "toon-scout", "toon-mage", "toon-warden", "toon-spark", "toon-ember", "toon-hunter", "toon-druid", "toon-momo" };
        for (int i = 0; i < names.Length; i++)
        {
            Transform model = SpawnModel(FindModel(heroes, names[i]), new Vector3(-(names.Length - 1) + i * 2f, 0f, 1.5f), HeroHeight, lineup, Mint, true);
            model.localRotation = Quaternion.Euler(0f, 90f, 0f) * Quaternion.Euler(0f, -25f, 0f);
            AddBlobShadow(model, HeroHeight);
            PlayLoop(model.GetComponentInChildren<Animation>(), "idle");
        }
        (GameObject[] Set, string Name, float Height)[] foeRow =
            { (miteVariants, "toon-mushroom", 1.5f), (miteVariants, "toon-lizard", 1.1f), (wispVariants, "toon-ghost-miner", 1.9f) };
        for (int i = 0; i < foeRow.Length; i++)
        {
            Transform model = SpawnModel(FindModel(foeRow[i].Set, foeRow[i].Name), new Vector3(-3f + i * 3f, 0f, -1.6f), foeRow[i].Height, lineup, Mint, false);
            model.localRotation = Quaternion.Euler(0f, -25f, 0f);
            PlayLoop(model.GetComponentInChildren<Animation>(), "walk");
        }
        modelShowcase = true;
        view.orthographicSize = 5.4f;
        view.transform.position = actor.position + CameraOffset * .6f + new Vector3(0f, .4f, 1.3f);
        yield return new WaitForSecondsRealtime(.5f);
        yield return new WaitForEndOfFrame();
        SavePreview("CrystalSurvivor-cartoon-lineup.png");
        Debug.Log("CRYSTAL_CARTOON_CAPTURE_PASS");
        Application.Quit(0);
    }
}
