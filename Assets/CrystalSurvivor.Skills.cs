using UnityEngine;

public sealed partial class CrystalSurvivor
{
    private enum SkillId
    {
        CrystalVolley, RepairKit, ShockRing, SparkLance, FrostCloud, TwinEmber,
        GuardField, MagnetPulse, MineDrop, Overdrive, RiftBurst, LastStand,
        SpinningPicks, CrystalStorm, LavaTrail, GravityCrystal,
        ScatterVolley, ArcaneMeteor, WhirlwindBlade, ThunderStorm,
        MagmaEruption, CrystalArrowRain, AutoTurret, VoidBlizzard, VenomCloud
    }

    private static readonly (string Name, string Effect, float Cooldown, int Maps)[] SkillCatalog =
    {
        ("수정 연사", "가까이에 적이 오면 여섯 방향으로 수정 발사", 7f, 0),
        ("응급 수리", "체력이 75% 이하일 때 최대 체력의 18% 회복", 20f, 0),
        ("채굴 충격파", "자신 주변의 적에게 범위 피해", 8f, 1),
        ("전류 창", "멀리 있는 적 하나에게 강한 전격", 6f, 1),
        ("한기 장막", "근처 적에게 피해를 주고 2.8초간 둔화", 11f, 2),
        ("쌍성 탄환", "적을 향해 폭발 탄환을 두 발 발사", 9f, 2),
        ("비상 보호막", "적이 접근하면 6초 동안 최대 피해 24 흡수", 18f, 3),
        ("수정 흡인", "반경 12m의 경험치 수정을 끌어당김", 13f, 3),
        ("공방 지뢰", "가까운 적 쪽에 접근 감지 지뢰 설치", 7f, 4),
        ("과열 가속", "교전 시 잠시 이동 속도와 공격 빈도 증가", 14f, 4),
        ("균열 붕괴", "멀리 있는 표적 주변에 강한 범위 피해", 13f, 5),
        ("심층 역전", "빈사 상태에서 회복하고 주변 적에게 피해", 30f, -1),
        ("회전 곡괭이", "곡괭이 세 자루가 5초간 주위를 돌며 타격", 12f, 0),
        ("수정 낙뢰", "주변 적들에게 번개 다섯 줄기를 떨어뜨림", 10f, 1),
        ("용암 발자국", "5초간 지나간 자리에 불길을 남김", 14f, 2),
        ("중력 수정", "적을 한곳으로 빨아들인 뒤 폭발", 15f, 3),
        ("산탄 난사", "전방 부채꼴로 날카로운 수정 파편 일제 사격", 6.5f, 1),
        ("비전 운석", "비전 운석을 낙하시켜 폭발 및 비전 장판 생성", 11.5f, 2),
        ("회전 분쇄", "주위를 고속 회전하는 3D 초승달 칼날 소환", 11f, 1),
        ("뇌전 폭풍", "넓은 반경에 고전압 연쇄 낙뢰 폭격", 9.5f, 2),
        ("용암 분출", "용암 간헐천을 분출시켜 화상 지대 형성", 11f, 3),
        ("수정 화살비", "표적 지점에 지속 타격 수정 화살비 투하", 10f, 3),
        ("자동 포탑", "근처 적을 자동 조준 사격하는 3D 수정 포탑 설치", 14f, 4),
        ("절대영도 소용돌이", "적을 끌어당기며 얼리는 한기 폭풍 소환", 13f, 5),
        ("부식 포자 안개", "중첩 침식 출혈을 입히는 독성 포자 지대 생성", 10.5f, 4)
    };

