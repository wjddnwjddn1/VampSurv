using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

// Soulstone Survivors-style 6-slot active skill bar, 13 class archetypes with unlockable
// signature active skills, unlimited rarity-tiered mastery/synergy cards (Multicast,
// Bonus Projectiles, Area, Cast Haste, DoT imbues), Tripo 3D summons/bosses/props, and
// visual polish from docs/ANTIGRAVITY_ASSET_PROPOSAL.md.
public sealed partial class CrystalSurvivor
{
    [SerializeField] private Texture2D menuLogo;
    [SerializeField] private GameObject rammerModel, sentinelModel, turretModel, mineChargeModel, whirlwindBladeModel;
    [SerializeField] private GameObject relayTowerModel, rescueLiftModel, pumpStationModel, surveyBeaconModel;
    [SerializeField] private GameObject breakableClusterModel, floodgateValveModel, magmaBossModel, riftBossModel;

    [Flags]
    private enum SkillTag
    {
        None = 0,
        Projectile = 1 << 0,
        Area = 1 << 1,
        Melee = 1 << 2,
        Beam = 1 << 3,
        Lasting = 1 << 4,
        Physical = 1 << 5,
        Fire = 1 << 6,
        Frost = 1 << 7,
        Shock = 1 << 8,
        Arcane = 1 << 9
    }

    private enum SoulstoneRarity { Common, Rare, Epic, Legendary }

    private enum SoulstoneMod
    {
        Multicast, BonusProjectile, AreaSize, CastHaste, CritMastery, DurationBoost,
        BurnImbue, ShockImbue, BleedImbue, Fortress,
        ProjectileSynergy, BlastSynergy, MeleeSynergy, ElementalSynergy,
        DashVolt, DashReload, DashShockwave
    }

    private enum SoulZoneKind { FrostVortex, MagmaPool, ArcanePool, VenomPool, ArrowRain, Whirlwind, Turret }

    private sealed class HeroClassSpec
    {
        public readonly string Archetype, Trait;
        public readonly SkillTag PrimaryTags;
        public readonly SkillId ExclusiveSkill;

        public HeroClassSpec(string archetype, string trait, SkillTag primaryTags, SkillId exclusiveSkill)
        {
            Archetype = archetype;
            Trait = trait;
            PrimaryTags = primaryTags;
            ExclusiveSkill = exclusiveSkill;
        }
    }

    private static readonly HeroClassSpec[] HeroClassSpecs =
    {
        new("속사 총잡이", "시전 빈도 +14% · 이동 속도 +6%", SkillTag.Projectile | SkillTag.Physical, SkillId.ScatterVolley),
        new("비전 마법사", "공격 범위 +18% · 다중 시전 +12%", SkillTag.Projectile | SkillTag.Arcane, SkillId.ArcaneMeteor),
        new("중장갑 근접 전사", "근접·광역 피해 +18% · 범위 +18% · 초당 체력 +0.5", SkillTag.Melee | SkillTag.Area | SkillTag.Physical, SkillId.WhirlwindBlade),
        new("전기술사", "치명타 확률 +10% · 감전 부여 +20%", SkillTag.Beam | SkillTag.Shock, SkillId.ThunderStorm),
        new("화염 폭파술사", "화상 피해 +30% · 폭발 범위 +14%", SkillTag.Projectile | SkillTag.Area | SkillTag.Fire, SkillId.MagmaEruption),
        new("저격 궁수", "치명타 확률 +16% · 치명타 피해 +35%", SkillTag.Projectile | SkillTag.Beam | SkillTag.Physical, SkillId.CrystalArrowRain),
        new("기계·함정 공병", "설치·장판 다중 시전 +20% · 빈도 +10%", SkillTag.Lasting | SkillTag.Area | SkillTag.Fire, SkillId.AutoTurret),
        new("공허 냉기 주술사", "상태이상 적 피해 +25% · 범위 +14%", SkillTag.Beam | SkillTag.Area | SkillTag.Frost, SkillId.VoidBlizzard),
        new("광산 돌격병", "이동 속도 +9% · 공격 빈도 +12%", SkillTag.Melee | SkillTag.Area | SkillTag.Physical, SkillId.WhirlwindBlade),
        new("전류 대장장이", "다중 시전 +12% · 감전 부여 +18%", SkillTag.Beam | SkillTag.Shock | SkillTag.Lasting, SkillId.AutoTurret),
        new("사슬 사냥꾼", "치명타 확률 +12% · 침식 출혈 +22%", SkillTag.Melee | SkillTag.Physical, SkillId.VenomCloud),
        new("자연 비전사", "지속시간 +22% · 초당 체력 +0.4", SkillTag.Lasting | SkillTag.Arcane, SkillId.ArcaneMeteor),
        new("룬 수호병", "근접 피해 +16% · 공격 범위 +15%", SkillTag.Melee | SkillTag.Area | SkillTag.Physical, SkillId.WhirlwindBlade),
        new("깡총 폭죽사", "이동 속도 +10% · 폭발 범위 +12%", SkillTag.Projectile | SkillTag.Area | SkillTag.Fire, SkillId.MagmaEruption)
    };

    private const int ExclusiveSkillStartIndex = 16;
    private const string ExclusiveUnlockPrefix = "exclusive-skill-mastered-";

    private sealed class SoulZone
    {
        public Transform Root, Head;
        public Renderer GroundFx;
        public string GroundFxName;
        public SoulZoneKind Kind;
        public Vector3 Position;
        public float Radius, Age, Duration, TickTimer, TickInterval, Damage;
        public SkillTag Tags;
    }

    private struct PendingEcho
    {
        public float FireAt;
        public int WeaponIndex; // >= 0 for weapon index in weapons, -1 for skill
        public int SkillIndex;
    }

    private readonly List<SoulZone> activeSoulZones = new();
    private readonly List<PendingEcho> pendingEchoes = new();
    private readonly List<Transform> riftOrbitShards = new();
    private Light foxLanternLight;

    private float soulMulticastChance, soulAreaBonus, soulCastHaste, soulMoveBonus, soulDurationScale = 1f;
    private float soulCritChanceBonus, soulCritDamageBonus, soulArmorReduction, soulRegenBonus;
    private float soulBurnProc, soulShockProc, soulBleedProc, soulBurnAmp = 1f, soulAfflictedAmp;
    private float soulProjDamage, soulBlastDamage, soulMeleeDamage, soulElemDamage;
    private float soulProjMulticast, soulLastingMulticast;
    private int soulBonusProjectiles, soulCardsTaken, replaceSkillCursor;
    private float bleedTickClock;
    private SkillTag currentDamageTags;

    private HeroClassSpec CurrentClassSpec => HeroClassSpecs[Mathf.Clamp(selection, 0, HeroClassSpecs.Length - 1)];

