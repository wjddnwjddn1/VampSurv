using System.Collections.Generic;
using UnityEngine;

// Procedural anti-aliased SDF vector icon badges for heroes, gear, exclusive skills,
// and Soulstone rarity mastery cards. All runtime textures register with Owned().
public sealed partial class CrystalSurvivor
{
    private enum IconGlyph
    {
        Bolt, Fan, Cleave, ChainZap, FireBomb, SniperCross, Mine, FrostVortex,
        RadialBurst, MedCross, ShockRings, SpearBolt, Snowflake, TwinOrbs, HexShield, Magnet,
        BoostChevrons, RiftDiamond, HeartBurst, Buckshot, Meteor, SpinBlades, StormCloud, Volcano,
        ArrowRain, Turret, BioSpores, OrbitSpheres, WhipLash, Pickaxe,
        EchoMulticast, SplitPrism, ExpandArea, HasteCoil, PowerCore, CritScope, Battery, FlameDot,
        BleedingFang, ArmorPlate, WingBoot, MedalStar
    }

    private readonly Dictionary<int, Texture2D> glyphIconCache = new();
    private static readonly Vector2[] BuckshotPoints =
        { new(-.30f, .28f), new(0f, .42f), new(.30f, .28f), new(-.16f, -.05f), new(.16f, -.05f), new(0f, -.36f) };

    private Texture2D GetHeroGlyphIcon(int heroIdx)
    {
        int key = 100 + heroIdx;
        if (glyphIconCache.TryGetValue(key, out Texture2D cached) && cached) return cached;
        IconGlyph glyph = heroIdx switch
        {
            0 => IconGlyph.Bolt,
            1 => IconGlyph.Fan,
            2 => IconGlyph.Cleave,
            3 => IconGlyph.ChainZap,
            4 => IconGlyph.FireBomb,
            5 => IconGlyph.SniperCross,
            6 => IconGlyph.Mine,
            7 => IconGlyph.FrostVortex,
            8 => IconGlyph.Pickaxe,
            9 => IconGlyph.Turret,
            10 => IconGlyph.WhipLash,
            11 => IconGlyph.OrbitSpheres,
            12 => IconGlyph.HexShield,
            13 => IconGlyph.FireBomb,
            _ => IconGlyph.HexShield
        };
        Color c = Roster[Mathf.Clamp(heroIdx, 0, Roster.Length - 1)].Color;
        return BuildGlyphBadge(key, glyph, c, Color.Lerp(c, Color.white, .55f));
    }

    private Texture2D GetGearGlyphIcon(int gearIdx)
    {
        int key = 200 + gearIdx;
        if (glyphIconCache.TryGetValue(key, out Texture2D cached) && cached) return cached;
        (IconGlyph glyph, Color c) = gearIdx switch
        {
            0 => (IconGlyph.Bolt, Muted),
            1 => (IconGlyph.ArmorPlate, new Color(.42f, .88f, .64f)),
            2 => (IconGlyph.Magnet, new Color(.42f, .82f, 1f)),
            3 => (IconGlyph.WingBoot, Mint),
            4 => (IconGlyph.HasteCoil, Gold),
            5 => (IconGlyph.RiftDiamond, new Color(.84f, .56f, 1f)),
            _ => (IconGlyph.MedalStar, Gold)
        };
        return BuildGlyphBadge(key, glyph, c, Color.Lerp(c, Color.white, .5f));
    }