    private const string SkillPreferencePrefix = "equipped-common-skill-";
    private readonly int[] equippedSkills = { -1, -1 };
    private readonly float[] skillReadyAt = new float[2];
    // Equipped skills start at rank 1 and can be raised to 3 by level-ups, like skills learned in the run.
    private readonly byte[] equippedSkillRanks = { 1, 1 };
    private readonly byte[] runSkillRanks = new byte[SkillCatalog.Length];
    private readonly float[] runSkillReadyAt = new float[SkillCatalog.Length];
    private const int RunSkillLimit = 4;
    private int EquippedSkillCount => (equippedSkills[0] >= 0 ? 1 : 0) + (equippedSkills[1] >= 0 ? 1 : 0);
    private int DynamicRunSkillLimit => Mathf.Max(0, MaxActiveSlots - weapons.Count - EquippedSkillCount);
    private float shieldUntil, shieldCharge, overdriveUntil;
    private string skillLoadoutMessage;

    private bool IsSkillAvailable(int index)
    {
        if (index < 0 || index >= SkillCatalog.Length) return false;
        if (index >= ExclusiveSkillStartIndex && !smokeTesting && !balanceTesting && IsExclusiveSkillMastered(index)) return true;
        int maps = SkillCatalog[index].Maps;
        return maps < 0 ? deepGearUnlocked : clearedChapters >= maps;
    }

    private void LoadSkills()
    {
        for (int slot = 0; slot < equippedSkills.Length; slot++)
        {
            int requested = PlayerPrefs.GetInt(SkillPreferencePrefix + slot, slot == 0 ? 0 : -1);
            if (IsSkillAvailable(requested) && System.Array.IndexOf(equippedSkills, requested) < 0)
                equippedSkills[slot] = requested;
        }
    }

    private void ToggleSkill(int index)
    {
        if (!IsSkillAvailable(index)) return;
        int slot = System.Array.IndexOf(equippedSkills, index);
        if (slot >= 0)
            equippedSkills[slot] = -1;
        else
        {
            slot = System.Array.IndexOf(equippedSkills, -1);
            if (slot < 0)
            {
                skillLoadoutMessage = "장착 중인 스킬을 먼저 하나 해제하세요.";
                return;
            }
            equippedSkills[slot] = index;
            MarkSeen(CollectionKind.Skill, index);
        }
        skillLoadoutMessage = null;
        if (ProgressFrozen) return;
        for (int i = 0; i < equippedSkills.Length; i++)
            PlayerPrefs.SetInt(SkillPreferencePrefix + i, equippedSkills[i]);
        PlayerPrefs.Save();
    }

    private void ResetRunSkills()
    {
        for (int i = 0; i < skillReadyAt.Length; i++)
        {
            skillReadyAt[i] = 1f + i * .7f;
            equippedSkillRanks[i] = 1;
            if (equippedSkills[i] >= 0) MarkSeen(CollectionKind.Skill, equippedSkills[i]);
        }
        shieldUntil = shieldCharge = overdriveUntil = 0f;
        System.Array.Clear(runSkillRanks, 0, runSkillRanks.Length);
        System.Array.Clear(runSkillReadyAt, 0, runSkillReadyAt.Length);
    }

    private void ExpireShield()
    {
        if (elapsed >= shieldUntil) shieldCharge = 0f;
    }

    private void ApplyShield(float charge, float duration)
    {
        ExpireShield();
        shieldCharge = Mathf.Max(shieldCharge, charge);
        shieldUntil = Mathf.Max(shieldUntil, elapsed + duration);
    }

    private void UpdateSkills()
    {
        for (int i = 0; i < equippedSkills.Length; i++)
        {
            int index = equippedSkills[i];
            if (index < 0 || elapsed < skillReadyAt[i]) continue;
            damageSource = SkillCatalog[index].Name;
            currentDamageTags = SkillTagsFor((SkillId)index);
            if (TryCastSkill((SkillId)index))
            {
                skillReadyAt[i] = elapsed + EquippedSkillCooldown(i);
                QueueSkillMulticast(index);
            }
        }
        for (int i = 0; i < runSkillRanks.Length; i++)
        {
            int rank = runSkillRanks[i];
            if (rank == 0 || elapsed < runSkillReadyAt[i]) continue;
            damageSource = SkillCatalog[i].Name;
            currentDamageTags = SkillTagsFor((SkillId)i);
            if (TryCastSkill((SkillId)i))
            {
                runSkillReadyAt[i] = elapsed + RunSkillCooldown(i);
                QueueSkillMulticast(i);
            }
        }
        damageSource = null;
        currentDamageTags = SkillTag.None;
    }