    private static Font LoadInstalledUiFont(int size)
    {
        Font bundled = Resources.Load<Font>("Fonts/Pretendard-SemiBold");
        if (bundled != null) return bundled;
        string[] candidates = { "Pretendard", "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "NanumGothic", "Microsoft YaHei", "Segoe UI", "Arial" };
        string[] installed = Font.GetOSInstalledFontNames();
        var matched = new List<string>();
        foreach (string candidate in candidates)
        {
            if (Array.Exists(installed, f => string.Equals(f, candidate, StringComparison.OrdinalIgnoreCase)))
                matched.Add(candidate);
        }
        if (matched.Count == 0) matched.Add("Arial");
        return Owned(Font.CreateDynamicFontFromOSFont(matched.ToArray(), size));
    }

    private static Color SoulstoneRarityColor(SoulstoneRarity rarity) => rarity switch
    {
        SoulstoneRarity.Legendary => new Color(1f, .78f, .22f),
        SoulstoneRarity.Epic => new Color(.82f, .42f, 1f),
        SoulstoneRarity.Rare => new Color(.30f, .76f, 1f),
        _ => new Color(.74f, .80f, .88f)
    };

    private static string SoulstoneRarityLabel(SoulstoneRarity rarity) => rarity switch
    {
        SoulstoneRarity.Legendary => "★ 전설",
        SoulstoneRarity.Epic => "◆ 영웅",
        SoulstoneRarity.Rare => "▲ 희귀",
        _ => "● 일반"
    };

    private static int PackSoulstoneOffer(SoulstoneMod mod, SoulstoneRarity rarity) => (int)mod | ((int)rarity << 8);

    private static (SoulstoneMod Mod, SoulstoneRarity Rarity) UnpackSoulstoneOffer(int packed) =>
        ((SoulstoneMod)(packed & 0xFF), (SoulstoneRarity)Mathf.Clamp(packed >> 8, 0, 3));

    private static SkillTag AttackTags(Attack attack) => attack switch
    {
        Attack.Bolt => SkillTag.Projectile | SkillTag.Physical,
        Attack.Fan => SkillTag.Projectile | SkillTag.Arcane,
        Attack.Pulse => SkillTag.Melee | SkillTag.Area | SkillTag.Physical,
        Attack.Chain => SkillTag.Beam | SkillTag.Shock,
        Attack.Burst => SkillTag.Projectile | SkillTag.Area | SkillTag.Fire,
        Attack.Pierce => SkillTag.Projectile | SkillTag.Beam | SkillTag.Physical,
        Attack.Mine => SkillTag.Lasting | SkillTag.Area | SkillTag.Fire,
        Attack.Resonance => SkillTag.Beam | SkillTag.Area | SkillTag.Frost,
        Attack.Whip => SkillTag.Melee | SkillTag.Area | SkillTag.Physical,
        _ => SkillTag.Lasting | SkillTag.Area | SkillTag.Arcane
    };

    private static SkillTag SkillTagsFor(SkillId id) => id switch
    {
        SkillId.CrystalVolley or SkillId.ScatterVolley => SkillTag.Projectile | SkillTag.Physical,
        SkillId.ShockRing => SkillTag.Melee | SkillTag.Area | SkillTag.Physical,
        SkillId.SparkLance or SkillId.CrystalStorm or SkillId.ThunderStorm => SkillTag.Beam | SkillTag.Area | SkillTag.Shock,
        SkillId.FrostCloud or SkillId.VoidBlizzard => SkillTag.Area | SkillTag.Lasting | SkillTag.Frost,
        SkillId.TwinEmber or SkillId.LavaTrail or SkillId.MagmaEruption => SkillTag.Projectile | SkillTag.Area | SkillTag.Lasting | SkillTag.Fire,
        SkillId.MineDrop or SkillId.AutoTurret => SkillTag.Lasting | SkillTag.Projectile | SkillTag.Fire,
        SkillId.RiftBurst or SkillId.GravityCrystal or SkillId.ArcaneMeteor => SkillTag.Area | SkillTag.Lasting | SkillTag.Arcane,
        SkillId.SpinningPicks or SkillId.WhirlwindBlade => SkillTag.Melee | SkillTag.Lasting | SkillTag.Physical,
        SkillId.CrystalArrowRain => SkillTag.Projectile | SkillTag.Area | SkillTag.Lasting | SkillTag.Physical,
        SkillId.VenomCloud => SkillTag.Area | SkillTag.Lasting | SkillTag.Arcane,
        _ => SkillTag.Arcane
    };

    private Color SkillAccentColor(int skillIndex)
    {
        SkillTag tags = SkillTagsFor((SkillId)skillIndex);
        if ((tags & SkillTag.Fire) != 0) return new Color(1f, .46f, .20f);
        if ((tags & SkillTag.Frost) != 0) return new Color(.48f, .88f, 1f);
        if ((tags & SkillTag.Shock) != 0) return new Color(.38f, .78f, 1f);
        if ((tags & SkillTag.Arcane) != 0) return new Color(.80f, .54f, 1f);
        if ((tags & SkillTag.Melee) != 0) return new Color(.46f, .94f, .66f);
        return Mint;
    }

    private bool IsExclusiveSkillMastered(int skillIndex)
    {
        if (skillIndex < ExclusiveSkillStartIndex) return true;
        return PlayerPrefs.GetInt(ExclusiveUnlockPrefix + skillIndex, 0) == 1;
    }

    private void UnlockHeroExclusiveMastery()
    {
        // A daily expedition borrows its hero, so it never unlocks that hero's exclusive skill.
        if (dailyRun.HasValue) return;
        int skillIndex = (int)CurrentClassSpec.ExclusiveSkill;
        if (skillIndex < ExclusiveSkillStartIndex || IsExclusiveSkillMastered(skillIndex)) return;
        if (!smokeTesting && !balanceTesting && !capturingUi)
        {
            PlayerPrefs.SetInt(ExclusiveUnlockPrefix + skillIndex, 1);
            PlayerPrefs.Save();
        }
        ShowToast($"전용 스킬 마스터 해금 · {SkillCatalog[skillIndex].Name}!");
    }

    private void ResetSoulstoneRun()
    {
        soulMulticastChance = 0f;
        soulAreaBonus = 0f;
        soulCastHaste = 0f;
        soulMoveBonus = 0f;
        soulDurationScale = 1f;
        soulCritChanceBonus = 0f;
        soulCritDamageBonus = 0f;
        soulArmorReduction = 0f;
        soulRegenBonus = 0f;
        soulBurnProc = soulShockProc = soulBleedProc = 0f;
        soulBurnAmp = 1f;
        soulAfflictedAmp = 0f;
        soulProjDamage = soulBlastDamage = soulMeleeDamage = soulElemDamage = 0f;
        soulProjMulticast = soulLastingMulticast = 0f;
        soulBonusProjectiles = 0;
        soulCardsTaken = 0;
        replaceSkillCursor = 0;
        bleedTickClock = 0f;
        currentDamageTags = SkillTag.None;
        pendingEchoes.Clear();
        ClearSoulZones();

        switch (selection)
        {
            case 0:
                soulCastHaste += .14f;
                soulMoveBonus += .06f;
                break;
            case 1:
                soulAreaBonus += .18f;
                soulMulticastChance += .12f;
                break;
            case 2:
                soulMeleeDamage += .18f;
                soulAreaBonus += .18f;
                soulRegenBonus += .5f;
                break;
            case 3:
                soulCritChanceBonus += .10f;
                soulShockProc += .20f;
                break;
            case 4:
                soulBurnAmp += .30f;
                soulAreaBonus += .14f;
                break;
            case 5:
                soulCritChanceBonus += .16f;
                soulCritDamageBonus += .35f;
                break;
            case 6:
                soulLastingMulticast += .20f;
                soulCastHaste += .10f;
                break;
            case 7:
                soulAfflictedAmp += .25f;
                soulAreaBonus += .14f;
                break;
            case 8:
                soulMoveBonus += .09f;
                soulCastHaste += .12f;
                break;
            case 9:
                soulMulticastChance += .12f;
                soulShockProc += .18f;
                break;
            case 10:
                soulCritChanceBonus += .12f;
                soulBleedProc += .22f;
                break;
            case 11:
                soulDurationScale += .22f;
                soulRegenBonus += .4f;
                break;
            case 12:
                soulMeleeDamage += .16f;
                soulAreaBonus += .15f;
                break;
            case 13:
                soulMoveBonus += .10f;
                soulAreaBonus += .12f;
                break;
        }
    }

    private void ClearSoulZones()
    {
        foreach (SoulZone zone in activeSoulZones) Remove(zone.Root);
        activeSoulZones.Clear();
        pendingEchoes.Clear();
        riftOrbitShards.Clear();
        foxLanternLight = null;
    }

    private float TotalMulticastChance(SkillTag tags)
    {
        float chance = soulMulticastChance;
        if ((tags & SkillTag.Projectile) != 0) chance += soulProjMulticast;
        if ((tags & (SkillTag.Lasting | SkillTag.Area)) != 0) chance += soulLastingMulticast;
        return chance;
    }

    private float SoulstoneTagMultiplier(SkillTag tags, Enemy victim = null)
    {
        float mult = 1f;
        if ((tags & SkillTag.Projectile) != 0) mult += soulProjDamage;
        if ((tags & SkillTag.Area) != 0) mult += soulBlastDamage;
        if ((tags & (SkillTag.Melee | SkillTag.Physical)) != 0) mult += soulMeleeDamage;
        if ((tags & (SkillTag.Fire | SkillTag.Frost | SkillTag.Shock | SkillTag.Arcane)) != 0) mult += soulElemDamage;
        if (victim != null)
        {
            if (soulAfflictedAmp > 0f && (victim.SlowTime > 0f || victim.BurnTime > 0f || victim.ShockTime > 0f || victim.BleedStacks > 0))
                mult *= 1f + soulAfflictedAmp;
            if (victim.BleedStacks > 0)
                mult *= 1f + Mathf.Min(.30f, victim.BleedStacks * .03f);
        }
        return mult;
    }

    private void QueueWeaponMulticast(int weaponIdx, Attack attack)
    {
        if (smokeTesting && soulMulticastChance <= 0f && soulProjMulticast <= 0f && soulLastingMulticast <= 0f) return;
        float chance = TotalMulticastChance(AttackTags(attack));
        QueueEchoInternal(chance, weaponIdx, -1);
    }

    private void QueueSkillMulticast(int skillIdx)
    {
        SkillId id = (SkillId)skillIdx;
        if (id is SkillId.RepairKit or SkillId.GuardField or SkillId.MagnetPulse or SkillId.Overdrive or SkillId.LastStand)
            return;
        float chance = TotalMulticastChance(SkillTagsFor(id));
        QueueEchoInternal(chance, -1, skillIdx);
    }

    private void QueueEchoInternal(float chance, int weaponIdx, int skillIdx)
    {
        if (chance <= 0f) return;
        int echoes = 0;
        while (chance >= 1f && echoes < 3)
        {
            echoes++;
            chance -= 1f;
        }
        if (echoes < 3 && Random.value < chance) echoes++;
        for (int i = 1; i <= echoes; i++)
            pendingEchoes.Add(new PendingEcho { FireAt = elapsed + i * .11f, WeaponIndex = weaponIdx, SkillIndex = skillIdx });
    }

    private void UpdatePendingEchoes()
    {
        for (int i = pendingEchoes.Count - 1; i >= 0; i--)
        {
            if (phase != Phase.Playing) return;
            if (elapsed < pendingEchoes[i].FireAt) continue;
            PendingEcho echo = pendingEchoes[i];
            pendingEchoes.RemoveAt(i);
            if (echo.WeaponIndex >= 0 && echo.WeaponIndex < weapons.Count)
            {
                Weapon w = weapons[echo.WeaponIndex];
                Enemy target = Nearest(actor.position, WeaponRange(w.Attack));
                if (target != null)
                {
                    FireWeapon(w, target);
                    damageSource = null;
                    shotStyle = ShotStyle.Orb;
                    shotEvolved = false;
                    currentDamageTags = SkillTag.None;
                    if (FxReady) FxSparkle(actor.position + Vector3.up * .5f, 3, WeaponColor(w), .35f);
                }
            }
            else if (echo.SkillIndex >= 0 && echo.SkillIndex < SkillCatalog.Length)
            {
                string saved = damageSource;
                SkillTag savedTags = currentDamageTags;
                damageSource = SkillCatalog[echo.SkillIndex].Name;
                currentDamageTags = SkillTagsFor((SkillId)echo.SkillIndex);
                if (TryCastSkill((SkillId)echo.SkillIndex) && FxReady)
                    FxSparkle(actor.position + Vector3.up * .5f, 3, SkillAccentColor(echo.SkillIndex), .35f);
                damageSource = saved;
                currentDamageTags = savedTags;
            }
        }
    }

    private void ApplyBleed(Enemy enemy, int stacks = 1, float duration = 3.5f)
    {
        if (enemy == null || enemy.Health <= 0f || stacks <= 0) return;
        enemy.BleedStacks = Mathf.Min(25, enemy.BleedStacks + stacks);
        enemy.BleedTime = Mathf.Max(enemy.BleedTime, duration * soulDurationScale);
        CheckElementalReactions(enemy);
    }

    private void ApplySoulstoneOnHitProcs(Enemy enemy)
    {
        if (enemy == null || enemy.Health <= 0f) return;
        if (soulBurnProc > 0f && Random.value < soulBurnProc)
            ApplyBurn(enemy, 10f, 2.6f); // ApplyBurn applies soulBurnAmp and soulDurationScale once
        if (soulShockProc > 0f && Random.value < soulShockProc)
            ApplyShock(enemy, .45f);
        if (soulBleedProc > 0f && Random.value < soulBleedProc)
            ApplyBleed(enemy, 1);
    }

    private void UpdateBleedStatuses(float dt)
    {
        bleedTickClock += dt;
        if (bleedTickClock < .5f) return;
        float step = bleedTickClock;
        bleedTickClock = 0f;
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            Enemy e = enemies[i];
            if (e.BleedTime <= 0f || e.BleedStacks <= 0) continue;
            e.BleedTime -= step;
            float dmg = 3.4f * e.BleedStacks * (1f + soulMeleeDamage);
            if (e.BleedTime <= 0f) e.BleedStacks = 0;
            if (FxReady) FxSparkle(e.Root.position + Vector3.up * .35f, 1, new Color(1f, .28f, .38f), .3f);
            string saved = damageSource;
            damageSource = "침식 출혈";
            if (e.Health - dmg * DamageScale > 0f)
            {
                float dealt = dmg * DamageScale;
                CountDamage(dealt);
                e.Health -= dealt;
                ShowDamage(e.Root.position, dealt, false);
            }
            else Hurt(e, dmg);
            damageSource = saved;
        }
    }

