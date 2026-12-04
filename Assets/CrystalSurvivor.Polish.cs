using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Polish & UX completion pass:
// 1. 14-Hero 3D Toon Portrait Baker (--crystal-portrait-bake) -> Assets/Resources/UI/Icons/portrait_0..13.png
// 2. Two-column Run Summary Dashboard (DPS Bar Chart + Source Icons + Complete Build Card)
// 3. Full Gamepad / Keyboard Arrow Navigation across Loadout, Meta Shop, and Skill Loadout screens
public sealed partial class CrystalSurvivor
{
    private const string TargetFpsKey = "crystal-target-fps";
    private static readonly int[] FpsChoices = { 30, 60, 120 };
    private int targetFpsSetting = -1;
    private int lastAppliedFps = -999;
    private Phase settingsReturnPhase = Phase.Menu;
    private int loadoutCursor, metaCursor, skillsCursor, resultCursor, settingsCursor;
    private float submenuNavCooldown;

    private int TargetFps
    {
        get
        {
            if (targetFpsSetting < 0)
            {
                int saved = PlayerPrefs.GetInt(TargetFpsKey, 60);
                targetFpsSetting = saved is 30 or 60 or 120 ? saved : 60;
            }
            return targetFpsSetting;
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused && phase == Phase.Playing && !smokeTesting && !capturingUi && !Application.isBatchMode)
            phase = Phase.Paused;
    }

    private void LoadAndApplyFrameRate(bool initial = false)
    {
        if (stressTesting) return;
        int desired = smokeTesting || balanceTesting ? 60 : TargetFps;
        QualitySettings.vSyncCount = 0;
        if (initial && Application.isMobilePlatform && desired >= 120)
            RequestMobileRefreshRate(120);
        ApplyEffectiveFrameRate(desired);
    }

    private void UpdateDynamicFrameRate()
    {
        if (stressTesting || smokeTesting || balanceTesting) return;
        // Save battery & heat on static menu / upgrade card screens when 120 FPS is selected
        int effective = TargetFps >= 120 && phase != Phase.Playing ? 60 : TargetFps;
        if (effective != lastAppliedFps)
            ApplyEffectiveFrameRate(effective);
    }

    private void ApplyEffectiveFrameRate(int fps)
    {
        lastAppliedFps = fps;
        QualitySettings.vSyncCount = 0;
#if UNITY_WEBGL && !UNITY_EDITOR
        Application.targetFrameRate = fps >= 120 ? -1 : fps;
#else
        Application.targetFrameRate = fps;
#endif
    }

    private static void RequestMobileRefreshRate(int hz)
    {
        if (!Application.isMobilePlatform) return;
        int w = Screen.width, h = Screen.height;
        if (w <= 0 || h <= 0) return;
        Screen.SetResolution(w, h, FullScreenMode.FullScreenWindow, new RefreshRate { numerator = (uint)hz, denominator = 1u });
    }

    private void SetTargetFps(int fps, bool persist = true)
    {
        if (fps is not (30 or 60 or 120)) fps = 60;
        targetFpsSetting = fps;
        lastAppliedFps = -999;
        if (Application.isMobilePlatform) RequestMobileRefreshRate(fps);
        UpdateDynamicFrameRate();
        if (persist && !smokeTesting && !balanceTesting && !capturingUi)
        {
            PlayerPrefs.SetInt(TargetFpsKey, fps);
            PlayerPrefs.Save();
        }
    }

    private void CycleTargetFps()
    {
        int idx = Array.IndexOf(FpsChoices, TargetFps);
        int next = FpsChoices[(idx + 1) % FpsChoices.Length];
        SetTargetFps(next);
        PlaySfx(uiClickSound, .35f, .05f);
    }

    private void SetExactVolume(float volume)
    {
        if (volume <= .001f)
        {
            audioEnabled = false;
            return;
        }
        audioEnabled = true;
        PlayerPrefs.SetFloat(VolumeKey, volume);
        PlayerPrefs.Save();
        AudioListener.volume = volume;
        PlaySfx(uiClickSound, .35f, 0f);
    }

    private void OpenSettingsMenu(Phase returnPhase)
    {
        settingsReturnPhase = returnPhase;
        settingsCursor = 0;
        submenuNavCooldown = .15f;
        phase = Phase.Settings;
    }

    private const string ApkDownloadUrl = "https://www.snomet.kr/static/ai/crystal-survivor/crystal-survivor.apk";