    private float SkillCooldownScale => smokeTesting ? 1f : Mathf.Max(.45f, 1f + (soulCastHaste + BenchmarkCastHasteBonus) * .6f);

    private float RunSkillCooldown(int index) => SkillCatalog[index].Cooldown * (1f - (runSkillRanks[index] - 1) * .20f) / SkillCooldownScale;

    private float EquippedSkillCooldown(int slot) =>
        SkillCatalog[equippedSkills[slot]].Cooldown * (1f - (equippedSkillRanks[slot] - 1) * .20f) / SkillCooldownScale;

    // The rank shown on level-up cards: equipped skills use their slot rank.
    private int SkillRank(int index)
    {
        int slot = System.Array.IndexOf(equippedSkills, index);
        return slot >= 0 ? equippedSkillRanks[slot] : runSkillRanks[index];
    }

    private int RunSkillReplacementVictim()
    {
        int limit = DynamicRunSkillLimit;
        int learned = 0;
        for (int i = 0; i < runSkillRanks.Length; i++)
            if (runSkillRanks[i] > 0) learned++;
        if (learned == 0 || learned < limit) return -1;
        int pick = replaceSkillCursor % learned;
        int seen = 0;
        for (int i = 0; i < runSkillRanks.Length; i++)
        {
            if (runSkillRanks[i] == 0) continue;
            if (seen == pick) return i;
            seen++;
        }
        return -1;
    }

    private void ApplySkillUpgrade(int index)
    {
        MarkSeen(CollectionKind.Skill, index);
        int slot = System.Array.IndexOf(equippedSkills, index);
        if (slot >= 0)
        {
            equippedSkillRanks[slot]++;
            skillReadyAt[slot] = Mathf.Min(skillReadyAt[slot], elapsed + .25f);
            return;
        }
        if (runSkillRanks[index] == 0)
        {
            int victim = RunSkillReplacementVictim();
            if (victim >= 0)
            {
                runSkillRanks[victim] = 0;
                runSkillReadyAt[victim] = 0f;
            }
        }
        runSkillRanks[index]++;
        runSkillReadyAt[index] = elapsed + .25f;
    }

