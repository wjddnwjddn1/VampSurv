using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

// Genre benchmark additions (DRG: Survivor, Vampire Survivors Arcanas/Seal/Skip,
// Brotato Keystone trade-offs, Death Must Die Dash triggers):
// - 4th card RollOffers fix + enhanced Loadout (starting skills + specialized gear perks)
// - Rare Field Veins (Gold Shard Vein, Volatile Shock Node), Cursed Shrine, Orbital Supply Drill Pod
// - 6 Keystone Core Relics (광산 코어 각성) + Elemental Detonation reactions
// - 3 Dash Trigger Synergies + Collection Pre-Run Seal (봉인) + Level-Up Skip (건너뛰기)
public sealed partial class CrystalSurvivor
{
    [SerializeField] private GameObject cursedShrineModel, supplyDrillPodModel, goldShardVeinModel, volatileShockNodeModel;

    private enum CoreRelic
    {
        RicochetPrism,
        SiegeOverclock,
        ElementalDetonator,
        BloodstoneFury,
        SingularityCore,
        MidasExtractor
    }

    private enum FieldVeinKind { GoldShardVein, VolatileShockNode }

    private const int MaxCoreRelics = 3;
    private const int MaxSealedEntries = 4;
    private const string CollectionSealKey = "crystal-collection-sealed-v1";
    private const float VeinRadius = .88f;
    private const float ShrineRadius = 2.15f;
    private const float ShrineHoldTime = 2.0f;
    private const float DrillWarningTime = 2.2f;
    private const float DrillBlastRadius = 2.8f;
    private const float DrillPickupRadius = 2.1f;
    private const float DrillCacheLifetime = 35f;
    private const float DrillClaimedModelLifetime = 6f;
    private const float DrillDespawnDistance = 54f;
    private const int CoreBlastLimit = 24;

    private sealed class FieldVein
    {
        public Transform Root, Core;
        public FieldVeinKind Kind;
        public float Age;
    }

    private sealed class CursedShrine
    {
        public Transform Root, Obelisk;
        public Vector3 Position;
        public float Progress, Age;
    }

    private sealed class SupplyDrillDrop
    {
        public Transform Root, Pod, WarningRing, CacheRing;
        public Vector3 Position;
        public float Timer, TotalTime;
        public bool Landed, Claimed;
    }

    private static readonly (string Name, string Tag, string Detail, Color Color)[] CoreRelicCatalog =
    {
        ("도탄 프리즘", "코어 각성 · 투사체", "직사 탄환이 적중 시 주변 다른 적에게 1회 도탄 (피해 75%)", new Color(.45f, .92f, 1f)),
        ("시즈 발진기", "코어 각성 · 진지", "정지 유지 시 무기 공격 빈도 +45%, 스킬 시전 빈도 +27% 및 보호막 충전 (최대 20)", new Color(.42f, .96f, .78f)),
        ("원소 연쇄 폭발", "코어 각성 · 반응", "빙결+화상 동시 부여 시 융해 폭발 · 침식 출혈 4중첩 시 혈류 파열 광역 피해", new Color(1f, .54f, .24f)),
        ("혈석 광전사", "코어 각성 · 광전", "잃은 체력 비례 피해 최대 +65% 증가 · 적 15마리 처치마다 체력 2 회복", new Color(1f, .38f, .48f)),
        ("중력 분쇄장", "코어 각성 · 치명", "치명타 적중 시 주변 적을 끌어당기고 비전 충격파 발생 (재사용 1.2초)", new Color(.84f, .52f, 1f)),
        ("황금 채굴자", "코어 각성 · 자원", "수집 반경 +35% · 광맥·정예·보스 영구 조각 증가 · 상자 3보상 대박 확률 2.5배", new Color(1f, .80f, .32f))
    };

    private static readonly string[] BenchmarkGearPerks =
    {
        "표준 광부 무장",
        "전투 시작 보호막 18 · 피격 무적 +0.25초",
        "수정 흡수 속도 +35% · 회복 효율 +20%",
        "대시 재사용 대기시간 -20%",
        "개전 8초간 시전 빈도 +25% 과부하",
        "정예 및 보스 대상 피해 +15%",
        "보스 처치마다 영구 수정 조각 +5 즉시 획득"
    };

    private readonly struct PendingCoreBlast
    {
        public readonly Vector3 Center;
        public readonly float Radius, Damage;
        public readonly string Source;
        public readonly SkillTag Tags;
        public readonly Color Color;

        public PendingCoreBlast(Vector3 center, float radius, float damage, string source, SkillTag tags, Color color)
        {
            Center = center;
            Radius = radius;
            Damage = damage;
            Source = source;
            Tags = tags;
            Color = color;
        }
    }

    private readonly List<CoreRelic> ownedCoreRelics = new();
    private readonly SoulstoneRarity[] ownedCoreRarities = new SoulstoneRarity[6];
    private readonly List<PendingCoreBlast> pendingCoreBlasts = new();
    private readonly List<Enemy> deferredElementalReactions = new();
    private Enemy deferredSingularityTarget;
    private readonly HashSet<int> offeredCoreMilestones = new();
    private readonly List<FieldVein> activeFieldVeins = new();
    private readonly HashSet<(CollectionKind Kind, string Id)> collectionSealed = new();
    private CursedShrine activeShrine;
    private SupplyDrillDrop activeDrillDrop;
    private Transform claimedDrillRoot;
    private float claimedDrillUntil;

    private Phase skillsReturnPhase = Phase.Collection;
    private bool coreAwakeningChoice, milestoneCoreOfferActive, triggeringCoreReaction, sealsLoaded, sealTestingOverride;
    private float nextVeinTime, nextShrineTime, nextDrillTime;
    private float stationaryTime, singularityReadyAt, gearOpeningHasteUntil;
    private float dashVoltDamage, dashReloadSeconds, dashReloadHaste, dashShockwaveDamage;
    private float dashBuffUntil, dashBuffHaste, dashBuffCrit;
    private int bloodstoneKillCounter;

    private bool HasCoreRelic(CoreRelic relic) => ownedCoreRelics.Contains(relic);
    private SoulstoneRarity CoreRelicRarity(CoreRelic relic)
    {
        SoulstoneRarity r = ownedCoreRarities[(int)relic];
        return r < SoulstoneRarity.Rare ? SoulstoneRarity.Rare : r;
    }
    private float CoreRelicScale(CoreRelic relic) => CoreRarityScale(CoreRelicRarity(relic));

    private static float CoreRarityScale(SoulstoneRarity rarity) => rarity switch
    {
        SoulstoneRarity.Legendary => 1.65f,
        SoulstoneRarity.Epic => 1.30f,
        _ => 1.0f
    };

    private static int SiegeShieldCap(SoulstoneRarity rarity) => rarity switch
    {
        SoulstoneRarity.Legendary => 34,
        SoulstoneRarity.Epic => 26,
        _ => 20
    };

    private static int PackCoreRelicOffer(CoreRelic relic, SoulstoneRarity rarity) =>
        ((int)relic & 0xFF) | ((int)rarity << 8);

    private static (CoreRelic Relic, SoulstoneRarity Rarity) UnpackCoreRelicOffer(int packed)
    {
        int idx = Mathf.Clamp(packed & 0xFF, 0, CoreRelicCatalog.Length - 1);
        int r = packed >> 8;
        SoulstoneRarity rarity = r <= 0 ? SoulstoneRarity.Rare : (SoulstoneRarity)Mathf.Clamp(r, 1, 3);
        return ((CoreRelic)idx, rarity);
    }

    private static (string Label, Color Color) CoreRelicCategory(CoreRelic relic) => relic switch
    {
        CoreRelic.RicochetPrism => ("투사체", new Color(.45f, .92f, 1f)),
        CoreRelic.SiegeOverclock => ("진지", new Color(.42f, .96f, .78f)),
        CoreRelic.ElementalDetonator => ("원소반응", new Color(1f, .54f, .24f)),
        CoreRelic.BloodstoneFury => ("광전", new Color(1f, .40f, .50f)),
        CoreRelic.SingularityCore => ("치명", new Color(.84f, .52f, 1f)),
        _ => ("자원", new Color(1f, .82f, .34f))
    };

    private bool CollectionSealActive => (!smokeTesting && !balanceTesting || sealTestingOverride) && collectionSealed.Count > 0;
    private bool CanSkipLevelUp => phase == Phase.Upgrade && !chestChoice && !coreAwakeningChoice;
    private const float SiegeAttackHaste = .45f;

    private float BenchmarkCastHasteBonus
    {
        get
        {
            float bonus = 0f;
            if (HasCoreRelic(CoreRelic.SiegeOverclock) && stationaryTime >= .25f) bonus += SiegeAttackHaste * CoreRelicScale(CoreRelic.SiegeOverclock);
            if (elapsed < dashBuffUntil) bonus += dashBuffHaste;
            if (!smokeTesting && !balanceTesting && elapsed < gearOpeningHasteUntil) bonus += .25f;
            return bonus;
        }
    }

    private float BenchmarkMagnetMultiplier => HasCoreRelic(CoreRelic.MidasExtractor) ? 1f + .35f * CoreRelicScale(CoreRelic.MidasExtractor) : 1f;
    private float BenchmarkCritChanceBonus => elapsed < dashBuffUntil ? dashBuffCrit : 0f;
    private float BenchmarkDashCooldownScale => !smokeTesting && !balanceTesting && equippedGear == 3 ? .80f : 1f;
    private float BenchmarkExtraInvuln => !smokeTesting && !balanceTesting && equippedGear == 1 ? .25f : 0f;
    private float BenchmarkHealScale => !smokeTesting && !balanceTesting && equippedGear == 2 ? 1.20f : 1f;
    private float BenchmarkPickupSpeedScale => !smokeTesting && !balanceTesting && equippedGear == 2 ? 1.35f : 1f;

    private float BenchmarkDamageMultiplier(Enemy target)
    {
        float mult = 1f;
        if (HasCoreRelic(CoreRelic.BloodstoneFury) && maxHp > 1f)
        {
            float missing = Mathf.Clamp01(1f - hp / maxHp);
            mult *= 1f + missing * .60f * CoreRelicScale(CoreRelic.BloodstoneFury);
        }
        if (!smokeTesting && !balanceTesting && equippedGear == 5 && target != null && (target.Elite || target.Kind == 2))
            mult *= 1.15f;
        return mult;
    }

    private void OpenSkillsFrom(Phase returnPhase)
    {
        skillsReturnPhase = returnPhase;
        skillLoadoutMessage = null;
        phase = Phase.Skills;
    }