    // ---------- Exclusive & Soulstone Active Skills ----------

    private bool TryCastSoulstoneSkill(SkillId id, Vector3 origin)
    {
        int rank = Mathf.Max(1, SkillRank((int)id));
        float rankPower = 1f + (rank - 1) * .25f;
        switch (id)
        {
            case SkillId.ScatterVolley:
            {
                Enemy target = Nearest(origin, 10.5f);
                if (target == null) return false;
                Vector3 dir = target.Root.position - origin;
                dir.y = 0f;
                dir = dir.sqrMagnitude > .001f ? dir.normalized : actor.forward;
                int pellets = 7 + rank + soulBonusProjectiles;
                shotStyle = ShotStyle.Blade;
                for (int i = 0; i < pellets; i++)
                {
                    float spread = (i - (pellets - 1) * .5f) * 6.8f;
                    Shoot(Quaternion.Euler(0f, spread, 0f) * dir, 16f * rankPower, color: new Color(1f, .76f, .30f));
                }
                shotStyle = ShotStyle.Orb;
                PlaySfx(bladeShotSound, .38f, .08f);
                if (FxReady) FxFlash(origin + dir * .6f + Vector3.up * .4f, Gold, 1.4f, .08f);
                return true;
            }
            case SkillId.ArcaneMeteor:
            {
                Enemy target = Nearest(origin, 13f);
                if (target == null) return false;
                Vector3 impact = target.Root.position;
                Color arcane = new(.82f, .50f, 1f);
                float radius = 3.2f;
                AreaHit(impact, radius, 54f * rankPower, arcane, showRing: !FxReady);
                PlayEffect("meteor_arcane", impact, radius * AreaScale * 1.45f, () =>
                {
                    if (FxReady) FxExplosion(impact, radius * AreaScale, arcane);
                });
                if (FxReady) FxShockwave(impact, radius * AreaScale, arcane, .35f, .32f);
                PlaySfx(boomSound, .65f, .1f);
                Shake(.16f, .14f);
                SpawnSoulZone(SoulZoneKind.ArcanePool, impact, 2.5f, 3.8f, 11f * rankPower, SkillTag.Area | SkillTag.Lasting | SkillTag.Arcane);
                return true;
            }
            case SkillId.WhirlwindBlade:
            {
                if (Nearest(origin, 5.8f) == null) return false;
                SpawnSoulZone(SoulZoneKind.Whirlwind, origin, 3.1f, 4.6f, 15f * rankPower, SkillTag.Melee | SkillTag.Area | SkillTag.Lasting | SkillTag.Physical);
                PlaySfx(whooshSound, .5f, .08f);
                return true;
            }
            case SkillId.ThunderStorm:
            {
                int count = 6 + rank + soulBonusProjectiles;
                if (CastCrystalStorm(origin, count, 30f * rankPower, SkillCatalog[(int)SkillId.ThunderStorm].Name, SkillTagsFor(SkillId.ThunderStorm)) == 0)
                    return false;
                return true;
            }
            case SkillId.MagmaEruption:
            {
                Enemy target = Nearest(origin, 11.5f);
                if (target == null) return false;
                int geysers = 2 + (rank >= 3 ? 1 : 0);
                // Each geyser bursts under a different enemy (nearest first), never on the hero,
                // one after another so the eruption reads as a chain rather than one flash.
                var picked = new HashSet<Enemy> { target };
                var spots = new List<Vector3> { target.Root.position };
                while (spots.Count < geysers)
                {
                    Enemy next = Nearest(origin, 11.5f, picked);
                    Vector3 spot = next != null ? next.Root.position
                        : target.Root.position + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(2.6f, 4f);
                    if (next != null) picked.Add(next);
                    Vector3 fromHero = spot - origin;
                    fromHero.y = 0f;
                    if (fromHero.magnitude < 2.6f) spot = origin + (fromHero.sqrMagnitude > .01f ? fromHero.normalized : Vector3.forward) * 2.6f;
                    spots.Add(spot);
                }
                float power = rankPower;
                for (int g = 0; g < spots.Count; g++)
                {
                    Vector3 pos = spots[g];
                    void Erupt()
                    {
                        if (phase != Phase.Playing) return;
                        string saved = damageSource;
                        SkillTag savedTags = currentDamageTags;
                        damageSource = SkillCatalog[(int)SkillId.MagmaEruption].Name;
                        currentDamageTags = SkillTagsFor(SkillId.MagmaEruption);
                        AreaHit(pos, 2.4f, 34f * power, Lava, showRing: !FxReady);
                        AreaBurn(pos, 2.4f, 12f * power);
                        damageSource = saved;
                        currentDamageTags = savedTags;
                        PlayEffect("explosion", pos, 3.2f * AreaScale);
                        if (FxReady)
                        {
                            FxExplosion(pos, 2.4f * AreaScale, Lava);
                            FxLavaSpout(pos);
                        }
                        StartCoroutine(LavaColumn(pos, 2.4f * AreaScale));
                        SpawnSoulZone(SoulZoneKind.MagmaPool, pos, 2.3f, 4.2f, 10f * power, SkillTag.Area | SkillTag.Lasting | SkillTag.Fire);
                        PlaySfx(boomSound, .5f, .15f);
                    }
                    if (g == 0) Erupt();
                    else CombatLater(.14f * g, Erupt);
                    else Erupt();
                }
                return true;
            }
            case SkillId.CrystalArrowRain:
            {
                Enemy target = Nearest(origin, 13f);
                if (target == null) return false;
                PlayEffect("volley", target.Root.position, 3.2f * AreaScale);
                SpawnSoulZone(SoulZoneKind.ArrowRain, target.Root.position, 3.4f, 3.6f, 14f * rankPower, SkillTag.Projectile | SkillTag.Area | SkillTag.Lasting | SkillTag.Physical);
                PlaySfx(pierceSound, .38f, .1f);
                return true;
            }
            case SkillId.AutoTurret:
            {
                if (Nearest(origin, 11f) == null) return false;
                Vector3 spot = MoveAroundProps(origin, actor.forward * 1.4f, .4f);
                SpawnSoulZone(SoulZoneKind.Turret, spot, 10.5f, 8.5f, 16f * rankPower, SkillTag.Lasting | SkillTag.Projectile | SkillTag.Fire);
                PlaySfx(mineSound, .45f, .08f);
                return true;
            }
            case SkillId.VoidBlizzard:
            {
                Enemy target = Nearest(origin, 12f);
                if (target == null) return false;
                PlayEffect("frost", target.Root.position, 3.4f * AreaScale);
                SpawnSoulZone(SoulZoneKind.FrostVortex, target.Root.position, 3.8f, 4.5f, 12f * rankPower, SkillTag.Area | SkillTag.Lasting | SkillTag.Frost);
                PlaySfx(resonanceSound, .45f, .1f);
                return true;
            }
            case SkillId.VenomCloud:
            {
                Enemy target = Nearest(origin, 10f);
                if (target == null) return false;
                PlayEffect("venom_hit", target.Root.position, 3.0f * AreaScale);
                SpawnSoulZone(SoulZoneKind.VenomPool, target.Root.position, 3.0f, 4.8f, 9f * rankPower, SkillTag.Area | SkillTag.Lasting | SkillTag.Arcane);
                PlaySfx(whooshSound, .38f, .1f);
                return true;
            }
            default:
                return false;
        }
    }