    private bool TryCastSkill(SkillId id)
    {
        Vector3 origin = actor.position;
        Color ice = new(.55f, .89f, 1f);
        Color violet = new(.79f, .52f, 1f);
        switch (id)
        {
            case SkillId.CrystalVolley:
            {
                if (Nearest(origin, 8f) == null) return false;
                shotStyle = ShotStyle.Crystal;
                int count = 6 + soulBonusProjectiles;
                for (int i = 0; i < count; i++)
                    Shoot(Quaternion.Euler(0f, i * (360f / count), 0f) * actor.forward, 13f);
                shotStyle = ShotStyle.Orb;
                Ring(origin, 1.7f, Mint);
                FxFlash(origin, Mint, 1.5f, .08f);
                break;
            }
            case SkillId.RepairKit:
                if (hp > maxHp * .75f) return false;
                hp = Mathf.Min(maxHp, hp + maxHp * .18f * BenchmarkHealScale);
                PlayEffect("heal", origin, 2.2f, () =>
                {
                    if (FxReady) FxHeal(origin, Mint);
                    else PixelBurst(origin, Mint, 10, .7f);
                });
                Sound(collectSound);
                break;
            case SkillId.ShockRing:
                if (Nearest(origin, 3.75f) == null) return false;
                AreaHit(origin, 3.8f, 27f, Gold, showRing: !FxReady);
                if (FxReady) FxPulse(origin, 3.8f, Gold);
                break;
            case SkillId.SparkLance:
            {
                Enemy target = Nearest(origin, 13f);
                if (target == null) return false;
                Vector3 position = target.Root.position;
                FxLightning(origin, position, ice, .22f);
                PlayEffect("lightning", position, 1.6f, () =>
                {
                    if (FxReady) EmitHitSparks(position + Vector3.up * .4f, position - origin, true, ice);
                    else PixelBurst(position, ice, 6, .6f);
                });
                Hurt(target, 39f);
                ApplyShock(target, .9f);
                break;
            }
            case SkillId.FrostCloud:
            {
                float radius = 4.5f * AreaScale;
                if (Nearest(origin, radius) == null) return false;
                foreach (Enemy enemy in enemies)
                    if ((enemy.Root.position - origin).sqrMagnitude <= radius * radius)
                        enemy.SlowTime = Mathf.Max(enemy.SlowTime, 2.8f * soulDurationScale);
                AreaHit(origin, 4.5f, 12f, ice, showRing: false);
                PlayEffect("frost", origin, radius * 2f, () =>
                {
                    if (FxReady) FxFrost(origin, radius, ice);
                    else SpawnImpact(origin, ImpactStyle.Frost, radius);
                });
                break;
            }
            case SkillId.TwinEmber:
            {
                Enemy target = Nearest(origin, 11f);
                if (target == null) return false;
                Vector3 delta = target.Root.position - origin;
                Vector3 direction = delta.sqrMagnitude > .01f ? delta.normalized : actor.forward;
                shotStyle = ShotStyle.Fireball;
                int count = 2 + soulBonusProjectiles;
                for (int i = 0; i < count; i++)
                    Shoot(Quaternion.Euler(0, (i - (count - 1) * .5f) * 12f, 0) * direction, 19f, true);
                shotStyle = ShotStyle.Orb;
                Ring(origin, 1.45f, Gold);
                FxFlash(origin, Gold, 1.2f, .08f);
                break;
            }
            case SkillId.GuardField:
                if (Nearest(origin, 4f) == null) return false;
                ApplyShield(24f, 6f);
                PlayEffect("shield", origin, 2.6f, () =>
                {
                    if (FxReady) FxShield(origin, Mint);
                    else Ring(origin, 1.45f, Mint);
                });
                break;
            case SkillId.MagnetPulse:
            {
                bool pulled = false;
                foreach (Pickup pickup in pickups)
                {
                    if (pickup.Kind != PickupKind.Experience) continue;
                    if ((pickup.Root.position - origin).sqrMagnitude > 12f * 12f) continue;
                    pickup.Pulling = true;
                    pulled = true;
                }
                if (!pulled) return false;
                Ring(origin, 4.2f, Mint);
                FxImplode(origin, 4.2f, 18, Mint, .25f);
                break;
            }
            case SkillId.MineDrop:
            {
                Enemy target = Nearest(origin, 7.5f);
                if (target == null) return false;
                PlaceMine(target.Root.position);
                break;
            }
            case SkillId.Overdrive:
                if (Nearest(origin, 7f) == null) return false;
                overdriveUntil = elapsed + 3f;
                if (FxReady)
                {
                    FxEmbers(origin, 16, Gold, 4f);
                    FxShockwave(origin, 1.6f, Gold, .25f, .25f);
                }
                else PixelBurst(origin, Gold, 10, 1.05f);
                break;
            case SkillId.RiftBurst:
            {
                Enemy target = Nearest(origin, 13f);
                if (target == null) return false;
                Vector3 center = target.Root.position;
                FxLightning(origin, center, violet, .1f);
                AreaHit(center, 3.45f, 50f, violet, showRing: false);
                PlayEffect("rift", center, 6.9f, () =>
                {
                    if (FxReady) FxRift(center, 3.45f, violet);
                    else SpawnImpact(center, ImpactStyle.Rift, 3.45f);
                });
                Shake(.12f, .12f);
                break;
            }
            case SkillId.LastStand:
                if (hp > maxHp * .38f) return false;
                hp = Mathf.Min(maxHp, hp + maxHp * .32f * BenchmarkHealScale);
                AreaHit(origin, 4.8f, 53f, violet, showRing: !FxReady);
                PlayEffect("heal", origin, 2.6f, () =>
                {
                    if (FxReady)
                    {
                        FxHeal(origin, violet);
                        FxPulse(origin, 4.8f, violet);
                    }
                    else PixelBurst(origin, violet, 16, 1.3f);
                });
                Shake(.2f, .18f);
                break;
            case SkillId.SpinningPicks:
                if (Nearest(origin, 6f) == null) return false;
                StartOrbit(3, 2.5f, 17f, 5f, 260f, Gold, false);
                break;
            case SkillId.CrystalStorm:
                if (CastCrystalStorm(origin, 5) == 0) return false;
                break;
            case SkillId.LavaTrail:
                if (Nearest(origin, 6.5f) == null) return false;
                lavaUntil = elapsed + 5f;
                nextLavaDrop = elapsed;
                if (FxReady) FxEmbers(origin, 14, Lava, 3f);
                break;
            case SkillId.GravityCrystal:
            {
                Enemy target = Nearest(origin, 11f);
                if (target == null) return false;
                StartGravityWell(target.Root.position);
                break;
            }
            default:
                return TryCastSoulstoneSkill(id, origin);
        }
        return true;
    }