    private void ResetBenchmarkRun()
    {
        ownedCoreRelics.Clear();
        Array.Clear(ownedCoreRarities, 0, ownedCoreRarities.Length);
        pendingCoreBlasts.Clear();
        deferredElementalReactions.Clear();
        deferredSingularityTarget = null;
        offeredCoreMilestones.Clear();
        coreAwakeningChoice = false;
        milestoneCoreOfferActive = false;
        triggeringCoreReaction = false;
        stationaryTime = 0f;
        singularityReadyAt = 0f;
        gearOpeningHasteUntil = 0f;
        dashVoltDamage = dashReloadSeconds = dashReloadHaste = dashShockwaveDamage = 0f;
        dashBuffUntil = dashBuffHaste = dashBuffCrit = 0f;
        bloodstoneKillCounter = 0;

        nextVeinTime = 22f;
        nextShrineTime = endlessMode ? 65f : 42f;
        nextDrillTime = endlessMode ? 55f : 46f;

        if (!smokeTesting && !balanceTesting)
        {
            switch (equippedGear)
            {
                case 1:
                    ApplyShield(18f, 18f);
                    break;
                case 4:
                    gearOpeningHasteUntil = 8f;
                    break;
            }
        }
    }

    private void ClearBenchmarkActors()
    {
        foreach (FieldVein vein in activeFieldVeins) Remove(vein.Root);
        activeFieldVeins.Clear();
        if (activeShrine != null)
        {
            Remove(activeShrine.Root);
            activeShrine = null;
        }
        ClearActiveDrillDrop();
        Remove(claimedDrillRoot);
        claimedDrillRoot = null;
    }

    private void ClearActiveDrillDrop()
    {
        if (activeDrillDrop == null) return;
        Remove(activeDrillDrop.WarningRing);
        Remove(activeDrillDrop.Root);
        activeDrillDrop = null;
    }

    private void AwardLiveShards(int amount)
    {
        if (amount <= 0) return;
        int scaled = Mathf.Max(1, Mathf.RoundToInt(amount * (1f + .1f * MetaLevel(9))));
        if (smokeTesting || balanceTesting) return;
        shardBank = ShardBank + scaled;
        if (capturingUi) return;
        PlayerPrefs.SetInt(ShardKey, shardBank);
        PlayerPrefs.Save();
    }

    // ---------- Loadout Screen Enhancement ----------

    private void DrawEnhancedLoadout()
    {
        Fill(guiScreenBounds, new(.018f, .027f, .049f, .88f));
        Card(new(160, 44, 960, 632), new(.06f, .104f, .15f), 22f);
        Label(new(198, 64, 480, 46), "탐사 장비 · 출격 준비", 36, Text, true);
        Label(new(200, 110, 500, 26), "장비 1종과 선장착 액티브 스킬 최대 2종을 조합해 출격합니다.", 15, Muted);

        // Starting Active Skills Preview Box (Top-Right)
        Rect skillPanel = new(706, 62, 376, 74);
        RoundFill(skillPanel, new(.09f, .15f, .23f), 14f);
        Label(new(skillPanel.x + 12, skillPanel.y + 6, 190, 20), "선장착 액티브 스킬", 13, Mint, true);
        for (int s = 0; s < 2; s++)
        {
            int idx = equippedSkills[s];
            Rect chip = new(skillPanel.x + 12 + s * 114, skillPanel.y + 30, 108, 34);
            RoundFill(chip, idx >= 0 ? new(.15f, .26f, .32f) : new(.07f, .11f, .17f), 10f);
            if (idx >= 0)
            {
                Rect iconRect = new(chip.x + 5, chip.y + 4, 26, 26);
                if (!DrawIcon(SkillIconId(idx), iconRect, 1f))
                {
                    Texture2D glyph = GetSkillGlyphIcon(idx);
                    if (glyph) GUI.DrawTexture(iconRect, glyph, ScaleMode.ScaleToFit, true);
                }
                string sName = SkillCatalog[idx].Name;
                if (sName.Length > 5) sName = sName.Substring(0, 5);
                Label(new(chip.x + 34, chip.y, 70, 34), sName, 12, Text, true);
            }
            else Label(chip, $"슬롯 {s + 1} 비어있음", 11, Muted, false, TextAnchor.MiddleCenter);
        }
        if (Button(new(skillPanel.x + 244, skillPanel.y + 16, 120, 44), "스킬 변경", Mint, Ink))
            OpenSkillsFrom(Phase.Loadout);

        for (int i = 0; i < Gear.Length; i++)
        {
            bool available = IsGearAvailable(i);
            bool equipped = equippedGear == i;
            var item = Gear[i];
            Rect row = new(198, 152 + i * 64, 884, 56);
            if (loadoutCursor == i)
                RoundFill(new(row.x - 2f, row.y - 2f, row.width + 4f, row.height + 4f), Mint, 16f);
            Color background = equipped ? new(.19f, .33f, .36f) : loadoutCursor == i ? new(.14f, .21f, .31f) : new(.10f, .15f, .23f);
            if (available)
            {
                if (Button(row, "", background, Text)) EquipGear(i);
            }
            else Fill(row, background);
            Rect iconRect = new(row.x + 12, row.y + 10, 36, 36);
            if (!DrawIcon($"gear_{i}", iconRect, available ? 1f : .45f))
            {
                Texture2D gearIcon = GetGearGlyphIcon(i);
                if (gearIcon) GUI.DrawTexture(iconRect, gearIcon, ScaleMode.ScaleToFit, true);
            }
            Label(new(row.x + 60, row.y + 6, 200, 24), $"{i + 1}  {item.Name}", 18, available ? Text : Muted, true);
            Label(new(row.x + 60, row.y + 30, 560, 20), $"{item.Bonus}  ·  특수: {BenchmarkGearPerks[i]}", 13, equipped ? Mint : Muted);
            string status = equipped ? "장착 중" : available ? "장착 가능" : item.Requirement;
            Label(new(row.x + 630, row.y, 236, row.height), status, 14, equipped ? Gold : available ? Mint : Muted,
                equipped, TextAnchor.MiddleRight);
        }
        if (Button(new(198, 612, 184, 44), "돌아가기", Mint, Ink)) phase = Phase.Menu;
    }

    // ---------- Field Objectives: Rare Veins, Cursed Shrine, Orbital Supply Drill ----------

    private void UpdateBenchmarkSystems(float dt, bool moving)
    {
        for (int i = 0; i < enemies.Count; i++)
            if (enemies[i].ReactionCooldown > 0f)
                enemies[i].ReactionCooldown = Mathf.Max(0f, enemies[i].ReactionCooldown - dt);

        if (!moving && !Dashing)
        {
            stationaryTime += dt;
            if (HasCoreRelic(CoreRelic.SiegeOverclock) && stationaryTime >= .35f)
            {
                ExpireShield();
                float maxShield = SiegeShieldCap(CoreRelicRarity(CoreRelic.SiegeOverclock));
                float recharge = 4.2f * CoreRelicScale(CoreRelic.SiegeOverclock) * dt;
                ApplyShield(Mathf.Min(maxShield, shieldCharge + recharge), 1.5f);
            }
        }
        else stationaryTime = 0f;

        UpdateFieldVeins(dt);
        UpdateCursedShrine(dt);
        if (phase != Phase.Playing) return;
        UpdateSupplyDrillPod(dt);
    }

    private void UpdateFieldVeins(float dt)
    {
        if (!smokeTesting && (!balanceTesting || balanceIncludeBenchmark) && !BossFight && elapsed >= nextVeinTime)
        {
            nextVeinTime = elapsed + Random.Range(28f, 40f);
            if (activeFieldVeins.Count < 2)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                Vector3 spot = FindObjectiveSpace(actor.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(9f, 14f));
                FieldVeinKind kind = Random.value < .52f ? FieldVeinKind.GoldShardVein : FieldVeinKind.VolatileShockNode;
                SpawnFieldVein(kind, spot);
            }
        }