    private void UpdateSettingsNavigation()
    {
        var (dx, dy, confirm) = PollSubmenuInput();
        int rowCount = Application.isMobilePlatform && Application.platform != RuntimePlatform.WebGLPlayer ? 4 : 5;
        if (dy != 0) settingsCursor = (settingsCursor + dy + rowCount) % rowCount;
        if (dx != 0 || confirm)
        {
            int dir = dx != 0 ? dx : 1;
            switch (settingsCursor)
            {
                case 0:
                {
                    int idx = Mathf.Max(0, Array.IndexOf(FpsChoices, TargetFps));
                    SetTargetFps(FpsChoices[(idx + dir + FpsChoices.Length) % FpsChoices.Length]);
                    PlaySfx(uiClickSound, .35f, .05f);
                    break;
                }
                case 1:
                    Screen.fullScreen = !Screen.fullScreen;
                    PlaySfx(uiClickSound, .35f, .05f);
                    break;
                case 2:
                {
                    float[] vols = { 0f, .15f, .4f, .7f, 1f };
                    int cur = !audioEnabled ? 0 : 4;
                    if (audioEnabled)
                        for (int i = 1; i < vols.Length; i++)
                            if (Mathf.Abs(vols[i] - MasterVolume) < .05f) cur = i;
                    int next = Mathf.Clamp(cur + dir, 0, vols.Length - 1);
                    SetExactVolume(vols[next]);
                    break;
                }
                case 3:
                    if (dir < 0 && view && view.TryGetComponent<CrystalBloom>(out var bloom) && bloom.Available)
                        bloom.Toggle();
                    else
                        ToggleShake();
                    break;
                case 4:
                    if (confirm) Application.OpenURL(ApkDownloadUrl);
                    break;
            }
        }
    }

    private void DrawSettingsScreen()
    {
        bool showApkRow = !Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer;
        Fill(guiScreenBounds, new(.018f, .027f, .049f, .90f));
        Rect panel = new(220, 46, 840, 628);
        Card(panel, new(.06f, .104f, .15f), 22f);

        Label(new(262, 66, 420, 44), "환경 설정", 36, Text, true);
        Label(new(264, 110, 560, 24), "주사율, 전체 화면, 사운드 및 앱 설치 옵션을 설정합니다.", 15, Muted);

        RoundFill(new(838, 74, 180, 34), new(.12f, .20f, .28f), 17f);
        Label(new(838, 74, 180, 34), $"현재 제한 · {TargetFps} FPS", 13, TargetFps >= 120 ? Mint : Gold, true, TextAnchor.MiddleCenter);

        // Row 0: Target FPS (30 / 60 / 120)
        DrawSettingsRowBox(0, 148, "목표 프레임 (FPS)", "120 FPS 선택 시 전투는 120Hz로 구동되고, 메뉴·카드 화면에선 60 FPS로 자동 절전됩니다.");
        (int Fps, string Title)[] fpsOpts = { (30, "30 FPS"), (60, "60 FPS"), (120, "120 FPS") };
        for (int i = 0; i < fpsOpts.Length; i++)
        {
            bool active = TargetFps == fpsOpts[i].Fps;
            Rect btn = new(622 + i * 132, 163, 124, 40);
            if (Button(btn, fpsOpts[i].Title, active ? Mint : new(.15f, .21f, .30f), active ? Ink : Text))
            {
                SetTargetFps(fpsOpts[i].Fps);
                PlaySfx(uiClickSound, .35f, .05f);
            }
        }

        // Row 1: Display Mode (Fullscreen / Windowed)
        bool isFs = Screen.fullScreen;
        DrawSettingsRowBox(1, 230, "화면 표시 모드", "웹 브라우저 및 데스크톱에서 전체 화면과 창 모드를 전환합니다.");
        if (Button(new(754, 245, 124, 40), "전체 화면", isFs ? Mint : new(.15f, .21f, .30f), isFs ? Ink : Text))
        {
            Screen.fullScreen = true;
            PlaySfx(uiClickSound, .35f, .05f);
        }
        if (Button(new(886, 245, 124, 40), "창 모드", !isFs ? Mint : new(.15f, .21f, .30f), !isFs ? Ink : Text))
        {
            Screen.fullScreen = false;
            PlaySfx(uiClickSound, .35f, .05f);
        }

        // Row 2: Master Volume
        DrawSettingsRowBox(2, 312, "사운드 음량", "배경음악과 전투 효과음 크기를 조절합니다.");
        (float Vol, string Title)[] volOpts = { (0f, "음소거"), (.15f, "15%"), (.40f, "40%"), (.70f, "70%"), (1f, "100%") };
        for (int i = 0; i < volOpts.Length; i++)
        {
            bool active = i == 0 ? !audioEnabled : audioEnabled && Mathf.Abs(MasterVolume - volOpts[i].Vol) < .05f;
            Rect btn = new(622 + i * 79, 327, 73, 40);
            if (Button(btn, volOpts[i].Title, active ? Gold : new(.15f, .21f, .30f), active ? Ink : Text))
                SetExactVolume(volOpts[i].Vol);
        }

        // Row 3: Graphics & Shake
        CrystalBloom bloomComp = null;
        bool hasBloom = view && view.TryGetComponent(out bloomComp) && bloomComp.Available;
        bool bloomOn = hasBloom && bloomComp.IsOn;
        bool shakeOn = ShakeEnabled;
        DrawSettingsRowBox(3, 394, "그래픽 및 연출", "발광 효과(빛 번짐)와 폭발·피격 시 화면 흔들림을 설정합니다.");
        if (Button(new(694, 409, 152, 40), bloomOn ? "빛 번짐 켜짐" : "빛 번짐 꺼짐", bloomOn ? Mint : new(.15f, .21f, .30f), bloomOn ? Ink : Text, hasBloom) && hasBloom)
            bloomComp.Toggle();
        if (Button(new(858, 409, 152, 40), shakeOn ? "화면 흔들림 켜짐" : "화면 흔들림 꺼짐", shakeOn ? Mint : new(.15f, .21f, .30f), shakeOn ? Ink : Text))
            ToggleShake();

        // Row 4: Android APK Download (Web / PC)
        if (showApkRow)
        {
            DrawSettingsRowBox(4, 476, "모바일 앱 설치 (Android)", "안드로이드 기기에서 120FPS 네이티브 앱으로 쾌적하게 즐길 수 있는 설치 파일입니다.");
            if (Button(new(782, 491, 228, 40), "Android APK 다운로드", Gold, Ink))
            {
                PlaySfx(uiClickSound, .4f, .08f);
                Application.OpenURL(ApkDownloadUrl);
            }
        }

        if (Button(new(262, 608, 184, 44), "돌아가기", Mint, Ink))
            phase = settingsReturnPhase;
    }

