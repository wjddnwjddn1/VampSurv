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
        Label(new(62, 514, 100, 36), "난이도  D", 15, Muted, true);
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
        bool mobileTouch = Application.isMobilePlatform && ShowTouchOverlay;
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

        // Kill counter and pause hint.
        Rect killCounter = new(topRight - 140, top + 42, 140, 34);
        Card(killCounter, PanelColor, 17);
        Label(killCounter, $"처치  {kills}", 15, Text, true, TextAnchor.MiddleCenter);
        DrawCombo();
        DrawEliteBars();
        DrawOffscreenMarkers();
        if (!mobileTouch)
        {
            Rect pauseHint = new(right - 196, bottom - 34, 180, 26);
            Card(pauseHint, PanelColor, 13);
            Label(pauseHint, "ESC 일시정지  ·  M 소리", 12, Fade(Text, .85f), false, TextAnchor.MiddleCenter);
        }

        DrawOverheadHealth();
        if (phase is not (Phase.Defeat or Phase.Victory))
        {
            DrawSkillHud();
            DrawArsenalHud();
            if (!mobileTouch) DrawDashChip();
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

    private void DrawArsenalHud()
    {
        float left = guiSafeBounds.xMin, top = guiSafeBounds.yMin;
        for (int i = 0; i < WeaponLimit; i++)
        {
            Rect slot = new(left + 16 + i * 52, top + 112, 46, 46);
            if (i < weapons.Count)
            {
                Weapon weapon = weapons[i];
                string name = weapon.Evolved ? Evolutions[(int)weapon.Attack].Name : WeaponName(weapon.Attack);
                DrawSlot(slot, name.Substring(0, Mathf.Min(2, name.Length)), WeaponColor(weapon), weapon.Level, MaxWeaponLevel, weapon.Evolved,
                    weapon.Evolved ? EvolvedIconId(weapon.Attack) : WeaponIconId(weapon.Attack));
            }
            else RoundFill(slot, new Color(1f, 1f, 1f, .07f), 11);
        }
        int column = 0;
        for (int i = 0; i < passiveRanks.Length; i++)
        {
            if (passiveRanks[i] == 0) continue;
            Rect slot = new(left + 16 + column++ * 52, top + 164, 46, 40);
            DrawSlot(slot, PassiveShortNames[i], Sky, passiveRanks[i], MaxPassiveLevel, false, PassiveIconId(i));
        }
        for (; column < PassiveLimit; column++)
            RoundFill(new Rect(left + 16 + column * 52, top + 164, 46, 40), new Color(1f, 1f, 1f, .05f), 11);
        DrawCoreRelicHud(left + 16f, top + 210f, false);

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

    private void DrawCasualUpgrades()
    {
        float t = Time.unscaledTime - upgradeShownAt;
        Fill(guiScreenBounds, new Color(.03f, .04f, .08f, .88f));

        bool coreHeader = coreAwakeningChoice || milestoneCoreOfferActive;
        Color headerColor = coreHeader ? new Color(.55f, .92f, 1f) : Gold;
        string headerTitle = coreHeader ? "코어 각성!" : chestChoice ? "보물상자!" : "LEVEL UP!";
        string headerSub = coreHeader ? "빌드 방향을 바꾸는 광산 코어를 선택하세요 (최대 3개)"
            : chestChoice ? "보상 하나를 골라주세요" : $"레벨 {level + 1}  ·  하나를 골라주세요";

        float bounce = 1f + .18f * Mathf.Exp(-t * 5f) * Mathf.Sin(t * 16f);
        Matrix4x4 saved = GUI.matrix;
        GUIUtility.ScaleAroundPivot(Vector2.one * bounce, new Vector2(640, 196) * guiScale + new Vector2(guiOffsetX, guiOffsetY));
        Label(new Rect(280, 160, 720, 72), headerTitle, 56, headerColor, true, TextAnchor.MiddleCenter);
        GUI.matrix = saved;
        Label(new Rect(280, 228, 720, 30), headerSub, 18, Text, false, TextAnchor.MiddleCenter);

        float width = offers.Count >= 4 ? 268f : 300f;
        float gap = offers.Count >= 4 ? 16f : 22f;
        const float top = 282f, height = 250f;
        float left = (1280f - (offers.Count * width + (offers.Count - 1) * gap)) / 2f;
        bool showBanish = offers.Exists(CanBanishCollectionOffer);
        Vector2 pointer = Event.current.mousePosition;
        bool mouseMoved = (pointer - lastUpgradeMousePos).sqrMagnitude > 4f;
        if (mouseMoved) lastUpgradeMousePos = pointer;
        for (int i = 0; i < offers.Count; i++)
        {
            var offer = DescribeOffer(offers[i]);
            float appear = Mathf.Clamp01((t - i * .07f) / .28f);
            float ease = 1f - (1f - appear) * (1f - appear) * (1f - appear);
            Rect hit = new(left + i * (width + gap), top, width, height);
            bool mouseOver = hit.Contains(pointer);
            if (mouseOver && mouseMoved) offerCursor = -1;
            bool hover = mouseOver || i == offerCursor;
            Rect box = new(hit.x, hit.y + (1f - ease) * 70f - (hover ? 8f : 0f), width, height);

            bool highTier = offers[i].Kind is OfferKind.Evolve or OfferKind.CoreRelic
                || (offers[i].Kind == OfferKind.Soulstone && UnpackSoulstoneOffer(offers[i].Index).Rarity != SoulstoneRarity.Common)
                || (offers[i].Kind == OfferKind.Skill && offers[i].Index == (int)CurrentClassSpec.ExclusiveSkill);
            if (highTier || hover)
                RoundFill(new Rect(box.x - 2f, box.y - 2f, box.width + 4f, box.height + 4f), Fade(offer.Color, ease * (hover ? .9f : .55f)), 24);
            Card(box, Fade(hover ? PanelLightColor : PanelColor, ease), 22);
            RoundFill(new Rect(box.x + 22, box.y + 10, box.width - 44, 6), Fade(offer.Color, ease), 3);
            float tagW = Mathf.Min(width - 96f, 26f + offer.Tag.Length * 13.5f);
            RoundFill(new Rect(box.x + 18, box.y + 26, tagW, 28), Fade(offer.Color, ease), 14);
            Label(new Rect(box.x + 18, box.y + 26, tagW, 28), offer.Tag, 13, Fade(Ink, ease), true, TextAnchor.MiddleCenter);
            Rect iconBox = new(box.x + width - 74, box.y + 20, 56, 56);
            if (!DrawIcon(OfferIconId(offers[i]), iconBox, ease))
            {
                Texture2D custom = offers[i].Kind == OfferKind.Skill ? GetSkillGlyphIcon(offers[i].Index)
                    : offers[i].Kind == OfferKind.Soulstone ? GetSoulstoneCardIcon((int)UnpackSoulstoneOffer(offers[i].Index).Mod, UnpackSoulstoneOffer(offers[i].Index).Rarity)
                    : offers[i].Kind == OfferKind.CoreRelic ? GetCoreRelicIcon(offers[i].Index)
                    : null;
                if (custom)
                {
                    Color prev = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, ease);
                    GUI.DrawTexture(iconBox, custom, ScaleMode.ScaleToFit, true);
                    GUI.color = prev;
                }
            }
            Label(new Rect(box.x + 18, box.y + 82, width - 36, 36), offer.Name, offers.Count >= 4 ? 20 : 23, Fade(Text, ease), true);
            Label(new Rect(box.x + 18, box.y + 120, width - 36, 76), offer.Detail, offers.Count >= 4 ? 14 : 15, Fade(Muted, ease), wrap: true);
            RoundFill(new Rect(box.x + 18, box.y + height - 52, width - 36, 34), Fade(hover ? offer.Color : new Color(1f, 1f, 1f, .08f), ease), 17);
            Label(new Rect(box.x + 18, box.y + height - 52, width - 36, 34), i == offerCursor ? "Enter로 선택" : $"선택  [{i + 1}]", 15, Fade(hover ? Ink : Text, ease), true, TextAnchor.MiddleCenter);
            if (GUI.Button(hit, GUIContent.none, GUIStyle.none))
            {
                ChooseUpgrade(i);
                return;
            }
            if (showBanish && CanBanishCollectionOffer(offers[i]) &&
                Button(new Rect(hit.center.x - 84, 543, 168, 44), "카드 제외 · 1회", PanelLightColor, Gold))
            {
                BanishCollectionOffer(i);
                return;
            }
        }
        float footerY = showBanish ? 602 : 558;
        bool hasReplace = RunSkillReplacementVictim() >= 0 && offers.Exists(o => o.Kind == OfferKind.Skill && SkillRank(o.Index) == 0);
        bool hasReroll = rerollsLeft > 0 && !chestChoice;
        bool hasSkip = CanSkipLevelUp;
        float replaceW = hasReplace ? 296f : 0f;
        float rerollW = hasReroll ? 204f : 0f;
        float skipW = hasSkip ? 320f : 0f;
        int btnCount = (hasReplace ? 1 : 0) + (hasReroll ? 1 : 0) + (hasSkip ? 1 : 0);
        float footerTotalW = replaceW + rerollW + skipW + Mathf.Max(0, btnCount - 1) * 14f;
        float fx = (1280f - footerTotalW) * .5f;
        if (hasReplace)
        {
            if (Button(new Rect(fx, footerY, replaceW, 44), $"교체 슬롯  Tab · {SkillCatalog[RunSkillReplacementVictim()].Name}", PanelLightColor, Gold))
                replaceSkillCursor = (replaceSkillCursor + 1) % Mathf.Max(1, DynamicRunSkillLimit);
            fx += replaceW + 14f;
        }
        if (hasReroll)
        {
            if (Button(new Rect(fx, footerY, rerollW, 44), $"다시 뽑기 R  ·  {rerollsLeft}", PanelLightColor, Text))
            {
                Reroll();
                return;
            }
            fx += rerollW + 14f;
        }
        if (hasSkip && Button(new Rect(fx, footerY, skipW, 44), "건너뛰기 G · 경험치 30% + 조각 3", PanelLightColor, Mint))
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
        ShowToast("원거리 위습! Space 대시로 탄을 피하세요");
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

    // Red edges instead of tinting the whole screen when the player is hurt.
    private void DrawHurtVignette(float strength)
    {
        if (strength <= 0f) return;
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
        OfferKind.NewPassive or OfferKind.PassiveLevel => PassiveIconId(offer.Index),
        OfferKind.Skill => SkillIconId(offer.Index),
        OfferKind.Soulstone => $"soulstone_{(int)UnpackSoulstoneOffer(offer.Index).Mod:00}",
        OfferKind.CoreRelic => $"core_{offer.Index}",
        _ => "heal"
    };

    // The current build, shown under the pause panel: weapons on top, passives below.
    private void DrawPauseBuild()
    {
        Rect card = new(340, 516, 600, 196);
        Card(card, PanelColor, 22);
        Label(new Rect(card.x + 20, card.y + 8, 220, 26), "현재 빌드", 15, Text, true);
        DrawCoreRelicHud(card.x + 130f, card.y + 7f, true);
        for (int i = 0; i < weapons.Count; i++)
        {
            Weapon weapon = weapons[i];
            Rect slot = new(card.x + 20 + i * 145, card.y + 40, 46, 46);
            string name = weapon.Evolved ? Evolutions[(int)weapon.Attack].Name : WeaponName(weapon.Attack);
            DrawSlot(slot, name.Substring(0, Mathf.Min(2, name.Length)), WeaponColor(weapon), weapon.Level, MaxWeaponLevel, weapon.Evolved,
                weapon.Evolved ? EvolvedIconId(weapon.Attack) : WeaponIconId(weapon.Attack));
            Label(new Rect(slot.xMax + 8, slot.y + 2, 86, 22), name, 13, Text, true);
            int partner = (int)Evolutions[(int)weapon.Attack].Partner;
            bool hasPartner = passiveRanks[partner] > 0;
            Label(new Rect(slot.xMax + 8, slot.y + 22, 86, 20),
                weapon.Evolved ? "진화" : $"Lv.{weapon.Level} · {PassiveShortNames[partner]}", 12,
                weapon.Evolved || hasPartner ? Gold : Muted);
        }
        int column = 0;
        for (int i = 0; i < passiveRanks.Length; i++)
        {
            if (passiveRanks[i] == 0) continue;
            Rect slot = new(card.x + 20 + column % 2 * 290, card.y + 96 + column / 2 * 48, 46, 40);
            column++;
            DrawSlot(slot, PassiveShortNames[i], Sky, passiveRanks[i], MaxPassiveLevel, false, PassiveIconId(i));
            Label(new Rect(slot.xMax + 8, slot.y, 220, 22), PassiveCatalog[i].Name, 13, Text, true);
            Label(new Rect(slot.xMax + 8, slot.y + 20, 220, 20), PassiveCatalog[i].Effect, 11, Fade(Text, .75f));
        }
        if (column == 0) Label(new Rect(card.x + 20, card.y + 100, 400, 40), "장신구 없음 · 레벨업에서 얻을 수 있어요", 13, Muted);
    }
}
