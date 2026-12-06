using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

// Enhanced VFX & Readability Suite:
// - #01 Melee blade arc trails + peeling edge embers
// - #02 & #04 Frost crystal encasement on slowed enemies + shattering ice shards on thaw/death
// - #03 Cohesive base flame flipbook + warm saturation pulse on burning enemies
// - #05 Diagonal Light & Shadow Impact Frame (0.09s) on Boss kills / Evolutions / Heavy blasts
// - #06 Feathered & noise-dissolving ground decals (Crater / Scorch / Frost)
// - #07 Nearby crystal cluster & vein shudder reaction on shockwaves/slams
// - #08 Desaturated 3D mesh dash afterimages
// - #09 Peripheral blur & crimson low-HP screen grading via CrystalBloom
// - #10 6-layer Boss Slam (flash + shockwave + bouncing rock debris + low ground mist + crater decal + prop shudder)
// - Screen Clutter Options: Ally FX Opacity (100% / 60% / 35%) & Damage Numbers (All / Crit Only / Off)
// - Auto-Aim <-> Manual Cursor Aim toggle (Tab or HUD button)
public sealed partial class CrystalSurvivor
{
    private const string FxOpacityKey = "crystal-fx-opacity";
    private const string DamageNumberModeKey = "crystal-dmg-numbers";
    private static readonly float[] FxOpacityChoices = { 1f, .60f, .35f };
    private static readonly string[] FxOpacityLabels = { "효과 100%", "효과 60%", "효과 35%" };
    private static readonly string[] DamageModeLabels = { "수치 모두", "치명타만", "수치 끄기" };

    private int fxOpacityIndex = -1;
    private int damageNumberMode = -1;
    private bool manualAimActive;

    private int FxOpacityIndex
    {
        get
        {
            if (fxOpacityIndex < 0)
                fxOpacityIndex = Mathf.Clamp(PlayerPrefs.GetInt(FxOpacityKey, 0), 0, FxOpacityChoices.Length - 1);
            return fxOpacityIndex;
        }
    }

    private float FxAlphaScale => smokeTesting || balanceTesting ? 1f : FxOpacityChoices[FxOpacityIndex];
    private string FxOpacityLabel => FxOpacityLabels[FxOpacityIndex];

    private int DamageNumberMode
    {
        get
        {
            if (damageNumberMode < 0)
                damageNumberMode = Mathf.Clamp(PlayerPrefs.GetInt(DamageNumberModeKey, 0), 0, DamageModeLabels.Length - 1);
            return damageNumberMode;
        }
    }

    private string DamageNumberLabel => DamageModeLabels[DamageNumberMode];

    private void SetFxOpacityIndex(int index, bool persist = true)
    {
        fxOpacityIndex = Mathf.Clamp(index, 0, FxOpacityChoices.Length - 1);
        if (persist && !ProgressFrozen)
        {
            PlayerPrefs.SetInt(FxOpacityKey, fxOpacityIndex);
            PlayerPrefs.Save();
        }
    }

    private void CycleFxOpacity()
    {
        SetFxOpacityIndex((FxOpacityIndex + 1) % FxOpacityChoices.Length);
        PlaySfx(uiClickSound, .35f, .05f);
    }

    private void SetDamageNumberMode(int mode, bool persist = true)
    {
        damageNumberMode = Mathf.Clamp(mode, 0, DamageModeLabels.Length - 1);
        if (persist && !ProgressFrozen)
        {
            PlayerPrefs.SetInt(DamageNumberModeKey, damageNumberMode);
            PlayerPrefs.Save();
        }
    }

    private void CycleDamageNumberMode()
    {
        SetDamageNumberMode((DamageNumberMode + 1) % DamageModeLabels.Length);
        PlaySfx(uiClickSound, .35f, .05f);
    }

    // ---------- Manual Cursor Aim <-> Auto-Aim ----------

    private void ToggleAimMode()
    {
        manualAimActive = !manualAimActive;
        PlaySfx(uiClickSound, .35f, manualAimActive ? .12f : -.06f);
        ShowToast(manualAimActive ? "수동 커서 조준 활성화 (Tab 전환)" : "자동 표적 조준 활성화 (Tab 전환)");
    }

    private bool TryGetCursorGroundPoint(out Vector3 worldPoint)
    {
        worldPoint = actor ? actor.position + actor.forward * 5f : Vector3.forward * 5f;
        if (!view) return false;
        Ray ray = view.ScreenPointToRay(Input.mousePosition);
        Plane ground = new(Vector3.up, Vector3.zero);
        if (!ground.Raycast(ray, out float enter) || enter <= 0f || enter > 200f) return false;
        worldPoint = ray.GetPoint(enter);
        worldPoint.y = 0f;
        return true;
    }