    private void DrawSkillLoadout()
    {
        Fill(guiScreenBounds, new(.018f, .027f, .049f, .90f));
        Card(new(76, 36, 1128, 648), new(.06f, .104f, .15f), 20f);
        Label(new(108, 52, 540, 44), "출격 스킬 장착", 34, Text, true);
        int equippedCount = (equippedSkills[0] >= 0 ? 1 : 0) + (equippedSkills[1] >= 0 ? 1 : 0);
        Label(new(856, 58, 312, 34), $"선장착 {equippedCount}/2  ·  전투 최대 6슬롯", 17, Mint, true, TextAnchor.MiddleRight);

        int sigIdx = (int)CurrentClassSpec.ExclusiveSkill;
        bool sigUnlocked = IsSkillAvailable(sigIdx);
        Label(new(108, 96, 1060, 24),
            $"현재 대원 [{Roster[selection].Name} · {CurrentClassSpec.Archetype}] 전용 액티브: {SkillCatalog[sigIdx].Name} ({(sigUnlocked ? "출격 장착 가능" : "전투 중 등장 · Lv.3 달성 시 영구 해금")})",
            15, Accent, true);

        const int cols = 3;
        const float cellW = 350f, cellH = 47f, gapX = 11f, gapY = 5f;
        for (int i = 0; i < SkillCatalog.Length; i++)
        {
            var skill = SkillCatalog[i];
            int col = i % cols, line = i / cols;
            Rect row = new(108f + col * (cellW + gapX), 124f + line * (cellH + gapY), cellW, cellH);
            bool available = IsSkillAvailable(i);
            bool equipped = System.Array.IndexOf(equippedSkills, i) >= 0;
            bool isExclusive = i >= ExclusiveSkillStartIndex;
            if (skillsCursor == i)
                RoundFill(new(row.x - 2f, row.y - 2f, row.width + 4f, row.height + 4f), Mint, 14f);
            Color background = equipped ? new(.19f, .34f, .37f) : isExclusive ? new(.13f, .14f, .24f) : new(.10f, .15f, .23f);
            if (available)
            {
                if (Button(row, "", background, Text)) ToggleSkill(i);
            }
            else Fill(row, background);

            Rect iconBox = new(row.x + 7f, row.y + 6f, 34f, 34f);
            if (!DrawIcon(SkillIconId(i), iconBox, available ? 1f : .45f))
            {
                Texture2D glyph = GetSkillGlyphIcon(i);
                if (glyph)
                {
                    Color saved = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, available ? 1f : .45f);
                    GUI.DrawTexture(iconBox, glyph, ScaleMode.ScaleToFit, true);
                    GUI.color = saved;
                }
            }

            Label(new(row.x + 48f, row.y + 2f, 178f, 21f), skill.Name, 14, available ? (isExclusive ? Gold : Text) : Muted, true);
            string status = equipped ? "장착 중" : available ? $"{skill.Cooldown:0.#}초" :
                skill.Maps < 0 ? "무한 골렘 3" : $"{skill.Maps}맵 / 마스터";
            Label(new(row.x + 230f, row.y + 2f, 110f, 21f), status, 12, equipped ? Mint : available ? Sky : Muted,
                true, TextAnchor.MiddleRight);
            Label(new(row.x + 48f, row.y + 23f, 294f, 20f), skill.Effect, 11, Muted);
        }

