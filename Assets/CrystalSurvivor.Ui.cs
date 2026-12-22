using System.Collections.Generic;
using UnityEngine;

// Casual UI layer: rounded panels and pills, soft shadows, a top experience bar,
// an overhead health bar, weapon and passive slots, and animated level-up cards.
public sealed partial class CrystalSurvivor
{
    private static readonly Dictionary<int, GUIStyle> roundStyles = new();
    private static readonly Color PanelColor = new(.11f, .14f, .22f, .94f);
    private static readonly Color PanelLightColor = new(.17f, .21f, .31f, .96f);
    private static readonly Color Shadow = new(0f, 0f, 0f, .32f);
    private static readonly Color Coral = new(1f, .45f, .47f);
    private static readonly Color Sky = new(.45f, .78f, 1f);
    private float guiScale = 1f, guiOffsetX, guiOffsetY;
    private Rect guiSafeBounds = new(0f, 0f, 1280f, 720f);
    private Rect guiScreenBounds = new(0f, 0f, 1280f, 720f);
    private float upgradeShownAt;
    private Vector2 lastUpgradeMousePos;
    private static readonly string[] PassiveShortNames = { "힘", "톱니", "장화", "랜턴", "갑주", "이끼", "렌즈", "행운" };

    private static GUIStyle RoundStyle(int radius)
    {
        if (roundStyles.TryGetValue(radius, out GUIStyle style) && style.normal.background) return style;
        int size = radius * 2 + 2;
        var texture = Owned(new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = $"Rounded {radius}", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave
        });
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float cx = Mathf.Clamp(x + .5f, radius, size - radius);
            float cy = Mathf.Clamp(y + .5f, radius, size - radius);
            float distance = Mathf.Sqrt((x + .5f - cx) * (x + .5f - cx) + (y + .5f - cy) * (y + .5f - cy));
            byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(radius - distance + .5f) * 255f);
            pixels[y * size + x] = new Color32(255, 255, 255, alpha);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        style = new GUIStyle { border = new RectOffset(radius, radius, radius, radius) };
        style.normal.background = texture;
        roundStyles[radius] = style;
        return style;
    }

    private static void RoundFill(Rect rect, Color color, float radius)
    {
        if (Event.current.type != EventType.Repaint || rect.width <= 0f || rect.height <= 0f) return;
        int r = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(radius, rect.width * .5f, rect.height * .5f)), 0, 24);
        Color previous = GUI.color, previousBackground = GUI.backgroundColor;
        GUI.color = color;
        GUI.backgroundColor = Color.white;
        if (r < 2) GUI.DrawTexture(rect, Texture2D.whiteTexture);
        else RoundStyle(r).Draw(rect, GUIContent.none, false, false, false, false);
        GUI.color = previous;
        GUI.backgroundColor = previousBackground;
    }

    private static void Card(Rect rect, Color color, float radius = 16f)
    {
        RoundFill(new Rect(rect.x, rect.y + 5f, rect.width, rect.height), Shadow, radius);
        RoundFill(rect, color, radius);
    }

    private static Color Fade(Color color, float alpha)
    {
        color.a *= alpha;
        return color;
    }

    private Vector2 WorldToGui(Vector3 world, out bool visible)
    {
        Vector3 screen = view.WorldToScreenPoint(world);
        visible = screen.z > 0f;
        return new Vector2((screen.x - guiOffsetX) / guiScale, (Screen.height - screen.y - guiOffsetY) / guiScale);
    }

    private static void GetGuiLayout(out float scale, out Vector2 offset, out Rect safeBounds)
    {
        Rect safe = Screen.safeArea;
        if (safe.width < 100f || safe.height < 100f)
            safe = new Rect(0f, 0f, Screen.width, Screen.height);
        scale = Mathf.Min(safe.width / 1280f, safe.height / 720f);
        Vector2 padding = new((safe.width - 1280f * scale) * .5f, (safe.height - 720f * scale) * .5f);
        offset = new Vector2(safe.x, Screen.height - safe.yMax) + padding;
        safeBounds = new Rect(-padding / scale, safe.size / scale);
    }

    private void DrawDifficultyPicker()
    {
        Label(new(62, 514, 100, 36), "난이도", 15, Muted, true);
        // Easy / Hard / Very Hard, then one Hell button that steps through Hell 1..5 on each click.
        for (int i = 0; i <= (int)Difficulty.VeryHard; i++)
        {
            bool selected = (Difficulty)i == gameDifficulty;
            Color background = selected ? Mint : new Color(.19f, .24f, .33f);
            if (Button(new(166 + i * 114, 514, 108, 36), DifficultyNames[i], background, selected ? Ink : Text) && !selected)
                SetDifficulty((Difficulty)i);
        }
        Color hellRed = new(1f, .32f, .30f);
        Rect hellButton = new(166 + 3 * 114, 514, 108, 36);
        if (HellUnlocked == 0 && !IsDifficultyUnlocked(Difficulty.Hell1))
        {
            // Locked: show the lock and what opens Hell 1, one step at a time.
            Button(hellButton, "지옥  잠김", new Color(.16f, .10f, .12f), Muted, false);
            Label(new(hellButton.x - 30, hellButton.yMax, hellButton.width + 60, 14), HellUnlockCondition(1), 10, Muted, false, TextAnchor.MiddleCenter);
            return;
        }
        string hellLabel = IsHell ? $"{DifficultyName}  ▶" : "지옥";
        if (Button(hellButton, hellLabel, IsHell ? hellRed : new Color(.30f, .13f, .15f), IsHell ? Ink : hellRed))
            SetDifficulty(IsHell && IsDifficultyUnlocked(gameDifficulty + 1) && HellTier < HellTiers ? gameDifficulty + 1 : Difficulty.Hell1);
        int nextTier = (TestBuild ? HellTiers : HellUnlocked) + 1;
        if (nextTier <= HellTiers && !IsDifficultyUnlocked((Difficulty)((int)Difficulty.VeryHard + nextTier)))
            Label(new(hellButton.x - 40, hellButton.yMax, hellButton.width + 80, 14), $"지옥 {nextTier}: {HellUnlockCondition(nextTier)}", 10, Muted, false, TextAnchor.MiddleCenter);
    }

    private void DrawCasualHud()
    {
        float left = guiSafeBounds.xMin, top = guiSafeBounds.yMin;
        float right = guiSafeBounds.xMax, bottom = guiSafeBounds.yMax;
        bool mobileTouch = ShowTouchOverlay;
        float topRight = mobileTouch ? TouchPauseRect(guiSafeBounds).xMin - 8f : right - 20f;

        // Experience bar across the top with a level badge.
        float ratio = Mathf.Clamp01(experience / (float)nextExperience);
        float experienceWidth = topRight - left - 64f;
        RoundFill(new Rect(left + 64, top + 14, experienceWidth, 16), new Color(0f, 0f, 0f, .45f), 8);
        RoundFill(new Rect(left + 66, top + 16, (experienceWidth - 4f) * ratio, 12), Color.Lerp(Mint, Sky, ratio), 6);
        Rect badge = new(left + 16, top + 8, 64, 30);
        Card(badge, Gold, 15);
        Label(badge, $"Lv.{level}", 16, Ink, true, TextAnchor.MiddleCenter);
        if (elapsed < experienceDisplayUntil)
        {
            Rect gain = new(Mathf.Clamp(left + 26 + (experienceWidth - 4f) * ratio, left + 96, left + experienceWidth - 46), top + 12, 80, 20);
            Label(new Rect(gain.x + 1, gain.y + 1, gain.width, gain.height), $"+{recentExperience}", 13, new Color(0f, 0f, 0f, .6f), true, TextAnchor.MiddleCenter);
            Label(gain, $"+{recentExperience}", 13, Text, true, TextAnchor.MiddleCenter);
        }

        // Timer and mode under the bar.
        int seconds = Mathf.FloorToInt(elapsed);
        Card(new Rect(560, top + 40, 160, 56), PanelColor, 24);
        Label(new Rect(560, top + 41, 160, 34), $"{seconds / 60:00}:{seconds % 60:00}", 28, Text, true, TextAnchor.MiddleCenter);
        Label(new Rect(560, top + 72, 160, 18), endlessMode ? SurvivalLabel() : CurrentChapter.Map, 12, Fade(Text, .75f), true, TextAnchor.MiddleCenter);
        Rect difficulty = new(732, top + 51, 104, 28);
        Card(difficulty, PanelColor, 14);
        Label(difficulty, DifficultyName, 13, Mint, true, TextAnchor.MiddleCenter);

        // Character card with health & class archetype.
        Card(new Rect(left + 16, top + 48, 266, 56), PanelColor, 16);
        Rect portrait = new(left + 24, top + 56, 38, 38);
        RoundFill(portrait, Accent, 12);
        if (!DrawIcon($"portrait_{selection}", new Rect(left + 25, top + 57, 36, 36), 1f))
        {
            Texture2D heroGlyph = GetHeroGlyphIcon(selection);
            if (heroGlyph) GUI.DrawTexture(new Rect(left + 25, top + 57, 36, 36), heroGlyph, ScaleMode.ScaleToFit, true);
            else Label(portrait, Roster[selection].Name.Substring(0, 1), 17, Ink, true, TextAnchor.MiddleCenter);
        }
        Label(new Rect(left + 68, top + 51, 206, 20), $"{Roster[selection].Name} · {CurrentClassSpec.Archetype}", 13, Text, true);
        float shieldRatio = elapsed < shieldUntil && shieldCharge > 0f ? Mathf.Clamp01(shieldCharge / 24f) : 0f;
        RoundFill(new Rect(left + 68, top + 76, 198, 13), new Color(0f, 0f, 0f, .45f), 6);
        RoundFill(new Rect(left + 68, top + 76, 198 * Mathf.Clamp01(hp / maxHp), 13), Coral, 6);
        if (shieldRatio > 0f) RoundFill(new Rect(left + 68, top + 76, 198 * shieldRatio, 4), Mint, 2);
        Label(new Rect(left + 68, top + 74, 198, 16), $"{Mathf.CeilToInt(hp)} / {Mathf.CeilToInt(maxHp)}", 10, Text, true, TextAnchor.MiddleCenter);

        // Kill counter and pause button.
        if (!mobileTouch)
        {
            Rect killCounter = new(topRight - 234f, top + 42, 138, 34);
            Card(killCounter, PanelColor, 17);
            Label(killCounter, $"처치  {kills}", 15, Text, true, TextAnchor.MiddleCenter);
            Rect pauseBtn = new(topRight - 88f, top + 42, 88, 34);
            if (CombatInputEnabled && Button(pauseBtn, "일시정지", PanelColor, Mint))
                ToggleCombatPause(Phase.Playing, Time.frameCount);
        }
        else
        {
            Rect killCounter = new(topRight - 140, top + 42, 140, 34);
            Card(killCounter, PanelColor, 17);
            Label(killCounter, $"처치  {kills}", 15, Text, true, TextAnchor.MiddleCenter);
        }
        DrawCombo();
        DrawEliteBars();
        DrawOffscreenMarkers();

        DrawOverheadHealth();
        if (phase is not (Phase.Defeat or Phase.Victory))
        {
            DrawSkillHud();
            DrawArsenalHud();
            if (!mobileTouch)
            {
                DrawDashChip();
                DrawAimReticleAndToggle();
            }
        }

        if (endlessMode)
        {
            string progress = deepGearUnlocked ? "훈장 · 감시자 · 심층 역전 해금" : $"심층 보상  ·  골렘 {bossesDefeated}/{DeepBossGoal}";
            float y = bottom - (mobileTouch ? 296f : 70f);
            Card(new Rect(left + 16, y, 300, 40), PanelColor, 20);
            Label(new Rect(left + 30, y, 280, 40), progress, 15, Mint, true);
        }

        Enemy boss = enemies.Find(e => e.Kind == 2);
        if (boss == null) return;
        Card(new Rect(390, top + 100, 500, 48), PanelColor, 22);
        string baseBossTitle = string.IsNullOrEmpty(boss.BossTitle) ? "수정 골렘" : boss.BossTitle;
        string bossName = boss == finalBoss && !baseBossTitle.StartsWith("최종") ? $"최종 보스 · {baseBossTitle}" : baseBossTitle;
        if (boss.Enraged) bossName += "  ·  분노";
        Label(new Rect(390, top + 103, 500, 22), bossName, 14, boss.Enraged ? Coral : Text, true, TextAnchor.MiddleCenter);
        RoundFill(new Rect(410, top + 128, 460, 10), new Color(0f, 0f, 0f, .5f), 5);
        float pulse = boss.Enraged ? .75f + Mathf.Sin(Time.unscaledTime * 8f) * .25f : 1f;
        RoundFill(new Rect(410, top + 128, 460 * Mathf.Clamp01(boss.Health / boss.MaxHealth), 10), Fade(Warning, pulse), 5);
        if (BossVolleys && !boss.Enraged) Fill(new Rect(639, top + 126, 2, 14), new Color(1f, 1f, 1f, .55f));
    }

    private void DrawOverheadHealth()
    {
        if (!actor) return;
        Vector2 head = WorldToGui(actor.position + Vector3.up * 2.3f, out bool visible);
        if (!visible) return;
        Rect track = new(head.x - 30f, head.y - 4f, 60f, 8f);
        RoundFill(track, new Color(0f, 0f, 0f, .55f), 4);
        RoundFill(new Rect(track.x + 1, track.y + 1, 58f * Mathf.Clamp01(hp / maxHp), 6f), hitFlash > 0f ? Color.white : Coral, 3);
    }

    private void DrawSlot(Rect rect, string label, Color color, int level, int maxLevel, bool evolved, string iconId = null)
    {
        if (evolved) RoundFill(new Rect(rect.x - 3, rect.y - 3, rect.width + 6, rect.height + 6), Gold, 13);
        Card(rect, PanelLightColor, 11);
        RoundFill(new Rect(rect.x + 4, rect.y + 4, rect.width - 8, rect.height - 14), Fade(color, .9f), 8);
        if (!DrawIcon(iconId, new Rect(rect.x + 6, rect.y + 5, rect.width - 12, rect.height - 16), 1f))
            Label(new Rect(rect.x, rect.y + 2, rect.width, rect.height - 12), label, 13, Ink, true, TextAnchor.MiddleCenter);
        float pip = (rect.width - 10f) / maxLevel;
        for (int i = 0; i < maxLevel; i++)
            RoundFill(new Rect(rect.x + 5 + i * pip + 1, rect.y + rect.height - 8, pip - 2, 4), i < level ? Gold : new Color(1f, 1f, 1f, .15f), 2);
    }

    private const int PassiveHudColumns = 6;
    private const float PassiveHudStep = 40f, PassiveHudSize = 36f;
    private float PassiveHudTop => guiSafeBounds.yMin + 112f + (ownedCoreRelics.Count > 0 ? 46f : 0f);
    private static float PassiveHudBottom(float top, int count) => count == 0 ? top :
        top + (count - 1) / PassiveHudColumns * PassiveHudStep + PassiveHudSize;
    private float ArsenalHudBottom
    {
        get
        {
            int count = 0;
            foreach (int rank in passiveRanks)
                if (rank != 0) count++;
            return PassiveHudBottom(PassiveHudTop, count);
        }
    }

    private void DrawArsenalHud()
    {
        float left = guiSafeBounds.xMin, top = guiSafeBounds.yMin;
        float rowY = PassiveHudTop;
        if (ownedCoreRelics.Count > 0) DrawCoreRelicHud(left + 16f, top + 112f, false);

        int column = 0;
        for (int i = 0; i < passiveRanks.Length; i++)
        {
            if (passiveRanks[i] == 0) continue;
            int col = column % PassiveHudColumns;
            int line = column / PassiveHudColumns;
            column++;
            Rect chip = new(left + 16f + col * PassiveHudStep, rowY + line * PassiveHudStep, PassiveHudSize, PassiveHudSize);
            RoundFill(chip, new Color(.06f, .10f, .16f, .86f), 9f);
            if (!DrawIcon(PassiveIconId(i), new Rect(chip.x + 4f, chip.y + 3f, 28f, 24f), 1f))
                Label(new Rect(chip.x, chip.y + 1f, 36f, 24f), PassiveShortNames[i], 10, Sky, true, TextAnchor.MiddleCenter);
            Label(new Rect(chip.x, chip.yMax - 12f, 36f, 12f), $"L{passiveRanks[i]}", 9, Gold, true, TextAnchor.MiddleCenter);
        }

        if (toastText != null && Time.unscaledTime < toastUntil)
        {
            float alpha = Mathf.Clamp01((toastUntil - Time.unscaledTime) / .4f);
            float pop = Mathf.Clamp01((Time.unscaledTime - (toastUntil - 2.2f)) / .18f);
            float toastWidth = Mathf.Clamp(96f + toastText.Length * 15f, 360f, 640f);
            Rect pill = new((1280f - toastWidth) * .5f, top + (BannerVisible ? 240 : 158) - (1f - pop) * 14f, toastWidth, 42);
            Card(pill, Fade(Gold, alpha), 21);
            Label(pill, toastText, 17, Fade(Ink, alpha), true, TextAnchor.MiddleCenter);
        }
    }

    private void DrawSkillChipCasual(int row, string name, float ready, float cooldown, Color accent)
    {
        float seconds = Mathf.Max(0f, ready - elapsed);
        float y = 84 + row * 34;
        Rect chip = new(1060, y, 200, 28);
        Card(chip, PanelColor, 14);
        float progress = Mathf.Clamp01(1f - seconds / Mathf.Max(.01f, cooldown));
        RoundFill(new Rect(chip.x + 14, chip.y + chip.height - 6, chip.width - 28, 3), new Color(1f, 1f, 1f, .1f), 1.5f);
        RoundFill(new Rect(chip.x + 14, chip.y + chip.height - 6, (chip.width - 28) * progress, 3), accent, 1.5f);
        Label(new Rect(chip.x + 14, y - 2, 124, 26), name, 13, Text, true);
        Label(new Rect(chip.x + 130, y, 60, 28), seconds > 0f ? $"{Mathf.CeilToInt(seconds)}초" : "준비!", 12,
            seconds > 0f ? Muted : accent, true, TextAnchor.MiddleRight);
    }

    private const float UpgradeCardStagger = .07f, UpgradeCardDuration = .28f;
    private static bool UpgradeCardsSettled(float time, int count) =>
        count > 0 && time >= (count - 1) * UpgradeCardStagger + UpgradeCardDuration;

    private static Rect UpgradeCardRect(int count, int index, float ease)
    {
        float width = count >= 4 ? 268f : 300f;
        float gap = count >= 4 ? 16f : 22f;
        float left = (1280f - (count * width + (count - 1) * gap)) * .5f;
        return new Rect(left + index * (width + gap), 282f + (1f - ease) * 70f, width, 250f);
    }

    private static Rect UpgradeBanishRect(Rect card) => new(card.center.x - 84f, card.yMax + 11f, 168f, 44f);

    private void DrawCasualUpgrades()
    {
        float t = Time.unscaledTime - upgradeShownAt;
        Fill(guiScreenBounds, new Color(.03f, .04f, .08f, .88f));

        bool coreHeader = coreAwakeningChoice || milestoneCoreOfferActive;
        Color headerColor = coreHeader ? new Color(.55f, .92f, 1f) : Gold;
        string headerTitle = coreHeader ? "코어 각성!" : chestJackpotChoice ? "✦ 대박! 3종 모두 획득! ✦" : chestChoice ? "보물상자!" : "레벨 업!";
        string headerSub = coreHeader ? "빌드 방향을 바꾸는 광산 코어를 선택하세요 (최대 3개)"
            : chestJackpotChoice ? "보물상자 잭팟이 터져 아래 3가지 보상이 모두 적용되었습니다!"
            : chestChoice ? "보상 하나를 골라주세요" : $"레벨 {level + 1}  ·  하나를 골라주세요";

        float bounce = 1f + .18f * Mathf.Exp(-t * 5f) * Mathf.Sin(t * 16f);
        Matrix4x4 saved = GUI.matrix;
        GUIUtility.ScaleAroundPivot(Vector2.one * bounce, new Vector2(640, 196) * guiScale + new Vector2(guiOffsetX, guiOffsetY));
        Label(new Rect(280, 160, 720, 72), headerTitle, 56, headerColor, true, TextAnchor.MiddleCenter);
        GUI.matrix = saved;
        Label(new Rect(280, 228, 720, 30), headerSub, 18, Text, false, TextAnchor.MiddleCenter);

        bool settled = UpgradeCardsSettled(t, offers.Count);
        bool showBanish = offers.Exists(CanBanishCollectionOffer);
        Vector2 pointer = Event.current.mousePosition;
        bool mouseMoved = (pointer - lastUpgradeMousePos).sqrMagnitude > 4f;
        if (mouseMoved) lastUpgradeMousePos = pointer;
        for (int i = 0; i < offers.Count; i++)
        {
            var offer = DescribeOffer(offers[i]);
            var category = OfferCategoryBadge(offers[i]);
            float appear = settled ? 1f : Mathf.Clamp01((t - i * UpgradeCardStagger) / UpgradeCardDuration);
            float ease = 1f - (1f - appear) * (1f - appear) * (1f - appear);
            Rect box = UpgradeCardRect(offers.Count, i, ease);
            float width = box.width, height = box.height;
            bool mouseOver = settled && box.Contains(pointer);
            if (mouseOver && mouseMoved) offerCursor = -1;
            bool hover = mouseOver || i == offerCursor;

            bool isLegendary = offer.Tag.StartsWith("★") || offers[i].Kind == OfferKind.Evolve;
            bool highTier = isLegendary || offer.Tag.StartsWith("◆") || offer.Tag.StartsWith("▲") || offers[i].Kind == OfferKind.CoreRelic;
            if (isLegendary)
                RoundFill(new Rect(box.x - 5f, box.y - 5f, box.width + 10f, box.height + 10f), Fade(offer.Color, ease * .32f), 26);
            if (highTier || hover)
                RoundFill(new Rect(box.x - 2f, box.y - 2f, box.width + 4f, box.height + 4f), Fade(offer.Color, ease * (hover ? .95f : .65f)), 24);
            Card(box, Fade(hover ? PanelLightColor : PanelColor, ease), 22);
            RoundFill(new Rect(box.x + 22, box.y + 10, box.width - 44, 6), Fade(offer.Color, ease), 3);

            // 1) Left badge: Rarity / Tier (card frame color matches this!)
            float tagW = Mathf.Min(width - 146f, 22f + offer.Tag.Length * 11.5f);
            RoundFill(new Rect(box.x + 16, box.y + 26, tagW, 26), Fade(offer.Color, ease), 13);
            Label(new Rect(box.x + 16, box.y + 26, tagW, 26), offer.Tag, 12, Fade(Ink, ease), true, TextAnchor.MiddleCenter);

            // 2) Right-adjacent badge: Category / Element
            float catW = Mathf.Min(72f, 18f + category.Label.Length * 11.5f);
            Rect catRect = new(box.x + 22 + tagW, box.y + 26, catW, 26);
            if (catRect.xMax <= box.x + width - 76f)
            {
                RoundFill(catRect, Fade(category.Color, ease * .24f), 13);
                Label(catRect, category.Label, 11, Fade(category.Color, ease), true, TextAnchor.MiddleCenter);
            }

            Rect iconBox = new(box.x + width - 72, box.y + 20, 54, 54);
            if (!DrawIcon(OfferIconId(offers[i]), iconBox, ease))
            {
                Texture2D custom = offers[i].Kind == OfferKind.Skill ? GetSkillGlyphIcon(offers[i].Index)
                    : offers[i].Kind == OfferKind.Soulstone ? GetSoulstoneCardIcon((int)UnpackSoulstoneOffer(offers[i].Index).Mod, UnpackSoulstoneOffer(offers[i].Index).Rarity)
                    : offers[i].Kind == OfferKind.CoreRelic ? GetCoreRelicIcon((int)UnpackCoreRelicOffer(offers[i].Index).Relic)
                    : null;
                if (custom)
                {
                    Color prev = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, ease);
                    GUI.DrawTexture(iconBox, custom, ScaleMode.ScaleToFit, true);
                    GUI.color = prev;
                }
            }
            Label(new Rect(box.x + 18, box.y + 82, width - 36, 36), offer.Name, offers.Count >= 4 ? 20 : 22, Fade(Text, ease), true);
            Label(new Rect(box.x + 18, box.y + 120, width - 36, 76), offer.Detail, offers.Count >= 4 ? 13 : 14, Fade(Muted, ease), wrap: true);
            string cardBtnLabel = chestJackpotChoice ? "✦ 획득 완료!" : "선택하기";
            Color cardBtnBg = chestJackpotChoice ? Gold : hover ? offer.Color : new Color(1f, 1f, 1f, .08f);
            Color cardBtnFg = chestJackpotChoice || hover ? Ink : Text;
            RoundFill(new Rect(box.x + 18, box.y + height - 52, width - 36, 34), Fade(cardBtnBg, ease), 17);
            Label(new Rect(box.x + 18, box.y + height - 52, width - 36, 34), cardBtnLabel, 15, Fade(cardBtnFg, ease), true, TextAnchor.MiddleCenter);
            if (settled && GUI.Button(box, GUIContent.none, GUIStyle.none))
            {
                ChooseUpgrade(i);
                return;
            }
            if (settled && !chestJackpotChoice && showBanish && CanBanishCollectionOffer(offers[i]) &&
                Button(UpgradeBanishRect(box), "이번 런에서 제외", PanelLightColor, Gold))
            {
                BanishCollectionOffer(i);
                return;
            }
        }
        if (chestJackpotChoice)
        {
            if (Button(new Rect(500, 556, 280, 48), "모두 확인 · 전투 복귀", Gold, Ink))
                ChooseUpgrade(0);
            return;
        }
        if (!settled) return;
        float footerY = showBanish ? 602 : 558;
        int replaceVictim = RunSkillReplacementVictim();
        bool hasReplace = replaceVictim >= 0 && offers.Exists(o => o.Kind == OfferKind.Skill && SkillRank(o.Index) == 0);
        bool hasReroll = rerollsLeft > 0 && !chestChoice;
        bool hasSkip = CanSkipLevelUp;
        string replaceLabel = hasReplace ? $"교체 · {SkillCatalog[replaceVictim].Name}" : "";
        float replaceW = hasReplace ? Mathf.Max(260f, 110f + replaceLabel.Length * 18f) : 0f;
        float rerollW = hasReroll ? 196f : 0f;
        float skipW = hasSkip ? 308f : 0f;
        int btnCount = (hasReplace ? 1 : 0) + (hasReroll ? 1 : 0) + (hasSkip ? 1 : 0);
        float footerTotalW = replaceW + rerollW + skipW + Mathf.Max(0, btnCount - 1) * 14f;
        float fx = (1280f - footerTotalW) * .5f;
        if (hasReplace)
        {
            if (Button(new Rect(fx, footerY, replaceW, 44), replaceLabel, PanelLightColor, Gold))
                replaceSkillCursor = (replaceSkillCursor + 1) % Mathf.Max(1, DynamicRunSkillLimit);
            fx += replaceW + 14f;
        }
        if (hasReroll)
        {
            if (Button(new Rect(fx, footerY, rerollW, 44), $"다시 뽑기 ({rerollsLeft}회)", PanelLightColor, Text))
            {
                Reroll();
                return;
            }
            fx += rerollW + 14f;
        }
        if (hasSkip && Button(new Rect(fx, footerY, skipW, 44), "건너뛰기 · 경험치 30% + 조각 3", PanelLightColor, Mint))
            SkipLevelUp();
    }

    // Run the player with --crystal-ui-capture to save screenshots of the main screens (UI included).
    private System.Collections.IEnumerator CaptureUi()
    {
        capturingUi = true;
        audioEnabled = false;
        yield return new WaitForSecondsRealtime(1f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-menu.png");
        yield return new WaitForSecondsRealtime(.5f);
        yield return CaptureCollectionUi();

        Begin(true);
        ApplyOffer(new Offer(OfferKind.NewWeapon, (int)Attack.Pulse));
        ApplyOffer(new Offer(OfferKind.NewPassive, (int)Passive.Might));
        ApplyOffer(new Offer(OfferKind.NewPassive, (int)Passive.Lens));
        ApplySkillUpgrade((int)SkillId.ShockRing);
        ApplySkillUpgrade((int)SkillId.WhirlwindBlade);
        ApplySkillUpgrade((int)SkillId.AutoTurret);
        ApplySoulstoneOffer(PackSoulstoneOffer(SoulstoneMod.Multicast, SoulstoneRarity.Epic));
        ApplySoulstoneOffer(PackSoulstoneOffer(SoulstoneMod.BonusProjectile, SoulstoneRarity.Rare));
        TryCastSkill(SkillId.WhirlwindBlade);
        TryCastSkill(SkillId.AutoTurret);
        PlaceMine(actor.position + new Vector3(-2.4f, 0f, -1.8f));
        SpawnEnemy(RammerKind, actor.position + new Vector3(-4.2f, 0f, 2.4f));
        SpawnEnemy(SentinelKind, actor.position + new Vector3(4.6f, 0f, 2.2f));
        for (int i = 0; i < 10; i++)
        {
            float angle = i * .63f;
            smokeForceShooter = i is 1 or 5;
            SpawnEnemy(i % 2, actor.position + new Vector3(Mathf.Sin(angle) * 6f, 0f, Mathf.Cos(angle) * 5f));
            if (smokeForceShooter) enemies[enemies.Count - 1].ShotCooldown = .75f;
        }
        smokeForceShooter = false;
        SpawnEnemy(2, actor.position + new Vector3(0f, 0f, 7f));
        DropSpecial(PickupKind.Chest, actor.position + new Vector3(22f, 0f, -5f));
        SpawnCluster(actor.position + new Vector3(-6.5f, 0f, -2.8f));
        SpawnElite(actor.position + new Vector3(4.5f, 0f, -3.5f));
        for (int i = 0; i < enemies.Count; i++)
        {
            if (enemies[i].Kind == 2) continue;
            if (i % 3 == 0) ApplyBurn(enemies[i], 0f, 5f);
            else if (i % 3 == 1) enemies[i].SlowTime = 5f;
            else ApplyShock(enemies[i], 5f);
        }
        RollEliteTrait(enemies[^1], EliteTrait.Rush);
        experience = 3;
        ShowToast("원거리 위습 출현! 대시로 탄환을 피하세요");
        yield return new WaitForSecondsRealtime(1.2f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-hud.png");
        yield return new WaitForSecondsRealtime(.5f);

        int savedNext = nextExperience;
        experience = 0;
        nextExperience = 99999;
        phase = Phase.Playing;
        Vector3 at = actor.position;
        FxExplosion(at + new Vector3(-4f, 0f, 1.5f), 2.2f, new Color(1f, .45f, .25f));
        FxLightning(at, at + new Vector3(4.5f, 0f, 2f), new Color(.4f, .8f, 1f));
        FxLightning(at + new Vector3(4.5f, 0f, 2f), at + new Vector3(6f, 0f, -1f), new Color(.4f, .8f, 1f));
        FxPulse(at, 3.4f, Mint);
        FxResonance(at + new Vector3(2f, 0f, -3f), 2.4f, new Color(.8f, .55f, 1f));
        FxChest(at + new Vector3(-3f, 0f, -2.5f));
        shotStyle = ShotStyle.Crystal;
        for (int i = 0; i < 3; i++) Shoot(Quaternion.Euler(0f, 60f + i * 8f, 0f) * Vector3.forward, 1f, color: Mint);
        shotStyle = ShotStyle.Blade;
        for (int i = 0; i < 5; i++) Shoot(Quaternion.Euler(0f, -100f + i * 13f, 0f) * Vector3.forward, 1f, color: Sky);
        shotStyle = ShotStyle.Fireball;
        Shoot(Quaternion.Euler(0f, -20f, 0f) * Vector3.forward, 1f, true, color: new Color(1f, .45f, .25f));
        shotStyle = ShotStyle.Orb;
        Enemy volleyBoss = enemies.Find(e => e.Kind == 2);
        toastText = null;
        if (volleyBoss != null) volleyBoss.Root.position = at + new Vector3(1.5f, 0f, -4f);
        if (volleyBoss != null)
            for (int i = 0; i < 12; i++) FireEnemyShot(volleyBoss, Quaternion.Euler(0f, i * 30f, 0f) * Vector3.forward);
        for (int i = 0; i < 6; i++) EmitKillShards(at + new Vector3(Mathf.Sin(i) * 5f, 0f, Mathf.Cos(i) * 3f), i % 2, false);
        yield return new WaitForSecondsRealtime(.17f);
        FxLightning(at, at + new Vector3(4.5f, 0f, 2f), new Color(.4f, .8f, 1f));
        FxLightning(at + new Vector3(4.5f, 0f, 2f), at + new Vector3(6f, 0f, -1f), new Color(.4f, .8f, 1f));
        yield return new WaitForSecondsRealtime(.03f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-fx.png");
        yield return new WaitForSecondsRealtime(.5f);
        nextExperience = savedNext;

        experience = nextExperience;
        RollOffers();
        phase = Phase.Upgrade;
        offerCursor = 1;
        if (offers.Count == 3)
        {
            offers[0] = new Offer(OfferKind.Skill, (int)CurrentClassSpec.ExclusiveSkill);
            offers[1] = new Offer(OfferKind.Soulstone, PackSoulstoneOffer(SoulstoneMod.Multicast, SoulstoneRarity.Epic));
            offers[2] = new Offer(OfferKind.NewPassive, (int)Passive.Gears);
        }
        yield return new WaitForSecondsRealtime(1f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-levelup.png");
        yield return new WaitForSecondsRealtime(.5f);
        collectionBanishReady = true;
        yield return new WaitForSecondsRealtime(.5f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-levelup-banish.png");
        yield return new WaitForSecondsRealtime(.5f);
        collectionBanishReady = false;

        ChooseUpgrade(0);
        for (int i = 0; i < 6 && phase != Phase.Upgrade; i++)
        {
            phase = Phase.Playing;
            OpenChest();
        }
        yield return new WaitForSecondsRealtime(1f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-chest.png");
        yield return new WaitForSecondsRealtime(.5f);

        if (phase == Phase.Upgrade) ChooseUpgrade(0);
        phase = Phase.Paused;
        yield return new WaitForSecondsRealtime(.6f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-pause.png");
        yield return new WaitForSecondsRealtime(.5f);

        phase = Phase.Defeat;
        RecordSurvivalTime();
        PayShards(false);
        yield return new WaitForSecondsRealtime(.6f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-ui-result.png");
        yield return new WaitForSecondsRealtime(.5f);
        yield return CaptureDailyUi();
        yield return CaptureBenchmarkUi();
        Application.Quit(0);
    }

    // Fallback hurt vignette when post-processing shader is unavailable.
    private void DrawHurtVignette(float strength)
    {
        if (strength <= 0f) return;
        if (view && view.TryGetComponent<CrystalBloom>(out var bloom) && bloom.Available) return;
        for (int band = 0; band < 4; band++)
        {
            float inset = band * 14f;
            Color color = new(1f, .2f, .2f, strength * (.32f - band * .07f));
            Fill(new Rect(guiScreenBounds.xMin, guiScreenBounds.yMin + inset, guiScreenBounds.width, 14), color);
            Fill(new Rect(guiScreenBounds.xMin, guiScreenBounds.yMax - 14 - inset, guiScreenBounds.width, 14), color);
            Fill(new Rect(guiScreenBounds.xMin + inset, guiScreenBounds.yMin, 14, guiScreenBounds.height), color);
            Fill(new Rect(guiScreenBounds.xMax - 14 - inset, guiScreenBounds.yMin, 14, guiScreenBounds.height), color);
        }
    }

    private readonly Dictionary<(string, int, int), string> wrappedText = new();

    // Unity wraps Korean between any two letters; break lines only at spaces instead.
    private string WrapWords(string text, GUIStyle style, float width)
    {
        var key = (text, style.fontSize | (style.fontStyle == FontStyle.Bold ? 1 << 10 : 0), Mathf.RoundToInt(width));
        if (wrappedText.TryGetValue(key, out string cached)) return cached;
        bool saved = style.wordWrap;
        style.wordWrap = false;
        var result = new System.Text.StringBuilder();
        foreach (string paragraph in text.Split('\n'))
        {
            if (result.Length > 0) result.Append('\n');
            string line = "";
            foreach (string word in paragraph.Split(' '))
            {
                string attempt = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && style.CalcSize(new GUIContent(attempt)).x > width - 4f)
                {
                    result.Append(line).Append('\n');
                    line = word;
                }
                else line = attempt;
            }
            result.Append(line);
        }
        style.wordWrap = saved;
        if (wrappedText.Count > 512) wrappedText.Clear();
        return wrappedText[key] = result.ToString();
    }

    // ---------- Optional icon art ----------
    // PNGs in Assets/Resources/UI/Icons/ replace the text in slots and cards (see docs/ART_REQUESTS.md).
    private readonly Dictionary<string, Texture2D> icons = new();

    private Texture2D Icon(string id)
    {
        if (id == null) return null;
        if (!icons.TryGetValue(id, out Texture2D texture))
            icons[id] = texture = Resources.Load<Texture2D>("UI/Icons/" + id);
        return texture;
    }

    private bool DrawIcon(string id, Rect rect, float alpha)
    {
        Texture2D texture = Icon(id);
        if (!texture) return false;
        Color saved = GUI.color;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit, true);
        GUI.color = saved;
        return true;
    }

    private static string WeaponIconId(Attack attack) => "weapon_" + attack.ToString().ToLowerInvariant();
    private static string EvolvedIconId(Attack attack) => "evolved_" + attack.ToString().ToLowerInvariant();
    private static string PassiveIconId(int passive) => "passive_" + ((Passive)passive).ToString().ToLowerInvariant();
    private static string SkillIconId(int skill) => $"skill_{skill:00}";

    private static string OfferIconId(Offer offer) => offer.Kind switch
    {
        OfferKind.NewWeapon or OfferKind.WeaponLevel => WeaponIconId((Attack)offer.Index),
        OfferKind.Evolve => EvolvedIconId((Attack)offer.Index),
        OfferKind.NewPassive or OfferKind.PassiveLevel => PassiveIconId(UnpackPassiveOffer(offer.Index).Index),
        OfferKind.Skill => SkillIconId(offer.Index),
        OfferKind.Soulstone => $"soulstone_{(int)UnpackSoulstoneOffer(offer.Index).Mod:00}",
        OfferKind.CoreRelic => $"core_{(int)UnpackCoreRelicOffer(offer.Index).Relic}",
        _ => "heal"
    };

    private void DrawPauseBuild()
    {
        Rect card = new(300, 510, 680, 204);
        Card(card, PanelColor, 22);
        bool hasCore = ownedCoreRelics.Count > 0;
        Label(new Rect(card.x + 20, card.y + 6, hasCore ? 250f : 440f, 24),
            hasCore ? "현재 빌드" : "현재 빌드 · 액티브 6 & 무제한 패시브", 13, Text, true);
        DrawCoreRelicHud(card.x + 294f, card.y + 5f, true);

        CollectActiveSkillSlots();
        for (int s = 0; s < MaxActiveSlots; s++)
        {
            Rect box = new(card.x + 20 + s * 108f, card.y + 34, 100f, 52f);
            if (s < activeBarCache.Count)
            {
                var entry = activeBarCache[s];
                RoundFill(new Rect(box.x - 1.5f, box.y - 1.5f, box.width + 3f, box.height + 3f), Fade(entry.Accent, .7f), 11f);
                RoundFill(box, new Color(.08f, .13f, .21f), 10f);
                Rect ic = new(box.x + 6, box.y + 9, 34, 34);
                if (!DrawIcon(entry.IconId, ic, 1f) && !entry.IsWeapon)
                {
                    Texture2D sg = GetSkillGlyphIcon(entry.Index);
                    if (sg) GUI.DrawTexture(ic, sg, ScaleMode.ScaleToFit, true);
                }
                string cleanName = entry.Name.Replace(" ", "");
                string sName = cleanName.Length > 4 ? cleanName.Substring(0, 4) : cleanName;
                Label(new Rect(box.x + 43, box.y + 6, 54, 20), sName, 11, Text, true);
                Label(new Rect(box.x + 43, box.y + 26, 54, 18), entry.Evolved ? "★ 진화" : $"Lv.{entry.Rank}", 11, entry.Evolved ? new Color(1f, .55f, .82f) : Gold, true);
            }
            else
            {
                RoundFill(box, new Color(1f, 1f, 1f, .04f), 10f);
                Label(box, $"슬롯 {s + 1}", 11, Fade(Muted, .5f), false, TextAnchor.MiddleCenter);
            }
        }

        int column = 0;
        for (int i = 0; i < passiveRanks.Length; i++)
        {
            if (passiveRanks[i] == 0) continue;
            Rect pill = new(card.x + 20 + (column % 4) * 162f, card.y + 94 + (column / 4) * 35f, 154f, 30f);
            column++;
            RoundFill(pill, new Color(.08f, .13f, .21f), 9f);
            DrawIcon(PassiveIconId(i), new Rect(pill.x + 6, pill.y + 3, 24, 24), 1f);
            Label(new Rect(pill.x + 34, pill.y, 84, 30), PassiveCatalog[i].Name, 12, Text, true);
            Label(new Rect(pill.x + 114, pill.y, 34, 30), $"L{passiveRanks[i]}", 12, Gold, true, TextAnchor.MiddleRight);
        }
        if (column == 0)
            Label(new Rect(card.x + 20, card.y + 104, 480, 28), $"획득한 특성 패시브 {soulCardsTaken}회 · 장신구와 특성은 개수 제한 없이 누적됩니다.", 12, Muted);

        // Live In-Run Combat Stat Summary Bar (Soulstone Survivors benchmark)
        float peakMulti = soulMulticastChance + Mathf.Max(soulProjMulticast, soulLastingMulticast);
        Rect statBar = new(card.x + 20, card.y + 168, 640, 26);
        RoundFill(statBar, new Color(.06f, .10f, .17f, .95f), 8f);
        string liveStats = $"피해 x{DamageScale:0.00}  ·  공속 +{Mathf.RoundToInt((SpeedScale - 1f) * 100f)}%  ·  범위 +{Mathf.RoundToInt((AreaScale - 1f) * 100f)}%  ·  치명 {Mathf.RoundToInt(CritChance * 100f)}%  ·  다중 {Mathf.RoundToInt(peakMulti * 100f)}%  ·  방어 {Mathf.RoundToInt(soulArmorReduction * 100f)}%  ·  회복 {Regeneration:0.0}/초";
        Label(statBar, liveStats, 11, Mint, true, TextAnchor.MiddleCenter);
    }
}
