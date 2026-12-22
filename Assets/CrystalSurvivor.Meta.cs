using UnityEngine;

// Permanent progression: every run pays out crystal shards, spent on small lasting upgrades from the menu (U).
public sealed partial class CrystalSurvivor
{
    private const string ShardKey = "crystal-meta-shards";
    private const string MetaLevelPrefix = "crystal-meta-level-";
    private const string EndlessMetaKey = "crystal-meta-overlimit";

    private readonly struct MetaUpgrade
    {
        public readonly string Name, Effect;
        public readonly int MaxLevel, BaseCost;
        public MetaUpgrade(string name, string effect, int maxLevel, int baseCost)
        {
            Name = name; Effect = effect; MaxLevel = maxLevel; BaseCost = baseCost;
        }
    }

    private static readonly MetaUpgrade[] MetaUpgrades =
    {
        new("단단한 몸", "최대 체력 +8", 5, 30),
        new("예리한 수정", "피해 +5%", 5, 40),
        new("가벼운 발", "이동 속도 +3%", 5, 30),
        new("자석 장갑", "수집 범위 +10%", 5, 25),
        new("빠른 손", "공격 속도 +4%", 5, 40),
        new("다시 뽑기", "레벨업 다시 뽑기 +1", 2, 80),
        new("두 번째 숨", "런마다 1회 부활 (체력 50%)", 1, 200),
        new("네 번째 카드", "레벨업 선택지 4장", 1, 500),
        new("행운의 부적", "희귀·영웅 특성 확률 증가", 5, 50),
        new("조각 수집가", "수정 조각 획득 +10%", 5, 60)
    };

    private int shardBank = -1;
    private int runShards;
    private bool runShardsPaid, clearBonus;
    private int revivesLeft;
    private float graceUntil = -1f;

    private int ShardBank
    {
        get
        {
            if (shardBank < 0) shardBank = PlayerPrefs.GetInt(ShardKey, 0);
            return shardBank;
        }
    }

    // Smoke and balance tests run with no upgrades so their numbers stay fixed.
    private int smokeMetaOverrideIndex = -1, smokeMetaOverrideLevel;
    private int MetaLevel(int index)
    {
        if ((uint)index >= (uint)MetaUpgrades.Length) return 0;
        if (smokeTesting && smokeMetaOverrideIndex == index)
            return Mathf.Clamp(smokeMetaOverrideLevel, 0, MetaUpgrades[index].MaxLevel);
        return (smokeTesting || balanceTesting) && !metaTesting ? 0 :
            Mathf.Clamp(PlayerPrefs.GetInt(MetaLevelPrefix + index), 0, MetaUpgrades[index].MaxLevel);
    }
    private int EndlessMetaLevel => (smokeTesting || balanceTesting) && !metaTesting ? 0 : Mathf.Max(0, PlayerPrefs.GetInt(EndlessMetaKey, 0));
    private int EndlessMetaCost => 120 + EndlessMetaLevel * 40;
    private bool metaTesting;

    private int MetaCost(int index) => MetaUpgrades[index].BaseCost * (MetaLevel(index) + 1);

    private int TotalMetaSpentShards
    {
        get
        {
            int spent = 0;
            for (int i = 0; i < MetaUpgrades.Length; i++)
            {
                int lv = PlayerPrefs.GetInt(MetaLevelPrefix + i, 0);
                if (lv > 0) spent += MetaUpgrades[i].BaseCost * lv * (lv + 1) / 2;
            }
            int over = Mathf.Max(0, PlayerPrefs.GetInt(EndlessMetaKey, 0));
            if (over > 0) spent += over * 120 + 40 * over * (over - 1) / 2;
            return spent;
        }
    }

    private bool BuyEndlessMeta()
    {
        int cost = EndlessMetaCost;
        if (ShardBank < cost) return false;
        int next = EndlessMetaLevel + 1;
        shardBank = ShardBank - cost;
        PlayerPrefs.SetInt(ShardKey, shardBank);
        PlayerPrefs.SetInt(EndlessMetaKey, next);
        PlayerPrefs.Save();
        PlaySfx(buySound, .65f, .08f);
        return true;
    }

    private bool RefundAllMeta()
    {
        int refund = TotalMetaSpentShards;
        if (refund <= 0) return false;
        for (int i = 0; i < MetaUpgrades.Length; i++)
            PlayerPrefs.SetInt(MetaLevelPrefix + i, 0);
        PlayerPrefs.SetInt(EndlessMetaKey, 0);
        shardBank = ShardBank + refund;
        PlayerPrefs.SetInt(ShardKey, shardBank);
        PlayerPrefs.Save();
        PlaySfx(chimeSound, .6f, 0f);
        return true;
    }