    private void SpawnSoulZone(SoulZoneKind kind, Vector3 center, float baseRadius, float baseDuration, float tickDamage, SkillTag tags)
    {
        if (kind == SoulZoneKind.Whirlwind)
        {
            for (int i = activeSoulZones.Count - 1; i >= 0; i--)
                if (activeSoulZones[i].Kind == SoulZoneKind.Whirlwind)
                {
                    Remove(activeSoulZones[i].Root);
                    activeSoulZones.RemoveAt(i);
                }
        }
        else if (kind == SoulZoneKind.Turret)
        {
            int turrets = 0;
            int oldestIdx = -1;
            for (int i = 0; i < activeSoulZones.Count; i++)
            {
                if (activeSoulZones[i].Kind != SoulZoneKind.Turret) continue;
                if (oldestIdx < 0) oldestIdx = i;
                turrets++;
            }
            if (turrets >= 3 && oldestIdx >= 0)
            {
                Remove(activeSoulZones[oldestIdx].Root);
                activeSoulZones.RemoveAt(oldestIdx);
            }
        }

        float radius = kind == SoulZoneKind.Turret ? baseRadius : baseRadius * AreaScale;
        float duration = baseDuration * soulDurationScale;
        Color color = kind switch
        {
            SoulZoneKind.FrostVortex => FrostBlue,
            SoulZoneKind.MagmaPool => Lava,
            SoulZoneKind.ArcanePool => GravityViolet,
            SoulZoneKind.VenomPool => new Color(.45f, .96f, .44f),
            SoulZoneKind.ArrowRain => Sky,
            SoulZoneKind.Whirlwind => Accent,
            _ => Gold
        };

        var root = new GameObject($"Soulstone zone {kind}").transform;
        root.position = center;
        Transform head = null;
        Renderer groundFx = null;
        string groundFxName = null;

        if (kind == SoulZoneKind.Turret)
        {
            AddBlobShadow(root, 1.3f);
            head = new GameObject("Turret head").transform;
            head.SetParent(root, false);
            if (turretModel)
                SpawnModel(turretModel, Vector3.zero, 1.18f, head, Copper, false);
            else
                Shape("Turret barrel", PrimitiveType.Cube, new(0f, .52f, .24f), new(.16f, .16f, .56f), Gold, head);
            if (FxReady) FxShockwave(center, 1.1f, Gold, .25f, .15f);
        }
        else if (kind == SoulZoneKind.Whirlwind)
        {
            Transform ring = MakeCircle(Vector3.zero, color);
            ring.SetParent(root, false);
            ring.localScale = new Vector3(radius, 1f, radius);
            head = new GameObject("Whirlwind blades").transform;
            head.SetParent(root, false);
            int blades = 4 + soulBonusProjectiles;
            for (int i = 0; i < blades; i++)
            {
                float angle = i * Mathf.PI * 2f / blades;
                Vector3 pos = new(Mathf.Cos(angle) * radius * .82f, .48f, Mathf.Sin(angle) * radius * .82f);
                if (whirlwindBladeModel)
                {
                    Transform blade = SpawnModel(whirlwindBladeModel, pos, .42f, head, color, false);
                    blade.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg + 90f, 0f);
                }
                else
                {
                    Transform blade = Shape("Whirl blade", PrimitiveType.Cube, pos, new(.82f, .07f, .20f), color, head);
                    blade.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 0f);
                }
            }
        }
        else
        {
            groundFxName = kind switch
            {
                SoulZoneKind.ArcanePool => "zone_arcane",
                SoulZoneKind.FrostVortex => "zone_frost",
                SoulZoneKind.VenomPool => "zone_venom",
                SoulZoneKind.MagmaPool => "zone_magma",
                SoulZoneKind.ArrowRain => "zone_arrow",
                _ => null
            };
            groundFx = AttachGroundEffectSheet(groundFxName, root, radius * 2.25f);
            if (!groundFx)
            {
                Transform ring = MakeCircle(Vector3.zero, color);
                ring.SetParent(root, false);
                ring.localScale = new Vector3(radius, 1f, radius);
                if (kind == SoulZoneKind.MagmaPool && LavaGlowMaterial())
                {
                    LavaGlowQuad(root, radius * 2.3f, .03f, .55f);
                    LavaGlowQuad(root, radius * 1.3f, .04f, 1f);
                }
                else
                {
                    Transform disc = Shape("Zone glow", PrimitiveType.Cylinder, new(0f, .018f, 0f), new(radius * 1.9f, .006f, radius * 1.9f), color * .42f, root);
                    disc.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            else if (kind == SoulZoneKind.MagmaPool && LavaGlowMaterial())
            {
                LavaGlowQuad(root, radius * 1.75f, .02f, .42f);
            }
        }

        activeSoulZones.Add(new SoulZone
        {
            Root = root,
            Head = head,
            GroundFx = groundFx,
            GroundFxName = groundFxName,
            Kind = kind,
            Position = center,
            Radius = radius,
            Duration = duration,
            TickInterval = kind == SoulZoneKind.Turret ? .52f : kind == SoulZoneKind.Whirlwind ? .32f : .48f,
            Damage = tickDamage,
            Tags = tags
        });
    }

    private void UpdateSoulZones(float dt)
    {
        for (int i = activeSoulZones.Count - 1; i >= 0; i--)
        {
            SoulZone zone = activeSoulZones[i];
            zone.Age += dt;
            if (zone.Age >= zone.Duration)
            {
                Remove(zone.Root);
                activeSoulZones.RemoveAt(i);
                continue;
            }

            if (zone.GroundFx)
                UpdateGroundEffectSheet(zone.GroundFx, zone.GroundFxName, zone.Age, 14f);

            if (zone.Kind == SoulZoneKind.Whirlwind && actor)
            {
                zone.Position = actor.position;
                zone.Root.position = actor.position;
                if (zone.Head) zone.Head.Rotate(0f, 520f * dt, 0f);
            }
            else if (zone.Kind == SoulZoneKind.FrostVortex)
            {
                foreach (Enemy enemy in enemies)
                {
                    Vector3 pull = zone.Position - enemy.Root.position;
                    pull.y = 0f;
                    if (pull.sqrMagnitude <= zone.Radius * zone.Radius && pull.sqrMagnitude > .12f)
                    {
                        float strength = (enemy.Kind == 2 ? 1.1f : 3.8f) * dt;
                        enemy.Root.position = MoveAroundProps(enemy.Root.position, Vector3.ClampMagnitude(pull, strength), enemy.Size * .68f);
                        enemy.SlowTime = Mathf.Max(enemy.SlowTime, 1.4f * soulDurationScale);
                    }
                }
            }

            zone.TickTimer -= dt;
            if (zone.TickTimer > 0f) continue;
            zone.TickTimer = zone.TickInterval / (zone.Kind == SoulZoneKind.Turret ? Mathf.Max(.5f, 1f + soulCastHaste + BenchmarkCastHasteBonus) : 1f);

            if (zone.Kind == SoulZoneKind.Turret)
            {
                Enemy target = Nearest(zone.Position, zone.Radius);
                if (target == null) continue;
                Vector3 dir = target.Root.position - zone.Position;
                dir.y = 0f;
                dir = dir.sqrMagnitude > .001f ? dir.normalized : Vector3.forward;
                if (zone.Head) zone.Head.rotation = Quaternion.LookRotation(dir);
                string saved = damageSource;
                damageSource = SkillCatalog[(int)SkillId.AutoTurret].Name;
                int shotsToFire = 1 + soulBonusProjectiles;
                int turretRicochets = HasCoreRelic(CoreRelic.RicochetPrism)
                    ? (CoreRelicRarity(CoreRelic.RicochetPrism) == SoulstoneRarity.Legendary ? 2 : 1) : 0;
                for (int s = 0; s < shotsToFire; s++)
                {
                    Vector3 shotDir = Quaternion.Euler(0f, (s - (shotsToFire - 1) * .5f) * 7f, 0f) * dir;
                    var shotRoot = SpawnStyledShot(ShotStyle.Crystal, zone.Position + shotDir * .4f + Vector3.up * .58f, shotDir, false, Gold);
                    shots.Add(new Projectile
                    {
                        Root = shotRoot, Direction = shotDir, Life = .78f, Hit = zone.Damage,
                        Explosive = false, Radius = 1.6f, Color = Gold, Source = damageSource, Style = ShotStyle.Crystal,
                        Tags = zone.Tags, RicochetsLeft = turretRicochets
                    });
                }
                damageSource = saved;
                PlaySfx(crystalShotSound, .22f, .08f);
                continue;
            }

            Vector2 jitter = Random.insideUnitCircle * (zone.Radius * .55f);
            Vector3 fxSpot = zone.Position + new Vector3(jitter.x, 0f, jitter.y);
            switch (zone.Kind)
            {
                case SoulZoneKind.ArcanePool:
                    PlayEffect("rift", fxSpot, 1.75f);
                    break;
                case SoulZoneKind.ArrowRain:
                    PlayEffect("volley", fxSpot, 2.0f);
                    if (FxReady) FxSparkle(zone.Position + Vector3.up * .8f, 4, Sky, zone.Radius * .65f);
                    break;
                case SoulZoneKind.MagmaPool:
                    PlayEffect("explosion", fxSpot, 1.85f);
                    if (FxReady) FxEmbers(zone.Position, 3, Lava, 2.2f);
                    break;
                case SoulZoneKind.VenomPool:
                    PlayEffect("venom_hit", fxSpot, 1.65f);
                    if (FxReady) FxDust(zone.Position, zone.Radius * .55f, 3, new Color(.45f, .95f, .44f, .75f));
                    break;
                case SoulZoneKind.FrostVortex:
                    PlayEffect("frost", fxSpot, 1.85f);
                    if (FxReady) FxSparkle(zone.Position + Vector3.up * .35f, 3, FrostBlue, zone.Radius * .6f);
                    break;
            }

            string prevSource = damageSource;
            SkillTag prevTags = currentDamageTags;
            damageSource = zone.Kind switch
            {
                SoulZoneKind.Whirlwind => SkillCatalog[(int)SkillId.WhirlwindBlade].Name,
                SoulZoneKind.ArcanePool => SkillCatalog[(int)SkillId.ArcaneMeteor].Name,
                SoulZoneKind.MagmaPool => SkillCatalog[(int)SkillId.MagmaEruption].Name,
                SoulZoneKind.ArrowRain => SkillCatalog[(int)SkillId.CrystalArrowRain].Name,
                SoulZoneKind.FrostVortex => SkillCatalog[(int)SkillId.VoidBlizzard].Name,
                _ => SkillCatalog[(int)SkillId.VenomCloud].Name
            };
            currentDamageTags = zone.Tags;
            bool struckFxPlayed = false;
            for (int e = enemies.Count - 1; e >= 0; e--)
            {
                if (e >= enemies.Count) continue;
                Enemy victim = enemies[e];
                if ((victim.Root.position - zone.Position).sqrMagnitude > zone.Radius * zone.Radius) continue;
                Vector3 hitPos = victim.Root.position;
                if (!struckFxPlayed && zone.Kind != SoulZoneKind.Whirlwind)
                {
                    struckFxPlayed = true;
                    string hitSheet = zone.Kind switch
                    {
                        SoulZoneKind.ArcanePool => "rift",
                        SoulZoneKind.FrostVortex => "frost",
                        SoulZoneKind.VenomPool => "venom_hit",
                        SoulZoneKind.MagmaPool => "explosion",
                        SoulZoneKind.ArrowRain => "volley",
                        _ => null
                    };
                    if (hitSheet != null) PlayEffect(hitSheet, hitPos, 1.45f);
                }
                if (zone.Kind == SoulZoneKind.MagmaPool) ApplyBurn(victim, 8f);
                else if (zone.Kind == SoulZoneKind.FrostVortex) victim.SlowTime = Mathf.Max(victim.SlowTime, 1.8f * soulDurationScale);
                else if (zone.Kind is SoulZoneKind.VenomPool or SoulZoneKind.Whirlwind) ApplyBleed(victim, 1);
                if (enemies.Contains(victim)) Hurt(victim, zone.Damage);
            }
            HitClusters(zone.Position, zone.Radius);
            damageSource = prevSource;
            currentDamageTags = prevTags;
        }
    }

    // ---------- Rarity Soulstone Mastery Cards (4-Tier RNG + Category Separation) ----------

    private float PlayerLuckBonus => level * .009f + passiveRanks[(int)Passive.Luck] * .038f + MetaLevel(8) * .022f;

    private SoulstoneRarity RollSoulstoneRarity(SoulstoneRarity minRarity = SoulstoneRarity.Common)
    {
        float luck = PlayerLuckBonus;
        float roll = Random.value;
        SoulstoneRarity result;
        if (roll < Mathf.Min(.18f, .025f + luck * .45f)) result = SoulstoneRarity.Legendary;
        else if (roll < Mathf.Min(.44f, .11f + luck * 1.05f)) result = SoulstoneRarity.Epic;
        else if (roll < Mathf.Min(.78f, .38f + luck * 1.55f)) result = SoulstoneRarity.Rare;
        else result = SoulstoneRarity.Common;
        return result < minRarity ? minRarity : result;
    }

    private static (string Label, Color Color) SoulstoneModCategory(SoulstoneMod mod) => mod switch
    {
        SoulstoneMod.Multicast => ("연속시전", new Color(.45f, .95f, .82f)),
        SoulstoneMod.BonusProjectile or SoulstoneMod.ProjectileSynergy => ("투사체", new Color(.42f, .92f, 1f)),
        SoulstoneMod.AreaSize or SoulstoneMod.BlastSynergy => ("광역", new Color(1f, .70f, .28f)),
        SoulstoneMod.CastHaste => ("가속", new Color(.52f, .96f, .68f)),
        SoulstoneMod.CritMastery => ("치명", new Color(1f, .52f, .72f)),
        SoulstoneMod.DurationBoost => ("지속", new Color(.58f, .84f, 1f)),
        SoulstoneMod.BurnImbue => ("화염", new Color(1f, .52f, .24f)),
        SoulstoneMod.ShockImbue => ("전격", new Color(.44f, .80f, 1f)),
        SoulstoneMod.BleedImbue => ("침식", new Color(1f, .40f, .50f)),
        SoulstoneMod.Fortress => ("생존", new Color(.56f, .92f, .62f)),
        SoulstoneMod.MeleeSynergy => ("근접", new Color(1f, .62f, .44f)),
        SoulstoneMod.ElementalSynergy => ("원소", new Color(.84f, .58f, 1f)),
        _ => ("기동·대시", new Color(.64f, .96f, .46f))
    };

    private void AddSoulstoneOffersToPool(List<(Offer Offer, float Weight)> pool)
    {
        var baseCandidates = new List<(SoulstoneMod Mod, float Weight)>
        {
            (SoulstoneMod.Multicast, .95f),
            (SoulstoneMod.BonusProjectile, .82f),
            (SoulstoneMod.AreaSize, .88f),
            (SoulstoneMod.CastHaste, .90f),
            (SoulstoneMod.CritMastery, .72f),
            (SoulstoneMod.DurationBoost, .62f),
            (SoulstoneMod.BurnImbue, .65f),
            (SoulstoneMod.ShockImbue, .65f),
            (SoulstoneMod.BleedImbue, .65f),
            (SoulstoneMod.Fortress, .58f),
            (SoulstoneMod.DashVolt, .60f),
            (SoulstoneMod.DashReload, .62f),
            (SoulstoneMod.DashShockwave, .60f)
        };
        for (int pick = 0; pick < 3 && baseCandidates.Count > 0; pick++)
        {
            int idx = Random.Range(0, baseCandidates.Count);
            var chosen = baseCandidates[idx];
            baseCandidates.RemoveAt(idx);
            pool.Add((new Offer(OfferKind.Soulstone, PackSoulstoneOffer(chosen.Mod, RollSoulstoneRarity())), chosen.Weight));
        }

        var synergies = new List<SoulstoneMod>();
        if (CountMatchingTags(SkillTag.Projectile) >= 2) synergies.Add(SoulstoneMod.ProjectileSynergy);
        if (CountMatchingTags(SkillTag.Area) >= 2) synergies.Add(SoulstoneMod.BlastSynergy);
        if (CountMatchingTags(SkillTag.Melee | SkillTag.Physical) >= 2) synergies.Add(SoulstoneMod.MeleeSynergy);
        if (CountMatchingTags(SkillTag.Fire | SkillTag.Frost | SkillTag.Shock | SkillTag.Arcane) >= 2) synergies.Add(SoulstoneMod.ElementalSynergy);
        if (synergies.Count > 0)
        {
            SoulstoneMod chosenSynergy = synergies[Random.Range(0, synergies.Count)];
            SoulstoneRarity rarity = RollSoulstoneRarity(SoulstoneRarity.Rare);
            pool.Add((new Offer(OfferKind.Soulstone, PackSoulstoneOffer(chosenSynergy, rarity)), 1.05f));
        }
    }

    private int CountMatchingTags(SkillTag mask)
    {
        int total = 0;
        foreach (Weapon w in weapons)
            if ((AttackTags(w.Attack) & mask) != 0) total++;
        for (int i = 0; i < equippedSkills.Length; i++)
            if (equippedSkills[i] >= 0 && (SkillTagsFor((SkillId)equippedSkills[i]) & mask) != 0) total++;
        for (int i = 0; i < runSkillRanks.Length; i++)
            if (runSkillRanks[i] > 0 && (SkillTagsFor((SkillId)i) & mask) != 0) total++;
        return total;
    }

    private void ApplySoulstoneOffer(int packed)
    {
        var (mod, rarity) = UnpackSoulstoneOffer(packed);
        MarkSeen(CollectionKind.Trait, (int)mod);
        int r = (int)rarity;
        soulCardsTaken++;
        switch (mod)
        {
            case SoulstoneMod.Multicast:
                soulMulticastChance += r == 3 ? .38f : r == 2 ? .26f : r == 1 ? .18f : .12f;
                break;
            case SoulstoneMod.BonusProjectile:
                soulBonusProjectiles += r >= 3 ? 3 : r == 2 ? 2 : 1;
                break;
            case SoulstoneMod.AreaSize:
                soulAreaBonus += r == 3 ? .40f : r == 2 ? .28f : r == 1 ? .20f : .14f;
                break;
            case SoulstoneMod.CastHaste:
                soulCastHaste += r == 3 ? .36f : r == 2 ? .25f : r == 1 ? .18f : .12f;
                break;
            case SoulstoneMod.CritMastery:
                soulCritChanceBonus += r == 3 ? .18f : r == 2 ? .12f : r == 1 ? .09f : .06f;
                soulCritDamageBonus += r == 3 ? .60f : r == 2 ? .40f : r == 1 ? .28f : .18f;
                break;
            case SoulstoneMod.DurationBoost:
                soulDurationScale += r == 3 ? .52f : r == 2 ? .36f : r == 1 ? .25f : .18f;
                break;
            case SoulstoneMod.BurnImbue:
                soulBurnProc += r == 3 ? .50f : r == 2 ? .36f : r == 1 ? .26f : .18f;
                soulBurnAmp += r == 3 ? .50f : r == 2 ? .35f : .20f;
                break;
            case SoulstoneMod.ShockImbue:
                soulShockProc += r == 3 ? .50f : r == 2 ? .36f : r == 1 ? .26f : .18f;
                soulElemDamage += r == 3 ? .26f : r == 2 ? .18f : .10f;
                break;
            case SoulstoneMod.BleedImbue:
                soulBleedProc += r == 3 ? .52f : r == 2 ? .38f : r == 1 ? .28f : .20f;
                soulMeleeDamage += r == 3 ? .24f : r == 2 ? .16f : .10f;
                break;
            case SoulstoneMod.Fortress:
                float hpGain = r == 3 ? 48f : r == 2 ? 32f : r == 1 ? 22f : 15f;
                maxHp += hpGain;
                hp += hpGain;
                soulArmorReduction = Mathf.Min(.50f, soulArmorReduction + (r == 3 ? .14f : r == 2 ? .10f : .06f));
                break;
            case SoulstoneMod.ProjectileSynergy:
                soulProjDamage += r == 3 ? .34f : r == 2 ? .26f : .20f;
                soulProjMulticast += r == 3 ? .26f : r == 2 ? .20f : .16f;
                break;
            case SoulstoneMod.BlastSynergy:
                soulBlastDamage += r == 3 ? .36f : r == 2 ? .28f : .22f;
                soulAreaBonus += r == 3 ? .24f : r == 2 ? .18f : .14f;
                break;
            case SoulstoneMod.MeleeSynergy:
                soulMeleeDamage += r == 3 ? .38f : r == 2 ? .30f : .24f;
                soulRegenBonus += r == 3 ? .8f : r == 2 ? .6f : .4f;
                break;
            case SoulstoneMod.ElementalSynergy:
                soulElemDamage += r == 3 ? .38f : r == 2 ? .30f : .24f;
                soulAfflictedAmp += r == 3 ? .26f : r == 2 ? .20f : .16f;
                break;
            case SoulstoneMod.DashVolt:
            case SoulstoneMod.DashReload:
            case SoulstoneMod.DashShockwave:
                ApplyDashSoulstone(mod, r);
                break;
        }
    }

    private (string Tag, string Name, string Detail, Color Color) DescribeSoulstoneOffer(int packed)
    {
        var (mod, rarity) = UnpackSoulstoneOffer(packed);
        int r = (int)rarity;
        Color col = SoulstoneRarityColor(rarity);
        string tag = SoulstoneRarityLabel(rarity);
        return mod switch
        {
            SoulstoneMod.Multicast => (tag, "공명 다중 시전", $"무기·스킬 연속 발동 확률 +{(r == 3 ? 38 : r == 2 ? 26 : r == 1 ? 18 : 12)}%", col),
            SoulstoneMod.BonusProjectile => (tag, "분광 프리즘", $"투사체·번개·칼날 수량 +{(r >= 3 ? 3 : r == 2 ? 2 : 1)}", col),
            SoulstoneMod.AreaSize => (tag, "균열 광역 팽창", $"모든 광역·장판 반경 +{(r == 3 ? 40 : r == 2 ? 28 : r == 1 ? 20 : 14)}%", col),
            SoulstoneMod.CastHaste => (tag, "가속 공진 코일", $"무기 및 스킬 시전 빈도 +{(r == 3 ? 36 : r == 2 ? 25 : r == 1 ? 18 : 12)}%", col),
            SoulstoneMod.CritMastery => (tag, "약점 정밀 조준", $"치명타 확률 +{(r == 3 ? 18 : r == 2 ? 12 : r == 1 ? 9 : 6)}% · 치명 피해 +{(r == 3 ? 60 : r == 2 ? 40 : r == 1 ? 28 : 18)}%", col),
            SoulstoneMod.DurationBoost => (tag, "축전 코어 연장", $"지속형 장판·포탑·상태이상 지속 +{(r == 3 ? 52 : r == 2 ? 36 : r == 1 ? 25 : 18)}%", col),
            SoulstoneMod.BurnImbue => (tag, "화염 도트 각인", $"타격 시 화상 확률 +{(r == 3 ? 50 : r == 2 ? 36 : r == 1 ? 26 : 18)}% · 화상 위력 +{(r == 3 ? 50 : r == 2 ? 35 : 20)}%", col),
            SoulstoneMod.ShockImbue => (tag, "뇌전 전류 각인", $"타격 시 감전 확률 +{(r == 3 ? 50 : r == 2 ? 36 : r == 1 ? 26 : 18)}% · 원소 피해 +{(r == 3 ? 26 : r == 2 ? 18 : 10)}%", col),
            SoulstoneMod.BleedImbue => (tag, "톱날 침식 출혈", $"타격 시 중첩 출혈 +{(r == 3 ? 52 : r == 2 ? 38 : r == 1 ? 28 : 20)}% · 근접 피해 +{(r == 3 ? 24 : r == 2 ? 16 : 10)}%", col),
            SoulstoneMod.Fortress => (tag, "중장갑 수호핵", $"최대 체력 +{(r == 3 ? 48 : r == 2 ? 32 : r == 1 ? 22 : 15)} · 피해 감소 +{(r == 3 ? 14 : r == 2 ? 10 : 6)}%", col),
            SoulstoneMod.ProjectileSynergy => (tag, "일제 사격 시너지", $"투사체 피해 +{(r == 3 ? 34 : r == 2 ? 26 : 20)}% · 투사체 다중 시전 +{(r == 3 ? 26 : r == 2 ? 20 : 16)}%", col),
            SoulstoneMod.BlastSynergy => (tag, "연쇄 폭발 시너지", $"광역 피해 +{(r == 3 ? 36 : r == 2 ? 28 : 22)}% · 전체 범위 +{(r == 3 ? 24 : r == 2 ? 18 : 14)}%", col),
            SoulstoneMod.MeleeSynergy => (tag, "광전사의 피 시너지", $"근접·물리 피해 +{(r == 3 ? 38 : r == 2 ? 30 : 24)}% · 초당 회복 +{(r == 3 ? "0.8" : r == 2 ? "0.6" : "0.4")}", col),
            SoulstoneMod.ElementalSynergy => (tag, "원소 과부하 시너지", $"원소 피해 +{(r == 3 ? 38 : r == 2 ? 30 : 24)}% · 상태이상 대상 피해 +{(r == 3 ? 26 : r == 2 ? 20 : 16)}%", col),
            SoulstoneMod.DashVolt => (tag, "섬광 잔상", $"대시 위치에 뇌전 잔상 방출 (감전 + 피해 +{(r == 3 ? 78 : r == 2 ? 54 : r == 1 ? 38 : 26)})", col),
            SoulstoneMod.DashReload => (tag, "전술 재장전", $"대시 시 스킬 쿨타임 -{(r == 3 ? "3.6" : r == 2 ? "2.6" : r == 1 ? "1.8" : "1.2")}초 · 치명·가속 상승", col),
            _ => (tag, "충격 돌파", $"대시 착지 지점에 물리 충격파 폭발 (피해 +{(r == 3 ? 92 : r == 2 ? 64 : r == 1 ? 46 : 32)})", col)
        };
    }

    // ---------- Unified 6-Slot Bottom-Center Active Action Bar (Weapons + Skills) ----------

    private struct ActiveSlotEntry
    {
        public bool IsWeapon;
        public int Index, Rank;
        public bool Evolved;
        public float Remain, Cooldown;
        public string IconId, Name;
        public Color Accent;
    }

    private readonly List<ActiveSlotEntry> activeBarCache = new(6);

    private void CollectActiveSkillSlots()
    {
        activeBarCache.Clear();
        for (int i = 0; i < weapons.Count && activeBarCache.Count < MaxActiveSlots; i++)
        {
            Weapon w = weapons[i];
            float cd = WeaponInterval(w);
            float rem = w.Primary ? Mathf.Max(0f, weaponTimer) : Mathf.Max(0f, w.Timer);
            string wName = w.Evolved ? Evolutions[(int)w.Attack].Name : WeaponName(w.Attack);
            activeBarCache.Add(new ActiveSlotEntry
            {
                IsWeapon = true,
                Index = (int)w.Attack,
                Rank = w.Level,
                Evolved = w.Evolved,
                Remain = cd >= .55f ? rem : 0f,
                Cooldown = cd,
                IconId = w.Evolved ? EvolvedIconId(w.Attack) : WeaponIconId(w.Attack),
                Name = wName,
                Accent = w.Evolved ? new Color(1f, .52f, .82f) : WeaponColor(w)
            });
        }
        for (int i = 0; i < equippedSkills.Length && activeBarCache.Count < MaxActiveSlots; i++)
        {
            int idx = equippedSkills[i];
            if (idx < 0) continue;
            activeBarCache.Add(new ActiveSlotEntry
            {
                IsWeapon = false,
                Index = idx,
                Rank = equippedSkillRanks[i],
                Remain = Mathf.Max(0f, skillReadyAt[i] - elapsed),
                Cooldown = EquippedSkillCooldown(i),
                IconId = SkillIconId(idx),
                Name = SkillCatalog[idx].Name,
                Accent = SkillAccentColor(idx)
            });
        }
        for (int i = 0; i < runSkillRanks.Length && activeBarCache.Count < MaxActiveSlots; i++)
        {
            if (runSkillRanks[i] == 0) continue;
            activeBarCache.Add(new ActiveSlotEntry
            {
                IsWeapon = false,
                Index = i,
                Rank = runSkillRanks[i],
                Remain = Mathf.Max(0f, runSkillReadyAt[i] - elapsed),
                Cooldown = RunSkillCooldown(i),
                IconId = SkillIconId(i),
                Name = SkillCatalog[i].Name,
                Accent = SkillAccentColor(i)
            });
        }
    }

    private void DrawSoulstoneActionBar()
    {
        CollectActiveSkillSlots();
        const int totalSlots = MaxActiveSlots;
        const float slotSize = 54f, gap = 8f;
        float barWidth = totalSlots * slotSize + (totalSlots - 1) * gap + 24f;
        float startX = (1280f - barWidth) * .5f;
        float barY = guiSafeBounds.yMax - 88f;

        Card(new Rect(startX, barY, barWidth, 78f), new Color(.06f, .09f, .15f, .94f), 16f);

        for (int s = 0; s < totalSlots; s++)
        {
            Rect box = new(startX + 12f + s * (slotSize + gap), barY + 6f, slotSize, slotSize);
            if (s >= activeBarCache.Count)
            {
                RoundFill(box, new Color(1f, 1f, 1f, .06f), 10f);
                Label(new Rect(box.x + 5f, box.y + 3f, 18f, 16f), $"{s + 1}", 10, new Color(1f, 1f, 1f, .28f), true);
                Label(new Rect(box.x, box.yMax + 2f, slotSize, 14f), "액티브", 9, new Color(1f, 1f, 1f, .28f), false, TextAnchor.MiddleCenter);
                continue;
            }

            ActiveSlotEntry entry = activeBarCache[s];
            RoundFill(new Rect(box.x - 1.5f, box.y - 1.5f, box.width + 3f, box.height + 3f), Fade(entry.Accent, .88f), 11f);
            RoundFill(box, new Color(.07f, .11f, .18f, .98f), 10f);

            Rect iconRect = new(box.x + 3f, box.y + 3f, box.width - 6f, box.height - 6f);
            if (!DrawIcon(entry.IconId, iconRect, 1f) && !entry.IsWeapon)
            {
                Texture2D glyph = GetSkillGlyphIcon(entry.Index);
                if (glyph) GUI.DrawTexture(iconRect, glyph, ScaleMode.ScaleToFit, true);
            }

            if (entry.Remain > .02f)
            {
                float ratio = Mathf.Clamp01(entry.Remain / Mathf.Max(.05f, entry.Cooldown));
                float curtainH = box.height * ratio;
                RoundFill(new Rect(box.x, box.yMax - curtainH, box.width, curtainH), new Color(0f, 0f, 0f, .66f), 6f);
                if (!entry.IsWeapon)
                    Label(box, entry.Remain >= 10f ? $"{Mathf.CeilToInt(entry.Remain)}" : $"{entry.Remain:0.0}", 14, Text, true, TextAnchor.MiddleCenter);
            }

            Label(new Rect(box.x + 4f, box.y + 2f, 16f, 14f), $"{s + 1}", 10, Mint, true);
            string rankTag = entry.Evolved ? "★" : $"L{entry.Rank}";
            Color rankCol = entry.Evolved ? new Color(1f, .60f, .86f) : Gold;
            RoundFill(new Rect(box.xMax - 22f, box.yMax - 15f, 20f, 13f), new Color(0f, 0f, 0f, .78f), 4f);
            Label(new Rect(box.xMax - 22f, box.yMax - 15f, 20f, 13f), rankTag, 9, rankCol, true, TextAnchor.MiddleCenter);

            string shortName = entry.Name.Replace(" ", "");
            if (shortName.Length > 5) shortName = shortName.Substring(0, 5);
            Label(new Rect(box.x - 2f, box.yMax + 2f, slotSize + 4f, 14f), shortName, 9, Fade(Text, .90f), false, TextAnchor.MiddleCenter);
        }

        float peakMulticast = soulMulticastChance + Mathf.Max(soulProjMulticast, soulLastingMulticast);
        if (peakMulticast > .001f || soulBonusProjectiles > 0 || soulAreaBonus > .001f || soulCastHaste > .001f || OwnedPassives > 0)
        {
            string statLine = $"다중 {Mathf.RoundToInt(peakMulticast * 100f)}%  ·  발사체 +{soulBonusProjectiles}  ·  범위 +{Mathf.RoundToInt((AreaScale - 1f) * 100f)}%  ·  빈도 +{Mathf.RoundToInt((SpeedScale - 1f) * 100f)}%  ·  패시브 {soulCardsTaken + OwnedPassives}";
            Rect pill = new((1280f - 448f) * .5f, barY - 22f, 448f, 19f);
            RoundFill(pill, new Color(.05f, .08f, .14f, .84f), 9f);
            Label(pill, statLine, 10, Mint, true, TextAnchor.MiddleCenter);
        }
    }

    // ---------- Proposal 1, 2, 3 & 3-Boss System ----------

    private GameObject SelectBossPrefab(out int bossVariant, out string bossTitle)
    {
        if (endlessMode)
        {
            bool isFinalBoss = !survivalWon && bossesDefeated == SurvivalBossCount - 1;
            bool isFinalOrRift = isFinalBoss || (bossesDefeated % 3 == 2);
            if (isFinalOrRift && riftBossModel)
            {
                bossVariant = 2;
                bossTitle = isFinalBoss ? "최종 보스 · 균열 집정관" : "균열 집정관";
                return riftBossModel;
            }
            if (bossesDefeated % 3 == 1 && magmaBossModel)
            {
                bossVariant = 1;
                bossTitle = "용암 거신";
                return magmaBossModel;
            }
        }
        else
        {
            if (chapter == RiftChapter && bossesDefeated >= 1 && riftBossModel)
            {
                bossVariant = 2;
                bossTitle = "심연의 균열 집정관";
                return riftBossModel;
            }
            if ((chapter == 2 || chapter == 3) && magmaBossModel)
            {
                bossVariant = 1;
                bossTitle = "용암 거신";
                return magmaBossModel;
            }
        }
        bossVariant = 0;
        bossTitle = "수정 골렘";
        return enemyModels[2];
    }

    private Color VariantShardColor(Enemy enemy)
    {
        if (enemy.Kind == 2)
        {
            return enemy.BossVariant == 2 ? new Color(.78f, .46f, 1f)
                : enemy.BossVariant == 1 ? new Color(1f, .46f, .18f) : Gold;
        }
        string v = enemy.VariantName;
        if (string.IsNullOrEmpty(v)) return enemy.Kind == 1 ? new Color(.63f, .40f, .94f) : new Color(.92f, .43f, .44f);
        if (v.Contains("ice")) return new Color(.52f, .90f, 1f);
        if (v.Contains("amber")) return new Color(1f, .76f, .24f);
        if (v.Contains("jade") || v.Contains("mushroom")) return new Color(.36f, .92f, .58f);
        if (v.Contains("wisp-red")) return new Color(1f, .40f, .20f);
        if (v.Contains("wisp-gold")) return Gold;
        return enemy.Kind == 1 ? new Color(.63f, .40f, .94f) : new Color(.92f, .43f, .44f);
    }

    private void AttachRiftIslandOrbits(Transform islandRoot)
    {
        riftOrbitShards.Clear();
        if (!islandRoot || !experienceCrystalMesh) return;
        for (int i = 0; i < 4; i++)
        {
            var shard = new GameObject($"Rift orbit shard {i}").transform;
            shard.SetParent(islandRoot, false);
            shard.gameObject.AddComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
            var mr = shard.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Paint(i % 2 == 0 ? Sky : GravityViolet);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            shard.localScale = new Vector3(.18f, .34f, .18f);
            riftOrbitShards.Add(shard);
        }
    }

    private void AnimateProposalLandmarks(float dt)
    {
        if (relayIsland && riftOrbitShards.Count > 0)
        {
            for (int i = 0; i < riftOrbitShards.Count; i++)
            {
                Transform shard = riftOrbitShards[i];
                if (!shard) continue;
                float a = elapsed * 1.9f + i * Mathf.PI * .5f;
                shard.localPosition = new Vector3(Mathf.Cos(a) * .95f, .55f + Mathf.Sin(a * 2f) * .12f, Mathf.Sin(a) * .95f);
                shard.localRotation = Quaternion.Euler(18f, -a * Mathf.Rad2Deg, 14f);
            }
            if (FxReady && Random.value < dt * 8f)
                FxSparkle(relayIsland.position + Vector3.up * .4f, 1, GravityViolet, .7f);
        }
        if (supplyFox)
        {
            if (!foxLanternLight)
            {
                var lightObj = new GameObject("Fox lantern glow");
                lightObj.transform.SetParent(supplyFox, false);
                lightObj.transform.localPosition = new Vector3(0f, .62f, .28f);
                foxLanternLight = lightObj.AddComponent<Light>();
                foxLanternLight.type = LightType.Point;
                foxLanternLight.color = new Color(1f, .78f, .36f);
                foxLanternLight.range = 4.2f;
                foxLanternLight.intensity = 1.65f;
                foxLanternLight.shadows = LightShadows.None;
            }
            if (FxReady && Random.value < dt * 6f)
                FxSparkle(supplyFox.position + Vector3.up * .35f, 1, Gold, .3f);
        }
    }

    // ---------- Comprehensive Integration Smoke Test ----------

    private void TestSoulstoneAndTripoAssets()
    {
        if (!rammerModel || !sentinelModel || !turretModel || !mineChargeModel || !whirlwindBladeModel ||
            !relayTowerModel || !rescueLiftModel || !pumpStationModel || !surveyBeaconModel ||
            !breakableClusterModel || !floodgateValveModel || !magmaBossModel || !riftBossModel)
            throw new Exception("One or more of the 13 new Tripo 3D GLB models were not wired into the scene");

        // Verify exclusive skills & 3D summons (AutoTurret + WhirlwindBlade)
        Select(6); // 공방 공병 (AutoTurret)
        Begin();
        SpawnEnemy(0, actor.position + Vector3.forward * 4f);
        Enemy dummy = enemies[^1];
        dummy.Health = dummy.MaxHealth = 5000f;
        if (!TryCastSkill(SkillId.AutoTurret) || !activeSoulZones.Exists(z => z.Kind == SoulZoneKind.Turret))
            throw new Exception("AutoTurret exclusive skill did not deploy its 3D turret");
        UpdateSoulZones(.6f);
        if (shots.Count == 0) throw new Exception("AutoTurret did not fire at nearby enemies");

        if (!TryCastSkill(SkillId.WhirlwindBlade) || !activeSoulZones.Exists(z => z.Kind == SoulZoneKind.Whirlwind))
            throw new Exception("WhirlwindBlade exclusive skill did not spawn orbiting 3D blades");

        // Verify Soulstone Rarity Mastery Cards (BonusProjectiles + Multicast + Bleed DoT)
        ApplySoulstoneOffer(PackSoulstoneOffer(SoulstoneMod.BonusProjectile, SoulstoneRarity.Epic));
        ApplySoulstoneOffer(PackSoulstoneOffer(SoulstoneMod.Multicast, SoulstoneRarity.Epic));
        if (soulBonusProjectiles < 2 || soulMulticastChance < .25f)
            throw new Exception("Soulstone rarity mastery cards did not stack bonus projectiles and multicast");

        Select(0);
        Begin();
        soulMulticastChance = 1f; // Exactly 1 guaranteed echo (deterministic)
        soulBonusProjectiles = 2;
        SpawnEnemy(0, actor.position + Vector3.right * 3f);
        enemies[^1].Health = enemies[^1].MaxHealth = 5000f;
        weaponTimer = 0f;
        UpdateWeapons(.01f);
        if (shots.Count < 3 || pendingEchoes.Count != 1)
            throw new Exception("Bonus projectiles or guaranteed multicast echo queue failed");
        elapsed += .25f;
        UpdatePendingEchoes();
        if (pendingEchoes.Count != 0)
            throw new Exception("Queued multicast echo did not fire after delay");

        ApplyBleed(enemies[^1], 3);
        float beforeBleed = enemies[^1].Health;
        UpdateBleedStatuses(.6f);
        if (enemies[^1].Health >= beforeBleed)
            throw new Exception("Bleed erosion DoT did not tick damage");

        // Verify Magma & Rift Boss variants spawn cleanly
        SelectChapter(2);
        Begin();
        rescueStep = RescueStep.Guardian;
        SpawnEnemy(2, actor.position + Vector3.forward * 8f);
        Enemy magmaBoss = enemies.Find(e => e.Kind == 2);
        if (magmaBoss == null || magmaBoss.BossVariant != 1)
            throw new Exception("Magma Colossus boss variant did not spawn on Map 3");

        SelectChapter(RiftChapter);
        Begin();
        rescueStep = RescueStep.Guardian;
        bossesDefeated = 1;
        SpawnEnemy(2, actor.position + Vector3.forward * 8f);
        Enemy riftBoss = enemies.Find(e => e.Kind == 2);
        if (riftBoss == null || riftBoss.BossVariant != 2)
            throw new Exception("Rift Archon boss variant did not spawn as Map 5 second guardian");

        ClearSoulZones();
    }
}