    private Vector3 ResolveWeaponAimDirection(Enemy autoTarget)
    {
        if (manualAimActive && !smokeTesting && !balanceTesting && !Application.isMobilePlatform && TryGetCursorGroundPoint(out Vector3 cursorWorld))
        {
            Vector3 manual = cursorWorld - actor.position;
            manual.y = 0f;
            if (manual.sqrMagnitude > .01f) return manual.normalized;
        }
        if (autoTarget != null && autoTarget.Root)
        {
            Vector3 dir = autoTarget.Root.position - actor.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > .0001f) return dir.normalized;
        }
        return actor ? actor.forward : Vector3.forward;
    }

    private Enemy PickManualOrNearestTarget(float range)
    {
        if (manualAimActive && !smokeTesting && !balanceTesting && !Application.isMobilePlatform && TryGetCursorGroundPoint(out Vector3 cursorWorld))
        {
            // Prefer enemy closest to the cursor point within weapon range so Chain/Mine/Resonance also focus cursor priority targets!
            Enemy best = null;
            float bestCursorDist = 4.5f * 4.5f;
            float maxRangeSq = (range + 1.5f) * (range + 1.5f);
            for (int i = 0; i < enemies.Count; i++)
            {
                Enemy e = enemies[i];
                if (!e.Root || e.Health <= 0f) continue;
                if ((e.Root.position - actor.position).sqrMagnitude > maxRangeSq) continue;
                float dSq = (e.Root.position - cursorWorld).sqrMagnitude;
                if (dSq < bestCursorDist)
                {
                    bestCursorDist = dSq;
                    best = e;
                }
            }
            if (best != null) return best;
        }
        return Nearest(actor.position, range);
    }

    private void DrawAimReticleAndToggle()
    {
        if (phase != Phase.Playing || smokeTesting || balanceTesting) return;
        bool mobileTouch = Application.isMobilePlatform && ShowTouchOverlay;
        if (mobileTouch) return;

        // Compact toggle pill right above or beside the dash chip
        Rect aimChip = new(1014, guiSafeBounds.yMax - 52, 118, 34);
        Color accent = manualAimActive ? Gold : new Color(.65f, .78f, .92f);
        if (Button(aimChip, manualAimActive ? "◎ 커서 조준" : "◉ 자동 조준", PanelColor, accent))
            ToggleAimMode();

        if (!manualAimActive) return;
        Vector2 mp = Event.current.mousePosition;
        float pulse = 1f + .12f * Mathf.Sin(Time.unscaledTime * 9f);
        float r = 13f * pulse;
        RoundFill(new Rect(mp.x - r, mp.y - 1.5f, r * .65f, 3f), Fade(Gold, .85f), 1.5f);
        RoundFill(new Rect(mp.x + r * .35f, mp.y - 1.5f, r * .65f, 3f), Fade(Gold, .85f), 1.5f);
        RoundFill(new Rect(mp.x - 1.5f, mp.y - r, 3f, r * .65f), Fade(Gold, .85f), 1.5f);
        RoundFill(new Rect(mp.x - 1.5f, mp.y + r * .35f, 3f, r * .65f), Fade(Gold, .85f), 1.5f);
        RoundFill(new Rect(mp.x - 2.5f, mp.y - 2.5f, 5f, 5f), Mint, 2.5f);
    }

    // ---------- #05 Impact Frame & #09 Low-HP Screen Post-Processing ----------

    private float impactFrameRemaining;
    private float impactFrameDuration = .09f;
    private float impactFramePeak = 1f;
    private Vector2 impactFrameDir = new(.7071f, .7071f);
    private Vector3 shockwaveWarpWorldPos;
    private float shockwaveWarpRemaining, shockwaveWarpDuration = .35f, shockwaveWarpStrength = .02f;

    private void TriggerShockwaveWarp(Vector3 worldPos, float duration = .35f, float strength = .022f)
    {
        if (smokeTesting || balanceTesting || !ShakeEnabled) return;
        shockwaveWarpWorldPos = worldPos;
        shockwaveWarpDuration = Mathf.Max(.08f, duration);
        shockwaveWarpRemaining = shockwaveWarpDuration;
        shockwaveWarpStrength = strength * Mathf.Lerp(.5f, 1f, FxAlphaScale);
    }

    private void TriggerImpactFrame(float angleDegrees = 32f, float strength = .85f, float duration = .09f)
    {
        if (smokeTesting || balanceTesting || !ShakeEnabled) return;
        float rad = angleDegrees * Mathf.Deg2Rad;
        impactFrameDir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
        impactFramePeak = Mathf.Clamp01(strength * Mathf.Lerp(.55f, 1f, FxAlphaScale));
        impactFrameDuration = Mathf.Max(.04f, duration);
        impactFrameRemaining = impactFrameDuration;
    }

    private void UpdateScreenPostVfx(float unscaledDt)
    {
        if (!view || !view.TryGetComponent<CrystalBloom>(out var bloom)) return;
        if (phase != Phase.Playing || smokeTesting || balanceTesting)
        {
            bloom.LowHealthEffect = 0f;
            bloom.ImpactStrength = 0f;
            bloom.ShockwaveWarp = Vector4.zero;
            impactFrameRemaining = 0f;
            shockwaveWarpRemaining = 0f;
            return;
        }

        // #09 Low-HP peripheral blur & crimson grading below 35% HP
        float lowRatio = hp > 0f && maxHp > 0f && hp < maxHp * .35f
            ? Mathf.Clamp01(1f - hp / (maxHp * .35f))
            : 0f;
        float pulse = lowRatio > 0f ? (.72f + .28f * Mathf.Sin(Time.unscaledTime * 6.5f)) : 0f;
        float hurtBoost = Mathf.Clamp01(hitFlash / .32f) * .48f;
        bloom.LowHealthEffect = Mathf.Clamp01(lowRatio * pulse + hurtBoost);

        // #05 Impact Frame decay
        if (impactFrameRemaining > 0f)
        {
            impactFrameRemaining = Mathf.Max(0f, impactFrameRemaining - unscaledDt);
            float t = impactFrameRemaining / impactFrameDuration;
            bloom.ImpactDirection = impactFrameDir;
            bloom.ImpactStrength = impactFramePeak * t * t;
        }
        else bloom.ImpactStrength = 0f;

        // Radial Shockwave Refraction Distortion decay
        if (shockwaveWarpRemaining > 0f)
        {
            shockwaveWarpRemaining = Mathf.Max(0f, shockwaveWarpRemaining - unscaledDt);
            float progress = 1f - shockwaveWarpRemaining / shockwaveWarpDuration;
            Vector3 vp = view.WorldToViewportPoint(shockwaveWarpWorldPos);
            float radius = Mathf.Lerp(.02f, .42f, 1f - (1f - progress) * (1f - progress));
            float amp = shockwaveWarpStrength * (1f - progress) * (1f - progress);
            bloom.ShockwaveWarp = vp.z > 0f ? new Vector4(vp.x, vp.y, radius, amp) : Vector4.zero;
        }
        else bloom.ShockwaveWarp = Vector4.zero;
    }

    // ---------- #08 Desaturated 3D Dash Afterimages ----------

    private sealed class DashGhost
    {
        public Transform Root;
        public MeshFilter Filter;
        public MeshRenderer Renderer;
        public Mesh BakedMesh;
        public Color BaseColor;
        public float Age, Duration;
    }

    private readonly List<DashGhost> activeDashGhosts = new();
    private readonly Stack<DashGhost> dashGhostPool = new();
    private Material dashGhostMaterial;
    private MaterialPropertyBlock dashGhostBlock;
    private float nextDashGhostAt;

    private Material EnsureDashGhostMaterial()
    {
        if (dashGhostMaterial) return dashGhostMaterial;
        Shader sh = alphaParticleMaterial ? alphaParticleMaterial.shader : Shader.Find("Sprites/Default");
        dashGhostMaterial = Owned(new Material(sh) { name = "Dash Ghost Unlit" });
        if (dashGhostMaterial.HasProperty("_MainTex")) dashGhostMaterial.SetTexture("_MainTex", Texture2D.whiteTexture);
        if (dashGhostMaterial.HasProperty("_UseVertexTint")) dashGhostMaterial.SetFloat("_UseVertexTint", 0f);
        return dashGhostMaterial;
    }

    private void SpawnDashGhost()
    {
        if (!actorVisual || smokeTesting || balanceTesting) return;
        SkinnedMeshRenderer skinned = actorVisual.GetComponentInChildren<SkinnedMeshRenderer>();
        MeshFilter staticFilter = skinned ? null : actorVisual.GetComponentInChildren<MeshFilter>();
        if (!skinned && (!staticFilter || !staticFilter.sharedMesh)) return;

        DashGhost ghost = null;
        while (dashGhostPool.Count > 0 && ghost == null)
        {
            DashGhost candidate = dashGhostPool.Pop();
            if (candidate != null && candidate.Root) ghost = candidate;
        }
        if (ghost == null)
        {
            var go = new GameObject("Dash Afterimage");
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sharedMaterial = EnsureDashGhostMaterial();
            ghost = new DashGhost
            {
                Root = go.transform,
                Filter = mf,
                Renderer = mr,
                BakedMesh = Owned(new Mesh { name = "Baked Dash Ghost" })
            };
        }

        Transform srcTransform;
        if (skinned)
        {
            ghost.BakedMesh.Clear();
            skinned.BakeMesh(ghost.BakedMesh, true);
            ghost.Filter.sharedMesh = ghost.BakedMesh;
            srcTransform = skinned.transform;
            ghost.Root.SetPositionAndRotation(srcTransform.position, srcTransform.rotation);
            ghost.Root.localScale = Vector3.one;
        }
        else
        {
            ghost.Filter.sharedMesh = staticFilter.sharedMesh;
            srcTransform = staticFilter.transform;
            ghost.Root.SetPositionAndRotation(srcTransform.position, srcTransform.rotation);
            ghost.Root.localScale = srcTransform.lossyScale;
        }

        // Desaturate hero color by ~0.35 so ghosts never strain the eyes (PDF #08)
        Color heroCol = Accent;
        float lum = heroCol.r * .299f + heroCol.g * .587f + heroCol.b * .114f;
        Color desat = Color.Lerp(heroCol, new Color(lum + .15f, lum + .18f, lum + .24f, 1f), .45f);
        desat.a = .44f * FxAlphaScale;
        ghost.BaseColor = desat;
        ghost.Age = 0f;
        ghost.Duration = .26f;
        ghost.Root.gameObject.SetActive(true);
        ApplyDashGhostAlpha(ghost, 1f);
        activeDashGhosts.Add(ghost);
    }

    private void ApplyDashGhostAlpha(DashGhost ghost, float k)
    {
        dashGhostBlock ??= new MaterialPropertyBlock();
        dashGhostBlock.Clear();
        Color c = ghost.BaseColor;
        c.a *= k;
        dashGhostBlock.SetColor("_Color", c);
        if (ghost.Renderer.sharedMaterial && ghost.Renderer.sharedMaterial.HasProperty("_BaseColor"))
            dashGhostBlock.SetColor("_BaseColor", c);
        ghost.Renderer.SetPropertyBlock(dashGhostBlock);
    }

    private void UpdateDashAfterimages(float dt)
    {
        if (Dashing && elapsed >= nextDashGhostAt)
        {
            SpawnDashGhost();
            if (FxReady && actor)
                FxSparkle(actor.position + Vector3.up * .45f, 2, Color.Lerp(Sky, Accent, .5f), .38f);
            nextDashGhostAt = elapsed + .055f;
        }

        for (int i = activeDashGhosts.Count - 1; i >= 0; i--)
        {
            DashGhost g = activeDashGhosts[i];
            if (!g.Root)
            {
                activeDashGhosts.RemoveAt(i);
                continue;
            }
            g.Age += dt;
            if (g.Age >= g.Duration)
            {
                g.Root.gameObject.SetActive(false);
                dashGhostPool.Push(g);
                activeDashGhosts.RemoveAt(i);
                continue;
            }
            float remain = 1f - g.Age / g.Duration;
            ApplyDashGhostAlpha(g, remain * remain);
        }
    }

    // ---------- #06 Feathered & Dissolving Ground Decals + #10 Boss Slam 6-Layer VFX ----------

    private enum DecalKind { Crater, Scorch, Frost }

    private sealed class GroundDecal
    {
        public Transform Root;
        public Renderer Renderer;
        public DecalKind Kind;
        public Color Tint;
        public float Age, Duration;
    }

    private sealed class SlamBoulder
    {
        public Transform Root;
        public Vector3 Velocity, SpinVel;
        public float Age, Duration, BaseScale;
        public bool Bounced;
    }

    private readonly List<GroundDecal> activeDecals = new();
    private readonly List<SlamBoulder> activeBoulders = new();
    private Texture2D craterDecalTex, scorchDecalTex, frostDecalTex;
    private Material groundDecalMaterial;
    private MaterialPropertyBlock decalBlock;

    private void EnsureDecalAssets()
    {
        if (groundDecalMaterial) return;
        Shader sh = spriteShader ? spriteShader : Shader.Find("Crystal/PixelFxSprite");
        if (!sh) sh = Shader.Find("Sprites/Default");
        groundDecalMaterial = Owned(new Material(sh) { name = "Feathered Ground Decal" });
        if (groundDecalMaterial.HasProperty("_SrcBlend"))
        {
            groundDecalMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            groundDecalMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            groundDecalMaterial.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
        }
        craterDecalTex = BuildFeatheredDecalTexture(DecalKind.Crater);
        scorchDecalTex = BuildFeatheredDecalTexture(DecalKind.Scorch);
        frostDecalTex = BuildFeatheredDecalTexture(DecalKind.Frost);
    }

    private static Texture2D BuildFeatheredDecalTexture(DecalKind kind)
    {
        const int size = 64;
        var tex = Owned(new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = $"Decal_{kind}",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        });
        var pixels = new Color32[size * size];
        float half = (size - 1) * .5f;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x - half) / half;
            float dy = (y - half) / half;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float angle = Mathf.Atan2(dy, dx);
            float n = Mathf.PerlinNoise(x * .13f + (int)kind * 7.3f, y * .13f + (int)kind * 3.1f);
            float feather = Mathf.Clamp01((1f - r + (n - .5f) * .28f) / .42f);
            feather = feather * feather * (3f - 2f * feather);

            float lum, alpha;
            if (kind == DecalKind.Crater)
            {
                // Cracked sunken center + raised bright rim + radial fracture lines (PDF #10 Overlay Crater Decal)
                float rim = Mathf.Exp(-Mathf.Pow((r - .58f) * 5.2f, 2f));
                float pit = Mathf.Clamp01(1f - r * 1.65f);
                float spokes = Mathf.Abs(Mathf.Sin(angle * 5f + n * 3.4f));
                float crack = spokes < .16f && r < .86f ? (1f - spokes / .16f) * (1f - r) : 0f;
                lum = Mathf.Clamp01(.16f * (1f - pit * .6f) + rim * .48f - crack * .14f);
                alpha = Mathf.Clamp01((pit * .72f + rim * .65f + crack * .75f) * feather);
            }
            else if (kind == DecalKind.Frost)
            {
                float crystal = Mathf.Abs(Mathf.Cos(angle * 3f)) * .35f + n * .45f;
                lum = Mathf.Clamp01(.72f + crystal * .28f);
                alpha = Mathf.Clamp01(feather * (.42f + crystal * .45f));
            }
            else
            {
                // Feathered soot/scorch mark (PDF #06)
                lum = Mathf.Clamp01(.10f + n * .16f + r * .12f);
                alpha = Mathf.Clamp01(feather * (.58f + n * .25f) * (1f - r * .3f));
            }
            byte c = (byte)Mathf.RoundToInt(lum * 255f);
            byte a = (byte)Mathf.RoundToInt(alpha * 255f);
            pixels[y * size + x] = new Color32(c, c, c, a);
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }

    private void SpawnGroundDecal(DecalKind kind, Vector3 center, float radius, Color tint, float duration = 3.6f)
    {
        if (smokeTesting || balanceTesting) return;
        EnsureDecalAssets();
        if (activeDecals.Count >= 28)
        {
            Release("ground_decal", activeDecals[0].Root);
            activeDecals.RemoveAt(0);
        }
        Transform root = Rent("ground_decal", CreateDecalQuad);
        root.position = new Vector3(center.x, .022f, center.z);
        root.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
        float d = radius * 2.15f;
        root.localScale = new Vector3(d, d, 1f);
        var rend = root.GetComponent<Renderer>();
        rend.sharedMaterial = groundDecalMaterial;
        var decal = new GroundDecal { Root = root, Renderer = rend, Kind = kind, Tint = tint, Duration = duration };
        UpdateDecalAppearance(decal, 1f);
        activeDecals.Add(decal);
    }

    private Transform CreateDecalQuad()
    {
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Ground Decal";
        if (quad.TryGetComponent<Collider>(out var col)) Destroy(col);
        var rend = quad.GetComponent<Renderer>();
        rend.shadowCastingMode = ShadowCastingMode.Off;
        rend.receiveShadows = false;
        return quad.transform;
    }

    private void UpdateDecalAppearance(GroundDecal decal, float alphaFactor)
    {
        decalBlock ??= new MaterialPropertyBlock();
        decalBlock.Clear();
        Texture2D tex = decal.Kind switch
        {
            DecalKind.Crater => craterDecalTex,
            DecalKind.Frost => frostDecalTex,
            _ => scorchDecalTex
        };
        if (tex) decalBlock.SetTexture("_MainTex", tex);
        Color c = decal.Tint;
        c.a *= alphaFactor;
        decalBlock.SetColor("_Color", c);
        decal.Renderer.SetPropertyBlock(decalBlock);
    }

    private void SpawnSlamBoulders(Vector3 center, float radius, int count, Color rockTint)
    {
        if (smokeTesting || balanceTesting) return;
        for (int i = 0; i < count && activeBoulders.Count < 42; i++)
        {
            Transform rock = Rent("slam_boulder", () =>
            {
                Transform t = Shape("Slam Boulder", PrimitiveType.Sphere, Vector3.zero, Vector3.one, new Color(.42f, .38f, .36f), null);
                if (experienceCrystalMesh) t.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
                t.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                return t;
            });
            float ang = (i / (float)count) * Mathf.PI * 2f + Random.Range(-.35f, .35f);
            Vector3 dir = new(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            float scale = Random.Range(.20f, .36f);
            rock.position = center + dir * Random.Range(.2f, radius * .45f) + Vector3.up * .18f;
            rock.rotation = Random.rotation;
            rock.localScale = new Vector3(scale * 1.25f, scale * .85f, scale);
            rock.GetComponent<Renderer>().sharedMaterial = Paint(Color.Lerp(new Color(.38f, .34f, .33f), rockTint, .28f));
            activeBoulders.Add(new SlamBoulder
            {
                Root = rock,
                Velocity = dir * Random.Range(3.0f, 5.4f) + Vector3.up * Random.Range(4.0f, 6.2f),
                SpinVel = Random.insideUnitSphere * 460f,
                Duration = Random.Range(1.35f, 1.85f),
                BaseScale = scale
            });
        }
    }

    private void SpawnLowGroundMist(Vector3 center, float radius, Color mistTint)
    {
        if (!FxReady || smokeTesting || balanceTesting) return;
        // Rolling dust & low fog kept below knee height so actors stay clearly readable (PDF #10)
        Color lowFog = new(mistTint.r, mistTint.g, mistTint.b, .42f * FxAlphaScale);
        for (int i = 0; i < 12; i++)
        {
            float ang = i * Mathf.PI * 2f / 12f + Random.Range(-.18f, .18f);
            Vector3 dir = new(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            smoke.Emit(new ParticleSystem.EmitParams
            {
                position = new Vector3(center.x, .08f, center.z) + dir * (radius * .28f),
                velocity = dir * Random.Range(1.8f, 3.4f) + Vector3.up * .12f,
                startLifetime = Random.Range(1.3f, 2.1f),
                startSize = Random.Range(.75f, 1.25f),
                startColor = lowFog
            }, 1);
        }
    }

    private void ShudderNearbyCrystals(Vector3 center, float radius)
    {
        if (smokeTesting || balanceTesting) return;
        float rSq = radius * radius * 4.8f;
        for (int i = 0; i < clusters.Count; i++)
        {
            Cluster c = clusters[i];
            if (!c.Root || (c.Root.position - center).sqrMagnitude > rSq) continue;
            if (FxReady) FxSparkle(c.Root.position + Vector3.up * .6f, 3, ClusterColor, .45f);
        }
        for (int i = 0; i < activeFieldVeins.Count; i++)
        {
            var v = activeFieldVeins[i];
            if (!v.Root || (v.Root.position - center).sqrMagnitude > rSq) continue;
            v.Root.localRotation = Quaternion.Euler(Random.Range(-5f, 5f), v.Root.localEulerAngles.y, Random.Range(-5f, 5f));
            if (FxReady) FxSparkle(v.Root.position + Vector3.up * .7f, 3, Gold, .5f);
        }
    }

    private void UpdateDecalsAndBoulders(float dt)
    {
        for (int i = activeDecals.Count - 1; i >= 0; i--)
        {
            GroundDecal d = activeDecals[i];
            if (!d.Root) { activeDecals.RemoveAt(i); continue; }
            d.Age += dt;
            if (d.Age >= d.Duration)
            {
                Release("ground_decal", d.Root);
                activeDecals.RemoveAt(i);
                continue;
            }
            // Dissolve-style ease out over the second half of lifetime
            float t = d.Age / d.Duration;
            float fade = t < .45f ? 1f : Mathf.SmoothStep(1f, 0f, (t - .45f) / .55f);
            UpdateDecalAppearance(d, fade);
        }

        for (int i = activeBoulders.Count - 1; i >= 0; i--)
        {
            SlamBoulder b = activeBoulders[i];
            if (!b.Root) { activeBoulders.RemoveAt(i); continue; }
            b.Age += dt;
            if (b.Age >= b.Duration)
            {
                Release("slam_boulder", b.Root);
                activeBoulders.RemoveAt(i);
                continue;
            }
            b.Velocity.y -= 15.5f * dt;
            b.Root.position += b.Velocity * dt;
            b.Root.Rotate(b.SpinVel * dt, Space.World);
            if (b.Root.position.y <= .07f && b.Velocity.y < 0f)
            {
                b.Root.position = new Vector3(b.Root.position.x, .07f, b.Root.position.z);
                if (!b.Bounced)
                {
                    b.Bounced = true;
                    b.Velocity.y = -b.Velocity.y * .42f;
                    b.Velocity.x *= .62f;
                    b.Velocity.z *= .62f;
                    if (FxReady) FxDust(b.Root.position, .22f, 2, new Color(.55f, .50f, .46f, .65f));
                }
                else
                {
                    b.Velocity.y = 0f;
                    b.Velocity *= Mathf.Exp(-7f * dt);
                }
            }
            float shrink = b.Age > b.Duration * .7f ? 1f - (b.Age - b.Duration * .7f) / (b.Duration * .3f) : 1f;
            float s = b.BaseScale * Mathf.Clamp01(shrink);
            b.Root.localScale = new Vector3(s * 1.25f, s * .85f, s);
        }
    }

    // ---------- #03 Burning Base Flame & #04 Frozen Crystal Cluster + Shatter ----------

    private void UpdateEnemyStatusAttachments(Enemy enemy, float dt)
    {
        if (smokeTesting || balanceTesting || !enemy.Root) return;

        // #04 Frozen Crystal Cluster covering lower half of enemy body
        if (enemy.SlowTime > 0f)
        {
            if (!enemy.FrostRig)
            {
                enemy.FrostRig = Rent("frost_cluster_rig", CreateFrostClusterRig);
                enemy.FrostRig.SetParent(enemy.Root, false);
                enemy.FrostRig.localPosition = Vector3.zero;
                enemy.FrostAnim = 0f;
            }
            enemy.FrostAnim = Mathf.Min(1f, enemy.FrostAnim + dt * 7.5f);
            float pop = Mathf.Sin(enemy.FrostAnim * Mathf.PI * .5f);
            float targetScale = Mathf.Clamp(enemy.Size * 1.15f, .55f, 1.85f);
            // Subtle fracture tremble right before thawing (< 0.35s)
            float crackJitter = enemy.SlowTime < .35f ? Mathf.Sin(Time.time * 48f) * .04f : 0f;
            enemy.FrostRig.localScale = new Vector3((targetScale + crackJitter) * pop, targetScale * pop, (targetScale - crackJitter) * pop);
        }
        else if (enemy.FrostRig)
        {
            ShatterEnemyFrost(enemy);
        }

        // #03 Cohesive Base Flame rising from feet (1 cluster instead of scattered body noise)
        if (enemy.BurnTime > 0f)
        {
            if (!enemy.BurnRig)
            {
                enemy.BurnRig = Rent("burn_base_rig", CreateBurnBaseRig);
                enemy.BurnRig.SetParent(enemy.Root, false);
                enemy.BurnRig.localPosition = new Vector3(0f, .06f, 0f);
            }
            float flicker = .88f + .18f * Mathf.Sin(Time.time * 19f + enemy.Step);
            float bScale = Mathf.Clamp(enemy.Size * 1.1f, .52f, 1.75f);
            enemy.BurnRig.localScale = new Vector3(bScale * flicker, bScale * (1.22f - flicker * .18f), bScale * flicker);
            if (view) enemy.BurnRig.rotation = Quaternion.Euler(0f, view.transform.eulerAngles.y, 0f);
        }
        else if (enemy.BurnRig)
        {
            DetachEnemyBurnRig(enemy);
        }
    }

    private Transform CreateFrostClusterRig()
    {
        var root = new GameObject("Frost Crystal Cluster").transform;
        Color iceOuter = new(.52f, .88f, 1f, .86f);
        Color iceCore = new(.82f, .96f, 1f, .92f);
        (Vector3 pos, Vector3 rot, Vector3 scale, Color col)[] shards =
        {
            (new(0f, .28f, .12f), new(-12f, 0f, 0f), new(.44f, .62f, .40f), iceCore),
            (new(-.22f, .22f, .04f), new(-8f, -28f, 22f), new(.34f, .50f, .32f), iceOuter),
            (new(.22f, .22f, .04f), new(-8f, 28f, -22f), new(.34f, .50f, .32f), iceOuter)
        };
        for (int i = 0; i < shards.Length; i++)
        {
            var s = Shape($"Ice spire {i}", PrimitiveType.Sphere, shards[i].pos, shards[i].scale, shards[i].col, root);
            if (experienceCrystalMesh) s.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
            s.localRotation = Quaternion.Euler(shards[i].rot);
            s.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
        return root;
    }

    private Transform CreateBurnBaseRig()
    {
        var root = new GameObject("Burn Base Flame").transform;
        var outer = Shape("Flame Outer", PrimitiveType.Sphere, new(0f, .28f, 0f), new(.52f, .66f, .32f), new Color(1f, .42f, .10f), root);
        var inner = Shape("Flame Core", PrimitiveType.Sphere, new(0f, .22f, -.02f), new(.30f, .44f, .20f), new Color(1f, .88f, .36f), root);
        if (experienceCrystalMesh)
        {
            outer.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
            inner.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
        }
        SetShotGlow(outer, new Color(1f, .38f, .08f));
        SetShotGlow(inner, new Color(1f, .82f, .28f));
        return root;
    }

    private void ShatterEnemyFrost(Enemy enemy)
    {
        if (!enemy.FrostRig) return;
        Vector3 pos = enemy.Root ? enemy.Root.position : enemy.FrostRig.position;
        enemy.FrostRig.SetParent(null, false);
        Release("frost_cluster_rig", enemy.FrostRig);
        enemy.FrostRig = null;
        enemy.FrostAnim = 0f;

        if (!smokeTesting && !balanceTesting)
        {
            // #02 Shatter into spinning ice fragments + sparkling frost powder!
            SpawnSlamBoulders(pos + Vector3.up * .25f, .45f, 4, FrostBlue);
            if (FxReady)
            {
                FxSparkle(pos + Vector3.up * .4f, 8, FrostBlue, .65f);
                FxDust(pos, .65f, 6, new Color(.78f, .94f, 1f, .75f));
            }
        }
    }

    private void DetachEnemyBurnRig(Enemy enemy)
    {
        if (!enemy.BurnRig) return;
        enemy.BurnRig.SetParent(null, false);
        Release("burn_base_rig", enemy.BurnRig);
        enemy.BurnRig = null;
    }

    private void ReleaseEnemyVfxAttachments(Enemy enemy, bool shatteredByDeath = false)
    {
        if (enemy.FrostRig)
        {
            if (shatteredByDeath) ShatterEnemyFrost(enemy);
            else
            {
                enemy.FrostRig.SetParent(null, false);
                Release("frost_cluster_rig", enemy.FrostRig);
                enemy.FrostRig = null;
            }
        }
        if (enemy.BurnRig) DetachEnemyBurnRig(enemy);
    }

    // ---------- #01 Melee Blade Arc Trail + Peeling Sparks ----------

    private void PlayMeleeArcVfx(Vector3 center, Vector3 direction, float radius, float halfAngle, Color color, bool heavy)
    {
        if (smokeTesting || balanceTesting) return;
        Color arcCol = color;
        arcCol.a *= FxAlphaScale;
        SpawnSlash(center, direction, radius, halfAngle, arcCol, heavy ? .26f : .18f);
        if (!FxReady) return;
        int sparks = heavy ? 10 : 6;
        for (int i = 0; i < sparks; i++)
        {
            float t = (i / Mathf.Max(1f, sparks - 1f)) * 2f - 1f;
            Quaternion rot = Quaternion.Euler(0f, t * halfAngle, 0f);
            Vector3 rimDir = rot * direction;
            Vector3 tangent = new(-rimDir.z, .15f, rimDir.x);
            Vector3 rimPos = center + rimDir * (radius * .86f) + Vector3.up * .55f;
            embers.Emit(new ParticleSystem.EmitParams
            {
                position = rimPos,
                velocity = (rimDir * .65f + tangent * .85f) * Random.Range(2.2f, 4.4f),
                startLifetime = Random.Range(.22f, .40f),
                startSize = Random.Range(.14f, .25f),
                startColor = Hdr(Color.Lerp(color, Color.white, .32f), 1.25f)
            }, 1);
        }
    }

    private void ClearVfxPlus()
    {
        for (int i = 0; i < activeDashGhosts.Count; i++)
        {
            if (!activeDashGhosts[i].Root) continue;
            activeDashGhosts[i].Root.gameObject.SetActive(false);
            dashGhostPool.Push(activeDashGhosts[i]);
        }
        activeDashGhosts.Clear();
        nextDashGhostAt = 0f;

        for (int i = 0; i < activeDecals.Count; i++)
            if (activeDecals[i].Root) Release("ground_decal", activeDecals[i].Root);
        activeDecals.Clear();

        for (int i = 0; i < activeBoulders.Count; i++)
            if (activeBoulders[i].Root) Release("slam_boulder", activeBoulders[i].Root);
        activeBoulders.Clear();

        impactFrameRemaining = 0f;
        shockwaveWarpRemaining = 0f;
        if (view && view.TryGetComponent<CrystalBloom>(out var bloom))
        {
            bloom.LowHealthEffect = 0f;
            bloom.ImpactStrength = 0f;
            bloom.ShockwaveWarp = Vector4.zero;
        }
    }
}
