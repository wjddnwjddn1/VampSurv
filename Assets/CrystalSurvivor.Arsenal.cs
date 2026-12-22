using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Run progression: several weapons at once, passive items, random level-up offers with rerolls,
// weapon evolutions, chests, healing and magnet drops, elite enemies and wave events.
public sealed partial class CrystalSurvivor
{
    private const int MaxActiveSlots = 6;
    private const int MaxWeaponLevel = 5;
    private const int MaxPassiveLevel = 99;
    private const int RerollsPerRun = 2;
    private const int EnemyLimit = 150;
    private const float RefillSpawnSeconds = .25f;

    private enum OfferKind { NewWeapon, WeaponLevel, Evolve, NewPassive, PassiveLevel, Skill, Soulstone, CoreRelic, Heal }
    private enum PickupKind { Experience, Chest, Heal, Magnet }
    private enum Passive { Might, Gears, Boots, Lantern, Armor, Moss, Lens, Luck }

    private readonly struct Offer
    {
        public readonly OfferKind Kind;
        public readonly int Index;
        public Offer(OfferKind kind, int index) { Kind = kind; Index = index; }
    }

    private sealed class Weapon
    {
        public Attack Attack;
        public int Level = 1;
        public bool Evolved, Primary;
        public float Timer;
    }

    private static readonly (string Name, string Effect)[] PassiveCatalog =
    {
        ("힘의 수정", "피해 +10%"),
        ("가속 톱니", "공격 빈도 +8%"),
        ("광부 장화", "이동 속도 +7%"),
        ("자석 랜턴", "수정 흡수 범위 +20%"),
        ("강화 갑주", "최대 체력 +15"),
        ("재생 이끼", "초당 체력 0.3 회복"),
        ("확산 렌즈", "공격 범위 +10%"),
        ("행운 원석", "치명타 확률 +4%")
    };

    // Each weapon evolves at level 5 while its partner passive is owned.
    private static readonly (string Name, Passive Partner)[] Evolutions =
    {
        ("수정 폭풍", Passive.Gears),     // Bolt
        ("만개 파편", Passive.Lens),      // Fan
        ("대지 진동", Passive.Armor),     // Pulse
        ("폭풍 전류", Passive.Luck),      // Chain
        ("용광로", Passive.Might),        // Burst
        ("섬광 관통", Passive.Boots),     // Pierce
        ("연쇄 지뢰", Passive.Lantern),   // Mine
        ("공명 붕괴", Passive.Moss),      // Resonance
        ("폭풍 채찍", Passive.Luck),      // Whip
        ("수정 은하", Passive.Lens)       // Orbit
    };

    private readonly List<Weapon> weapons = new();
    private readonly int[] passiveRanks = new int[PassiveCatalog.Length];
    private readonly List<Offer> offers = new();
    private int rerollsLeft;
    private float nextEliteTime, nextRingEventTime, nextSwarmEventTime;
    private string toastText;
    private float toastUntil;

    private float DamageScale => damageMultiplier * (1f + .10f * passiveRanks[(int)Passive.Might]);
    private float SpeedScale => attackSpeed * (1f + .08f * passiveRanks[(int)Passive.Gears] + soulCastHaste + BenchmarkCastHasteBonus);
    private float MoveScale => movementMultiplier * (1f + Mathf.Min(.70f, .07f * passiveRanks[(int)Passive.Boots]) + soulMoveBonus);
    private float MagnetScale => (1f + .20f * passiveRanks[(int)Passive.Lantern]) * BenchmarkMagnetMultiplier;
    private float AreaScale => 1f + .10f * passiveRanks[(int)Passive.Lens] + soulAreaBonus;
    private float CritChance => CriticalChance + .04f * passiveRanks[(int)Passive.Luck] + soulCritChanceBonus + BenchmarkCritChanceBonus;
    private float Regeneration => .3f * passiveRanks[(int)Passive.Moss] + soulRegenBonus;
    private int OwnedPassives => Array.FindAll(passiveRanks, rank => rank > 0).Length;