    private Texture2D GetSkillGlyphIcon(int skillIdx)
    {
        int key = 300 + skillIdx;
        if (glyphIconCache.TryGetValue(key, out Texture2D cached) && cached) return cached;
        Color primary = SkillAccentColor(skillIdx);
        IconGlyph glyph = (SkillId)skillIdx switch
        {
            SkillId.CrystalVolley => IconGlyph.RadialBurst,
            SkillId.RepairKit => IconGlyph.MedCross,
            SkillId.ShockRing => IconGlyph.ShockRings,
            SkillId.SparkLance => IconGlyph.SpearBolt,
            SkillId.FrostCloud => IconGlyph.Snowflake,
            SkillId.TwinEmber => IconGlyph.TwinOrbs,
            SkillId.GuardField => IconGlyph.HexShield,
            SkillId.MagnetPulse => IconGlyph.Magnet,
            SkillId.MineDrop => IconGlyph.Mine,
            SkillId.Overdrive => IconGlyph.BoostChevrons,
            SkillId.RiftBurst => IconGlyph.RiftDiamond,
            SkillId.LastStand => IconGlyph.HeartBurst,
            SkillId.SpinningPicks => IconGlyph.Pickaxe,
            SkillId.CrystalStorm => IconGlyph.StormCloud,
            SkillId.LavaTrail => IconGlyph.FlameDot,
            SkillId.GravityCrystal => IconGlyph.FrostVortex,
            SkillId.ScatterVolley => IconGlyph.Buckshot,
            SkillId.ArcaneMeteor => IconGlyph.Meteor,
            SkillId.WhirlwindBlade => IconGlyph.SpinBlades,
            SkillId.ThunderStorm => IconGlyph.StormCloud,
            SkillId.MagmaEruption => IconGlyph.Volcano,
            SkillId.CrystalArrowRain => IconGlyph.ArrowRain,
            SkillId.AutoTurret => IconGlyph.Turret,
            SkillId.VoidBlizzard => IconGlyph.FrostVortex,
            _ => IconGlyph.BioSpores
        };
        return BuildGlyphBadge(key, glyph, primary, Color.Lerp(primary, Color.white, .6f));
    }

    private Texture2D GetSoulstoneCardIcon(int specIndex, SoulstoneRarity rarity)
    {
        int key = 700 + specIndex * 10 + (int)rarity;
        if (glyphIconCache.TryGetValue(key, out Texture2D cached) && cached) return cached;
        Color rc = SoulstoneRarityColor(rarity);
        (IconGlyph glyph, Color c) = (SoulstoneMod)specIndex switch
        {
            SoulstoneMod.Multicast => (IconGlyph.EchoMulticast, rc),
            SoulstoneMod.BonusProjectile => (IconGlyph.SplitPrism, rc),
            SoulstoneMod.AreaSize => (IconGlyph.ExpandArea, rc),
            SoulstoneMod.CastHaste => (IconGlyph.HasteCoil, rc),
            SoulstoneMod.CritMastery => (IconGlyph.CritScope, rc),
            SoulstoneMod.DurationBoost => (IconGlyph.Battery, rc),
            SoulstoneMod.BurnImbue => (IconGlyph.FlameDot, new Color(1f, .46f, .18f)),
            SoulstoneMod.ShockImbue => (IconGlyph.ChainZap, new Color(.42f, .86f, 1f)),
            SoulstoneMod.BleedImbue => (IconGlyph.BleedingFang, new Color(1f, .32f, .42f)),
            SoulstoneMod.Fortress => (IconGlyph.ArmorPlate, rc),
            SoulstoneMod.ProjectileSynergy => (IconGlyph.Buckshot, rc),
            SoulstoneMod.BlastSynergy => (IconGlyph.Volcano, rc),
            SoulstoneMod.MeleeSynergy => (IconGlyph.Cleave, rc),
            SoulstoneMod.ElementalSynergy => (IconGlyph.StormCloud, rc),
            SoulstoneMod.DashVolt => (IconGlyph.ChainZap, new Color(.42f, .86f, 1f)),
            SoulstoneMod.DashReload => (IconGlyph.BoostChevrons, rc),
            _ => (IconGlyph.ShockRings, rc)
        };
        return BuildGlyphBadge(key, glyph, c, Color.Lerp(c, Color.white, .62f));
    }