    private void DrawSettingsRowBox(int rowIndex, float y, string title, string subtitle)
    {
        Rect box = new(262, y, 756, 70);
        if (settingsCursor == rowIndex)
            RoundFill(new(box.x - 2f, box.y - 2f, box.width + 4f, box.height + 4f), Mint, 16f);
        RoundFill(box, settingsCursor == rowIndex ? new(.13f, .20f, .30f) : new(.09f, .14f, .22f), 14f);
        Label(new(box.x + 18, box.y + 8, 330, 24), title, 17, Text, true);
        Label(new(box.x + 18, box.y + 34, 336, 30), subtitle, 11, Muted, wrap: true);
    }

    private void OpenLoadoutMenu()
    {
        loadoutCursor = Mathf.Clamp(equippedGear, 0, Gear.Length - 1);
        submenuNavCooldown = .15f;
        phase = Phase.Loadout;
    }

    private void OpenMetaMenu()
    {
        metaCursor = Mathf.Clamp(metaCursor, 0, MetaUpgrades.Length - 1);
        submenuNavCooldown = .15f;
        phase = Phase.Meta;
    }

    private (int dx, int dy, bool confirm) PollSubmenuInput()
    {
        submenuNavCooldown = Mathf.Max(0f, submenuNavCooldown - Time.unscaledDeltaTime);
        int dx = 0, dy = 0;
        if (Input.GetKeyDown(KeyCode.RightArrow)) dx = 1;
        else if (Input.GetKeyDown(KeyCode.LeftArrow)) dx = -1;
        if (Input.GetKeyDown(KeyCode.DownArrow)) dy = 1;
        else if (Input.GetKeyDown(KeyCode.UpArrow)) dy = -1;
        if (dx != 0 || dy != 0) submenuNavCooldown = .18f;

        bool keyboardAxes = Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow) ||
            Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.DownArrow) ||
            Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D);
        if (dx == 0 && dy == 0 && !keyboardAxes && submenuNavCooldown <= 0f)
        {
            float hx = Input.GetAxisRaw("Horizontal");
            float vy = Input.GetAxisRaw("Vertical");
            if (Mathf.Abs(hx) > .55f || Mathf.Abs(vy) > .55f)
            {
                gamepadActive = true;
                touchControlsActive = false;
                if (Mathf.Abs(hx) >= Mathf.Abs(vy)) dx = hx > 0f ? 1 : -1;
                else dy = vy < 0f ? 1 : -1;
                submenuNavCooldown = .18f;
            }
        }
        bool confirm = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.JoystickButton0);
        return (dx, dy, confirm);
    }

    private void UpdateLoadoutNavigation()
    {
        var (dx, dy, confirm) = PollSubmenuInput();
        if (dy != 0) loadoutCursor = (loadoutCursor + dy + Gear.Length) % Gear.Length;
        else if (dx != 0) loadoutCursor = (loadoutCursor + dx + Gear.Length) % Gear.Length;
        if (confirm && IsGearAvailable(loadoutCursor))
            EquipGear(loadoutCursor);
    }

    private void UpdateMetaNavigation()
    {
        var (dx, dy, confirm) = PollSubmenuInput();
        int count = MetaUpgrades.Length;
        if (dx != 0) metaCursor = (metaCursor + dx + count) % count;
        else if (dy != 0) metaCursor = (metaCursor + dy * 2 + count) % count;
        if (confirm) BuyMeta(metaCursor);
    }

    private void UpdateSkillsNavigation()
    {
        var (dx, dy, confirm) = PollSubmenuInput();
        int count = SkillCatalog.Length;
        if (dx != 0) skillsCursor = (skillsCursor + dx + count) % count;
        else if (dy != 0) skillsCursor = (skillsCursor + dy * 3 + count) % count;
        if (confirm && IsSkillAvailable(skillsCursor))
            ToggleSkill(skillsCursor);
    }

    // ---------- Two-Column Run Summary Dashboard (Defeat & Victory) ----------

    private static string FormatDamageNumber(float value)
    {
        if (value >= 1_000_000f) return $"{value / 1_000_000f:0.00}M";
        if (value >= 10_000f) return $"{value / 1_000f:0.0}K";
        if (value >= 1_000f) return $"{value / 1_000f:0.00}K";
        return Mathf.RoundToInt(value).ToString();
    }

    private string ResolveSourceIconId(string sourceName, out Texture2D fallbackGlyph)
    {
        fallbackGlyph = null;
        if (string.IsNullOrEmpty(sourceName)) return null;
        foreach (Attack attack in Enum.GetValues(typeof(Attack)))
        {
            if (WeaponName(attack) == sourceName) return WeaponIconId(attack);
            if (Evolutions[(int)attack].Name == sourceName) return EvolvedIconId(attack);
        }
        for (int i = 0; i < SkillCatalog.Length; i++)
        {
            if (SkillCatalog[i].Name == sourceName)
            {
                fallbackGlyph = GetSkillGlyphIcon(i);
                return SkillIconId(i);
            }
        }
        for (int i = 0; i < CoreRelicCatalog.Length; i++)
        {
            if (CoreRelicCatalog[i].Name == sourceName)
            {
                fallbackGlyph = GetCoreRelicIcon(i);
                return $"core_{i}";
            }
        }
        return sourceName switch
        {
            "화상" or "융해 폭발" => "soulstone_06",
            "과충전 뇌전핵" or "섬광 잔상" => "soulstone_14",
            "침식 출혈" or "침식 파열" => "soulstone_08",
            "충격 돌파" => "soulstone_16",
            "궤도 보급 드릴" => "core_5",
            _ => null
        };
    }

    private void DrawRunSummaryScreen(bool victory)
    {
        Fill(guiScreenBounds, new(.016f, .025f, .046f, .86f));

        // 1. Top Summary Header Card
        Rect topCard = new(280, 48, 720, 218);
        Card(topCard, PanelColor, 24f);
        Color accent = victory ? Mint : Coral;
        RoundFill(new Rect(topCard.x + 36, topCard.y + 8, topCard.width - 72, 5), accent, 2.5f);

        Rect portraitBox = new(topCard.x + 26, topCard.y + 24, 56, 56);
        RoundFill(new Rect(portraitBox.x - 2, portraitBox.y - 2, 60, 60), Fade(Accent, .8f), 15f);
        RoundFill(portraitBox, new Color(.08f, .12f, .20f), 13f);
        if (!DrawIcon($"portrait_{selection}", new Rect(portraitBox.x + 2, portraitBox.y + 2, 52, 52), 1f))
        {
            Texture2D hGlyph = GetHeroGlyphIcon(selection);
            if (hGlyph) GUI.DrawTexture(new Rect(portraitBox.x + 6, portraitBox.y + 6, 44, 44), hGlyph, ScaleMode.ScaleToFit, true);
        }

        Label(new(topCard.x + 94, topCard.y + 24, 340, 24), $"{Roster[selection].Name}  ·  {CurrentClassSpec.Archetype}", 15, Mint, true);
        Label(new(topCard.x + 94, topCard.y + 48, 340, 22), endlessMode ? "심층 무한 생존" : $"{chapter + 1}맵  {CurrentChapter.Map}", 13, Muted);

        Rect diffPill = new(topCard.xMax - 142, topCard.y + 26, 116, 28);
        RoundFill(diffPill, new Color(.14f, .20f, .30f), 14f);
        Label(diffPill, DifficultyName, 13, Mint, true, TextAnchor.MiddleCenter);

        Label(new(topCard.x, topCard.y + 72, topCard.width, 50), victory ? "15분 생존 성공!" : "탐험 종료", 40,
            victory ? Mint : Text, true, TextAnchor.MiddleCenter);

        string statLine = endlessMode
            ? $"생존 {Clock(elapsed)}/15:00   ·   {(elapsed >= BestSurvival && elapsed > 0f ? "신기록!" : $"최고 {Clock(BestSurvival)}")}   ·   처치 {kills}   ·   보스 {bossesDefeated}   ·   Lv.{level}"
            : $"생존 {Clock(elapsed)}   ·   처치 {kills}   ·   수호 보스 {bossesDefeated}   ·   Lv.{level}";
        Label(new(topCard.x + 20, topCard.y + 122, topCard.width - 40, 24), statLine, 16, Text, false, TextAnchor.MiddleCenter);
        if (runShardsPaid)
            Label(new(topCard.x + 20, topCard.y + 146, topCard.width - 40, 22), ShardLine, 15, Gold, true, TextAnchor.MiddleCenter);

        if (Button(new(topCard.center.x - 208, topCard.y + 174, 198, 40), victory ? "계속 탐색" : "다시 출격", Mint, Ink))
        {
            if (victory) ContinueAfterVictory();
            else Begin(endlessMode);
            return;
        }
        if (Button(new(topCard.center.x + 10, topCard.y + 174, 198, 40), "본부로 귀환", new(.19f, .24f, .33f), Text))
        {
            ShowMenu();
            return;
        }

        // 2. Left Card: DPS & Damage Breakdown Bar Chart
        Rect dmgCard = new(104, 282, 526, 386);
        Card(dmgCard, PanelColor, 22f);
        var rows = new List<KeyValuePair<string, float>>(damageBySource);
        foreach (Weapon weapon in weapons)
        {
            string wName = weapon.Evolved ? Evolutions[(int)weapon.Attack].Name : WeaponName(weapon.Attack);
            if (!damageBySource.ContainsKey(wName)) rows.Add(new KeyValuePair<string, float>(wName, 0f));
        }
        rows.Sort((a, b) => b.Value.CompareTo(a.Value));
        float totalDamage = 0f;
        foreach (var r in rows) totalDamage += r.Value;
        float avgDps = elapsed > .1f ? totalDamage / elapsed : totalDamage;

        Label(new(dmgCard.x + 22, dmgCard.y + 14, 200, 26), "피해량 & DPS 분석", 17, Text, true);
        Label(new(dmgCard.x + 210, dmgCard.y + 15, dmgCard.width - 232, 24),
            $"총합 {FormatDamageNumber(totalDamage)}  ·  평균 {FormatDamageNumber(avgDps)}/초", 13, Gold, true, TextAnchor.MiddleRight);

        int maxRows = Mathf.Min(7, rows.Count);
        float peakRow = maxRows > 0 ? Mathf.Max(1f, rows[0].Value) : 1f;
        if (maxRows == 0)
        {
            Label(new(dmgCard.x + 22, dmgCard.y + 68, 400, 30), "기록된 전투 피해가 없습니다.", 14, Muted);
        }
        for (int i = 0; i < maxRows; i++)
        {
            float ry = dmgCard.y + 52 + i * 46;
            RoundFill(new(dmgCard.x + 16, ry, dmgCard.width - 32, 40), new Color(1f, 1f, 1f, .035f), 10f);

            Rect sIcon = new(dmgCard.x + 24, ry + 6, 28, 28);
            string iconId = ResolveSourceIconId(rows[i].Key, out Texture2D fallback);
            if (!DrawIcon(iconId, sIcon, 1f) && fallback)
                GUI.DrawTexture(sIcon, fallback, ScaleMode.ScaleToFit, true);

            Label(new(dmgCard.x + 58, ry + 2, 138, 22), rows[i].Key, 14, Text, true);
            float srcDps = elapsed > .1f ? rows[i].Value / elapsed : rows[i].Value;
            Label(new(dmgCard.x + 58, ry + 20, 138, 17), $"{FormatDamageNumber(rows[i].Value)} ({FormatDamageNumber(srcDps)}/초)", 11, Muted);

            float share = rows[i].Value / Mathf.Max(1f, totalDamage);
            float barRatio = rows[i].Value / peakRow;
            Color barCol = i == 0 ? Gold : Color.Lerp(Mint, Sky, i / 5f);
            RoundFill(new(dmgCard.x + 202, ry + 14, 236, 12), new Color(0f, 0f, 0f, .42f), 6f);
            if (barRatio > .002f)
                RoundFill(new(dmgCard.x + 202, ry + 14, Mathf.Max(10f, 236f * barRatio), 12), barCol, 6f);
            Label(new(dmgCard.x + 444, ry + 8, 60, 24), $"{Mathf.RoundToInt(share * 100f)}%", 14, i == 0 ? Gold : Text, true, TextAnchor.MiddleRight);
        }

        // 3. Right Card: Complete Build Summary
        Rect buildCard = new(650, 282, 526, 386);
        Card(buildCard, PanelColor, 22f);
        Label(new(buildCard.x + 22, buildCard.y + 14, 210, 26), "완성 빌드 리포트", 17, Text, true);
        Label(new(buildCard.x + 220, buildCard.y + 15, buildCard.width - 242, 24),
            $"장비: {Gear[equippedGear].Name}", 13, Mint, true, TextAnchor.MiddleRight);

        // Unified Active 6-Slots
        Label(new(buildCard.x + 22, buildCard.y + 46, 300, 20), "액티브 6슬롯 (무기 · 스킬 통합)", 13, Muted, true);
        CollectActiveSkillSlots();
        for (int s = 0; s < MaxActiveSlots; s++)
        {
            Rect box = new(buildCard.x + 22 + s * 81, buildCard.y + 68, 72, 54);
            if (s < activeBarCache.Count)
            {
                var entry = activeBarCache[s];
                RoundFill(new(box.x - 1.5f, box.y - 1.5f, box.width + 3f, box.height + 3f), Fade(entry.Accent, .78f), 11f);
                RoundFill(box, new Color(.08f, .13f, .21f), 10f);
                Rect ic = new(box.x + 5, box.y + 9, 34, 34);
                if (!DrawIcon(entry.IconId, ic, 1f) && !entry.IsWeapon)
                {
                    Texture2D sg = GetSkillGlyphIcon(entry.Index);
                    if (sg) GUI.DrawTexture(ic, sg, ScaleMode.ScaleToFit, true);
                }
                Label(new(box.x + 41, box.y + 6, 28, 20), entry.Evolved ? "★" : $"L{entry.Rank}", 12, entry.Evolved ? new Color(1f, .55f, .82f) : Gold, true);
                string shortN = entry.Name.Length > 4 ? entry.Name.Substring(0, 4) : entry.Name;
                Label(new(box.x + 39, box.y + 26, 31, 20), shortN, 9, Muted);
            }
            else
            {
                RoundFill(box, new Color(1f, 1f, 1f, .04f), 10f);
                Label(box, "-", 14, Fade(Muted, .4f), false, TextAnchor.MiddleCenter);
            }
        }

        // Keystone Core Relics (3)
        Label(new(buildCard.x + 22, buildCard.y + 132, 300, 20), "광산 코어 각성", 13, Muted, true);
        for (int i = 0; i < MaxCoreRelics; i++)
        {
            Rect pill = new(buildCard.x + 22 + i * 164, buildCard.y + 154, 156, 40);
            if (i < ownedCoreRelics.Count)
            {
                CoreRelic cRelic = ownedCoreRelics[i];
                int cIdx = (int)cRelic;
                var cInfo = CoreRelicCatalog[cIdx];
                Color cCol = SoulstoneRarityColor(CoreRelicRarity(cRelic));
                RoundFill(new(pill.x - 1.5f, pill.y - 1.5f, pill.width + 3f, pill.height + 3f), Fade(cCol, .78f), 12f);
                RoundFill(pill, new Color(.09f, .14f, .22f), 11f);
                Rect cIcon = new(pill.x + 6, pill.y + 4, 32, 32);
                if (!DrawIcon($"core_{cIdx}", cIcon, 1f))
                {
                    Texture2D cg = GetCoreRelicIcon(cIdx);
                    if (cg) GUI.DrawTexture(cIcon, cg, ScaleMode.ScaleToFit, true);
                }
                Label(new(pill.x + 42, pill.y, 108, 40), cInfo.Name, 13, cCol, true);
            }
            else
            {
                RoundFill(pill, new Color(1f, 1f, 1f, .04f), 11f);
                Label(pill, "미획득", 12, Fade(Muted, .55f), false, TextAnchor.MiddleCenter);
            }
        }
        // Unlimited Passives & Trinkets Summary
        Label(new(buildCard.x + 22, buildCard.y + 204, 340, 20), $"무제한 패시브 누적 ({soulCardsTaken + OwnedPassives}회)", 13, Muted, true);
        int pCol = 0;
        for (int i = 0; i < passiveRanks.Length; i++)
        {
            if (passiveRanks[i] == 0) continue;
            Rect pChip = new(buildCard.x + 22 + (pCol % 4) * 122f, buildCard.y + 226 + (pCol / 4) * 32f, 114f, 28f);
            pCol++;
            RoundFill(pChip, new Color(.08f, .13f, .21f), 9f);
            DrawIcon(PassiveIconId(i), new Rect(pChip.x + 5, pChip.y + 3, 22, 22), 1f);
            Label(new(pChip.x + 30, pChip.y, 54, 28), PassiveShortNames[i], 11, Text, true);
            Label(new(pChip.x + 80, pChip.y, 28, 28), $"L{passiveRanks[i]}", 11, Gold, true, TextAnchor.MiddleRight);
        }
        if (pCol == 0)
            Label(new(buildCard.x + 22, buildCard.y + 232, 420, 28), $"특성 패시브 {soulCardsTaken}회 누적 적용됨", 12, Fade(Text, .75f));

        // Soulstone & Final Stat Strip
        Rect statBox = new(buildCard.x + 22, buildCard.y + 302, buildCard.width - 44, 64);
        RoundFill(statBox, new Color(.07f, .11f, .18f), 14f);
        float peakMulti = soulMulticastChance + Mathf.Max(soulProjMulticast, soulLastingMulticast);
        Label(new(statBox.x + 14, statBox.y + 8, statBox.width - 28, 22),
            $"소울스톤 특성 {soulCardsTaken}회  ·  다중 시전 +{Mathf.RoundToInt(peakMulti * 100f)}%  ·  추가 발사체 +{soulBonusProjectiles}",
            13, Mint, true);
        Label(new(statBox.x + 14, statBox.y + 34, statBox.width - 28, 22),
            $"피해 배율 x{DamageScale:0.00}  ·  빈도 +{Mathf.RoundToInt((SpeedScale - 1f) * 100f)}%  ·  범위 +{Mathf.RoundToInt((AreaScale - 1f) * 100f)}%  ·  치명타 {Mathf.RoundToInt(CritChance * 100f)}%",
            12, Text);
    }

    // ---------- 14-Hero 3D Toon Portrait Baker (--crystal-portrait-bake) ----------

    private IEnumerator BakeHeroPortraitsCoroutine()
    {
        modelShowcase = true;
        audioEnabled = false;
        string outDir = Path.Combine("Assets", "Resources", "UI", "Icons");
        foreach (string arg in Environment.GetCommandLineArgs())
            if (arg.StartsWith("--crystal-portrait-bake=", StringComparison.Ordinal))
                outDir = arg.Substring("--crystal-portrait-bake=".Length);
        Directory.CreateDirectory(outDir);

        yield return null;
        ResetActors();

        var stage = new GameObject("Portrait bake stage").transform;
        stage.position = new Vector3(0f, 400f, 0f);

        var keyLightObj = new GameObject("Portrait key light");
        keyLightObj.transform.SetParent(stage, false);
        keyLightObj.transform.rotation = Quaternion.Euler(28f, -24f, 0f);
        var keyLight = keyLightObj.AddComponent<Light>();
        keyLight.type = LightType.Directional;
        keyLight.color = new Color(1f, .97f, .92f);
        keyLight.intensity = 1.15f;
        keyLight.shadows = LightShadows.None;

        var camObj = new GameObject("Portrait camera");
        camObj.transform.SetParent(stage, false);
        var cam = camObj.AddComponent<Camera>();
        cam.orthographic = true;
        cam.nearClipPlane = .1f;
        cam.farClipPlane = 30f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);

        const int hiRes = 256, finalRes = 128;
        var rt = new RenderTexture(hiRes, hiRes, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam.targetTexture = rt;

        for (int i = 0; i < Roster.Length; i++)
        {
            actor = new GameObject($"Portrait pivot {i}").transform;
            actor.SetParent(stage, false);
            actor.localPosition = Vector3.zero;

            Transform visual = SpawnHero(Vector3.zero, 4.0f, i);
            visual.localRotation = Quaternion.Euler(0f, -76f, 0f);
            foreach (Transform child in visual.GetComponentsInChildren<Transform>(true))
                if (child && child.name == "Blob shadow")
                    child.gameObject.SetActive(false);

            Animation anim = visual.GetComponentInChildren<Animation>();
            if (anim && anim.GetClip("idle"))
            {
                anim.Play("idle");
                anim["idle"].time = .12f;
                anim.Sample();
            }
            yield return null;

            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            Bounds b = new(actor.position + Vector3.up * 2f, Vector3.one);
            bool hasBounds = false;
            foreach (Renderer r in renderers)
            {
                if (!r || !r.gameObject.activeInHierarchy) continue;
                if (!hasBounds) { b = r.bounds; hasBounds = true; }
                else b.Encapsulate(r.bounds);
            }

            float focusY = b.min.y + b.size.y * .62f;
            Vector3 focus = new(b.center.x, focusY, b.center.z);
            cam.orthographicSize = Mathf.Max(.65f, b.size.y * .48f);
            cam.transform.position = focus + new Vector3(0f, b.size.y * .03f, -8f);
            cam.transform.LookAt(focus);
            cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var rawTex = new Texture2D(hiRes, hiRes, TextureFormat.RGBA32, false);
            rawTex.ReadPixels(new Rect(0, 0, hiRes, hiRes), 0, 0);
            rawTex.Apply();
            RenderTexture.active = prev;

            Texture2D finalTex = PostProcessPortrait(rawTex, Roster[i].Color, finalRes);
            byte[] png = finalTex.EncodeToPNG();
            File.WriteAllBytes(Path.Combine(outDir, $"portrait_{i}.png"), png);
            Destroy(rawTex);
            Destroy(finalTex);
            Destroy(actor.gameObject);
            actor = null;
        }

        cam.targetTexture = null;
        rt.Release();
        Destroy(rt);
        Destroy(stage.gameObject);
        Debug.Log($"CRYSTAL_PORTRAIT_BAKE_PASS count={Roster.Length} dir={outDir}");
        Application.Quit(0);
    }

    private static Texture2D PostProcessPortrait(Texture2D hiTex, Color heroColor, int size)
    {
        int srcW = hiTex.width, srcH = hiTex.height;
        Color[] src = hiTex.GetPixels();

        // Find tight upper-body / head bounding box in pixel space so every hero has consistent bust framing
        int topY = -1, bottomY = srcH, minX = srcW, maxX = -1;
        for (int y = 0; y < srcH; y++)
        for (int x = 0; x < srcW; x++)
        {
            if (src[y * srcW + x].a <= .08f) continue;
            if (y > topY) topY = y;
            if (y < bottomY) bottomY = y;
        }

        float cropHalf = srcW * .34f;
        float cropCenterX = srcW * .5f;
        float cropCenterY = srcH * .56f;
        if (topY > bottomY + 8)
        {
            int fullCharH = topY - bottomY + 1;
            int headScanBottom = Mathf.RoundToInt(topY - fullCharH * .48f);
            for (int y = Mathf.Max(0, headScanBottom); y <= topY; y++)
            for (int x = 0; x < srcW; x++)
            {
                if (src[y * srcW + x].a <= .08f) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
            }
            if (maxX > minX)
                cropCenterX = (minX + maxX) * .5f;
            float bustSpan = Mathf.Max(fullCharH * .58f, (maxX > minX ? maxX - minX : fullCharH * .4f) * .92f);
            cropHalf = Mathf.Clamp(bustSpan * .56f, srcW * .20f, srcW * .44f);
            // Place top of head/hat comfortably near 86% of badge height
            cropCenterY = topY + cropHalf * .24f - cropHalf;
        }

        var down = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + .5f) / size * 2f - 1f;
            float v = (y + .5f) / size * 2f - 1f;
            float sx = cropCenterX + u * cropHalf;
            float sy = cropCenterY + v * cropHalf;
            down[y * size + x] = SampleBilinear(src, srcW, srcH, sx, sy);
        }

        // Add crisp 3px dark Ink outline + circular vignette mask so portraits pop cleanly in HUD & Roster
        var outPixels = new Color[size * size];
        Color outlineCol = new(.045f, .065f, .11f, 1f);
        float center = (size - 1) * .5f;
        float maxR = size * .48f;

        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = x - center, dy = y - center;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            if (dist > maxR + 1.5f)
            {
                outPixels[y * size + x] = Color.clear;
                continue;
            }

            float circleMask = Mathf.Clamp01(maxR + 1f - dist);
            Color fg = down[y * size + x];
            float neighborAlpha = 0f;
            for (int oy = -2; oy <= 2; oy++)
            for (int ox = -2; ox <= 2; ox++)
            {
                int nx = Mathf.Clamp(x + ox, 0, size - 1);
                int ny = Mathf.Clamp(y + oy, 0, size - 1);
                neighborAlpha = Mathf.Max(neighborAlpha, down[ny * size + nx].a);
            }

            // Soft hero-tinted radial backdrop inside badge + dark border ring
            float tRad = Mathf.Clamp01(dist / maxR);
            Color bg = Color.Lerp(Color.Lerp(new Color(.09f, .13f, .21f, 1f), heroColor, .32f), new Color(.05f, .08f, .14f, 1f), tRad);
            bg.a = 1f;
            if (dist > maxR - 3.2f)
                bg = Color.Lerp(bg, Color.Lerp(outlineCol, heroColor, .55f), Mathf.Clamp01((dist - (maxR - 3.2f)) / 2.2f));

            Color charLayer = fg.a > .05f
                ? Color.Lerp(outlineCol, new Color(fg.r, fg.g, fg.b, 1f), Mathf.Clamp01(fg.a * 1.15f))
                : neighborAlpha > .18f ? outlineCol : bg;

            Color blended = fg.a > .05f
                ? Color.Lerp(bg, new Color(fg.r, fg.g, fg.b, 1f), fg.a)
                : neighborAlpha > .18f ? Color.Lerp(bg, outlineCol, Mathf.Clamp01(neighborAlpha * .95f)) : bg;
            blended.a = circleMask;
            outPixels[y * size + x] = blended;
        }

        var result = new Texture2D(size, size, TextureFormat.RGBA32, false);
        result.SetPixels(outPixels);
        result.Apply();
        return result;
    }

    private static Color SampleBilinear(Color[] pixels, int w, int h, float fx, float fy)
    {
        if (fx < 0f || fx >= w - 1 || fy < 0f || fy >= h - 1) return Color.clear;
        int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
        float tx = fx - x0, ty = fy - y0;
        Color c00 = pixels[y0 * w + x0];
        Color c10 = pixels[y0 * w + x0 + 1];
        Color c01 = pixels[(y0 + 1) * w + x0];
        Color c11 = pixels[(y0 + 1) * w + x0 + 1];
        return Color.Lerp(Color.Lerp(c00, c10, tx), Color.Lerp(c01, c11, tx), ty);
    }
}