        for (int i = activeFieldVeins.Count - 1; i >= 0; i--)
        {
            FieldVein vein = activeFieldVeins[i];
            Vector3 offset = vein.Root.position - actor.position;
            offset.y = 0f;
            if (offset.sqrMagnitude > 52f * 52f)
            {
                Remove(vein.Root);
                activeFieldVeins.RemoveAt(i);
                continue;
            }
            vein.Age += dt;
            if (vein.Core)
            {
                float pulse = 1f + Mathf.Sin(vein.Age * 4.5f) * .12f;
                vein.Core.localScale = new Vector3(.32f, .56f, .32f) * pulse;
                vein.Core.Rotate(0f, 65f * dt, 0f);
            }
            if (offset.sqrMagnitude < (VeinRadius + .42f) * (VeinRadius + .42f))
                BreakFieldVein(i);
        }
    }

    private void SpawnFieldVein(FieldVeinKind kind, Vector3 position)
    {
        position.y = 0f;
        var root = new GameObject(kind == FieldVeinKind.GoldShardVein ? "Gold shard vein" : "Volatile shock node").transform;
        root.position = position;
        Color accent = kind == FieldVeinKind.GoldShardVein ? Gold : Sky;
        GameObject prefab = kind == FieldVeinKind.GoldShardVein ? goldShardVeinModel : volatileShockNodeModel;
        if (prefab)
            SpawnModel(prefab, Vector3.zero, 1.35f, root, accent, false);
        else
            Rock(Vector3.zero, 1.15f, root, accent);

        AddBlobShadow(root, 1.45f);
        Transform ring = MakeCircle(Vector3.zero, accent);
        ring.SetParent(root, false);
        ring.localScale = new Vector3(1.05f, 1f, 1.05f);

        Transform core = Shape("Vein core", PrimitiveType.Sphere, new Vector3(0f, .95f, 0f), new Vector3(.32f, .56f, .32f), accent, root);
        if (experienceCrystalMesh) core.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
        core.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        SetShotGlow(core, accent * .65f);

        activeFieldVeins.Add(new FieldVein { Root = root, Core = core, Kind = kind });
    }

    private void HitBenchmarkVeins(Vector3 center, float range)
    {
        for (int i = activeFieldVeins.Count - 1; i >= 0; i--)
        {
            Vector3 offset = activeFieldVeins[i].Root.position - center;
            offset.y = 0f;
            float reach = range + VeinRadius;
            if (offset.sqrMagnitude < reach * reach) BreakFieldVein(i);
        }
    }

    private void BreakFieldVein(int index)
    {
        FieldVein vein = activeFieldVeins[index];
        activeFieldVeins.RemoveAt(index);
        Vector3 origin = vein.Root.position;
        Remove(vein.Root);
        PlaySfx(shatterSound, .65f, .12f);

        if (vein.Kind == FieldVeinKind.GoldShardVein)
        {
            int shards = HasCoreRelic(CoreRelic.MidasExtractor) ? 6 : 4;
            AwardLiveShards(shards);
            for (int i = 0; i < 4; i++) DropExperience(origin, 3);
            if (FxReady)
            {
                FxFlash(origin + Vector3.up * .5f, Gold, 2.1f, .14f);
                FxSparkle(origin + Vector3.up * .5f, 16, Gold, 1.1f);
                FxShockwave(origin, 2.2f, Gold, .32f, .26f);
            }
            ShowToast($"황금 원석 채굴!  영구 수정 조각 +{shards}");
        }
        else
        {
            const float novaRadius = 5.5f;
            string saved = damageSource;
            SkillTag savedTags = currentDamageTags;
            damageSource = "과충전 뇌전핵";
            currentDamageTags = SkillTag.Area | SkillTag.Shock | SkillTag.Frost;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                if (i >= enemies.Count) continue;
                Enemy e = enemies[i];
                if ((e.Root.position - origin).sqrMagnitude > novaRadius * novaRadius) continue;
                e.SlowTime = Mathf.Max(e.SlowTime, 3.2f);
                ApplyShock(e, 1.1f);
                Hurt(e, 95f);
            }
            damageSource = saved;
            currentDamageTags = savedTags;
            PlaySfx(boomSound, .6f, .15f);
            Shake(.16f, .15f);
            if (FxReady)
            {
                FxFrost(origin, novaRadius, Sky);
                FxShockwave(origin, novaRadius, ShockYellow, .38f, .32f);
                FxSparkle(origin + Vector3.up * .5f, 18, Sky, 1.6f);
            }
            else Ring(origin, novaRadius, Sky);
            ShowToast("과충전 뇌전핵 폭발! 주변 적 감전·빙결");
        }
    }

    private void UpdateCursedShrine(float dt)
    {
        if (activeShrine == null)
        {
            if (!smokeTesting && (!balanceTesting || balanceIncludeBenchmark) && !BossFight && elapsed >= nextShrineTime)
            {
                nextShrineTime = elapsed + Random.Range(85f, 110f);
                float angle = Random.Range(0f, Mathf.PI * 2f);
                Vector3 spot = FindObjectiveSpace(actor.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(11f, 15f));
                SpawnCursedShrine(spot);
                ShowToast("심연의 공명 제단 발견! 제단 해방 시 광산 코어 각성");
            }
            return;
        }

        activeShrine.Age += dt;
        if (activeShrine.Obelisk)
        {
            activeShrine.Obelisk.localPosition = Vector3.up * (.22f + Mathf.Sin(activeShrine.Age * 2.6f) * .08f);
            activeShrine.Obelisk.Rotate(0f, 34f * dt, 0f);
        }

        Vector3 offset = actor.position - activeShrine.Position;
        offset.y = 0f;
        if (offset.sqrMagnitude > 56f * 56f)
        {
            Remove(activeShrine.Root);
            activeShrine = null;
            return;
        }

        if (offset.sqrMagnitude <= ShrineRadius * ShrineRadius)
        {
            activeShrine.Progress += dt;
            SetShrineRing(activeShrine.Root, activeShrine.Progress / ShrineHoldTime, new Color(.82f, .46f, 1f));
            if (FxReady && Random.value < dt * 12f)
                FxSparkle(activeShrine.Position + Vector3.up * .9f, 2, GravityViolet, .85f);
            if (activeShrine.Progress >= ShrineHoldTime)
                CompleteCursedShrine();
        }
        else if (activeShrine.Progress > 0f)
        {
            activeShrine.Progress = Mathf.Max(0f, activeShrine.Progress - dt * 1.5f);
            SetShrineRing(activeShrine.Root, activeShrine.Progress / ShrineHoldTime, new Color(.82f, .46f, 1f));
        }
    }

    private void SpawnCursedShrine(Vector3 position)
    {
        position.y = 0f;
        if (activeShrine != null) Remove(activeShrine.Root);
        Transform ring = MakeCircle(position, new Color(.36f, .22f, .48f));
        ring.name = "Cursed resonance shrine";
        ring.localScale = new Vector3(ShrineRadius, 1f, ShrineRadius);

        var holder = new GameObject("Shrine holder").transform;
        holder.SetParent(ring, false);
        holder.localScale = new Vector3(1f / ShrineRadius, 1f, 1f / ShrineRadius);

        Transform obelisk = cursedShrineModel
            ? SpawnModel(cursedShrineModel, Vector3.zero, 2.05f, holder, GravityViolet, false)
            : Rock(Vector3.zero, 1.6f, holder, GravityViolet);
        AddBlobShadow(holder, 1.9f);

        activeShrine = new CursedShrine { Root = ring, Obelisk = obelisk, Position = position };
    }

    private void SetShrineRing(Transform ring, float progress, Color activeColor)
    {
        Material ready = Paint(activeColor);
        Material dim = Paint(new Color(.32f, .20f, .44f));
        int lit = Mathf.CeilToInt(Mathf.Clamp01(progress) * 24);
        for (int i = 0; i < 24 && i < ring.childCount; i++)
            if (ring.GetChild(i).TryGetComponent<Renderer>(out var r))
                r.sharedMaterial = i < lit ? ready : dim;
    }

    private void CompleteCursedShrine()
    {
        Vector3 pos = activeShrine.Position;
        Remove(activeShrine.Root);
        activeShrine = null;

        int eliteCount = Mathf.Min(2, EnemyLimit - enemies.Count);
        for (int i = 0; i < eliteCount; i++)
        {
            float angle = i * Mathf.PI + .4f;
            Vector3 spawnPos = FindObjectiveSpace(pos + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 4.8f);
            SpawnElite(spawnPos);
        }

        PlayJingle(evolveJingle, .58f);
        Shake(.24f, .2f);
        if (FxReady)
        {
            FxShockwave(pos, 4.2f, GravityViolet, .45f, .35f);
            FxSparkle(pos + Vector3.up * .8f, 22, GravityViolet, 1.4f);
        }
        else Ring(pos, 4.2f, GravityViolet);
        ShowBanner("심연의 제단 해방!", eliteCount > 0 ? "정예 수호자 출현 · 광산 코어 각성 획득" : "광산 코어 각성 획득", GravityViolet);
        OpenCoreAwakeningChoice();
    }

    private void UpdateSupplyDrillPod(float dt)
    {
        if (claimedDrillRoot && elapsed >= claimedDrillUntil)
        {
            Remove(claimedDrillRoot);
            claimedDrillRoot = null;
        }
        if (activeDrillDrop == null)
        {
            if (!smokeTesting && (!balanceTesting || balanceIncludeBenchmark) && !BossFight && (endlessMode || chapter >= 1) && elapsed >= nextDrillTime)
            {
                nextDrillTime = elapsed + Random.Range(62f, 82f);
                float angle = Random.Range(0f, Mathf.PI * 2f);
                Vector3 target = FindObjectiveSpace(actor.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * Random.Range(7f, 11f));
                SpawnSupplyDrillPod(target);
                ShowToast("궤도 보급 드릴 낙하 중! 착륙 지점으로 적을 유인하세요");
            }
            return;
        }

        Vector3 dist = actor.position - activeDrillDrop.Position;
        dist.y = 0f;
        if (dist.sqrMagnitude > DrillDespawnDistance * DrillDespawnDistance)
        {
            ClearActiveDrillDrop();
            return;
        }
        if (!activeDrillDrop.Landed)
        {
            activeDrillDrop.Timer -= dt;
            float progress = Mathf.Clamp01(1f - activeDrillDrop.Timer / activeDrillDrop.TotalTime);
            UpdateWarning(activeDrillDrop.WarningRing, progress, false);
            if (activeDrillDrop.Pod)
            {
                float dropY = Mathf.Lerp(15f, 0f, progress * progress);
                activeDrillDrop.Pod.localPosition = Vector3.up * dropY;
                activeDrillDrop.Pod.Rotate(0f, 320f * dt, 0f);
            }
            if (activeDrillDrop.Timer > 0f) return;

            activeDrillDrop.Landed = true;
            activeDrillDrop.Timer = DrillCacheLifetime;
            Remove(activeDrillDrop.WarningRing);
            activeDrillDrop.WarningRing = null;
            if (activeDrillDrop.Pod)
            {
                activeDrillDrop.Pod.localPosition = Vector3.zero;
                activeDrillDrop.Pod.localRotation = Quaternion.Euler(0f, 28f, 0f);
            }

            Vector3 impact = activeDrillDrop.Position;
            string saved = damageSource;
            SkillTag savedTags = currentDamageTags;
            damageSource = "궤도 보급 드릴";
            currentDamageTags = SkillTag.Area | SkillTag.Physical;
            AreaHit(impact, DrillBlastRadius, 320f, Gold, showRing: !FxReady);
            damageSource = saved;
            currentDamageTags = savedTags;

            PlaySfx(boomSound, .78f, -.08f);
            Shake(.30f, .24f);
            if (FxReady)
            {
                FxExplosion(impact, DrillBlastRadius, Gold);
                FxShockwave(impact, DrillBlastRadius * 1.25f, Gold, .42f, .35f);
                FxDust(impact, 2.4f, 10, new Color(.65f, .58f, .48f));
            }

            activeDrillDrop.CacheRing = MakeCircle(impact, Mint);
            activeDrillDrop.CacheRing.SetParent(activeDrillDrop.Root, true);
            activeDrillDrop.CacheRing.localScale = new Vector3(DrillPickupRadius, 1f, DrillPickupRadius);
            return;
        }

        activeDrillDrop.Timer -= dt;
        if (activeDrillDrop.Timer <= 0f)
        {
            ClearActiveDrillDrop();
            return;
        }

        if (dist.sqrMagnitude > DrillPickupRadius * DrillPickupRadius) return;

        SupplyDrillDrop claimed = activeDrillDrop;
        claimed.Claimed = true;
        activeDrillDrop = null;
        Remove(claimed.CacheRing);
        Remove(claimedDrillRoot);
        claimedDrillRoot = claimed.Root;
        claimedDrillUntil = elapsed + DrillClaimedModelLifetime;
        hp = Mathf.Min(maxHp, hp + maxHp * .30f * BenchmarkHealScale);
        foreach (Pickup gem in pickups)
            if (gem.Kind == PickupKind.Experience) gem.Pulling = true;
        AwardLiveShards(3);
        PlaySfx(chimeSound, .65f, .05f);
        if (FxReady)
        {
            FxHeal(actor.position, Mint);
            FxShockwave(claimed.Position, 2.6f, Mint, .32f, .24f);
        }
        ShowToast("보급 드릴 회수! 체력 회복 · 자석 회수 · 수정 조각 +3");
    }

    private void SpawnSupplyDrillPod(Vector3 position)
    {
        position.y = 0f;
        ClearActiveDrillDrop();
        var root = new GameObject("Orbital supply drill pod").transform;
        root.position = position;
        Transform pod = supplyDrillPodModel
            ? SpawnModel(supplyDrillPodModel, Vector3.up * 15f, 1.95f, root, Gold, false)
            : Shape("Drill pod fallback", PrimitiveType.Cylinder, Vector3.up * 15f, new Vector3(.9f, 1.1f, .9f), Gold, root);
        AddBlobShadow(root, 1.85f);
        Transform warning = CreateTargetWarning(position, DrillBlastRadius, false);
        activeDrillDrop = new SupplyDrillDrop
        {
            Root = root,
            Pod = pod,
            WarningRing = warning,
            Position = position,
            Timer = DrillWarningTime,
            TotalTime = DrillWarningTime
        };
    }

    private void DrawBenchmarkMarkers()
    {
        if (activeShrine != null)
        {
            Color col = new(.84f, .52f, 1f);
            if (!DrawEdgeMarker(activeShrine.Position, "공명 제단", col))
            {
                Vector2 pt = WorldToGui(activeShrine.Position + Vector3.up * 2.2f, out bool vis);
                if (vis)
                {
                    Rect pill = new(pt.x - 54f, pt.y - 12f, 108f, 24f);
                    Card(pill, PanelColor, 10f);
                    Label(pill, activeShrine.Progress > 0f ? $"제단 {Mathf.RoundToInt(activeShrine.Progress / ShrineHoldTime * 100f)}%" : "공명 제단",
                        13, col, true, TextAnchor.MiddleCenter);
                }
            }
        }
        if (activeDrillDrop != null)
        {
            string title = activeDrillDrop.Landed ? "보급 드릴" : "드릴 낙하!";
            Color col = activeDrillDrop.Landed ? Mint : Gold;
            if (!DrawEdgeMarker(activeDrillDrop.Position, title, col))
            {
                Vector2 pt = WorldToGui(activeDrillDrop.Position + Vector3.up * 2.1f, out bool vis);
                if (vis)
                {
                    Rect pill = new(pt.x - 52f, pt.y - 12f, 104f, 24f);
                    Card(pill, PanelColor, 10f);
                    Label(pill, title, 13, col, true, TextAnchor.MiddleCenter);
                }
            }
        }
        for (int i = 0; i < activeFieldVeins.Count && i < 2; i++)
        {
            FieldVein vein = activeFieldVeins[i];
            DrawEdgeMarker(vein.Root.position, vein.Kind == FieldVeinKind.GoldShardVein ? "황금맥" : "뇌전핵",
                vein.Kind == FieldVeinKind.GoldShardVein ? Gold : Sky);
        }
    }

    // ---------- Keystone Core Relics (광산 코어 각성) & Combat Hooks ----------

    private bool TryRollMilestoneCoreOffers()
    {
        milestoneCoreOfferActive = false;
        if ((balanceTesting && !balanceIncludeBenchmark) || (capturingUi && !balanceTesting) || dailyRun.HasValue) return false;
        int nextLv = level + 1;
        if (nextLv is not (8 or 18) || ownedCoreRelics.Count >= MaxCoreRelics || offeredCoreMilestones.Contains(nextLv))
            return false;
        offeredCoreMilestones.Add(nextLv);
        milestoneCoreOfferActive = RollCoreRelicChoices(LevelUpOfferCount);
        return milestoneCoreOfferActive;
    }

    private bool RollCoreRelicChoices(int targetCount)
    {
        offers.Clear();
        var candidates = new List<CoreRelic>();
        foreach (CoreRelic relic in Enum.GetValues(typeof(CoreRelic)))
        {
            if (ownedCoreRelics.Contains(relic)) continue;
            if (!IsRewardOfferAllowed(new Offer(OfferKind.CoreRelic, PackCoreRelicOffer(relic, SoulstoneRarity.Rare)))) continue;
            candidates.Add(relic);
        }
        if (candidates.Count == 0 || ownedCoreRelics.Count >= MaxCoreRelics) return false;

        while (offers.Count < targetCount && candidates.Count > 0)
        {
            int idx = Random.Range(0, candidates.Count);
            SoulstoneRarity rarity = RollSoulstoneRarity(SoulstoneRarity.Rare);
            offers.Add(new Offer(OfferKind.CoreRelic, PackCoreRelicOffer(candidates[idx], rarity)));
            candidates.RemoveAt(idx);
        }
        FillCoreSoulstoneRewards(targetCount);
        return true;
    }

    private void FillCoreSoulstoneRewards(int targetCount)
    {
        if (offers.Count >= targetCount) return;
        SoulstoneMod[] epicPool = { SoulstoneMod.Multicast, SoulstoneMod.BonusProjectile, SoulstoneMod.AreaSize, SoulstoneMod.CastHaste, SoulstoneMod.CritMastery };
        int start = Random.Range(0, epicPool.Length);
        for (int i = 0; i < epicPool.Length && offers.Count < targetCount; i++)
        {
            SoulstoneMod mod = epicPool[(start + i) % epicPool.Length];
            var offer = new Offer(OfferKind.Soulstone, PackSoulstoneOffer(mod, SoulstoneRarity.Epic));
            if (IsRewardOfferAllowed(offer))
                offers.Add(new Offer(OfferKind.Soulstone, PackSoulstoneOffer(mod, RollSoulstoneRarity(SoulstoneRarity.Epic))));
        }
        while (offers.Count < targetCount) offers.Add(new Offer(OfferKind.Heal, offers.Count));
    }

    private void OpenCoreAwakeningChoice()
    {
        int offerCount = DailyOfferCount(3);
        if (!RollCoreRelicChoices(offerCount))
        {
            FillCoreSoulstoneRewards(offerCount);
            hp = Mathf.Min(maxHp, hp + maxHp * .30f * BenchmarkHealScale);
            AwardLiveShards(6);
        }
        upgradeShownAt = Time.unscaledTime;
        offerCursor = -1;
        lastCursorAxis = 0f;
        coreAwakeningChoice = true;
        chestChoice = false;
        phase = Phase.Upgrade;
    }

    private void ApplyCoreRelicOffer(int packed)
    {
        var (relic, rarity) = UnpackCoreRelicOffer(packed);
        int index = (int)relic;
        if (ownedCoreRelics.Contains(relic) || ownedCoreRelics.Count >= MaxCoreRelics) return;
        ownedCoreRelics.Add(relic);
        ownedCoreRarities[index] = rarity;
        var info = CoreRelicCatalog[index];
        Color col = SoulstoneRarityColor(rarity);
        PlayJingle(evolveJingle, .55f);
        if (actor && FxReady)
        {
            FxSparkle(actor.position + Vector3.up * .5f, 18, col, 1.2f);
            FxShockwave(actor.position, 2.8f, col, .35f, .28f);
        }
        ShowToast($"{SoulstoneRarityLabel(rarity)} 코어 장착 · {info.Name}!");
    }

    private (string Tag, string Name, string Detail, Color Color) DescribeCoreRelicOffer(int packed)
    {
        var (relic, rarity) = UnpackCoreRelicOffer(packed);
        int r = (int)rarity; // 1 = Rare, 2 = Epic, 3 = Legendary
        float siegeHaste = SiegeAttackHaste * CoreRarityScale(rarity);
        float siegeSkillHaste = siegeHaste * .6f; // SkillCooldownScale uses 60% of the cast haste bonus.
        Color col = SoulstoneRarityColor(rarity);
        string tag = $"{SoulstoneRarityLabel(rarity)} 코어";
        string detail = relic switch
        {
            CoreRelic.RicochetPrism => $"직사 탄환 적중 시 주변 적에게 {(r >= 3 ? 2 : 1)}회 도탄 (피해 {(r >= 3 ? 90 : r == 2 ? 82 : 75)}%)",
            CoreRelic.SiegeOverclock => $"정지 유지 시 무기 공격 빈도 +{siegeHaste * 100f:0.#}%, 스킬 시전 빈도 +{siegeSkillHaste * 100f:0.#}% 및 보호막 충전 (최대 {SiegeShieldCap(rarity)})",
            CoreRelic.ElementalDetonator => $"빙결+화상 융해 폭발 · 출혈 4중첩 침식 파열 (위력 +{(r == 3 ? 65 : r == 2 ? 30 : 0)}%)",
            CoreRelic.BloodstoneFury => $"잃은 체력 비례 피해 최대 +{(r == 3 ? 99 : r == 2 ? 78 : 60)}% · 적 {(r >= 3 ? 11 : r == 2 ? 13 : 15)}마리 처치마다 체력 {(r >= 3 ? 3 : 2)} 회복",
            CoreRelic.SingularityCore => $"치명타 시 주변 적 흡인 및 비전 충격파 (피해 +{(r == 3 ? 46 : r == 2 ? 36 : 28)}, 재사용 {(r >= 3 ? "0.9" : "1.1")}초)",
            _ => $"수집 반경 +{(r == 3 ? 58 : r == 2 ? 45 : 35)}% · 광맥·보스 조각 보너스 · 상자 3보상 대박 확률 {(r == 3 ? "3.5" : r == 2 ? "3.0" : "2.5")}배"
        };
        return (tag, CoreRelicCatalog[(int)relic].Name, detail, col);
    }

    private void DrawCoreRelicHud(float x, float y, bool compact)
    {
        if (ownedCoreRelics.Count == 0) return;
        for (int i = 0; i < ownedCoreRelics.Count; i++)
        {
            CoreRelic relic = ownedCoreRelics[i];
            int idx = (int)relic;
            var info = CoreRelicCatalog[idx];
            Color rCol = SoulstoneRarityColor(CoreRelicRarity(relic));
            if (compact)
            {
                Rect pill = new(x + i * 124f, y, 118f, 24f);
                RoundFill(pill, Fade(rCol, .22f), 12f);
                Texture2D icon = GetCoreRelicIcon(idx);
                if (icon) GUI.DrawTexture(new Rect(pill.x + 4f, pill.y + 2f, 20f, 20f), icon, ScaleMode.ScaleToFit, true);
                Label(new Rect(pill.x + 26f, pill.y, 88f, 24f), info.Name, 11, rCol, true);
            }
            else
            {
                Rect slot = new(x + i * 44f, y, 38f, 38f);
                RoundFill(new Rect(slot.x - 2f, slot.y - 2f, slot.width + 4f, slot.height + 4f), Fade(rCol, .85f), 11f);
                Card(slot, PanelLightColor, 9f);
                Texture2D icon = GetCoreRelicIcon(idx);
                if (icon) GUI.DrawTexture(new Rect(slot.x + 4f, slot.y + 4f, 30f, 30f), icon, ScaleMode.ScaleToFit, true);
            }
        }
    }

    private bool TryRicochetShot(Projectile shot, Enemy struckEnemy, Vector3 struckPos)
    {
        if (shot.RicochetsLeft <= 0) return false;
        Enemy nextTarget = null;
        float bestSqr = 7.5f * 7.5f;
        for (int i = 0; i < enemies.Count; i++)
        {
            Enemy candidate = enemies[i];
            if (candidate == struckEnemy || candidate.Health <= 0f) continue;
            Vector3 d = candidate.Root.position - struckPos;
            d.y = 0f;
            if (d.sqrMagnitude < bestSqr && d.sqrMagnitude > .01f)
            {
                bestSqr = d.sqrMagnitude;
                nextTarget = candidate;
            }
        }
        if (nextTarget == null) return false;

        shot.RicochetsLeft--;
        shot.IgnoreEnemy = struckEnemy;
        Vector3 dir = nextTarget.Root.position - struckPos;
        dir.y = 0f;
        shot.Direction = dir.normalized;
        float bounceMult = CoreRelicRarity(CoreRelic.RicochetPrism) switch
        {
            SoulstoneRarity.Legendary => .90f,
            SoulstoneRarity.Epic => .82f,
            _ => .75f
        };
        shot.Hit *= bounceMult;
        shot.Life = Mathf.Max(shot.Life, .55f);
        shot.Root.position = struckPos + shot.Direction * .42f + Vector3.up * .48f;
        shot.Root.rotation = Quaternion.LookRotation(shot.Direction);
        if (FxReady)
            FxLightning(struckPos + Vector3.up * .45f, struckPos + shot.Direction * 1.1f + Vector3.up * .45f, new Color(.45f, .92f, 1f), .07f);
        return true;
    }

    private void CheckElementalReactions(Enemy enemy)
    {
        if (triggeringCoreReaction || enemy == null || enemy.Health <= 0f || enemy.ReactionCooldown > 0f) return;
        if (!HasCoreRelic(CoreRelic.ElementalDetonator)) return;

        float detScale = CoreRelicScale(CoreRelic.ElementalDetonator);
        // 1) Melt Blast: Frost + Burn simultaneous
        if (enemy.SlowTime > 0f && enemy.BurnTime > 0f)
        {
            if (!TryQueueCoreBlast(enemy.Root.position, 2.6f, 68f * detScale, "융해 폭발",
                SkillTag.Area | SkillTag.Fire | SkillTag.Frost, new Color(1f, .62f, .30f)))
            {
                if (!deferredElementalReactions.Contains(enemy)) deferredElementalReactions.Add(enemy);
                return;
            }
            enemy.SlowTime = 0f;
            enemy.BurnTime = 0f;
            enemy.BurnDps = 0f;
            enemy.ReactionCooldown = .8f;
            return;
        }

        // 2) Erosion Rupture: 4+ Bleed stacks
        if (enemy.BleedStacks >= 4)
        {
            if (!TryQueueCoreBlast(enemy.Root.position, 2.4f, 56f * detScale, "침식 파열",
                SkillTag.Area | SkillTag.Physical, new Color(1f, .32f, .44f)))
            {
                if (!deferredElementalReactions.Contains(enemy)) deferredElementalReactions.Add(enemy);
                return;
            }
            enemy.BleedStacks = 0;
            enemy.BleedTime = 0f;
            enemy.ReactionCooldown = .65f;
        }
    }

    private bool TryQueueCoreBlast(Vector3 center, float radius, float baseDamage, string sourceName, SkillTag tags, Color color)
    {
        if (pendingCoreBlasts.Count >= CoreBlastLimit) return false;
        pendingCoreBlasts.Add(new PendingCoreBlast(center, radius, baseDamage, sourceName, tags, color));
        return true;
    }

    private void RetryDeferredCoreReactions()
    {
        int retried = 0;
        while (retried < deferredElementalReactions.Count && pendingCoreBlasts.Count < CoreBlastLimit)
        {
            Enemy enemy = deferredElementalReactions[retried++];
            if (enemies.Contains(enemy)) CheckElementalReactions(enemy);
        }
        deferredElementalReactions.RemoveRange(0, retried);
        if (deferredSingularityTarget == null || pendingCoreBlasts.Count >= CoreBlastLimit) return;
        Enemy target = deferredSingularityTarget;
        deferredSingularityTarget = null;
        if (target.Health > 0f && enemies.Contains(target) && elapsed >= singularityReadyAt) QueueSingularity(target);
    }

    private void FlushCoreBlasts()
    {
        if (pendingCoreBlasts.Count == 0 || triggeringCoreReaction) return;
        triggeringCoreReaction = true;
        string saved = damageSource;
        SkillTag savedTags = currentDamageTags;
        int processed = 0;
        try
        {
            while (processed < pendingCoreBlasts.Count)
            {
                if (phase != Phase.Playing && !smokeTesting) break;
                PendingCoreBlast blast = pendingCoreBlasts[processed++];
                damageSource = blast.Source;
                currentDamageTags = blast.Tags;
                AreaHit(blast.Center, blast.Radius, blast.Damage, blast.Color, showRing: !FxReady);
                if (FxReady)
                {
                    FxExplosion(blast.Center, blast.Radius * AreaScale * .85f, blast.Color);
                    FxShockwave(blast.Center, blast.Radius * AreaScale, blast.Color, .30f, .25f);
                }
                PlaySfx(boomSound, .42f, .18f);
            }
        }
        finally
        {
            pendingCoreBlasts.RemoveRange(0, processed);
            damageSource = saved;
            currentDamageTags = savedTags;
            triggeringCoreReaction = false;
        }
    }

    private void OnBenchmarkHit(Enemy enemy, float dealt, bool critical)
    {
        if (triggeringCoreReaction || enemy == null) return;
        CheckElementalReactions(enemy);
        if (!enemies.Contains(enemy)) return;

        if (critical && HasCoreRelic(CoreRelic.SingularityCore) && elapsed >= singularityReadyAt && deferredSingularityTarget == null)
            QueueSingularity(enemy);
    }

    private void QueueSingularity(Enemy enemy)
    {
        Vector3 center = enemy.Root.position;
        if (!TryQueueCoreBlast(center, 2.3f, 28f * CoreRelicScale(CoreRelic.SingularityCore), "중력 분쇄장",
            SkillTag.Area | SkillTag.Arcane, GravityViolet))
        {
            deferredSingularityTarget = enemy;
            return;
        }
        SoulstoneRarity rarity = CoreRelicRarity(CoreRelic.SingularityCore);
        singularityReadyAt = elapsed + (rarity == SoulstoneRarity.Legendary ? .9f : 1.1f);
        const float pullRadius = 3.6f;
        for (int i = 0; i < enemies.Count; i++)
        {
            Enemy other = enemies[i];
            if (other == enemy) continue;
            Vector3 pull = center - other.Root.position;
            pull.y = 0f;
            if (pull.sqrMagnitude <= pullRadius * pullRadius && pull.sqrMagnitude > .1f)
                other.Root.position = MoveAroundProps(other.Root.position, Vector3.ClampMagnitude(pull, other.Kind == 2 ? .55f : 1.45f), other.Size * .68f);
        }
    }

    private void OnBenchmarkKill(Enemy enemy, Vector3 origin)
    {
        if (HasCoreRelic(CoreRelic.BloodstoneFury))
        {
            SoulstoneRarity bTier = CoreRelicRarity(CoreRelic.BloodstoneFury);
            int needed = bTier == SoulstoneRarity.Legendary ? 11 : bTier == SoulstoneRarity.Epic ? 13 : 15;
            bloodstoneKillCounter++;
            if (bloodstoneKillCounter >= needed)
            {
                bloodstoneKillCounter = 0;
                hp = Mathf.Min(maxHp, hp + (bTier == SoulstoneRarity.Legendary ? 3f : 2f) * BenchmarkHealScale);
                if (FxReady && actor) FxSparkle(actor.position + Vector3.up * .4f, 4, Coral, .4f);
            }
        }
        if (HasCoreRelic(CoreRelic.MidasExtractor))
        {
            if (enemy.Kind == 2) AwardLiveShards(6);
            else if (enemy.Elite) AwardLiveShards(2);
        }
        if (!smokeTesting && !balanceTesting && equippedGear == 6 && enemy.Kind == 2)
        {
            AwardLiveShards(5);
            ShowToast("심층 탐사 훈장 · 보스 처치 조각 +5");
        }
    }

    // ---------- Dash Trigger Synergies (Death Must Die / Hades style) ----------

    private void ApplyDashSoulstone(SoulstoneMod mod, int rarity)
    {
        switch (mod)
        {
            case SoulstoneMod.DashVolt:
                dashVoltDamage += rarity == 3 ? 78f : rarity == 2 ? 54f : rarity == 1 ? 38f : 26f;
                break;
            case SoulstoneMod.DashReload:
                dashReloadSeconds += rarity == 3 ? 3.6f : rarity == 2 ? 2.6f : rarity == 1 ? 1.8f : 1.2f;
                dashReloadHaste = Mathf.Max(dashReloadHaste, rarity == 3 ? .65f : rarity == 2 ? .50f : rarity == 1 ? .35f : .25f);
                break;
            case SoulstoneMod.DashShockwave:
                dashShockwaveDamage += rarity == 3 ? 92f : rarity == 2 ? 64f : rarity == 1 ? 46f : 32f;
                break;
        }
    }

    private void OnPlayerDashed(Vector3 origin)
    {
        if (dashVoltDamage > 0f)
        {
            string saved = damageSource;
            SkillTag savedTags = currentDamageTags;
            damageSource = "섬광 잔상";
            currentDamageTags = SkillTag.Area | SkillTag.Shock;
            float rad = 2.4f * AreaScale;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                if (i >= enemies.Count) continue;
                Enemy e = enemies[i];
                if ((e.Root.position - origin).sqrMagnitude > rad * rad) continue;
                ApplyShock(e, .7f);
                Hurt(e, dashVoltDamage);
            }
            HitClusters(origin, 2.4f);
            damageSource = saved;
            currentDamageTags = savedTags;
            if (FxReady)
            {
                FxShockwave(origin, rad, ShockYellow, .28f, .22f);
                FxSparkle(origin + Vector3.up * .4f, 10, Sky, .8f);
            }
            else Ring(origin, rad, ShockYellow);
        }

        if (dashReloadSeconds > 0f)
        {
            for (int i = 0; i < skillReadyAt.Length; i++)
                skillReadyAt[i] = Mathf.Max(elapsed, skillReadyAt[i] - dashReloadSeconds);
            for (int i = 0; i < runSkillReadyAt.Length; i++)
                runSkillReadyAt[i] = Mathf.Max(elapsed, runSkillReadyAt[i] - dashReloadSeconds);
            dashBuffUntil = elapsed + 2.0f;
            dashBuffHaste = dashReloadHaste;
            dashBuffCrit = .15f;
            if (FxReady && actor) FxSparkle(actor.position + Vector3.up * .5f, 8, Mint, .55f);
        }

    }

    private void OnPlayerDashEnded(Vector3 impact)
    {
        if (dashShockwaveDamage > 0f)
        {
            string saved = damageSource;
            SkillTag savedTags = currentDamageTags;
            damageSource = "충격 돌파";
            currentDamageTags = SkillTag.Melee | SkillTag.Area | SkillTag.Physical;
            float rad = 2.9f;
            for (int i = 0; i < enemies.Count; i++)
            {
                Vector3 away = enemies[i].Root.position - impact;
                away.y = 0f;
                if (away.sqrMagnitude <= (rad * AreaScale) * (rad * AreaScale) && away.sqrMagnitude > .001f)
                    enemies[i].Knock = away.normalized * 5.2f;
            }
            AreaHit(impact, rad, dashShockwaveDamage, Mint, showRing: !FxReady);
            damageSource = saved;
            currentDamageTags = savedTags;
            if (FxReady) FxShockwave(impact, rad * AreaScale, Mint, .32f, .25f);
        }
    }

    // ---------- Collection Pre-Run Seal (사전 봉인) & Level-Up Skip (건너뛰기) ----------

    private void LoadCollectionSeals()
    {
        if (sealsLoaded) return;
        sealsLoaded = true;
        collectionSealed.Clear();
        string raw = PlayerPrefs.GetString(CollectionSealKey, "");
        if (string.IsNullOrEmpty(raw)) return;
        foreach (string token in raw.Split(';'))
        {
            int sep = token.IndexOf(':');
            if (sep <= 0) continue;
            if (Enum.TryParse(token.Substring(0, sep), out CollectionKind kind))
            {
                string id = token.Substring(sep + 1);
                if (CollectionCatalog.Exists(e => e.Kind == kind && e.Id == id))
                    collectionSealed.Add((kind, id));
            }
        }
    }

    private void SaveCollectionSeals()
    {
        if (!CollectionEnabled) return;
        var parts = new List<string>();
        foreach (var item in collectionSealed)
            parts.Add($"{item.Kind}:{item.Id}");
        PlayerPrefs.SetString(CollectionSealKey, string.Join(";", parts));
        PlayerPrefs.Save();
    }

    private static bool CanSealCollectionEntry(CollectionEntry entry) => entry.Kind switch
    {
        CollectionKind.Weapon or CollectionKind.Passive or CollectionKind.Trait => true,
        CollectionKind.Skill => int.TryParse(entry.Id, out int idx) && idx >= 2,
        _ => false
    };

    private bool IsCollectionEntrySealed(CollectionEntry entry) => collectionSealed.Contains(entry.Key);

    private void ToggleCollectionSeal(CollectionEntry entry)
    {
        if (!CanSealCollectionEntry(entry)) return;
        if (collectionSealed.Contains(entry.Key))
        {
            collectionSealed.Remove(entry.Key);
            SaveCollectionSeals();
            PlaySfx(chimeSound, .4f, -.1f);
            return;
        }
        if (collectionSealed.Count >= MaxSealedEntries)
        {
            ShowToast($"사전 봉인은 최대 {MaxSealedEntries}개까지 지정할 수 있습니다");
            return;
        }
        collectionSealed.Add(entry.Key);
        SaveCollectionSeals();
        PlaySfx(chimeSound, .45f, .12f);
    }

    private bool IsCollectionSealed(Offer offer)
    {
        if (!CollectionSealActive) return false;
        return offer.Kind switch
        {
            OfferKind.NewWeapon or OfferKind.WeaponLevel or OfferKind.Evolve =>
                collectionSealed.Contains((CollectionKind.Weapon, offer.Index.ToString())),
            OfferKind.NewPassive or OfferKind.PassiveLevel =>
                collectionSealed.Contains((CollectionKind.Passive, UnpackPassiveOffer(offer.Index).Index.ToString())),
            OfferKind.Skill =>
                collectionSealed.Contains((CollectionKind.Skill, offer.Index.ToString())),
            OfferKind.Soulstone =>
                collectionSealed.Contains((CollectionKind.Trait, ((int)UnpackSoulstoneOffer(offer.Index).Mod).ToString())),
            _ => false
        };
    }

    private bool IsRewardOfferAllowed(Offer offer) =>
        !IsCollectionBanned(offer) && !IsCollectionSealed(offer);

    private void SkipLevelUp()
    {
        if (!CanSkipLevelUp) return;
        milestoneCoreOfferActive = false;
        experience = Mathf.Max(0, experience - nextExperience);
        level++;
        if (level >= 3 && !dailyRun.HasValue) UnlockHeroExclusiveMastery();
        nextExperience += endlessMode ? 3 + level / 3 + level * level / 50 : 3 + level / 4;
        int refund = Mathf.CeilToInt(nextExperience * .30f);
        experience += refund;
        AwardLiveShards(3);
        PlaySfx(chimeSound, .5f, .1f);
        ShowToast($"레벨업 건너뛰기 · 경험치 +{refund} 환급 + 수정 조각 +3");
        if (experience >= nextExperience)
        {
            RollOffers();
            return;
        }
        phase = Phase.Playing;
    }

    // ---------- Comprehensive Benchmark Smoke Test ----------

    private void TestRewardOfferFilters()
    {
        var savedSeals = new List<(CollectionKind Kind, string Id)>(collectionSealed);
        int equippedSkill = equippedSkills[0];
        try
        {
            int skill = (int)SkillId.FrostCloud;
            int primary = (int)Roster[selection].Attack;
            Attack otherAttack = (Attack)primary == Attack.Pulse ? Attack.Fan : Attack.Pulse;
            collectionSealed.Clear();
            collectionSealed.Add((CollectionKind.Weapon, primary.ToString()));
            collectionSealed.Add((CollectionKind.Weapon, ((int)otherAttack).ToString()));
            collectionSealed.Add((CollectionKind.Skill, skill.ToString()));
            sealTestingOverride = true;
            equippedSkills[0] = skill;
            Begin();
            if (weapons.Count != 1 || (int)weapons[0].Attack != primary || SkillRank(skill) != 1)
                throw new Exception("Sealing removed a starting weapon or pre-equipped skill");

            int partner = (int)Evolutions[(int)otherAttack].Partner;
            int bannedPassive = (partner + 1) % passiveRanks.Length;
            const int trials = 12;
            collectionBan = new Offer(OfferKind.NewPassive, PackPassiveOffer(bannedPassive, SoulstoneRarity.Rare));
            for (int trial = 0; trial < trials; trial++)
            {
                RollOffers();
                if (offers.Exists(offer =>
                    (offer.Kind == OfferKind.WeaponLevel && offer.Index == primary) ||
                    (offer.Kind == OfferKind.NewWeapon && offer.Index == (int)otherAttack) ||
                    (offer.Kind == OfferKind.Skill && offer.Index == skill) ||
                    (offer.Kind == OfferKind.NewPassive && UnpackPassiveOffer(offer.Index).Index == bannedPassive)))
                    throw new Exception("A sealed or banished card appeared in normal level-up rewards");
            }

            weapons.Add(new Weapon { Attack = otherAttack, Level = MaxWeaponLevel });
            passiveRanks[partner] = MaxPassiveLevel;
            passiveRanks[bannedPassive] = 1;
            OpenChest();
            if (!chestChoice || offers.Count != 3 || !offers.TrueForAll(offer => offer.Kind == OfferKind.Heal))
                throw new Exception("Chest did not filter sealed weapon upgrades/evolutions and banished passives");
            ChooseUpgrade(0);

            collectionSealed.Clear();
            foreach (SoulstoneMod mod in new[] { SoulstoneMod.Multicast, SoulstoneMod.BonusProjectile, SoulstoneMod.AreaSize, SoulstoneMod.CastHaste })
                collectionSealed.Add((CollectionKind.Trait, ((int)mod).ToString()));
            collectionBan = new Offer(OfferKind.Soulstone, PackSoulstoneOffer(SoulstoneMod.CritMastery, SoulstoneRarity.Common));
            ownedCoreRelics.Add(CoreRelic.RicochetPrism);
            ownedCoreRelics.Add(CoreRelic.SiegeOverclock);
            ownedCoreRelics.Add(CoreRelic.ElementalDetonator);
            OpenCoreAwakeningChoice();
            if (offers.Count != 3 || !offers.TrueForAll(offer => offer.Kind == OfferKind.Heal))
                throw new Exception("Shrine rewards did not fall back to healing when all substitute soulstones were excluded");
            collectionSealed.Remove((CollectionKind.Trait, ((int)SoulstoneMod.AreaSize).ToString()));
            rerollsLeft = 1;
            Reroll();
            if (offers.Count != 3 || offers.FindAll(offer => offer.Kind == OfferKind.Heal).Count != 2 ||
                !offers.Exists(offer => offer.Kind == OfferKind.Soulstone && UnpackSoulstoneOffer(offer.Index).Mod == SoulstoneMod.AreaSize))
                throw new Exception("Shrine reroll did not use the one allowed substitute soulstone");
        }
        finally
        {
            collectionSealed.Clear();
            collectionSealed.UnionWith(savedSeals);
            collectionBan = null;
            sealTestingOverride = false;
            equippedSkills[0] = equippedSkill;
        }
    }

    private void TestSharedShield()
    {
        Begin();
        var siegeRare = DescribeCoreRelicOffer(PackCoreRelicOffer(CoreRelic.SiegeOverclock, SoulstoneRarity.Rare));
        ownedCoreRelics.Add(CoreRelic.SiegeOverclock);
        UpdateBenchmarkSystems(10f, false);
        if (!Mathf.Approximately(BenchmarkCastHasteBonus, .45f) || shieldCharge != 20f ||
            !siegeRare.Detail.Contains("+45%") || !siegeRare.Detail.Contains("+27%") || !siegeRare.Detail.Contains("최대 20"))
            throw new Exception("Rare Siege haste or shield cap differs from its description");
        var prism = DescribeOffer(new Offer(OfferKind.Soulstone, PackSoulstoneOffer(SoulstoneMod.BonusProjectile, SoulstoneRarity.Epic)));
        if (!prism.Detail.Contains("일부 무기·스킬") || !prism.Detail.Contains("포탑") || !prism.Detail.EndsWith("+2"))
            throw new Exception("Spectral Prism card did not describe its scope and rarity bonus");

        ownedCoreRarities[(int)CoreRelic.SiegeOverclock] = SoulstoneRarity.Legendary;
        UpdateBenchmarkSystems(10f, false);
        ApplyShield(18f, 18f); // Opening gear shield.
        SpawnEnemy(0, actor.position + Vector3.right * 2f);
        if (!TryCastSkill(SkillId.GuardField) || shieldCharge != 34f || shieldUntil != elapsed + 18f)
            throw new Exception("Guard and opening gear overwrote stronger Siege charge or shortened expiry");
        elapsed = shieldUntil;
        UpdateBenchmarkSystems(.1f, false);
        if (!Mathf.Approximately(shieldCharge, 4.2f * 1.65f * .1f))
            throw new Exception("Siege recharge reused expired shield charge");
        elapsed = shieldUntil;
        for (int i = 0; i < skillReadyAt.Length; i++) skillReadyAt[i] = elapsed + 10f;
        Tick(.01f, Vector3.right);
        if (shieldCharge != 0f) throw new Exception("Shield retained charge after expiry");
    }

    private void TestBenchmarkSystems()
    {
        if (!cursedShrineModel || !supplyDrillPodModel || !goldShardVeinModel || !volatileShockNodeModel)
            throw new Exception("One or more of the 4 benchmark Tripo 3D GLB models were not wired into the scene");

        // 1. Verify 4th level-up card fix (MetaLevel(7) == 1 -> 4 cards; NarrowDeck -> 2 cards)
        smokeMetaOverrideIndex = 7;
        smokeMetaOverrideLevel = 1;
        try
        {
            Select(0);
            Begin();
            phase = Phase.Upgrade;
            RollOffers();
            if (offers.Count != 4)
                throw new Exception($"4th card meta upgrade produced {offers.Count} offers instead of 4");
            if (offers[3].Kind == OfferKind.Heal && ActiveSlotRoom)
                throw new Exception("4th card was wrongly truncated and replaced with fallback Heal");
            foreach (int milestone in new[] { 8, 18 })
            {
                level = milestone - 1;
                if (!TryRollMilestoneCoreOffers() || offers.Count != 4 || !offers.TrueForAll(o => o.Kind == OfferKind.CoreRelic))
                    throw new Exception($"Level {milestone} core level-up did not offer four relics");
                Reroll();
                if (offers.Count != 4 || !offers.TrueForAll(o => o.Kind == OfferKind.CoreRelic))
                    throw new Exception($"Level {milestone} core reroll did not keep four relics");
            }

            // NarrowDeck daily rule must cap at 2 offers even when evolutions/4th card exist
            Begin(true, new DailyChallenge(new DateTime(2026, 5, 4), 0, -1, DailyRule.NarrowDeck));
            phase = Phase.Upgrade;
            RollOffers();
            if (offers.Count != 2)
                throw new Exception($"NarrowDeck daily challenge produced {offers.Count} offers instead of 2");
            if (!RollCoreRelicChoices(LevelUpOfferCount) || offers.Count != 2)
                throw new Exception("NarrowDeck did not cap core rewards at two cards");
            LeaveDailyRun();
        }
        finally
        {
            smokeMetaOverrideIndex = -1;
            smokeMetaOverrideLevel = 0;
        }
        TestWaveSpawnLimits();
        TestSharedShield();
        TestRewardOfferFilters();

        // 2. Verify Rare Field Veins (GoldShardVein & VolatileShockNode)
        Select(0);
        Begin();
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();

        SpawnFieldVein(FieldVeinKind.GoldShardVein, actor.position + Vector3.right * 4f);
        int gemsBefore = pickups.Count;
        AreaHit(actor.position + Vector3.right * 4f, 1.2f, 10f, Mint, showRing: false);
        if (activeFieldVeins.Count != 0 || pickups.Count < gemsBefore + 4)
            throw new Exception("Gold Shard Vein did not break into bonus experience crystals");

        SpawnFieldVein(FieldVeinKind.VolatileShockNode, actor.position + Vector3.forward * 5f);
        SpawnEnemy(0, actor.position + Vector3.forward * 6.5f);
        Enemy shockVictim = enemies[^1];
        shockVictim.Health = shockVictim.MaxHealth = 500f;
        AreaHit(actor.position + Vector3.forward * 5f, 1.0f, 5f, Mint, showRing: false);
        if (activeFieldVeins.Count != 0 || shockVictim.Health >= 500f || shockVictim.ShockTime <= 0f || shockVictim.SlowTime <= 0f)
            throw new Exception("Volatile Shock Node did not detonate and shock/freeze nearby enemies");

        // 3. Verify Cursed Shrine -> 2 Elites + 3-choice Core Awakening
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        SpawnCursedShrine(actor.position + Vector3.left * 4f);
        actor.position = activeShrine.Position;
        UpdateCursedShrine(ShrineHoldTime + .1f);
        int eliteCount = enemies.FindAll(e => e.Elite).Count;
        if (activeShrine != null || eliteCount != 2 || phase != Phase.Upgrade || !coreAwakeningChoice || offers.Count != 3 ||
            !offers.TrueForAll(o => o.Kind == OfferKind.CoreRelic))
            throw new Exception("Cursed Shrine did not summon 2 elites and open 3 Core Awakening offers");
        ChooseUpgrade(0);
        if (ownedCoreRelics.Count != 1 || phase != Phase.Playing || coreAwakeningChoice)
            throw new Exception("Choosing a Core Awakening relic did not equip it and resume play");

        // 4. Verify Orbital Supply Drill Pod crush damage + supply claim
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        Vector3 podSpot = actor.position + Vector3.right * 6f;
        SpawnSupplyDrillPod(podSpot);
        SpawnEnemy(0, podSpot + Vector3.forward * 1.0f);
        Enemy crushed = enemies[^1];
        crushed.Health = crushed.MaxHealth = 250f;
        UpdateSupplyDrillPod(DrillWarningTime + .1f);
        if (!activeDrillDrop.Landed || crushed.Health > 0f)
            throw new Exception("Orbital Supply Drill Pod did not crush the enemy in its landing zone");
        hp = maxHp * .4f;
        DropExperience(actor.position + Vector3.left * 18f, 1);
        actor.position = podSpot;
        UpdateSupplyDrillPod(.1f);
        if (activeDrillDrop != null || !claimedDrillRoot || hp <= maxHp * .4f || !pickups[^1].Pulling)
            throw new Exception("Claiming Orbital Supply Drill Pod did not heal and magnetize gems");
        Transform claimedModel = claimedDrillRoot;
        SpawnSupplyDrillPod(actor.position + Vector3.forward * 6f);
        if (!claimedModel.gameObject.activeSelf)
            throw new Exception("Starting a new drill removed the claimed drill model early");
        UpdateSupplyDrillPod(DrillWarningTime + .1f);
        Transform abandonedModel = activeDrillDrop.Root;
        elapsed = claimedDrillUntil;
        UpdateSupplyDrillPod(DrillCacheLifetime);
        if (activeDrillDrop != null || claimedDrillRoot || claimedModel.gameObject.activeSelf || abandonedModel.gameObject.activeSelf)
            throw new Exception("Claimed or abandoned drill models survived their separate lifetimes");
        SpawnSupplyDrillPod(actor.position + Vector3.forward * 6f);
        UpdateSupplyDrillPod(DrillWarningTime + .1f);
        Transform distantModel = activeDrillDrop.Root;
        actor.position = activeDrillDrop.Position + Vector3.right * (DrillDespawnDistance + 1f);
        UpdateSupplyDrillPod(.1f);
        if (activeDrillDrop != null || distantModel.gameObject.activeSelf)
            throw new Exception("An out-of-range unclaimed drill kept its spawn slot or model");

        // 5. Verify Ricochet Prism & Elemental Detonator reactions
        Begin();
        propObstacles.Clear();
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        ownedCoreRelics.Add(CoreRelic.RicochetPrism);
        ownedCoreRelics.Add(CoreRelic.ElementalDetonator);

        SpawnEnemy(0, actor.position + Vector3.right * 3f);
        SpawnEnemy(0, actor.position + Vector3.right * 3f + Vector3.forward * 3f);
        Enemy first = enemies[0], second = enemies[1];
        first.Health = first.MaxHealth = 500f;
        second.Health = second.MaxHealth = 500f;
        Shoot(Vector3.right, 40f);
        for (int step = 0; step < 30 && shots.Count > 0; step++) MoveShots(.02f);
        if (first.Health >= 500f || second.Health >= 500f)
            throw new Exception("Ricochet Prism shot did not bounce from the first enemy to the second");

        first.SlowTime = 2f;
        float hpBeforeMelt = second.Health;
        second.Root.position = first.Root.position + Vector3.right * 1.2f;
        ApplyBurn(first, 10f, 2f);
        FlushCoreBlasts();
        if (first.SlowTime != 0f || first.BurnTime != 0f || second.Health >= hpBeforeMelt)
            throw new Exception("Elemental Detonator did not trigger Melt Blast on Frost + Burn");

        float hpBeforeRupture = second.Health;
        first.ReactionCooldown = 0f;
        ApplyBleed(first, 4);
        FlushCoreBlasts();
        if (first.BleedStacks != 0 || second.Health >= hpBeforeRupture)
            throw new Exception("Elemental Detonator did not trigger Erosion Rupture at 4 Bleed stacks");
        Vector3 emptySpot = actor.position + Vector3.right * 30f;
        for (int i = 0; i < CoreBlastLimit; i++)
            TryQueueCoreBlast(emptySpot, .5f, 1f, "Smoke", SkillTag.Area, Gold);
        first.ReactionCooldown = second.ReactionCooldown = 0f;
        first.SlowTime = 2f;
        ApplyBurn(first, 10f, 2f);
        ApplyBleed(second, 4);
        CheckElementalReactions(first);
        if (first.SlowTime <= 0f || first.BurnTime <= 0f || first.ReactionCooldown != 0f ||
            second.BleedStacks != 4 || second.ReactionCooldown != 0f || deferredElementalReactions.Count != 2)
            throw new Exception("A full reaction queue consumed a status or duplicated a retry");
        FlushCoreBlasts();
        hpBeforeRupture = first.Health;
        weaponTimer = 100f;
        Tick(.01f, Vector3.zero);
        if (first.SlowTime != 0f || first.BurnTime != 0f || second.BleedStacks != 0 ||
            first.ReactionCooldown <= 0f || second.ReactionCooldown <= 0f ||
            deferredElementalReactions.Count != 0 || pendingCoreBlasts.Count != 0 || first.Health >= hpBeforeRupture)
            throw new Exception("The next gameplay tick did not register and apply the deferred reactions");

        // 6. Verify Dash Trigger Synergies
        Begin();
        propObstacles.Clear();
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        ApplySoulstoneOffer(PackSoulstoneOffer(SoulstoneMod.DashVolt, SoulstoneRarity.Rare));
        ApplySoulstoneOffer(PackSoulstoneOffer(SoulstoneMod.DashReload, SoulstoneRarity.Rare));
        ApplySoulstoneOffer(PackSoulstoneOffer(SoulstoneMod.DashShockwave, SoulstoneRarity.Rare));
        for (int i = 0; i < skillReadyAt.Length; i++) skillReadyAt[i] = elapsed + 5f;
        SpawnEnemy(0, actor.position + Vector3.right * 1.2f);
        Enemy dashVictim = enemies[^1];
        dashVictim.Health = dashVictim.MaxHealth = 500f;
        dashVictim.Speed = 0f;
        Vector3 dashStart = actor.position;
        float dashDistance = Roster[selection].Speed * MoveScale * playerWaterFactor * DashSpeed * DashDuration;
        SpawnEnemy(0, dashStart + Vector3.right * (dashDistance + 2.9f * AreaScale - .2f));
        Enemy endpointVictim = enemies[^1];
        endpointVictim.Health = endpointVictim.MaxHealth = 500f;
        endpointVictim.Speed = 0f;
        weaponTimer = 100f;
        if (!TryDash(Vector3.right) || dashVictim.Health >= 500f || dashVictim.ShockTime <= 0f || skillReadyAt[0] >= elapsed + 4f)
            throw new Exception("Dash trigger synergies did not shock, damage, and reduce skill cooldowns");
        Tick(.1f, Vector3.zero);
        if (damageBySource.ContainsKey("충격 돌파") || endpointVictim.Health != 500f)
            throw new Exception("Dash Shockwave triggered before the dash ended");
        Tick(.15f, Vector3.left);
        if (!damageBySource.TryGetValue("충격 돌파", out float dashDamage) || endpointVictim.Health >= 500f)
            throw new Exception("Dash Shockwave missed the actual dash endpoint");
        Tick(.02f, Vector3.zero);
        if (damageBySource["충격 돌파"] != dashDamage)
            throw new Exception("Dash Shockwave triggered more than once per dash");

        // 7. Verify Level-Up Skip XP refund
        Begin();
        experience = nextExperience;
        int prevLevel = level;
        phase = Phase.Upgrade;
        RollOffers();
        SkipLevelUp();
        if (level != prevLevel + 1 || experience <= 0 || phase != Phase.Playing)
            throw new Exception("Level-Up Skip did not advance level, refund 30% XP, and return to Playing");

        // 8. Verify 14 baked 3D hero portraits & unified pixel-art icons in Resources/UI/Icons
        for (int i = 0; i < Roster.Length; i++)
            if (!Icon($"portrait_{i}"))
                throw new Exception($"Missing hero portrait_{i} in Resources/UI/Icons");
        if (!Icon("skill_24") || !Icon("soulstone_16") || !Icon("core_5") || !Icon("gear_6"))
            throw new Exception("Missing unified pixel-art icons in Resources/UI/Icons");

        // 8b. Verify Core Relic reroll fallback when maxed & glyph badge caching (no texture leak)
        Begin();
        ownedCoreRelics.Add(CoreRelic.RicochetPrism);
        ownedCoreRelics.Add(CoreRelic.SiegeOverclock);
        ownedCoreRelics.Add(CoreRelic.ElementalDetonator);
        rerollsLeft = 2;
        OpenCoreAwakeningChoice();
        Reroll();
        if (offers.Count == 0)
            throw new Exception("Core awakening reroll with 3 owned relics emptied offers (softlock)");
        Texture2D badgeA = BuildGlyphBadge(9999, IconGlyph.RiftDiamond, Gold, Color.white);
        Texture2D badgeB = BuildGlyphBadge(9999, IconGlyph.RiftDiamond, Gold, Color.white);
        if (badgeA != badgeB)
            throw new Exception("BuildGlyphBadge failed to return cached Texture2D");

        // 9. Verify configurable 30 / 60 / 120 FPS setting & dynamic combat frame cap
        int savedFps = targetFpsSetting;
        try
        {
            SetTargetFps(120, false);
            if (TargetFps != 120) throw new Exception("Failed to select 120 FPS target");
            CycleTargetFps();
            if (TargetFps != 30) throw new Exception("CycleTargetFps did not wrap 120 -> 30");
            CycleTargetFps();
            if (TargetFps != 60) throw new Exception("CycleTargetFps did not step 30 -> 60");
        }
        finally
        {
            targetFpsSetting = savedFps;
            LoadAndApplyFrameRate();
        }

        // 10. Verify Cross-Device Save Code Export / Import round-trip
        var originalStore = PlayerPrefs.Store;
        var testObject = new GameObject("Cross-device save smoke test");
        testObject.SetActive(false);
        try
        {
            PlayerPrefs.Store = new MemorySaveStore();
            var probe = testObject.AddComponent<CrystalSurvivor>();
            probe.collectionCatalog = CollectionCatalog;
            probe.smokeTesting = true;
            probe.phase = phase;
            PlayerPrefs.SetInt(ShardKey, 7777);
            PlayerPrefs.SetInt(CampaignKey, 4);
            string testCode = probe.ExportSaveCode();
            PlayerPrefs.SetInt(ShardKey, 0);
            PlayerPrefs.SetInt(CampaignKey, 0);
            if (!probe.TryImportSaveCode(testCode, out string status))
                throw new Exception($"Cross-device save code import failed: {status}");
            if (probe.ShardBank != 7777 || probe.clearedChapters != 4 ||
                PlayerPrefs.GetInt(ShardKey) != 7777 || PlayerPrefs.GetInt(CampaignKey) != 4)
                throw new Exception("Cross-device save code did not restore the exported progress");
            if (probe.phase != phase)
                throw new Exception("TryImportSaveCode unexpectedly changed active game phase");
            if (probe.TryImportSaveCode("CS1:corrupted_payload", out _) ||
                PlayerPrefs.GetInt(ShardKey) != 7777 || PlayerPrefs.GetInt(CampaignKey) != 4)
                throw new Exception("Corrupted save code should be rejected");
        }
        finally
        {
            PlayerPrefs.Store = originalStore;
            Destroy(testObject);
        }

        // 11. Verify Chest 64m persistence, Smart Heal (full HP preservation), Meta Refund & Overlimit
        Select(0);
        Begin(true);
        DropSpecial(PickupKind.Chest, actor.position + Vector3.right * 90f);
        MovePickups(.05f);
        if (!pickups.Exists(p => p.Kind == PickupKind.Chest))
            throw new Exception("Boss/Elite Chest wrongly despawned when kiting beyond 64m");

        hp = maxHp;
        DropSpecial(PickupKind.Heal, actor.position);
        MovePickups(.05f);
        if (!pickups.Exists(p => p.Kind == PickupKind.Heal))
            throw new Exception("Smart Heal failed: full-HP player wasted healing crystal");
        hp = maxHp * .5f;
        MovePickups(.05f);
        if (pickups.Exists(p => p.Kind == PickupKind.Heal) || hp <= maxHp * .5f)
            throw new Exception("Smart Heal failed: damaged player did not collect healing crystal");

        // Runs against an in-memory save so the player's real progress is never touched.
        ISaveStore realStore = PlayerPrefs.Store;
        int realBank = shardBank;
        PlayerPrefs.Store = new MemorySaveStore();
        metaTesting = true;
        try
        {
            shardBank = 500;
            PlayerPrefs.SetInt(ShardKey, 500);
            if (!BuyMeta(0) || !BuyEndlessMeta() || EndlessMetaLevel != 1)
                throw new Exception("BuyMeta or BuyEndlessMeta failed");
            if (!RefundAllMeta() || ShardBank != 500 || MetaLevel(0) != 0 || EndlessMetaLevel != 0)
                throw new Exception($"RefundAllMeta failed to refund 100% shards (got {ShardBank})");
        }
        finally
        {
            metaTesting = false;
            PlayerPrefs.Store = realStore;
            shardBank = realBank;
        }

        ClearBenchmarkActors();
    }

    private System.Collections.IEnumerator CaptureBenchmarkUi()
    {
        ShowMenu();
        SetTargetFps(120, false);
        OpenSettingsMenu(Phase.Menu);
        yield return new WaitForSecondsRealtime(.4f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-settings.png");
        yield return new WaitForSecondsRealtime(.3f);
        OpenSaveBackupModal();
        yield return new WaitForSecondsRealtime(.3f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-settings-backup.png");
        yield return new WaitForSecondsRealtime(.3f);
        saveModalOpen = false;
        SetTargetFps(60, false);
        OpenMetaMenu();
        yield return new WaitForSecondsRealtime(.35f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-meta.png");
        yield return new WaitForSecondsRealtime(.3f);
        OpenLeaderboard(Phase.Menu, true, false);
        yield return new WaitForSecondsRealtime(.35f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-leaderboard.png");
        yield return new WaitForSecondsRealtime(.3f);
        ShowMenu();
        equippedSkills[0] = (int)SkillId.CrystalVolley;
        equippedSkills[1] = (int)SkillId.FrostCloud;
        phase = Phase.Loadout;
        yield return new WaitForSecondsRealtime(.5f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-loadout.png");
        yield return new WaitForSecondsRealtime(.4f);

        Begin(true);
        ownedCoreRelics.Add(CoreRelic.RicochetPrism);
        ownedCoreRelics.Add(CoreRelic.ElementalDetonator);
        SpawnCursedShrine(actor.position + new Vector3(-4.2f, 0f, 2.4f));
        activeShrine.Progress = ShrineHoldTime * .55f;
        SetShrineRing(activeShrine.Root, .55f, new Color(.82f, .46f, 1f));
        SpawnSupplyDrillPod(actor.position + new Vector3(4.6f, 0f, 1.8f));
        UpdateSupplyDrillPod(DrillWarningTime + .1f);
        SpawnFieldVein(FieldVeinKind.GoldShardVein, actor.position + new Vector3(-3.2f, 0f, -2.6f));
        SpawnFieldVein(FieldVeinKind.VolatileShockNode, actor.position + new Vector3(3.4f, 0f, -2.6f));
        // Showcase new VFX: Boss Slam crater + boulders + frost crystal enemy + burning base flame enemy + dash ghost
        FxSlam(actor.position + new Vector3(-2.0f, 0f, .8f), 2.3f, Warning);
        SpawnEnemy(0, actor.position + new Vector3(2.2f, 0f, .6f));
        enemies[^1].SlowTime = 6f;
        UpdateEnemyStatusAttachments(enemies[^1], .3f);
        UpdateStatusTint(enemies[^1]);
        SpawnEnemy(0, actor.position + new Vector3(.6f, 0f, 2.4f));
        ApplyBurn(enemies[^1], 12f, 6f);
        UpdateEnemyStatusAttachments(enemies[^1], .3f);
        UpdateStatusTint(enemies[^1]);
        SpawnDashGhost();
        ShowToast("심연의 공명 제단 · 궤도 보급 드릴 · 희귀 광맥 출현!");
        yield return new WaitForSecondsRealtime(.8f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-benchmark-field.png");
        yield return new WaitForSecondsRealtime(.4f);

        // Capture Chest Jackpot 3-card celebration screen
        chestChoice = true;
        chestJackpotChoice = true;
        offers.Clear();
        offers.Add(new Offer(OfferKind.Evolve, (int)Attack.Bolt));
        offers.Add(new Offer(OfferKind.PassiveLevel, PackPassiveOffer((int)Passive.Gears, SoulstoneRarity.Epic)));
        offers.Add(new Offer(OfferKind.WeaponLevel, (int)Attack.Pulse));
        upgradeShownAt = Time.unscaledTime - 1f;
        phase = Phase.Upgrade;
        yield return new WaitForSecondsRealtime(.4f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-chest-jackpot.png");
        yield return new WaitForSecondsRealtime(.3f);
        chestChoice = chestJackpotChoice = false;

        OpenCoreAwakeningChoice();
        offerCursor = 0;
        yield return new WaitForSecondsRealtime(.8f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-core-awakening.png");
        yield return new WaitForSecondsRealtime(.4f);

        coreAwakeningChoice = false;
        chestChoice = false;
        rerollsLeft = 2;
        offers.Clear();
        offers.Add(new Offer(OfferKind.NewWeapon, (int)Attack.Chain));
        offers.Add(new Offer(OfferKind.Soulstone, PackSoulstoneOffer(SoulstoneMod.DashVolt, SoulstoneRarity.Rare)));
        offers.Add(new Offer(OfferKind.Soulstone, PackSoulstoneOffer(SoulstoneMod.DashReload, SoulstoneRarity.Epic)));
        offers.Add(new Offer(OfferKind.NewPassive, (int)Passive.Lens));
        upgradeShownAt = Time.unscaledTime - 1f;
        offerCursor = 1;
        phase = Phase.Upgrade;
        yield return new WaitForSecondsRealtime(.6f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-4cards.png");
        yield return new WaitForSecondsRealtime(.4f);
        equippedSkills[0] = equippedSkills[1] = -1;
        ShowMenu();
    }
}