    private Texture2D GetCoreRelicIcon(int coreIndex)
    {
        int key = 1200 + coreIndex;
        if (glyphIconCache.TryGetValue(key, out Texture2D cached) && cached) return cached;
        (IconGlyph glyph, Color c) = (CoreRelic)coreIndex switch
        {
            CoreRelic.RicochetPrism => (IconGlyph.SplitPrism, new Color(.45f, .92f, 1f)),
            CoreRelic.SiegeOverclock => (IconGlyph.HasteCoil, new Color(.42f, .96f, .78f)),
            CoreRelic.ElementalDetonator => (IconGlyph.Volcano, new Color(1f, .52f, .24f)),
            CoreRelic.BloodstoneFury => (IconGlyph.HeartBurst, new Color(1f, .36f, .46f)),
            CoreRelic.SingularityCore => (IconGlyph.FrostVortex, new Color(.84f, .52f, 1f)),
            _ => (IconGlyph.RiftDiamond, Gold)
        };
        return BuildGlyphBadge(key, glyph, c, Color.Lerp(c, Color.white, .68f));
    }

    private Texture2D BuildGlyphBadge(int cacheKey, IconGlyph glyph, Color primary, Color coreColor, int size = 64)
    {
        if (glyphIconCache.TryGetValue(cacheKey, out Texture2D cached) && cached) return cached;
        var tex = Owned(new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = $"Glyph {cacheKey}",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave
        });
        var pixels = new Color[size * size];
        Color bgOuter = new(.045f, .068f, .115f, 1f);
        Color bgInner = Color.Lerp(bgOuter, primary, .24f);
        bgInner.a = 1f;

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float nx = (x + .5f) / size * 2f - 1f;
            float ny = (y + .5f) / size * 2f - 1f;
            float boxDist = Mathf.Max(Mathf.Abs(nx), Mathf.Abs(ny));
            if (boxDist > .97f)
            {
                pixels[y * size + x] = Color.clear;
                continue;
            }
            float radial = Mathf.Clamp01(Mathf.Sqrt(nx * nx + ny * ny));
            Color col = Color.Lerp(bgInner, bgOuter, radial * .92f);
            if (ny > .1f) col = Color.Lerp(col, Color.white, (ny - .1f) * .08f);

            if (boxDist > .86f)
            {
                float rim = Mathf.InverseLerp(.86f, .96f, boxDist);
                Color borderCol = Color.Lerp(primary * .85f, coreColor, ny * .35f + .35f);
                borderCol.a = 1f;
                col = Color.Lerp(col, borderCol, 1f - Mathf.Abs(rim - .5f) * 1.4f);
            }

            float sd = SampleGlyphDistance(glyph, nx, ny);
            float glow = Mathf.Clamp01(1f - Mathf.Max(0f, sd) / .24f);
            col = Color.Lerp(col, primary, glow * glow * .46f);