        string backLabel = skillsReturnPhase == Phase.Loadout ? "장비 화면으로" : "도감으로";
        if (Button(new(108, 636, 184, 38), backLabel, Mint, Ink))
        {
            skillLoadoutMessage = null;
            phase = skillsReturnPhase;
        }
        if (skillLoadoutMessage != null)
            Label(new(334, 636, 728, 36), skillLoadoutMessage, 16, Gold);
    }

    private void DrawSkillHud() => DrawSoulstoneActionBar();

    private void TestCommonSkills()
    {
        for (int i = 0; i < SkillCatalog.Length; i++)
            if (!IsSkillAvailable(i)) throw new System.Exception($"Skill {i} did not unlock");

        Select(0);
        ToggleSkill((int)SkillId.CrystalVolley);
        ToggleSkill((int)SkillId.RepairKit);
        ToggleSkill((int)SkillId.ShockRing);
        if (equippedSkills[0] != 0 || equippedSkills[1] != 1)
            throw new System.Exception("The common skill loadout did not enforce its two-slot limit");
        Begin();
        elapsed = 2f;
        UpdateSkills();
        if (shots.Count != 6 || skillReadyAt[0] <= elapsed)
            throw new System.Exception("Crystal Volley did not fire or start its cooldown");
        hp = maxHp * .5f;
        UpdateSkills();
        if (shots.Count != 6 || !Mathf.Approximately(hp, maxHp * .68f) || skillReadyAt[1] <= elapsed)
            throw new System.Exception("The cooldown or conditional healing failed");

        float previousCooldown = skillReadyAt[1] - elapsed;
        for (int rank = 2; rank <= 3; rank++)
        {
            ApplySkillUpgrade((int)SkillId.RepairKit);
            if (SkillRank((int)SkillId.RepairKit) != rank)
                throw new System.Exception($"Equipped Repair Kit did not reach Lv.{rank}");

            elapsed = skillReadyAt[1];
            hp = maxHp * .5f;
            UpdateSkills();
            float readyAt = skillReadyAt[1];
            float cooldown = readyAt - elapsed;
            if (!Mathf.Approximately(hp, maxHp * .68f) || cooldown <= .01f || cooldown >= previousCooldown)
                throw new System.Exception($"Equipped Repair Kit did not cast with a shorter Lv.{rank} cooldown");

            hp = maxHp * .5f;
            elapsed = readyAt - .01f;
            UpdateSkills();
            if (!Mathf.Approximately(hp, maxHp * .5f) || skillReadyAt[1] != readyAt)
                throw new System.Exception($"Equipped Repair Kit recast before its Lv.{rank} cooldown ended");
            elapsed = readyAt;
            UpdateSkills();
            if (!Mathf.Approximately(hp, maxHp * .68f) || skillReadyAt[1] <= elapsed)
                throw new System.Exception($"Equipped Repair Kit did not recast after its Lv.{rank} cooldown ended");
            previousCooldown = cooldown;
        }

        ToggleSkill(0);
        ToggleSkill(1);
        if (equippedSkills[0] != -1 || equippedSkills[1] != -1)
            throw new System.Exception("Skill removal failed");

        Begin();
        Vector3 origin = actor.position;
        DropExperience(origin + Vector3.right * 12.1f, 1);
        Pickup distantShard = pickups[^1];
        DropSpecial(PickupKind.Heal, origin + Vector3.left * 8f);
        Pickup healingCrystal = pickups[^1];
        DropExperience(origin + Vector3.right * 11.9f, 1);
        Pickup shard = pickups[^1];
        Vector3 shardStart = shard.Root.position;
        int experienceBefore = experience;
        if (!TryCastSkill(SkillId.MagnetPulse) || !shard.Pulling || shard.Root.position != shardStart ||
            distantShard.Pulling || healingCrystal.Pulling)
            throw new System.Exception("Magnet Pulse did not start pulling only nearby experience crystals in place");

        const float pickupStep = .02f;
        elapsed += pickupStep;
        MovePickups(pickupStep);
        if (!pickups.Contains(shard) || experience != experienceBefore ||
            (shard.Root.position - origin).sqrMagnitude >= (shardStart - origin).sqrMagnitude)
            throw new System.Exception("Magnet Pulse did not move the experience crystal toward the player over time");
        for (int step = 0; step < 60 && pickups.Contains(shard); step++)
        {
            elapsed += pickupStep;
            MovePickups(pickupStep);
        }
        if (pickups.Contains(shard) || experience != experienceBefore + shard.Value ||
            !pickups.Contains(distantShard) || !pickups.Contains(healingCrystal))
            throw new System.Exception("Magnet Pulse did not collect only the pulled experience crystal");

        SpawnEnemy(0, origin + Vector3.right * 1.65f);
        Enemy target = enemies[^1];
        if (!TryCastSkill(SkillId.ShockRing) || target.Health > 0f)
            throw new System.Exception("Shock Ring did not hit a nearby enemy");
        SpawnEnemy(0, origin + Vector3.right * 1.85f);
        target = enemies[^1];
        if (!TryCastSkill(SkillId.SparkLance) || target.Health > 0f)
            throw new System.Exception("Spark Lance did not hit the target");
        SpawnEnemy(1, origin + Vector3.right * 1.8f);
        target = enemies[^1];
        if (!TryCastSkill(SkillId.FrostCloud) || target.SlowTime <= 0f || target.Health >= target.MaxHealth)
            throw new System.Exception("Frost Cloud did not damage and slow the target");
        if (!TryCastSkill(SkillId.TwinEmber) || shots.Count != 2 || !shots[0].Explosive || !shots[1].Explosive)
            throw new System.Exception("Twin Ember did not fire two explosive projectiles");
        if (!TryCastSkill(SkillId.GuardField)) throw new System.Exception("Guard Field did not activate");
        float healthBefore = hp;
        DamagePlayer(16f);
        if (hp != healthBefore || shieldCharge != 8f) throw new System.Exception("Guard Field did not absorb damage");
        if (!TryCastSkill(SkillId.MineDrop) || mines.Count != 1)
            throw new System.Exception("Mine Drop did not place a mine");
        if (!TryCastSkill(SkillId.Overdrive) || overdriveUntil <= elapsed)
            throw new System.Exception("Overdrive did not start");
        if (!TryCastSkill(SkillId.RiftBurst) || target.Health > 0f)
            throw new System.Exception("Rift Burst did not hit the target");
        hp = maxHp * .25f;
        if (!TryCastSkill(SkillId.LastStand) || !Mathf.Approximately(hp, maxHp * .57f))
            throw new System.Exception("Last Stand did not restore health");
    }
}