    private bool BuyMeta(int index)
    {
        int level = MetaLevel(index);
        if (level >= MetaUpgrades[index].MaxLevel || ShardBank < MetaCost(index)) return false;
        shardBank = ShardBank - MetaCost(index);
        PlayerPrefs.SetInt(ShardKey, shardBank);
        PlayerPrefs.SetInt(MetaLevelPrefix + index, level + 1);
        PlayerPrefs.Save();
        PlaySfx(buySound, .6f, 0f);
        return true;
    }

    // Called at the end of Begin, after gear and the arsenal reset.
    private void ApplyMeta()
    {
        int overLimit = EndlessMetaLevel;
        maxHp += 8f * MetaLevel(0) + 3f * overLimit;
        hp = maxHp;
        damageMultiplier *= (1f + .05f * MetaLevel(1)) * (1f + .02f * overLimit);
        movementMultiplier *= 1f + .03f * MetaLevel(2);
        collectionRange *= 1f + .1f * MetaLevel(3);
        attackSpeed *= 1f + .04f * MetaLevel(4);
        rerollsLeft += MetaLevel(5);
        // The "진화의 힘" achievement grants one permanent extra reroll.
        if (!smokeTesting && !balanceTesting && HasAchievement(AchievementId.Evolution)) rerollsLeft++;
        // A hero who finished all three of its challenges hits a little harder.
        if (!dailyRun.HasValue && IsHeroMastered(selection)) damageMultiplier *= 1f + MasteryDamageBonus;
        revivesLeft = MetaLevel(6);
        runShards = 0;
        runShardsPaid = clearBonus = false;
        graceUntil = -1f;
    }

    // Shards for this run: kills, time survived, bosses, and a bonus for clearing a story map.
    private int ShardsEarned(bool cleared) => Mathf.FloorToInt(ShardRewardScale * DailyRunShardScale * (1f + .1f * MetaLevel(9)) *
        (kills / 12 + Mathf.FloorToInt(elapsed / 60f) * 4 + bossesDefeated * 25 + (cleared ? 40 : 0)));

    // Pays only what is new since the last payout, so a run that continues after victory still earns.
    private void PayShards(bool cleared)
    {
        clearBonus |= cleared;
        runShardsPaid = true;
        // The daily expedition borrows heroes and bends the rules, so it pays its own bonus instead.
        if (!dailyRun.HasValue)
        {
            OnRunFinished();
            if (cleared) OnRunCleared();
        }
        int total = ShardsEarned(clearBonus);
        int delta = total - runShards;
        if (delta <= 0) return;
        runShards = total;
        if (smokeTesting && !metaTesting) return;
        shardBank = ShardBank + delta;
        if (smokeTesting || capturingUi) return;
        PlayerPrefs.SetInt(ShardKey, shardBank);
        PlayerPrefs.Save();
    }

    private string ShardLine => runShardsPaid ? $"수정 조각 +{runShards}  (보유 {ShardBank})" : "";

