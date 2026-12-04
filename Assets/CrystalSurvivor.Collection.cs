using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CrystalSurvivor
{
    private enum CollectionKind { Weapon, Evolution, Passive, Skill, Trait, Enemy }
    private const string CollectionSeenPrefix = "crystal-collection-seen-";
    private const string CollectionRewardsKey = "crystal-collection-rewards";
    private const int CollectionRerollReward = 1 << 1;
    private const int CollectionBanishReward = 1 << 2;
    private static readonly string[] CollectionTabs = { "무기", "진화 무기", "장신구", "공용 스킬", "특성", "적" };
    private static readonly (int Percent, int Shards, string Unlock)[] CollectionRewards =
    {
        (25, 50, ""),
        (50, 100, "영구 다시 뽑기 +1"),
        (75, 150, "런마다 카드 제외 1회"),
        (100, 250, "")
    };

    private readonly struct CollectionEntry
    {
        public readonly CollectionKind Kind;
        public readonly string Id, Name, Detail;
        public readonly Offer? IconOffer;

        public CollectionEntry(CollectionKind kind, string id, string name, string detail, Offer? iconOffer = null)
        {
            Kind = kind;
            Id = id;
            Name = name;
            Detail = detail;
            IconOffer = iconOffer;
        }

        public (CollectionKind Kind, string Id) Key => (Kind, Id);
    }

    private List<CollectionEntry> collectionCatalog;
    private readonly HashSet<(CollectionKind Kind, string Id)> collectionSeen = new();
    private HashSet<(CollectionKind Kind, string Id)> collectionPreview;
    private int collectionRewardMask;
    private bool collectionLoaded;
    private bool collectionBanishReady;
    private Offer? collectionBan;

    private bool CollectionEnabled => !smokeTesting && !balanceTesting && !capturingUi;
    private List<CollectionEntry> CollectionCatalog => collectionCatalog ??= BuildCollectionCatalog();

    private List<CollectionEntry> BuildCollectionCatalog()
    {
        var entries = new List<CollectionEntry>();
        foreach (Attack attack in Enum.GetValues(typeof(Attack)))
        {
            int index = (int)attack;
            entries.Add(new(CollectionKind.Weapon, index.ToString(), WeaponName(attack), WeaponDescription(attack),
                new Offer(OfferKind.NewWeapon, index)));
            var evolution = Evolutions[index];
            entries.Add(new(CollectionKind.Evolution, index.ToString(), evolution.Name,
                $"{WeaponName(attack)} Lv.5 + {PassiveCatalog[(int)evolution.Partner].Name}", new Offer(OfferKind.Evolve, index)));
        }

        for (int i = 0; i < PassiveCatalog.Length; i++)
            entries.Add(new(CollectionKind.Passive, i.ToString(), PassiveCatalog[i].Name, PassiveCatalog[i].Effect,
                new Offer(OfferKind.NewPassive, i)));
        for (int i = 0; i < SkillCatalog.Length; i++)
            entries.Add(new(CollectionKind.Skill, i.ToString(), SkillCatalog[i].Name, SkillCatalog[i].Effect,
                new Offer(OfferKind.Skill, i)));
        foreach (SoulstoneMod mod in Enum.GetValues(typeof(SoulstoneMod)))
        {
            int packed = PackSoulstoneOffer(mod, SoulstoneRarity.Common);
            var info = DescribeSoulstoneOffer(packed);
            entries.Add(new(CollectionKind.Trait, ((int)mod).ToString(), info.Name, info.Detail,
                new Offer(OfferKind.Soulstone, packed)));
        }

        entries.Add(new(CollectionKind.Enemy, enemyModels[0] ? enemyModels[0].name : "mite", "수정 진드기", "일반 적"));
        entries.Add(new(CollectionKind.Enemy, enemyModels[1] ? enemyModels[1].name : "wisp", "위습", "일반 적"));
        foreach (GameObject model in miteVariants) AddCollectionVariant(entries, model);
        foreach (GameObject model in wispVariants) AddCollectionVariant(entries, model);
        entries.Add(new(CollectionKind.Enemy, "shooter", "원거리 위습", "거리를 벌리며 구체를 발사합니다"));
        entries.Add(new(CollectionKind.Enemy, "treasure", "보물 위습", "도주하기 전에 처치하면 상자를 떨어뜨립니다"));
        entries.Add(new(CollectionKind.Enemy, "rammer", "철갑 돌진충", "공방 · 정면으로 돌진합니다"));
        entries.Add(new(CollectionKind.Enemy, "sentinel", "수정 감시기", "공방 · 범위를 조준한 뒤 공격합니다"));
        foreach (EliteTrait trait in Enum.GetValues(typeof(EliteTrait)))
        {
            string name = trait == EliteTrait.None ? "엘리트" : $"엘리트 · {EliteTraitNames[(int)trait]}";
            entries.Add(new(CollectionKind.Enemy, $"elite-{trait}", name, "강화 개체"));
        }
        entries.Add(new(CollectionKind.Enemy, "boss-0", "수정 골렘", "보스"));
        if (magmaBossModel) entries.Add(new(CollectionKind.Enemy, "boss-1", "용암 거신", "보스"));
        if (riftBossModel) entries.Add(new(CollectionKind.Enemy, "boss-2", "균열 집정관", "보스"));
        return entries;
    }

    private static void AddCollectionVariant(List<CollectionEntry> entries, GameObject model)
    {
        if (!model || entries.Exists(entry => entry.Kind == CollectionKind.Enemy && entry.Id == model.name)) return;
        string name = model.name switch
        {
            "mite-amber" => "호박빛 진드기",
            "mite-ice" => "얼음 진드기",
            "mite-jade" => "비취 진드기",
            "crystal-beetle" => "수정 딱정벌레",
            "crystal-golem" => "변종 수정 골렘",
            "crystal-spider" => "수정 거미",
            "crystal-boar" => "수정 멧돼지",
            "toon-mushroom" => "버섯 괴물",
            "toon-lizard" => "도마뱀 괴물",
            "wisp-gold" => "황금 위습",
            "wisp-red" => "붉은 위습",
            "cave-bat" => "동굴 박쥐",
            "toon-ghost-miner" => "광부 유령",
            _ => model.name
        };
        entries.Add(new(CollectionKind.Enemy, model.name, name, "변종 모델"));
    }

    private static string CollectionSeenKey(CollectionKind kind, string id) => $"{CollectionSeenPrefix}{kind}-{id}";

    private void LoadCollection()
    {
        if (collectionLoaded) return;
        foreach (CollectionEntry entry in CollectionCatalog)
            if (PlayerPrefs.GetInt(CollectionSeenKey(entry.Kind, entry.Id)) != 0)
                collectionSeen.Add(entry.Key);
        collectionRewardMask = PlayerPrefs.GetInt(CollectionRewardsKey);
        collectionLoaded = true;
    }

    private static int CollectionPercent(int seen, int total) => total > 0 ? seen * 100 / total : 0;

    private static int CollectionMilestones(int seen, int total)
    {
        int percent = CollectionPercent(seen, total);
        int mask = 0;
        for (int i = 0; i < CollectionRewards.Length; i++)
            if (percent >= CollectionRewards[i].Percent) mask |= 1 << i;
        return mask;
    }

    private bool TryRecordCollectionEntry(HashSet<(CollectionKind Kind, string Id)> seen, CollectionKind kind, string id) =>
        !seen.Contains((kind, id)) && CollectionCatalog.Exists(entry => entry.Kind == kind && entry.Id == id)
        && seen.Add((kind, id));

    private void MarkSeen(CollectionKind kind, int id) => MarkSeen(kind, id.ToString());

    private void MarkSeen(CollectionKind kind, string id)
    {
        if (!CollectionEnabled) return;
        LoadCollection();
        if (!TryRecordCollectionEntry(collectionSeen, kind, id)) return;

        PlayerPrefs.SetInt(CollectionSeenKey(kind, id), 1);
        int newRewards = CollectionMilestones(collectionSeen.Count, CollectionCatalog.Count) & ~collectionRewardMask;
        if (newRewards != 0)
        {
            int shards = 0;
            for (int i = 0; i < CollectionRewards.Length; i++)
                if ((newRewards & (1 << i)) != 0) shards += CollectionRewards[i].Shards;
            shardBank = ShardBank + shards;
            collectionRewardMask |= newRewards;
            PlayerPrefs.SetInt(ShardKey, shardBank);
            PlayerPrefs.SetInt(CollectionRewardsKey, collectionRewardMask);
            ShowToast($"도감 보상 · 수정 조각 +{shards}");
        }
        PlayerPrefs.Save();
    }

    private void ResetCollectionRun()
    {
        collectionBan = null;
        collectionBanishReady = false;
        if (!CollectionEnabled) return;
        LoadCollection();
        LoadCollectionSeals();
        if ((collectionRewardMask & CollectionRerollReward) != 0) rerollsLeft++;
        collectionBanishReady = (collectionRewardMask & CollectionBanishReward) != 0;
    }

    private static (OfferKind Kind, int Index) CollectionBanKey(Offer offer) => offer.Kind switch
    {
        OfferKind.WeaponLevel => (OfferKind.NewWeapon, offer.Index),
        OfferKind.NewPassive or OfferKind.PassiveLevel => (OfferKind.NewPassive, UnpackPassiveOffer(offer.Index).Index),
        OfferKind.Soulstone => (OfferKind.Soulstone, (int)UnpackSoulstoneOffer(offer.Index).Mod),
        OfferKind.CoreRelic => (OfferKind.CoreRelic, (int)UnpackCoreRelicOffer(offer.Index).Relic),
        _ => (offer.Kind, offer.Index)
    };

    private bool IsCollectionBanned(Offer offer) =>
        collectionBan.HasValue && CollectionBanKey(collectionBan.Value) == CollectionBanKey(offer);

    private bool CanBanishCollectionOffer(Offer offer) =>
        phase == Phase.Upgrade && !chestChoice && collectionBanishReady && offers.Count > 1 && offer.Kind != OfferKind.Heal;

    private void BanishCollectionOffer(int index)
    {
        if (index < 0 || index >= offers.Count || !CanBanishCollectionOffer(offers[index])) return;
        collectionBan = offers[index];
        collectionBanishReady = false;
        offers.RemoveAt(index);
        offerCursor = -1;
    }

    private static readonly Rect CollectionViewport = new(110, 205, 1060, 329);
    private const int CollectionColumns = 4;
    private const float CollectionRow = 83f, CollectionCell = 73f;
    private const float CollectionDragThreshold = 10f;
    private int collectionTab;
    private bool collectionPointerDown, collectionDragged;
    private Vector2 collectionPointerStart, collectionPointerLast;
    private float collectionScroll;
    private float CollectionScrollMax
    {
        get
        {
            int count = 0;
            foreach (CollectionEntry entry in CollectionCatalog)
                if ((int)entry.Kind == collectionTab) count++;
            int rows = (count + CollectionColumns - 1) / CollectionColumns;
            return Mathf.Max(0f, rows * CollectionRow - (CollectionRow - CollectionCell) - CollectionViewport.height);
        }
    }

    private void OpenCollection()
    {
        if (!CollectionEnabled && collectionPreview == null) return;
        if (collectionPreview == null)
        {
            LoadCollection();
            LoadCollectionSeals();
        }
        SelectCollectionTab(0);
        phase = Phase.Collection;
    }

    private void SelectCollectionTab(int tab)
    {
        collectionTab = tab;
        collectionScroll = 0f;
        collectionPointerDown = false;
    }

    private void ScrollCollection(float delta) =>
        collectionScroll = Mathf.Clamp(collectionScroll + delta, 0f, CollectionScrollMax);

    private void UpdateCollectionScroll()
    {
        if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.JoystickButton4))
            SelectCollectionTab((collectionTab + CollectionTabs.Length - 1) % CollectionTabs.Length);
        if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.JoystickButton5))
            SelectCollectionTab((collectionTab + 1) % CollectionTabs.Length);
        bool down = Input.GetKeyDown(KeyCode.DownArrow);
        bool up = Input.GetKeyDown(KeyCode.UpArrow);
        if (down || up) collectionPointerDown = false;
        if (down) ScrollCollection(CollectionRow);
        if (up) ScrollCollection(-CollectionRow);
    }

    private void MoveCollectionPointer(Vector2 position)
    {
        if (!collectionDragged)
        {
            if ((position - collectionPointerStart).sqrMagnitude < CollectionDragThreshold * CollectionDragThreshold) return;
            collectionDragged = true;
        }
        ScrollCollection(collectionPointerLast.y - position.y);
        collectionPointerLast = position;
    }

    private (bool Consumed, bool Clicked) HandleCollectionPointer(
        EventType type, int button, Vector2 position, float scrollDelta)
    {
        if (type == EventType.ScrollWheel && CollectionViewport.Contains(position))
        {
            collectionPointerDown = false;
            ScrollCollection(scrollDelta * 28f);
            return (true, false);
        }
        if (button != 0) return (false, false);
        if (type == EventType.MouseDown)
        {
            collectionPointerDown = CollectionViewport.Contains(position);
            collectionDragged = false;
            collectionPointerStart = collectionPointerLast = position;
            return (collectionPointerDown, false);
        }
        if (collectionPointerDown && type is (EventType.MouseDrag or EventType.MouseUp))
        {
            MoveCollectionPointer(position);
            bool released = type == EventType.MouseUp;
            if (released) collectionPointerDown = false;
            return (true, released && !collectionDragged && CollectionViewport.Contains(position));
        }
        return (false, false);
    }

    private void TestCollectionPointer()
    {
        var previous = (collectionTab, collectionPointerDown, collectionDragged, collectionPointerStart, collectionPointerLast, collectionScroll);
        try
        {
            (bool Consumed, bool Clicked) Pointer(EventType type, Vector2 position) =>
                HandleCollectionPointer(type, 0, position, 0f);
            SelectCollectionTab((int)CollectionKind.Skill);
            Vector2 start = CollectionViewport.center;
            Vector2 smallMove = start + new Vector2(0f, -4f);
            Vector2 dragMove = start + new Vector2(0f, -16f);
            if (Pointer(EventType.MouseDown, start) != (true, false) ||
                Pointer(EventType.MouseDrag, smallMove) != (true, false) ||
                Pointer(EventType.MouseUp, smallMove) != (true, true) ||
                collectionScroll != 0f || collectionPointerDown)
                throw new Exception("Small collection pointer movement blocked a tap.");
            if (Pointer(EventType.MouseDown, start) != (true, false) ||
                Pointer(EventType.MouseDrag, dragMove) != (true, false) ||
                Pointer(EventType.MouseUp, dragMove) != (true, false) ||
                !collectionDragged || collectionScroll != 16f || collectionPointerDown)
                throw new Exception("Collection scroll released as a seal click.");
            if (Pointer(EventType.MouseDown, start) != (true, false) ||
                Pointer(EventType.MouseUp, dragMove) != (true, false) ||
                !collectionDragged || collectionPointerDown)
                throw new Exception("Collection release beyond the drag threshold registered a click.");
        }
        finally
        {
            (collectionTab, collectionPointerDown, collectionDragged, collectionPointerStart, collectionPointerLast, collectionScroll) = previous;
        }
    }

    private void DrawCollection()
    {
        // IMGUI receives both mouse events and the first touch's mouse events.
        Event input = Event.current;
        Vector2 position = input.mousePosition;
        Vector2 pointer = position - CollectionViewport.position;
        var (consumed, clicked) = HandleCollectionPointer(input.type, input.button, position, input.delta.y);
        if (consumed) input.Use();
        var seen = collectionPreview ?? collectionSeen;
        int total = CollectionCatalog.Count;
        int percent = CollectionPercent(seen.Count, total);
        Fill(guiScreenBounds, new(.018f, .027f, .049f, .90f));
        Card(new(78, 34, 1124, 654), new(.06f, .104f, .15f), 20f);
        Label(new(110, 51, 280, 52), "도감", 38, Text, true);
        if (Button(new(831, 56, 182, 44), "출격 스킬 장착", PanelLightColor, Mint)) OpenSkillsFrom(Phase.Collection);
        if (Button(new(1023, 56, 147, 44), "돌아가기", PanelLightColor, Text)) phase = Phase.Menu;
        Label(new(110, 105, 1060, 27),
            $"전체 수집  {seen.Count}/{total}  ·  {percent}%   |   사전 봉인  {collectionSealed.Count}/{MaxSealedEntries}  (발견 항목 클릭 시 런 등장 제외)",
            16, Mint, true);
        RoundFill(new(110, 138, 1060, 8), PanelLightColor, 4);
        if (seen.Count > 0) RoundFill(new(110, 138, 1060f * seen.Count / total, 8), Mint, 4);

        for (int i = 0; i < CollectionTabs.Length; i++)
        {
            int tabTotal = 0, tabSeen = 0;
            foreach (CollectionEntry entry in CollectionCatalog)
            {
                if ((int)entry.Kind != i) continue;
                tabTotal++;
                if (seen.Contains(entry.Key)) tabSeen++;
            }
            bool active = collectionTab == i;
            if (Button(new(110 + i * 178, 157, 170, 42), $"{CollectionTabs[i]}  {tabSeen}/{tabTotal}",
                active ? Mint : PanelLightColor, active ? Ink : Text))
                SelectCollectionTab(i);
        }

        GUI.BeginGroup(CollectionViewport);
        int slot = 0;
        foreach (CollectionEntry entry in CollectionCatalog)
        {
            if ((int)entry.Kind != collectionTab) continue;
            float x = slot % CollectionColumns * 264f, y = slot / CollectionColumns * CollectionRow - collectionScroll;
            slot++;
            if (y + CollectionCell <= 0f || y >= CollectionViewport.height) continue;
            bool discovered = seen.Contains(entry.Key);
            bool canSeal = discovered && CanSealCollectionEntry(entry);
            bool isSealed = canSeal && IsCollectionEntrySealed(entry);
            Rect cellRect = new(x, y, 254, CollectionCell);
            RoundFill(cellRect, isSealed ? new(.24f, .13f, .17f) : discovered ? PanelLightColor : new(.075f, .12f, .18f), 12f);
            DrawCollectionIcon(entry, new(x + 10, y + 14, 44, 44), discovered);
            Label(new(x + 63, y + 6, isSealed ? 132 : 181, 25), discovered ? entry.Name : "미발견", 16,
                isSealed ? Coral : discovered ? Text : Muted, true);
            if (isSealed)
            {
                RoundFill(new(x + 196, y + 8, 48, 20), Coral, 10f);
                Label(new(x + 196, y + 8, 48, 20), "봉인됨", 11, Ink, true, TextAnchor.MiddleCenter);
            }
            if (discovered) Label(new(x + 63, y + 31, 181, 35), entry.Detail, 12, Muted, wrap: true);
            if (clicked && canSeal && collectionPreview == null && cellRect.Contains(pointer) &&
                cellRect.Contains(collectionPointerStart - CollectionViewport.position))
                ToggleCollectionSeal(entry);
        }
        GUI.EndGroup();

        float scrollMax = CollectionScrollMax;
        if (scrollMax > 0f)
        {
            float thumb = CollectionViewport.height * CollectionViewport.height / (CollectionViewport.height + scrollMax);
            RoundFill(new(1166, CollectionViewport.y, 4, CollectionViewport.height), PanelLightColor, 2);
            RoundFill(new(1166, CollectionViewport.y + (CollectionViewport.height - thumb) * collectionScroll / scrollMax,
                4, thumb), Mint, 2);
        }

        Label(new(110, 550, 650, 28), "수집 보상", 18, Text, true);
        int mask = collectionPreview == null ? collectionRewardMask : CollectionMilestones(seen.Count, total);
        for (int i = 0; i < CollectionRewards.Length; i++)
        {
            var reward = CollectionRewards[i];
            bool received = (mask & (1 << i)) != 0;
            float x = 110 + i * 267;
            RoundFill(new(x, 583, 259, 79), received ? new(.13f, .27f, .29f) : PanelLightColor, 12f);
            Label(new(x + 12, 589, 100, 24), $"{reward.Percent}%", 17, received ? Mint : Text, true);
            Label(new(x + 124, 589, 123, 24), received ? "획득 완료" : "미달성", 13, received ? Mint : Muted, false, TextAnchor.MiddleRight);
            Label(new(x + 12, 613, 235, 19), $"수정 조각 +{reward.Shards}", 14, Gold);
            if (reward.Unlock.Length > 0) Label(new(x + 12, 633, 235, 20), reward.Unlock, 13, Text);
        }
    }

    private void DrawCollectionIcon(CollectionEntry entry, Rect box, bool discovered)
    {
        if (!discovered)
        {
            RoundFill(box, PanelLightColor, 11);
            Label(box, "?", 25, Muted, true, TextAnchor.MiddleCenter);
            return;
        }
        if (entry.IconOffer.HasValue)
        {
            Offer offer = entry.IconOffer.Value;
            if (DrawIcon(OfferIconId(offer), box, 1f)) return;
            Texture2D glyph = offer.Kind switch
            {
                OfferKind.Skill => GetSkillGlyphIcon(offer.Index),
                OfferKind.Soulstone => GetSoulstoneCardIcon((int)UnpackSoulstoneOffer(offer.Index).Mod, SoulstoneRarity.Common),
                OfferKind.NewWeapon or OfferKind.Evolve => GetHeroGlyphIcon(Array.FindIndex(Roster, hero => (int)hero.Attack == offer.Index)),
                _ => null
            };
            if (glyph)
            {
                GUI.DrawTexture(box, glyph, ScaleMode.ScaleToFit, true);
                return;
            }
        }
        IconGlyph fallback = entry.Kind == CollectionKind.Enemy ? IconGlyph.CritScope : IconGlyph.RiftDiamond;
        Color color = entry.Kind == CollectionKind.Enemy ? Coral : Gold;
        GUI.DrawTexture(box, BuildGlyphBadge(9900 + (int)entry.Kind, fallback, color, Text), ScaleMode.ScaleToFit, true);
    }

    private System.Collections.IEnumerator CaptureCollectionUi()
    {
        collectionPreview = new();
        int index = 0;
        foreach (CollectionEntry entry in CollectionCatalog)
            if (index++ % 5 != 4) collectionPreview.Add(entry.Key);
        OpenCollection();
        yield return new WaitForSecondsRealtime(.5f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-collection.png");
        yield return new WaitForSecondsRealtime(.5f);
        SelectCollectionTab((int)CollectionKind.Enemy);
        ScrollCollection(CollectionScrollMax);
        yield return new WaitForSecondsRealtime(.5f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-collection-enemies.png");
        yield return new WaitForSecondsRealtime(.5f);
        collectionPreview = null;
        phase = Phase.Menu;
    }

    private void TestCollection()
    {
        Phase savedPhase = phase;
        string weaponKey = CollectionSeenKey(CollectionKind.Weapon, ((int)Attack.Bolt).ToString());
        int previousSeen = PlayerPrefs.GetInt(weaponKey, -1);
        int previousRewards = PlayerPrefs.GetInt(CollectionRewardsKey, -1);
        int previousShards = PlayerPrefs.GetInt(ShardKey, -1);
        MarkSeen(CollectionKind.Weapon, (int)Attack.Bolt);
        OpenCollection();
        if (phase != savedPhase || collectionLoaded || collectionSeen.Count != 0 || collectionRewardMask != 0 ||
            PlayerPrefs.GetInt(weaponKey, -1) != previousSeen || PlayerPrefs.GetInt(CollectionRewardsKey, -1) != previousRewards ||
            PlayerPrefs.GetInt(ShardKey, -1) != previousShards)
            throw new Exception("Collection must stay disabled during smoke tests");

        var seen = new HashSet<(CollectionKind Kind, string Id)>();
        if (!TryRecordCollectionEntry(seen, CollectionKind.Weapon, "0") ||
            TryRecordCollectionEntry(seen, CollectionKind.Weapon, "0") ||
            TryRecordCollectionEntry(seen, CollectionKind.Enemy, "unknown") || seen.Count != 1)
            throw new Exception("Collection discovery was duplicated or accepted an unknown entry");
        foreach (CollectionEntry entry in CollectionCatalog) seen.Add(entry.Key);
        if (seen.Count != CollectionCatalog.Count)
            throw new Exception("Collection catalog has duplicate keys");

        int total = CollectionCatalog.Count;
        if (CollectionMilestones(0, 0) != 0 || CollectionMilestones(total, total) != 15)
            throw new Exception("Collection milestone endpoints failed");
        for (int i = 0; i < CollectionRewards.Length; i++)
        {
            int minimum = (CollectionRewards[i].Percent * total + 99) / 100;
            if (CollectionMilestones(minimum - 1, total) != (1 << i) - 1 ||
                CollectionMilestones(minimum, total) != (1 << (i + 1)) - 1)
                throw new Exception("Collection milestone boundary failed");
        }
    }
}