    private int LearnedRunSkillCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < runSkillRanks.Length; i++)
                if (runSkillRanks[i] > 0) count++;
            return count;
        }
    }

    private int TotalActiveCount => weapons.Count + EquippedSkillCount + LearnedRunSkillCount;
    private bool ActiveSlotRoom => TotalActiveCount < MaxActiveSlots;

    private static int PackPassiveOffer(int passiveIndex, SoulstoneRarity rarity) =>
        (Mathf.Clamp(passiveIndex, 0, PassiveCatalog.Length - 1) & 0xFF) | ((int)rarity << 8);

    private static (int Index, SoulstoneRarity Rarity) UnpackPassiveOffer(int packed) =>
        (Mathf.Clamp(packed & 0xFF, 0, PassiveCatalog.Length - 1), (SoulstoneRarity)Mathf.Clamp(packed >> 8, 0, 3));

    // A second line "수정 탄환 진화 재료" when this passive evolves a weapon the player owns.
    private string EvolutionHint(int passive)
    {
        foreach (Weapon weapon in weapons)
            if (!weapon.Evolved && (int)Evolutions[(int)weapon.Attack].Partner == passive)
                return $"\n{WeaponName(weapon.Attack)} 진화\u00A0재료";
        return "";
    }

    private static string WeaponName(Attack attack) => Array.Find(Roster, hero => hero.Attack == attack).Power;
    private static string WeaponDescription(Attack attack) => Array.Find(Roster, hero => hero.Attack == attack).Description;
    private static float WeaponInterval(Attack attack) => Array.Find(Roster, hero => hero.Attack == attack).Interval;
    private float WeaponInterval(Weapon weapon) =>
        ((weapon.Primary ? Roster[selection].Interval : WeaponInterval(weapon.Attack))
        * (1f - .06f * (weapon.Level - 1)) * (weapon.Evolved && weapon.Attack == Attack.Bolt ? .7f : 1f))
        / Mathf.Max(.1f, SpeedScale);
    private static float WeaponRange(Attack attack) => attack switch
    {
        Attack.Pulse => 3.4f, Attack.Pierce => 14f, Attack.Mine => 8f, Attack.Whip => 4.4f, Attack.Orbit => 6f, _ => 12f
    };

    private Color WeaponColor(Weapon weapon) =>
        weapon.Primary ? Accent : Array.Find(Roster, hero => hero.Attack == weapon.Attack).Color;

    private bool IsWeaponUnlocked(Attack attack)
    {
        for (int i = 0; i < Roster.Length; i++)
            if (Roster[i].Attack == attack && IsHeroAvailable(i)) return true;
        return false;
    }

    private void ResetArsenal()
    {
        weapons.Clear();
        weapons.Add(new Weapon { Attack = Roster[selection].Attack, Primary = true });
        MarkSeen(CollectionKind.Weapon, (int)Roster[selection].Attack);
        Array.Clear(passiveRanks, 0, passiveRanks.Length);
        offers.Clear();
        rerollsLeft = RerollsPerRun;
        nextEliteTime = 42f * EventDelayScale;
        nextRingEventTime = 75f * EventDelayScale;
        nextSwarmEventTime = 120f * EventDelayScale;
    }

    private void UpdateWeapons(float dt)
    {
        float boost = elapsed < overdriveUntil ? 1.4f : 1f;
        weaponTimer -= dt;
        for (int i = 0; i < weapons.Count; i++)
        {
            Weapon weapon = weapons[i];
            if (weapon.Primary) weapon.Timer = weaponTimer;
            else weapon.Timer -= dt;
            if (weapon.Timer > 0f) continue;
            Enemy target = PickManualOrNearestTarget(WeaponRange(weapon.Attack));
            if (target == null && !(manualAimActive && !smokeTesting && !balanceTesting && weapon.Attack is Attack.Bolt or Attack.Fan or Attack.Pierce or Attack.Burst or Attack.Whip))
                continue;
            FireWeapon(weapon, target);
            QueueWeaponMulticast(i, weapon.Attack);
            float interval = (weapon.Primary ? Roster[selection].Interval : WeaponInterval(weapon.Attack))
                * (1f - .06f * (weapon.Level - 1)) * (weapon.Evolved && weapon.Attack == Attack.Bolt ? .7f : 1f);
            weapon.Timer = interval / (SpeedScale * boost);
            if (weapon.Primary) weaponTimer = weapon.Timer;
        }
        damageSource = null;
        shotStyle = ShotStyle.Orb;
        shotEvolved = false;
        currentDamageTags = SkillTag.None;
    }

    private readonly HashSet<Enemy> chainVisited = new();
    private const float EndlessEvolveTime = 360f;

    private void FireWeapon(Weapon weapon, Enemy target)
    {
        Color color = WeaponColor(weapon);
        PlayWeaponSound(weapon.Attack);
        damageSource = weapon.Evolved ? Evolutions[(int)weapon.Attack].Name : WeaponName(weapon.Attack);
        currentDamageTags = AttackTags(weapon.Attack);
        shotStyle = StyleFor(weapon.Attack);
        shotEvolved = weapon.Evolved;
        int level = weapon.Level;
        bool evolved = weapon.Evolved;
        float power = (1f + .22f * (level - 1)) * (evolved ? 1.6f : 1f);
        float reach = (1f + .08f * (level - 1)) * (evolved ? 1.3f : 1f);
        if (weapon.Primary)
        {
            bool closeAttack = weapon.Attack is Attack.Pulse or Attack.Burst or Attack.Mine or Attack.Whip or Attack.Orbit;
            if (poseLock <= 0 && PlayAction(actorMotion, closeAttack ? "slash" : "shoot", closeAttack ? 1.15f : 0f, closeAttack ? 2.2f : 1.8f))
                poseLock = closeAttack ? .28f : .22f;
        }
        Vector3 direction = ResolveWeaponAimDirection(target);
        switch (weapon.Attack)
        {
            case Attack.Bolt:
            {
                int count = 1 + (level >= 3 ? 1 : 0) + (level >= 5 ? 1 : 0) + (evolved ? 2 : 0) + soulBonusProjectiles;
                for (int i = 0; i < count; i++)
                    Shoot(Quaternion.Euler(0, (i - (count - 1) * .5f) * 6f, 0) * direction, 17f * power, color: color);
                break;
            }
            case Attack.Fan:
            {
                int count = 3 + (level >= 3 ? 2 : 0) + (level >= 5 ? 2 : 0) + soulBonusProjectiles;
                if (evolved) count *= 2;
                float step = evolved ? 360f / count : 13f;
                for (int i = 0; i < count; i++)
                    Shoot(Quaternion.Euler(0, (i - (count - 1) * .5f) * step, 0) * direction, 13f * power, color: color);
                break;
            }
            case Attack.Pulse:
            {
                Vector3 center = actor.position;
                float radius = 3.5f * reach;
                AreaHit(center, radius, 38f * power, color, showRing: false);
                PlaySfx(whooshSound, .5f, .2f);
                PlayMeleeArcVfx(center, direction, radius * AreaScale * .85f, 115f, color, evolved || level >= 4);
                if (evolved)
                    foreach (Enemy enemy in enemies)
                        if ((enemy.Root.position - center).sqrMagnitude < radius * radius * AreaScale * AreaScale)
                            enemy.SlowTime = Mathf.Max(enemy.SlowTime, 1.2f);
                PlayEffect("pulse", center, radius * AreaScale * 2f, () =>
                {
                    if (FxReady) FxPulse(center, radius * AreaScale, color);
                    else Ring(center, radius * AreaScale, color);
                });
                WeaponTierFx(Attack.Pulse, center, radius * AreaScale, level, evolved, color);
                break;
            }
            case Attack.Chain:
            {
                var visited = chainVisited;
                visited.Clear();
                Vector3 origin = actor.position;
                int jumps = 3 + (level - 1) + (evolved ? 4 : 0);
                for (int i = 0; i < jumps && target != null; i++)
                {
                    Vector3 point = target.Root.position;
                    FxLightning(origin, point, color, evolved ? .2f : .14f);
                    if (i == 0) PlaySfx(zapSound, .45f);
                    PlayEffect("lightning", point, 1.3f, () => EmitHitSparks(point + Vector3.up * .4f, point - origin, false, color));
                    visited.Add(target);
                    Hurt(target, Mathf.Max(12f, 28f - i * 4f) * power);
                    ApplyShock(target, evolved ? .8f : .45f);
                    WeaponTierFx(Attack.Chain, point, 1f, level, evolved, color);
                    origin = point;
                    target = Nearest(origin, 4.0f * reach, visited);
                }
                break;
            }
            case Attack.Burst:
            {
                // At level 1, 40 damage clears a 33.6-HP mite at 1:00 in endless mode.
                // A 2.55-unit blast gives the blacksmith about 41% more coverage than a 2.15-unit blast.
                float damage = weapon.Primary ? 40f : 32f;
                float radius = weapon.Primary ? 2.55f : 2.15f;
                int count = 1 + soulBonusProjectiles;
                for (int i = 0; i < count; i++)
                {
                    Vector3 aim = Quaternion.Euler(0f, (i - (count - 1) * .5f) * 8f, 0f) * direction;
                    Shoot(aim, damage * power, true, radius * reach * (evolved ? 1.5f : 1f), color);
                }
                break;
            }
            case Attack.Pierce:
                Pierce(direction, 30f * power, evolved ? 99 : 4 + (level - 1), color);
                break;
            case Attack.Mine:
            {
                int count = (level >= 4 ? 2 : 1) + (evolved ? 1 : 0);
                for (int i = 0; i < count; i++)
                {
                    Vector3 spot = target != null ? target.Root.position : actor.position + direction * 3f;
                    if (i > 0) spot += Quaternion.Euler(0, i * 120f, 0) * Vector3.forward * 1.6f;
                    PlaceMine(spot, 45f * power, 2.65f * reach, color);
                }
                break;
            }
            case Attack.Resonance:
            {
                Vector3 center = target != null ? target.Root.position : actor.position + direction * 4f;
                float radius = 2.85f * reach * (evolved ? 1.5f : 1f);
                float scaledRadius = radius * AreaScale;
                FxLightning(actor.position, center, color, .08f);
                for (int i = 0; i < enemies.Count; i++)
                    if ((enemies[i].Root.position - center).sqrMagnitude < scaledRadius * scaledRadius)
                        enemies[i].SlowTime = Mathf.Max(enemies[i].SlowTime, 1.1f);
                AreaHit(center, radius, 26f * power, color, showRing: !FxReady);
                PlayEffect("resonance", center, scaledRadius * 2f, () =>
                {
                    if (FxReady) FxResonance(center, scaledRadius, color);
                    else PixelBurst(center, color, 8, .65f);
                });
                WeaponTierFx(Attack.Resonance, center, scaledRadius, level, evolved, color);
                break;
            }
            case Attack.Whip:
                FireWhip(direction, level, evolved, power, reach, color);
                break;
            case Attack.Orbit:
                FireOrbit(level, evolved, power, reach, color);
                break;
        }
    }

    // ---------- Level-up offers ----------

    private int LevelUpOfferCount => DailyOfferCount(MetaLevel(7) > 0 ? 4 : 3);

    private void RollOffers()
    {
        StressMark("offers");
        upgradeShownAt = Time.unscaledTime;
        offerCursor = -1;
        lastCursorAxis = 0f;
        offers.Clear();
        if (!smokeTesting && TryRollMilestoneCoreOffers()) return;
        var pool = new List<(Offer Offer, float Weight)>();
        bool weaponRoom = ActiveSlotRoom;
        foreach (Attack attack in Enum.GetValues(typeof(Attack)))
        {
            Weapon owned = weapons.Find(w => w.Attack == attack);
            if (owned == null)
            {
                if (weaponRoom && IsWeaponUnlocked(attack)) pool.Add((new Offer(OfferKind.NewWeapon, (int)attack), .9f));
            }
            else if (owned.Level < MaxWeaponLevel) pool.Add((new Offer(OfferKind.WeaponLevel, (int)attack), 2.1f));
            else if (!owned.Evolved && passiveRanks[(int)Evolutions[(int)attack].Partner] > 0 && (!endlessMode || elapsed >= EndlessEvolveTime))
            {
                var evolution = new Offer(OfferKind.Evolve, (int)attack);
                if (IsRewardOfferAllowed(evolution)) offers.Add(evolution);
            }
        }
        for (int i = 0; i < passiveRanks.Length; i++)
        {
            if (passiveRanks[i] >= MaxPassiveLevel) continue;
            SoulstoneRarity pRarity = RollSoulstoneRarity();
            OfferKind pKind = passiveRanks[i] == 0 ? OfferKind.NewPassive : OfferKind.PassiveLevel;
            float pWeight = passiveRanks[i] == 0 ? .88f : 1.18f;
            pool.Add((new Offer(pKind, PackPassiveOffer(i, pRarity)), pWeight));
        }
        int learned = LearnedRunSkillCount;
        int exclusiveIdx = (int)CurrentClassSpec.ExclusiveSkill;
        for (int i = 0; i < SkillCatalog.Length; i++)
        {
            int rank = SkillRank(i);
            if (rank >= 3) continue;
            bool isHeroSignature = i == exclusiveIdx;
            if (!isHeroSignature && i >= 4 && !IsSkillAvailable(i)) continue;
            if (rank == 0 && !ActiveSlotRoom && !(isHeroSignature && learned > 0)) continue;
            pool.Add((new Offer(OfferKind.Skill, i), isHeroSignature ? 1.35f : .62f));
        }
        AddSoulstoneOffersToPool(pool);
        pool.RemoveAll(entry => !IsRewardOfferAllowed(entry.Offer));

        int offerCount = LevelUpOfferCount;
        while (offers.Count < offerCount && pool.Count > 0)
        {
            float total = 0f;
            foreach (var entry in pool) total += entry.Weight;
            float roll = Random.value * total;
            int pick = 0;
            for (; pick < pool.Count - 1; pick++)
            {
                roll -= pool[pick].Weight;
                if (roll <= 0f) break;
            }
            offers.Add(pool[pick].Offer);
            pool.RemoveAt(pick);
        }
        if (offers.Count > offerCount) offers.RemoveRange(offerCount, offers.Count - offerCount);
        while (offers.Count < offerCount) offers.Add(new Offer(OfferKind.Heal, offers.Count));
    }

    private void Reroll()
    {
        if (phase != Phase.Upgrade || rerollsLeft <= 0 || chestChoice) return;
        rerollsLeft--;
        if (coreAwakeningChoice || milestoneCoreOfferActive)
        {
            int offerCount = milestoneCoreOfferActive ? LevelUpOfferCount : DailyOfferCount(3);
            if (!RollCoreRelicChoices(offerCount)) FillCoreSoulstoneRewards(offerCount);
            upgradeShownAt = Time.unscaledTime;
            offerCursor = -1;
            lastCursorAxis = 0f;
            return;
        }
        RollOffers();
    }

    private void ApplyOffer(Offer offer)
    {
        if (offer.Kind == OfferKind.Evolve) PlayJingle(evolveJingle, .6f);
        switch (offer.Kind)
        {
            case OfferKind.NewWeapon:
                if (ActiveSlotRoom && weapons.Find(w => w.Attack == (Attack)offer.Index) == null)
                {
                    weapons.Add(new Weapon { Attack = (Attack)offer.Index, Timer = .2f });
                    MarkSeen(CollectionKind.Weapon, offer.Index);
                }
                break;
            case OfferKind.WeaponLevel:
            {
                Weapon weapon = weapons.Find(w => w.Attack == (Attack)offer.Index);
                if (weapon != null) weapon.Level = Mathf.Min(MaxWeaponLevel, weapon.Level + 1);
                break;
            }
            case OfferKind.Evolve:
            {
                Weapon weapon = weapons.Find(w => w.Attack == (Attack)offer.Index);
                if (weapon != null)
                {
                    weapon.Evolved = true;
                    MarkSeen(CollectionKind.Evolution, offer.Index);
                }
                Shake(.25f, .2f);
                TriggerImpactFrame(36f, .95f, .095f);
                TriggerHaptic(34, 200);
                ShowBanner("진화!", $"{WeaponName((Attack)offer.Index)} → {Evolutions[offer.Index].Name}", new Color(1f, .5f, .8f));
                if (actor)
                {
                    FxSparkle(actor.position, 24, new Color(1f, .45f, .75f), 1.3f);
                    FxShockwave(actor.position, 3.5f, new Color(1f, .45f, .75f), .45f, .35f);
                }
                break;
            }
            case OfferKind.NewPassive:
            case OfferKind.PassiveLevel:
            {
                var (pIdx, pRarity) = UnpackPassiveOffer(offer.Index);
                int prev = passiveRanks[pIdx];
                int step = 1 + (int)pRarity;
                passiveRanks[pIdx] = Mathf.Min(MaxPassiveLevel, prev + step);
                int added = passiveRanks[pIdx] - prev;
                MarkSeen(CollectionKind.Passive, pIdx);
                if (pIdx == (int)Passive.Armor && added > 0)
                {
                    maxHp += 15f * added;
                    hp += 15f * added;
                }
                break;
            }
            case OfferKind.Skill:
                ApplySkillUpgrade(offer.Index);
                break;
            case OfferKind.Soulstone:
                ApplySoulstoneOffer(offer.Index);
                break;
            case OfferKind.CoreRelic:
                ApplyCoreRelicOffer(offer.Index);
                break;
            case OfferKind.Heal:
                hp = Mathf.Min(maxHp, hp + maxHp * .3f * BenchmarkHealScale);
                break;
        }
    }

    private (string Label, Color Color) OfferCategoryBadge(Offer offer)
    {
        switch (offer.Kind)
        {
            case OfferKind.NewWeapon:
            case OfferKind.WeaponLevel:
            case OfferKind.Evolve:
                return TagCategoryBadge(AttackTags((Attack)offer.Index));
            case OfferKind.Skill:
                return TagCategoryBadge(SkillTagsFor((SkillId)offer.Index));
            case OfferKind.NewPassive:
            case OfferKind.PassiveLevel:
            {
                int pIdx = UnpackPassiveOffer(offer.Index).Index;
                return (Passive)pIdx switch
                {
                    Passive.Might => ("공격", new Color(1f, .54f, .46f)),
                    Passive.Gears => ("가속", new Color(.52f, .96f, .68f)),
                    Passive.Boots => ("기동", new Color(.64f, .96f, .46f)),
                    Passive.Lantern => ("자원", new Color(1f, .84f, .36f)),
                    Passive.Armor or Passive.Moss => ("생존", new Color(.56f, .92f, .62f)),
                    Passive.Lens => ("광역", new Color(1f, .70f, .28f)),
                    _ => ("행운", new Color(1f, .86f, .42f))
                };
            }
            case OfferKind.Soulstone:
                return SoulstoneModCategory(UnpackSoulstoneOffer(offer.Index).Mod);
            case OfferKind.CoreRelic:
                return CoreRelicCategory(UnpackCoreRelicOffer(offer.Index).Relic);
            default:
                return ("회복", new Color(1f, .52f, .56f));
        }
    }

    private static (string Label, Color Color) TagCategoryBadge(SkillTag tags)
    {
        if ((tags & SkillTag.Fire) != 0) return ("화염", new Color(1f, .52f, .24f));
        if ((tags & SkillTag.Frost) != 0) return ("냉기", new Color(.48f, .88f, 1f));
        if ((tags & SkillTag.Shock) != 0) return ("전격", new Color(.44f, .80f, 1f));
        if ((tags & SkillTag.Arcane) != 0) return ("비전", new Color(.84f, .58f, 1f));
        if ((tags & SkillTag.Melee) != 0) return ("근접", new Color(.56f, .94f, .68f));
        if ((tags & SkillTag.Projectile) != 0) return ("투사체", new Color(.42f, .92f, 1f));
        return ("전술", Mint);
    }

    private string WeaponEvolutionHint(Attack attack)
    {
        Passive partner = Evolutions[(int)attack].Partner;
        bool owned = passiveRanks[(int)partner] > 0;
        return $"\n진화 조합: {PassiveCatalog[(int)partner].Name} ({(owned ? "보유✓" : "미보유")})";
    }

    private (string Tag, string Name, string Detail, Color Color) DescribeOffer(Offer offer)
    {
        switch (offer.Kind)
        {
            case OfferKind.NewWeapon:
                return ("▲ 액티브 습득", WeaponName((Attack)offer.Index),
                    $"{WeaponDescription((Attack)offer.Index)}{WeaponEvolutionHint((Attack)offer.Index)}",
                    SoulstoneRarityColor(SoulstoneRarity.Rare));
            case OfferKind.WeaponLevel:
            {
                Attack atk = (Attack)offer.Index;
                Weapon weapon = weapons.Find(w => w.Attack == atk);
                int next = (weapon?.Level ?? 0) + 1;
                Passive partner = Evolutions[(int)atk].Partner;
                bool hasPartner = passiveRanks[(int)partner] > 0;
                string extra = next == MaxWeaponLevel
                    ? (hasPartner ? " · 최대 레벨(진화 준비 완료!)" : $" · 최대 레벨({PassiveCatalog[(int)partner].Name} 필요)")
                    : WeaponEvolutionHint(atk);
                Color wCol = next >= MaxWeaponLevel ? SoulstoneRarityColor(SoulstoneRarity.Epic)
                    : next >= 3 ? SoulstoneRarityColor(SoulstoneRarity.Rare)
                    : SoulstoneRarityColor(SoulstoneRarity.Common);
                return ($"액티브 Lv.{next - 1}→{next}", WeaponName(atk), $"공격 피해·범위·연사 속도 강화{extra}", wCol);
            }
            case OfferKind.Evolve:
                return ("✦ 최종 진화", Evolutions[offer.Index].Name,
                    $"{WeaponName((Attack)offer.Index)}이(가) 궁극 형태로 각성합니다.", new Color(1f, .45f, .75f));
            case OfferKind.NewPassive:
            case OfferKind.PassiveLevel:
            {
                var (pIdx, pRarity) = UnpackPassiveOffer(offer.Index);
                int cur = passiveRanks[pIdx];
                int step = 1 + (int)pRarity;
                string stepText = step > 1 ? $" (+{step}단 도약!)" : "";
                string lvLine = cur == 0
                    ? $"Lv.{Mathf.Min(MaxPassiveLevel, step)}{stepText} 습득"
                    : $"Lv.{cur} → {Mathf.Min(MaxPassiveLevel, cur + step)}{stepText}";
                return (SoulstoneRarityLabel(pRarity), PassiveCatalog[pIdx].Name,
                    $"{lvLine} · {PassiveCatalog[pIdx].Effect}{EvolutionHint(pIdx)}", SoulstoneRarityColor(pRarity));
            }
            case OfferKind.Skill:
            {
                int rank = SkillRank(offer.Index);
                bool exclusive = offer.Index == (int)CurrentClassSpec.ExclusiveSkill;
                string tag = rank == 0 ? (exclusive ? "◆ 전용 액티브" : "▲ 액티브 습득") : $"액티브 Lv.{rank}→{rank + 1}";
                Color sCol = exclusive || rank + 1 >= 3 ? SoulstoneRarityColor(SoulstoneRarity.Epic) : SoulstoneRarityColor(SoulstoneRarity.Rare);
                string detail;
                if (rank == 0)
                {
                    int victim = RunSkillReplacementVictim();
                    detail = victim >= 0
                        ? $"{SkillCatalog[offer.Index].Effect} (교체: {SkillCatalog[victim].Name})"
                        : SkillCatalog[offer.Index].Effect;
                }
                else detail = offer.Index >= ExclusiveSkillStartIndex ? "스킬 위력 상승 · 재사용 대기시간 단축" : "재사용 대기시간 20% 단축";
                return (tag, SkillCatalog[offer.Index].Name, detail, sCol);
            }
            case OfferKind.Soulstone:
            {
                var (mod, rarity) = UnpackSoulstoneOffer(offer.Index);
                if (mod == SoulstoneMod.BonusProjectile)
                {
                    var info = DescribeSoulstoneOffer(offer.Index);
                    int extra = rarity == SoulstoneRarity.Legendary ? 3 : rarity == SoulstoneRarity.Epic ? 2 : 1;
                    return (info.Tag, info.Name, $"일부 무기·스킬의 탄환·낙뢰·회전 수정 및 포탑 탄환 수 +{extra}", info.Color);
                }
                return DescribeSoulstoneOffer(offer.Index);
            }
            case OfferKind.CoreRelic:
                return DescribeCoreRelicOffer(offer.Index);
            default:
                return ("● 보급", "수정 도시락", "즉시 최대 체력의 30% 회복", SoulstoneRarityColor(SoulstoneRarity.Common));
        }
    }

    // ---------- Drops ----------

    private void DropSpecial(PickupKind kind, Vector3 origin)
    {
        if (kind == PickupKind.Chest)
            origin = FindObjectiveSpace(origin, .45f, .75f);
        var root = new GameObject(kind + " drop").transform;
        root.position = origin + Vector3.up * .21f;
        Transform visual;
        if (kind == PickupKind.Chest)
        {
            visual = SpawnModel(chestModel, Vector3.zero, .9f, root, Gold, false);
            AddBlobShadow(root, 1.35f, -.185f);
            Ring(origin, 1.4f, Gold);
            FxFlash(origin, Gold, 1.8f, .12f);
            FxSparkle(origin, 8, Gold, .6f);
        }
        else
        {
            Color color = kind == PickupKind.Heal ? new Color(1f, .36f, .42f) : new Color(.35f, .62f, 1f);
            visual = Shape(kind == PickupKind.Heal ? "Healing crystal" : "Magnet crystal", PrimitiveType.Sphere,
                Vector3.zero, new Vector3(.32f, .5f, .32f), color, root);
            visual.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
        }
        pickups.Add(new Pickup { Root = root, Crystal = visual, Kind = kind, Spin = Random.Range(0f, 360f) });
    }

    private void CollectSpecial(Pickup pickup)
    {
        switch (pickup.Kind)
        {
            case PickupKind.Chest:
                OpenChest();
                break;
            case PickupKind.Heal:
                hp = Mathf.Min(maxHp, hp + maxHp * .25f * BenchmarkHealScale);
                PlayEffect("heal", actor.position, 2.2f, () =>
                {
                    if (FxReady) FxHeal(actor.position, new Color(1f, .36f, .42f));
                    else PixelBurst(actor.position, new Color(1f, .36f, .42f), 10, .7f);
                });
                ShowToast("체력 25% 회복");
                break;
            case PickupKind.Magnet:
                foreach (Pickup gem in pickups) if (gem.Kind == PickupKind.Experience) gem.Pulling = true;
                Ring(actor.position, 4f, new Color(.35f, .62f, 1f));
                FxImplode(actor.position, 4f, 18, new Color(.35f, .62f, 1f), .25f);
                ShowToast("모든 수정을 끌어당깁니다");
                break;
        }
        Sound(upgradeSound);
    }

    private void ShowToast(string text)
    {
        toastText = text;
        toastUntil = Time.unscaledTime + 2.2f;
    }

    private void DropLoot(Enemy enemy, Vector3 origin)
    {
        if (enemy.Treasure)
        {
            DropTreasure(origin);
            return;
        }
        if (enemy.Elite || (enemy.Kind == 2 && endlessMode))
        {
            DropSpecial(PickupKind.Chest, origin + Vector3.right * .6f);
            return;
        }
        float roll = Random.value;
        if (roll < .012f) DropSpecial(PickupKind.Heal, origin);
        else if (roll < .016f) DropSpecial(PickupKind.Magnet, origin);
    }

    // ---------- Elites and wave events ----------

    private void SpawnElite(Vector3 position)
    {
        if (enemies.Count >= EnemyLimit) return;
        StressMark("elite");
        int kind = Random.value < .5f ? 0 : 1;
        SpawnEnemy(kind, position);
        Enemy elite = enemies[^1];
        elite.Elite = true;
        elite.MaxHealth = elite.Health = elite.Health * 9f;
        elite.Size *= 1.6f;
        elite.Speed *= .85f;
        elite.Root.localScale = Vector3.one * 1.75f;
        elite.Root.name = "Elite " + elite.Root.name;
        RollEliteTrait(elite);
        Sound(bossWarningSound);
        PlaySfx(eliteSound, .4f, .5f);
    }

    private void UpdateWaves(float dt)
    {
        if (BossFight)
        {
            // Only a light trickle of regular enemies while a boss fight is on.
            spawnTimer -= dt;
            if (spawnTimer > 0 || enemies.Count >= ArenaEnemyLimit) return;
            spawnTimer = 1.1f * SpawnIntervalScale;
            SpawnEnemy(ChooseEnemyKind(3, .4f), OffscreenEntry());
            return;
        }
        if (elapsed >= nextEliteTime)
        {
            nextEliteTime = elapsed + (endlessMode ? 45f : 55f) * EventDelayScale;
            for (int i = 0; i < DailyEliteCount && enemies.Count < EnemyLimit; i++)
                SpawnElite(OffscreenEntry());
        }
        if (elapsed >= nextRingEventTime)
        {
            nextRingEventTime = elapsed + 80f * EventDelayScale;
            int count = Mathf.Min(EnemyLimit - enemies.Count, 16 + Mathf.FloorToInt(elapsed / (60f * EventDelayScale)) * 2);
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                SpawnEnemy(0, actor.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 11.5f);
            }
            ShowToast("포위당했습니다!");
        }
        if (elapsed >= nextSwarmEventTime)
        {
            nextSwarmEventTime = elapsed + 95f * EventDelayScale;
            Vector3 start = OffscreenEntry();
            Vector3 side = Vector3.Cross(Vector3.up, (actor.position - start).normalized);
            int count = Mathf.Min(EnemyLimit - enemies.Count, 12);
            for (int i = 0; i < count; i++)
            {
                Vector2 jitter = Random.insideUnitCircle * .3f;
                SpawnEnemy(1, start + side * ((i - count * .5f) * .9f) + new Vector3(jitter.x, 0f, jitter.y));
            }
            ShowToast("떼거리가 몰려옵니다!");
        }

        int minimumAlive = Mathf.RoundToInt(Mathf.Min(endlessMode ? 100 : 70,
            6 + Mathf.FloorToInt(elapsed / 6f)) / SpawnIntervalScale);
        float refillInterval = RefillSpawnSeconds * SpawnIntervalScale;
        if (enemies.Count < minimumAlive) spawnTimer = Mathf.Min(spawnTimer, refillInterval);
        spawnTimer -= dt;
        int waveTier = endlessMode ? 3 : chapter;
        float regularInterval = (.30f + (.95f - waveTier * .13f) / (1f + elapsed / 75f)) * SpawnIntervalScale;
        float wispChance = Mathf.Min(.6f, .24f + waveTier * .105f + elapsed / 650f);
        int group = Mathf.Min(5, 1 + Mathf.FloorToInt(elapsed / GroupGrowthSeconds));
        while (spawnTimer <= 0f && enemies.Count < EnemyLimit)
        {
            Vector3 entry = OffscreenEntry();
            for (int i = 0; i < group && enemies.Count < EnemyLimit; i++)
            {
                Vector2 spread = Random.insideUnitCircle * 1.2f;
                SpawnEnemy(ChooseEnemyKind(waveTier, wispChance), entry + new Vector3(spread.x, 0f, spread.y));
            }
            spawnTimer += enemies.Count < minimumAlive ? refillInterval : regularInterval;
        }
        // Don't accumulate missed waves while the arena is full.
        spawnTimer = Mathf.Max(0f, spawnTimer);
    }

    // ---------- Smoke test ----------

    private void TestWaveSpawnLimits()
    {
        foreach (int fps in new[] { 30, 60, 120 })
        {
            Begin();
            int before = enemies.Count;
            float duration = 3.5f * spawnTimer;
            int frames = Mathf.CeilToInt(duration * fps);
            float dt = duration / frames;
            for (int i = 0; i < frames; i++)
            {
                elapsed += dt;
                UpdateWaves(dt);
            }
            if (enemies.Count != before + 3)
                throw new Exception($"Refill spawned {enemies.Count - before} groups at {fps} FPS over {duration} seconds");
        }

        // Fill unused slots without instantiating 150 enemy models in the smoke test.
        while (enemies.Count < EnemyLimit - 1) enemies.Add(new Enemy());
        elapsed = nextEliteTime;
        UpdateWaves(0f);
        if (enemies.Count != EnemyLimit || enemies.FindAll(enemy => enemy.Elite).Count != 1)
            throw new Exception("Periodic elite did not use the last free enemy slot");
        elapsed = nextEliteTime;
        UpdateWaves(0f);
        if (enemies.Count != EnemyLimit || enemies.FindAll(enemy => enemy.Elite).Count != 1)
            throw new Exception("Periodic elite ignored the enemy limit");

        // The shrine must still give a reward when only one of its two guards fits.
        enemies.RemoveAt(enemies.Count - 2);
        SpawnCursedShrine(actor.position + Vector3.left * 4f);
        CompleteCursedShrine();
        if (enemies.Count != EnemyLimit || enemies.FindAll(enemy => enemy.Elite).Count != 2 ||
            !coreAwakeningChoice || offers.Count == 0)
            throw new Exception("Cursed Shrine ignored the enemy limit or withheld its reward");
        enemies.RemoveAll(enemy => !enemy.Root);
    }

    private int ProgressScore()
    {
        int score = soulCardsTaken + ownedCoreRelics.Count * 3;
        foreach (Weapon weapon in weapons) score += weapon.Level + (weapon.Evolved ? 10 : 0);
        foreach (int rank in passiveRanks) score += rank;
        foreach (byte r in runSkillRanks) score += r;
        foreach (byte r in equippedSkillRanks) score += r - 1;
        return score;
    }

    private void TestProgression()
    {
        Select(0);
        Begin();
        if (weapons.Count != 1 || weapons[0].Attack != Roster[selection].Attack || !weapons[0].Primary)
            throw new Exception("The run did not start with the character's own weapon");

        ApplyOffer(new Offer(OfferKind.NewWeapon, (int)Attack.Pulse));
        if (weapons.Count != 2) throw new Exception("A second weapon could not be added");
        SpawnEnemy(0, actor.position + Vector3.right * 1.5f);
        Enemy target = enemies[^1];
        target.Health = target.MaxHealth = 10000f;
        weaponTimer = 100f;
        weapons[1].Timer = 0f;
        UpdateWeapons(.01f);
        if (target.Health >= target.MaxHealth || weapons[1].Timer <= 0f)
            throw new Exception("The second weapon did not fire on its own timer");

        float damageBefore = DamageScale;
        ApplyOffer(new Offer(OfferKind.NewPassive, (int)Passive.Might));
        if (passiveRanks[(int)Passive.Might] != 1 || DamageScale <= damageBefore)
            throw new Exception("Passive item did not apply");
        float maxBefore = maxHp;
        ApplyOffer(new Offer(OfferKind.NewPassive, (int)Passive.Armor));
        if (maxHp != maxBefore + 15f) throw new Exception("Armor passive did not raise max health");

        for (int i = 0; i < 4; i++) ApplyOffer(new Offer(OfferKind.WeaponLevel, (int)Attack.Pulse));
        if (weapons[1].Level != MaxWeaponLevel) throw new Exception("Weapon levels failed");
        experience = nextExperience;
        phase = Phase.Upgrade;
        RollOffers();
        if (offers.Count != 3 || !offers.Exists(o => o.Kind == OfferKind.Evolve && o.Index == (int)Attack.Pulse))
            throw new Exception("Evolution was not offered when its passive was owned");
        int evolveSlot = offers.FindIndex(o => o.Kind == OfferKind.Evolve);
        ChooseUpgrade(evolveSlot);
        if (!weapons[1].Evolved || phase != Phase.Playing) throw new Exception("Evolution failed");

        experience = nextExperience;
        phase = Phase.Upgrade;
        RollOffers();
        Reroll();
        if (rerollsLeft != RerollsPerRun - 1 || offers.Count != 3) throw new Exception("Reroll failed");
        ChooseUpgrade(0);

        int progressBefore = ProgressScore();
        toastText = null;
        Vector3 start = actor.position;
        Vector3 blockedDrop = start + Vector3.right * 5f;
        Transform chunk = terrain[ChunkAt(blockedDrop)];
        if (!propObstacles.TryGetValue(chunk, out var obstacles))
            propObstacles.Add(chunk, obstacles = new List<Bounds>());
        // The closest the player can stand to this drop is outside magnet range.
        obstacles.Add(new Bounds(blockedDrop, new Vector3(6f, 2f, 6f)));
        try
        {
            DropLoot(new Enemy { Elite = true }, blockedDrop - Vector3.right * .6f);
            Pickup chest = pickups.Find(p => p.Kind == PickupKind.Chest);
            if (chest == null || PropOverlap(chest.Root.position, .33f) > 0f)
                throw new Exception("Elite chest dropped inside a solid prop");
            Vector3 landing = chest.Root.position;
            actor.position = new Vector3(landing.x, start.y, landing.z);
            MovePickups(.01f);
        }
        finally
        {
            actor.position = start;
            obstacles.RemoveAt(obstacles.Count - 1);
        }
        if (pickups.Exists(p => p.Kind == PickupKind.Chest)) throw new Exception("Chest was not opened");
        if (phase == Phase.Upgrade)
        {
            if (!chestChoice || offers.Count != 3) throw new Exception("Chest did not offer three cards");
            ChooseUpgrade(0);
            if (chestChoice || phase != Phase.Playing) throw new Exception("Chest choice did not close");
        }
        else if (toastText == null) throw new Exception("Chest jackpot gave no notice");
        if (ProgressScore() <= progressBefore) throw new Exception("Chest gave no reward");

        hp = 1f;
        DropSpecial(PickupKind.Heal, actor.position);
        MovePickups(.01f);
        if (hp <= 1f) throw new Exception("Healing drop failed");

        DropExperience(actor.position + Vector3.right * 20f, 1);
        DropSpecial(PickupKind.Magnet, actor.position);
        MovePickups(.01f);
        if (!pickups.Exists(p => p.Kind == PickupKind.Experience && p.Pulling)) throw new Exception("Magnet drop failed");

        for (int i = pickups.Count; i < MaxLooseGems + 5; i++) DropExperience(actor.position + Vector3.right * 30f, 1);
        if (pickups.Count != MaxLooseGems + 1 || overflowGem == null || overflowGem.Value != 5)
            throw new Exception("Gems past the cap were not merged");

        SpawnElite(actor.position + Vector3.forward * 3f);
        Enemy elite = enemies[^1];
        if (!elite.Elite || elite.MaxHealth < 100f) throw new Exception("Elite enemy failed");
        Hurt(elite, 100000f);
        if (!pickups.Exists(p => p.Kind == PickupKind.Chest)) throw new Exception("Elite did not drop a chest");

        int enemiesBefore = enemies.Count;
        nextRingEventTime = elapsed;
        UpdateWaves(0f);
        if (enemies.Count <= enemiesBefore) throw new Exception("Ring wave event failed");
    }
}