    // One revive per run if bought: back to half health and a blast that clears space.
    private bool TryRevive()
    {
        if (revivesLeft <= 0) return false;
        revivesLeft--;
        hp = maxHp * .5f;
        hitFlash = .32f;
        graceUntil = elapsed + 1.5f; // short grace so the player is not killed again at once
        Vector3 at = actor.position;
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            Enemy enemy = enemies[i];
            Vector3 away = enemy.Root.position - at;
            away.y = 0f;
            if (away.sqrMagnitude > 5f * 5f) continue;
            if (away.sqrMagnitude > .0001f) enemy.Knock = away.normalized * 7f;
        }
        ClearEnemyShots(false);
        ShowBanner("두 번째 숨!", "체력 50%로 다시 일어났습니다", Mint);
        PlaySfx(reviveSound, .7f, 0f);
        Shake(.25f, .2f);
        PlayEffect("revive", at, 6f, () =>
        {
            if (!FxReady) return;
            FxFlash(at + Vector3.up * .8f, Mint, 3.2f, .16f);
            FxShockwave(at, 5f, Mint, .45f, .35f);
            FxSparkle(at + Vector3.up * .6f, 20, Gold, 1.6f);
        });
        return true;
    }

    private void DrawMetaShop()
    {
        Fill(guiScreenBounds, new(.018f, .027f, .049f, .86f));
        RoundFill(new(213, 44, 854, 632), new(.06f, .104f, .15f), 22f);
        Label(new(248, 62, 500, 46), "영구 강화", 36, Text, true);
        Label(new(250, 110, 600, 26), "탐험마다 모은 수정 조각으로 능력을 영구히 올리거나 언제든 전액 환불할 수 있습니다.", 15, Muted);
        RoundFill(new(834, 72, 198, 40), new(.13f, .2f, .27f), 20f);
        Label(new(834, 72, 198, 40), $"수정 조각 {ShardBank:N0}", 17, Gold, true, TextAnchor.MiddleCenter);
        for (int i = 0; i < MetaUpgrades.Length; i++)
        {
            MetaUpgrade item = MetaUpgrades[i];
            int level = MetaLevel(i);
            bool maxed = level >= item.MaxLevel;
            bool affordable = !maxed && ShardBank >= MetaCost(i);
            Rect row = new(250 + i % 2 * 400, 148 + i / 2 * 76, 380, 68);
            if (metaCursor == i)
                RoundFill(new(row.x - 2f, row.y - 2f, row.width + 4f, row.height + 4f), Mint, 16f);
            RoundFill(row, metaCursor == i ? new(.14f, .21f, .31f) : new(.10f, .15f, .23f), 14f);
            Label(new(row.x + 16, row.y + 6, 150, 24), item.Name, 17, Text, true);
            Label(new(row.x + 16, row.y + 34, 224, 24), item.Effect, 14, Muted);
            for (int pip = 0; pip < item.MaxLevel; pip++)
                RoundFill(new(row.x + 174 + pip * 14, row.y + 14, 10, 8), pip < level ? Gold : new Color(.2f, .26f, .34f), 4f);
            Rect buy = new(row.x + 250, row.y + 12, 114, 42);
            if (maxed) Label(buy, "최대", 15, Mint, true, TextAnchor.MiddleCenter);
            else if (Button(buy, $"{MetaCost(i)}", Gold, Ink, affordable))
                BuyMeta(i);
        }

        // Infinite Shard Sink: Abyss Resonance Tempering (심연 공명 단련)
        int overLv = EndlessMetaLevel;
        int overCost = EndlessMetaCost;
        bool overSelected = metaCursor == MetaUpgrades.Length;
        Rect overRow = new(250, 534, 780, 56);
        RoundFill(new(overRow.x - 1.5f, overRow.y - 1.5f, overRow.width + 3f, overRow.height + 3f), overSelected ? Mint : Fade(Gold, .45f), 15f);
        RoundFill(overRow, overSelected ? new(.14f, .21f, .31f) : new(.09f, .13f, .21f), 14f);
        Label(new(overRow.x + 18, overRow.y + 6, 480, 22), $"✦ 심연 공명 단련  Lv.{overLv}  (무한 한계 돌파)", 16, Gold, true);
        Label(new(overRow.x + 18, overRow.y + 29, 560, 20),
            $"단계당 전체 피해 +2% · 최대 체력 +3 영구 누적 (현재 +{overLv * 2}% 피해, +{overLv * 3} 체력)", 12, Muted);
        if (Button(new(overRow.xMax - 166, overRow.y + 8, 150, 40), $"단련 · {overCost}", Gold, Ink, ShardBank >= overCost))
            BuyEndlessMeta();

        if (Button(new(250, 608, 177, 46), "돌아가기", Mint, Ink)) phase = Phase.Menu;
        int refundable = TotalMetaSpentShards;
        if (Button(new(782, 608, 248, 46), refundable > 0 ? $"강화 초기화 (+{refundable:N0} 환불)" : "강화 초기화", new(.18f, .23f, .32f), refundable > 0 ? Coral : Muted, refundable > 0))
            RefundAllMeta();
    }

    private void TestMeta()
    {
        int savedBank = shardBank;
        Begin(true);
        metaTesting = true;
        try
        {
            kills = 120;
            elapsed = 300f;
            bossesDefeated = 1;
            shardBank = 0;
            PayShards(false);
            if (runShards != 10 + 20 + 25 || shardBank != runShards) throw new System.Exception("Shard payout was wrong");
            PayShards(false);
            if (shardBank != runShards) throw new System.Exception("Shards were paid twice");

            revivesLeft = 1;
            hp = 1f;
            hitFlash = 0f;
            graceUntil = -1f;
            DamagePlayer(50f);
            if (phase != Phase.Playing || hp < maxHp * .5f - .01f) throw new System.Exception("Revive did not save the player");
            hitFlash = 0f;
            graceUntil = -1f;
            hp = 1f;
            DamagePlayer(50f);
            if (phase != Phase.Defeat) throw new System.Exception("Revive worked twice");
        }
        finally
        {
            metaTesting = false;
            shardBank = savedBank;
        }
    }
}