            float fill = Mathf.Clamp01(.5f - sd * (size * .42f));
            if (fill > 0f)
            {
                float coreMix = Mathf.Clamp01(-sd * 7.5f);
                Color symbolCol = Color.Lerp(primary, coreColor, .45f + coreMix * .55f);
                symbolCol.a = 1f;
                col = Color.Lerp(col, symbolCol, fill);
            }
            col.a = 1f;
            pixels[y * size + x] = col;
        }
        tex.SetPixels(pixels);
        tex.Apply(false, true);
        glyphIconCache[cacheKey] = tex;
        return tex;
    }

    private static float SdSegment(Vector2 p, Vector2 a, Vector2 b, float r)
    {
        Vector2 pa = p - a, ba = b - a;
        float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(.0001f, Vector2.Dot(ba, ba)));
        return (pa - ba * h).magnitude - r;
    }

    private static float SdBox(Vector2 p, Vector2 b)
    {
        Vector2 d = new(Mathf.Abs(p.x) - b.x, Mathf.Abs(p.y) - b.y);
        return Vector2.Max(d, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(d.x, d.y), 0f);
    }

    private static float SdDiamond(Vector2 p, float rx, float ry)
    {
        return (Mathf.Abs(p.x) / rx + Mathf.Abs(p.y) / ry - 1f) * Mathf.Min(rx, ry) * .7f;
    }

    private static float SampleGlyphDistance(IconGlyph glyph, float x, float y)
    {
        Vector2 p = new(x, y);
        float d = 10f;
        switch (glyph)
        {
            case IconGlyph.Bolt:
                d = Mathf.Min(SdSegment(p, new(-.38f, -.32f), new(.36f, .38f), .11f),
                    SdDiamond(p - new Vector2(.28f, .30f), .22f, .22f));
                break;
            case IconGlyph.Fan:
                for (int i = -1; i <= 1; i++)
                {
                    float ang = (90f + i * 28f) * Mathf.Deg2Rad;
                    Vector2 dir = new(Mathf.Cos(ang), Mathf.Sin(ang));
                    d = Mathf.Min(d, SdSegment(p, dir * -.25f, dir * .52f, .085f));
                }
                break;
            case IconGlyph.Cleave:
                d = Mathf.Abs(p.magnitude - .46f) - .11f;
                if (p.x + p.y < -.08f) d = 10f;
                d = Mathf.Min(d, SdSegment(p, new(-.42f, -.42f), new(.22f, .22f), .08f));
                break;
            case IconGlyph.WhipLash:
                d = Mathf.Min(SdSegment(p, new(-.44f, -.36f), new(.12f, .36f), .08f),
                    SdSegment(p, new(.12f, .36f), new(.46f, -.08f), .07f));
                break;
            case IconGlyph.Pickaxe:
                d = SdSegment(p, new(-.38f, -.40f), new(.28f, .28f), .075f);
                d = Mathf.Min(d, SdSegment(p, new(-.06f, .44f), new(.44f, -.06f), .085f));
                break;
            case IconGlyph.ChainZap:
            case IconGlyph.SpearBolt:
                d = Mathf.Min(
                    SdSegment(p, new(.18f, .56f), new(-.18f, .06f), .085f),
                    Mathf.Min(
                        SdSegment(p, new(-.18f, .06f), new(.18f, -.04f), .085f),
                        SdSegment(p, new(.18f, -.04f), new(-.20f, -.56f), .085f)));
                break;
            case IconGlyph.FireBomb:
            case IconGlyph.FlameDot:
                d = (p - new Vector2(0f, -.10f)).magnitude - .34f;
                d = Mathf.Min(d, SdDiamond(p - new Vector2(0f, .22f), .24f, .36f));
                break;
            case IconGlyph.SniperCross:
            case IconGlyph.CritScope:
                d = Mathf.Abs(p.magnitude - .42f) - .065f;
                d = Mathf.Min(d, SdSegment(p, new(-.58f, 0f), new(.58f, 0f), .05f));
                d = Mathf.Min(d, SdSegment(p, new(0f, -.58f), new(0f, .58f), .05f));
                break;
            case IconGlyph.Mine:
                d = p.magnitude - .30f;
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * .25f;
                    Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
                    d = Mathf.Min(d, SdSegment(p, dir * -.48f, dir * .48f, .065f));
                }
                break;
            case IconGlyph.FrostVortex:
            case IconGlyph.Snowflake:
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.PI / 3f;
                    Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
                    d = Mathf.Min(d, SdSegment(p, dir * -.54f, dir * .54f, .065f));
                }
                d = Mathf.Min(d, Mathf.Abs(p.magnitude - .30f) - .05f);
                break;
            case IconGlyph.RadialBurst:
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.PI / 3f;
                    Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
                    d = Mathf.Min(d, SdSegment(p, dir * .16f, dir * .56f, .075f));
                }
                d = Mathf.Min(d, p.magnitude - .14f);
                break;
            case IconGlyph.MedCross:
                d = Mathf.Min(SdBox(p, new(.15f, .48f)), SdBox(p, new(.48f, .15f)));
                break;
            case IconGlyph.ShockRings:
            case IconGlyph.ExpandArea:
                d = Mathf.Min(Mathf.Abs(p.magnitude - .26f) - .055f, Mathf.Abs(p.magnitude - .52f) - .055f);
                d = Mathf.Min(d, p.magnitude - .10f);
                break;
            case IconGlyph.TwinOrbs:
                d = Mathf.Min((p - new Vector2(-.24f, -.08f)).magnitude - .23f,
                    (p - new Vector2(.24f, .12f)).magnitude - .23f);
                break;
            case IconGlyph.HexShield:
            case IconGlyph.ArmorPlate:
                d = SdBox(new Vector2(p.x, p.y - .06f), new(.36f, .34f)) - .06f;
                d = Mathf.Min(d, SdDiamond(p - new Vector2(0f, -.16f), .38f, .38f));
                break;
            case IconGlyph.Magnet:
                d = Mathf.Abs((p - new Vector2(0f, .05f)).magnitude - .36f) - .09f;
                if (p.y > .12f) d = Mathf.Min(SdBox(p - new Vector2(-.36f, .24f), new(.09f, .18f)),
                    SdBox(p - new Vector2(.36f, .24f), new(.09f, .18f)));
                break;
            case IconGlyph.BoostChevrons:
            case IconGlyph.HasteCoil:
                for (int i = -1; i <= 1; i += 2)
                {
                    float oy = i * .16f;
                    d = Mathf.Min(d, SdSegment(p, new(-.36f, oy - .18f), new(0f, oy + .16f), .075f));
                    d = Mathf.Min(d, SdSegment(p, new(.36f, oy - .18f), new(0f, oy + .16f), .075f));
                }
                break;
            case IconGlyph.RiftDiamond:
            case IconGlyph.PowerCore:
                d = Mathf.Min(SdDiamond(p, .44f, .56f), Mathf.Abs(SdDiamond(p, .60f, .60f)) - .045f);
                break;
            case IconGlyph.HeartBurst:
                d = Mathf.Min((p - new Vector2(-.18f, .14f)).magnitude - .24f,
                    (p - new Vector2(.18f, .14f)).magnitude - .24f);
                d = Mathf.Min(d, SdDiamond(p - new Vector2(0f, -.08f), .38f, .42f));
                break;
            case IconGlyph.Buckshot:
                foreach (Vector2 pt in BuckshotPoints) d = Mathf.Min(d, (p - pt).magnitude - .11f);
                break;
            case IconGlyph.Meteor:
                d = (p - new Vector2(-.16f, -.16f)).magnitude - .26f;
                d = Mathf.Min(d, SdSegment(p, new(-.10f, -.10f), new(.46f, .46f), .11f));
                d = Mathf.Min(d, SdSegment(p, new(-.28f, .06f), new(.26f, .52f), .06f));
                break;
            case IconGlyph.SpinBlades:
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.PI * .5f + .4f;
                    Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
                    Vector2 perp = new(-dir.y, dir.x);
                    d = Mathf.Min(d, SdSegment(p, dir * .12f, dir * .48f + perp * .18f, .08f));
                }
                break;
            case IconGlyph.StormCloud:
                d = SdBox(p - new Vector2(0f, .26f), new(.38f, .12f)) - .08f;
                d = Mathf.Min(d, SdSegment(p, new(-.20f, .10f), new(-.30f, -.44f), .065f));
                d = Mathf.Min(d, SdSegment(p, new(.04f, .10f), new(-.06f, -.52f), .075f));
                d = Mathf.Min(d, SdSegment(p, new(.28f, .10f), new(.18f, -.44f), .065f));
                break;
            case IconGlyph.Volcano:
                d = Mathf.Min(SdSegment(p, new(-.46f, -.46f), new(-.14f, .08f), .10f),
                    SdSegment(p, new(.46f, -.46f), new(.14f, .08f), .10f));
                d = Mathf.Min(d, SdSegment(p, new(-.46f, -.46f), new(.46f, -.46f), .09f));
                d = Mathf.Min(d, (p - new Vector2(0f, .34f)).magnitude - .16f);
                d = Mathf.Min(d, (p - new Vector2(-.26f, .42f)).magnitude - .10f);
                d = Mathf.Min(d, (p - new Vector2(.26f, .42f)).magnitude - .10f);
                break;
            case IconGlyph.ArrowRain:
                for (int i = -1; i <= 1; i++)
                {
                    Vector2 off = new(i * .26f, i == 0 ? -.08f : .08f);
                    d = Mathf.Min(d, SdSegment(p - off, new(.12f, .38f), new(-.12f, -.38f), .065f));
                }
                break;
            case IconGlyph.Turret:
                d = SdBox(p - new Vector2(0f, -.36f), new(.40f, .10f));
                d = Mathf.Min(d, SdBox(p - new Vector2(0f, -.12f), new(.12f, .18f)));
                d = Mathf.Min(d, SdBox(p - new Vector2(-.06f, .16f), new(.24f, .16f)) - .04f);
                d = Mathf.Min(d, SdSegment(p, new(.10f, .18f), new(.50f, .18f), .075f));
                break;
            case IconGlyph.BioSpores:
                d = Mathf.Min((p - new Vector2(0f, .24f)).magnitude - .20f,
                    Mathf.Min((p - new Vector2(-.26f, -.18f)).magnitude - .20f,
                        (p - new Vector2(.26f, -.18f)).magnitude - .20f));
                break;
            case IconGlyph.OrbitSpheres:
                d = Mathf.Abs(p.magnitude - .38f) - .04f;
                for (int i = 0; i < 3; i++)
                {
                    float a = i * Mathf.PI * 2f / 3f + .5f;
                    d = Mathf.Min(d, (p - new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * .38f).magnitude - .13f);
                }
                break;
            case IconGlyph.EchoMulticast:
                d = Mathf.Min(Mathf.Abs(SdDiamond(p - new Vector2(-.16f, -.10f), .32f, .40f)) - .055f,
                    SdDiamond(p - new Vector2(.14f, .10f), .32f, .40f));
                break;
            case IconGlyph.SplitPrism:
                d = SdSegment(p, new(0f, -.48f), new(0f, -.05f), .08f);
                d = Mathf.Min(d, SdSegment(p, new(0f, -.05f), new(-.42f, .44f), .075f));
                d = Mathf.Min(d, SdSegment(p, new(0f, -.05f), new(0f, .50f), .075f));
                d = Mathf.Min(d, SdSegment(p, new(0f, -.05f), new(.42f, .44f), .075f));
                break;
            case IconGlyph.Battery:
                d = SdBox(p - new Vector2(0f, -.04f), new(.28f, .42f)) - .04f;
                d = Mathf.Min(d, SdBox(p - new Vector2(0f, .46f), new(.14f, .07f)));
                break;
            case IconGlyph.BleedingFang:
                d = Mathf.Min(SdSegment(p, new(-.26f, .42f), new(-.14f, -.36f), .10f),
                    SdSegment(p, new(.26f, .42f), new(.14f, -.36f), .10f));
                d = Mathf.Min(d, (p - new Vector2(0f, -.46f)).magnitude - .09f);
                break;
            case IconGlyph.WingBoot:
                d = SdBox(p - new Vector2(-.10f, -.08f), new(.14f, .32f));
                d = Mathf.Min(d, SdBox(p - new Vector2(.06f, -.34f), new(.30f, .11f)));
                d = Mathf.Min(d, SdSegment(p, new(-.20f, .12f), new(-.50f, .34f), .07f));
                break;
            default:
                for (int i = 0; i < 5; i++)
                {
                    float a = i * Mathf.PI * .4f + Mathf.PI * .5f;
                    d = Mathf.Min(d, SdSegment(p, Vector2.zero, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * .52f, .09f));
                }
                break;
        }
        return d;
    }
}
