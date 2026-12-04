using UnityEngine;

// Mobile touch virtual joystick, dash/pause buttons, SafeArea layout,
// and extended Bluetooth/USB gamepad navigation for Android/iOS & desktop.
public sealed partial class CrystalSurvivor
{
    private const float JoyRadius = 68f;
    private const float JoyDeadzone = 8f;
    private static Rect TouchDashRect(Rect safe) => new(safe.xMax - 158f, safe.yMax - 206f, 118f, 118f);
    private static Rect TouchPauseRect(Rect safe) => Application.isMobilePlatform
        ? new(safe.xMax - 112f, safe.yMin + 8f, 96f, 96f)
        : new(safe.xMax - 70f, safe.yMin + 18f, 54f, 44f);

    private int joyFingerId = -1;
    private Vector2 joyOrigin;
    private Vector2 joyKnob;
    private Vector2 joyTouchStart;
    private Vector3 touchMoveVector;
    private bool touchDashQueued;
    private bool touchControlsActive;
    private bool gamepadActive;
    private float menuAxisCooldown;
    private int pauseToggleFrame = -1;
    private bool CombatInputEnabled => phase == Phase.Playing;

    private bool ToggleCombatPause(Phase expectedPhase, int frame)
    {
        if (phase != expectedPhase || phase is not (Phase.Playing or Phase.Paused) ||
            pauseToggleFrame == frame) return false;
        pauseToggleFrame = frame;
        phase = CombatInputEnabled ? Phase.Paused : Phase.Playing;
        ResetTouchControls();
        return true;
    }

    private bool ShowTouchOverlay =>
        !smokeTesting && !capturingUi && !balanceTesting &&
        ((Application.isMobilePlatform && !gamepadActive) || touchControlsActive);

    private void InitMobilePlatform()
    {
        Input.multiTouchEnabled = true;
        if (!Application.isMobilePlatform) return;
        touchControlsActive = true;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        Screen.autorotateToPortrait = false;
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = true;
        Screen.autorotateToLandscapeRight = true;
        Screen.orientation = ScreenOrientation.AutoRotation;
    }

    private static Vector3 ComputeJoystickVector(Vector2 origin, Vector2 current)
    {
        Vector2 delta = current - origin;
        float mag = delta.magnitude;
        if (mag < JoyDeadzone) return Vector3.zero;
        Vector2 clamped = Vector2.ClampMagnitude(delta, JoyRadius);
        float norm = (clamped.magnitude - JoyDeadzone) / (JoyRadius - JoyDeadzone);
        Vector2 dir = clamped.normalized * Mathf.Clamp01(norm);
        return new Vector3(dir.x, 0f, -dir.y);
    }

    private void ResetTouchControls()
    {
        joyFingerId = -1;
        touchMoveVector = Vector3.zero;
        touchDashQueued = false;
    }

    private void PollTouchControls()
    {
        touchDashQueued = false;
        if (!CombatInputEnabled)
        {
            if (joyFingerId != -1) ResetTouchControls();
            if (Input.touchCount > 0)
            {
                touchControlsActive = true;
                gamepadActive = false;
            }
            return;
        }

        if (Input.touchCount == 0)
        {
            if (joyFingerId != -1) ResetTouchControls();
            return;
        }

        touchControlsActive = true;
        gamepadActive = false;
        bool joyStillAlive = false;
        GetGuiLayout(out float scale, out Vector2 offset, out Rect safe);
        Rect pause = TouchPauseRect(safe);
        Rect dash = TouchDashRect(safe);
        bool mobile = Application.isMobilePlatform;
        float joyTouchTop = mobile ? safe.yMax - 300f : safe.yMin + 110f;
        float joyOriginTop = safe.yMax - (mobile ? 195f : 460f);

        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch touch = Input.GetTouch(i);
            Vector2 guiPos = (new Vector2(touch.position.x, Screen.height - touch.position.y) - offset) / scale;

            if (touch.phase == TouchPhase.Began)
            {
                if (!safe.Contains(guiPos)) continue;
                if (pause.Contains(guiPos))
                {
                    ToggleCombatPause(Phase.Playing, Time.frameCount);
                    return;
                }
                if (dash.Contains(guiPos))
                {
                    touchDashQueued = true;
                    continue;
                }
                if (joyFingerId == -1 && guiPos.x < safe.xMin + 780f && guiPos.y > joyTouchTop)
                {
                    joyFingerId = touch.fingerId;
                    joyOrigin = new Vector2(
                        Mathf.Clamp(guiPos.x, safe.xMin + (mobile ? 96f : 90f), safe.xMin + 520f),
                        Mathf.Clamp(guiPos.y, joyOriginTop, safe.yMax - 100f));
                    joyTouchStart = mobile ? guiPos : joyOrigin;
                    joyKnob = joyOrigin;
                    touchMoveVector = Vector3.zero;
                    joyStillAlive = true;
                }
            }
            else if (touch.fingerId == joyFingerId)
            {
                if (touch.phase is TouchPhase.Ended or TouchPhase.Canceled)
                {
                    joyFingerId = -1;
                    touchMoveVector = Vector3.zero;
                }
                else
                {
                    Vector2 delta = Vector2.ClampMagnitude(guiPos - joyTouchStart, JoyRadius);
                    joyKnob = joyOrigin + delta;
                    touchMoveVector = ComputeJoystickVector(joyTouchStart, guiPos);
                    joyStillAlive = true;
                }
            }
        }

        if (joyFingerId != -1 && !joyStillAlive)
        {
            joyFingerId = -1;
            touchMoveVector = Vector3.zero;
        }
    }

    private bool GamepadPausePressed()
    {
        bool pressed = Input.GetKeyDown(KeyCode.JoystickButton7) || Input.GetKeyDown(KeyCode.JoystickButton10);
        if (pressed) { gamepadActive = true; touchControlsActive = false; }
        return pressed;
    }

    private bool GamepadDashPressed()
    {
        bool pressed = Input.GetKeyDown(KeyCode.JoystickButton0)
            || Input.GetKeyDown(KeyCode.JoystickButton2)
            || Input.GetKeyDown(KeyCode.JoystickButton5);
        if (pressed) { gamepadActive = true; touchControlsActive = false; }
        return pressed;
    }

    private bool GamepadConfirmPressed()
    {
        bool pressed = Input.GetKeyDown(KeyCode.JoystickButton0) || Input.GetKeyDown(KeyCode.JoystickButton7);
        if (pressed) { gamepadActive = true; touchControlsActive = false; }
        return pressed;
    }

    private bool GamepadBackPressed()
    {
        bool pressed = Input.GetKeyDown(KeyCode.JoystickButton1);
        if (pressed) { gamepadActive = true; touchControlsActive = false; }
        return pressed;
    }

    private void UpdateMenuGamepad()
    {
        menuAxisCooldown = Mathf.Max(0f, menuAxisCooldown - Time.unscaledDeltaTime);
        bool keyWasd = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D);
        bool keyArrows = Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.DownArrow);
        if (!keyWasd)
        {
            float hx = Input.GetAxisRaw("Horizontal");
            float vy = Input.GetAxisRaw("Vertical");
            if (Mathf.Abs(hx) > .55f || Mathf.Abs(vy) > .55f)
            {
                if (!keyArrows)
                {
                    gamepadActive = true;
                    touchControlsActive = false;
                }
                if (menuAxisCooldown <= 0f)
                {
                    int delta = Mathf.Abs(hx) >= Mathf.Abs(vy) ? (hx > 0f ? 1 : -1) : (vy < 0f ? 2 : -2);
                    int next = (MenuHeroIndex + delta + Roster.Length) % Roster.Length;
                    PreviewHero(next);
                    menuAxisCooldown = .20f;
                }
            }
        }
        if (Input.GetKeyDown(KeyCode.JoystickButton4))
        {
            gamepadActive = true; touchControlsActive = false;
            int prev = (chapter - 1 + Chapters.Length) % Chapters.Length;
            for (int tries = 0; tries < Chapters.Length; tries++)
            {
                if (IsChapterAvailable(prev)) { SelectChapter(prev); break; }
                prev = (prev - 1 + Chapters.Length) % Chapters.Length;
            }
        }
        if (Input.GetKeyDown(KeyCode.JoystickButton5))
        {
            gamepadActive = true; touchControlsActive = false;
            int next = (chapter + 1) % Chapters.Length;
            for (int tries = 0; tries < Chapters.Length; tries++)
            {
                if (IsChapterAvailable(next)) { SelectChapter(next); break; }
                next = (next + 1) % Chapters.Length;
            }
        }
        if (Input.GetKeyDown(KeyCode.JoystickButton3)) { gamepadActive = true; touchControlsActive = false; CycleDifficulty(); }
        if (Input.GetKeyDown(KeyCode.JoystickButton2)) { gamepadActive = true; touchControlsActive = false; OpenLoadoutMenu(); }
        if (Input.GetKeyDown(KeyCode.JoystickButton6)) { gamepadActive = true; touchControlsActive = false; OpenMetaMenu(); }
        if (Input.GetKeyDown(KeyCode.JoystickButton0))
        {
            gamepadActive = true; touchControlsActive = false;
            int heroIdx = MenuHeroIndex;
            if (CanDeployMenuHero) phase = Phase.Briefing;
            else if (CanBuyHero(heroIdx) && BuyHero(heroIdx)) Select(heroIdx);
        }
    }

    private void DrawMobileControls()
    {
        if (!CombatInputEnabled) return;

        // Top-right pause button (always handy on touch & clickable on desktop)
        if (ShowTouchOverlay)
        {
            if (Button(TouchPauseRect(guiSafeBounds), "II", new Color(.08f, .12f, .20f, .86f), Text))
            {
                ToggleCombatPause(Phase.Playing, Time.frameCount);
                return;
            }

            // Virtual joystick (floating when pressed, subtle hint when idle)
            bool dragging = joyFingerId != -1;
            Vector2 idleCenter = new(guiSafeBounds.xMin + 146f, guiSafeBounds.yMax - 158f);
            Vector2 center = dragging ? joyOrigin : idleCenter;
            Vector2 knob = dragging ? joyKnob : idleCenter;
            float alpha = dragging ? .82f : .34f;
            float baseDia = JoyRadius * 2f;
            RoundFill(new Rect(center.x - JoyRadius, center.y - JoyRadius, baseDia, baseDia),
                new Color(.07f, .12f, .20f, alpha * .65f), JoyRadius);
            RoundFill(new Rect(center.x - JoyRadius + 4f, center.y - JoyRadius + 4f, baseDia - 8f, baseDia - 8f),
                new Color(.32f, .92f, .80f, alpha * .18f), JoyRadius - 4f);
            const float knobR = 28f;
            RoundFill(new Rect(knob.x - knobR, knob.y - knobR, knobR * 2f, knobR * 2f),
                new Color(.42f, .96f, .84f, dragging ? .88f : .48f), knobR);
            if (!dragging)
                Label(new Rect(center.x - 42f, center.y + JoyRadius + 4f, 84f, 18f), "이동", 11,
                    new Color(1f, 1f, 1f, .45f), true, TextAnchor.MiddleCenter);

            // Bottom-right circular Dash button
            float remain = Mathf.Max(0f, dashReadyAt - elapsed);
            bool ready = remain <= .02f;
            Rect dash = TouchDashRect(guiSafeBounds);
            float r = dash.width * .5f;
            RoundFill(new Rect(dash.x - 3f, dash.y - 3f, dash.width + 6f, dash.height + 6f),
                ready ? Fade(Mint, .78f) : new Color(1f, 1f, 1f, .18f), r + 3f);
            RoundFill(dash, ready ? new Color(.09f, .20f, .27f, .88f) : new Color(.06f, .09f, .15f, .78f), r);
            string dashText = ready ? "대시" : $"{remain:0.0}";
            Label(dash, dashText, ready ? 22 : 24, ready ? Mint : Muted, true, TextAnchor.MiddleCenter);
        }
    }

    private void TestMobileControls()
    {
        if (ComputeJoystickVector(Vector2.zero, new Vector2(4f, 0f)) != Vector3.zero)
            throw new System.Exception("Joystick deadzone failed");
        Vector3 up = ComputeJoystickVector(new Vector2(100f, 100f), new Vector2(100f, 20f));
        if (up.z <= .95f || Mathf.Abs(up.x) > .01f)
            throw new System.Exception("Joystick forward mapping failed");
        Vector3 right = ComputeJoystickVector(new Vector2(100f, 100f), new Vector2(300f, 100f));
        if (right.magnitude > 1.01f || right.x <= .95f)
            throw new System.Exception("Joystick clamp failed");
        if (!uiFont)
            throw new System.Exception("UI font (Pretendard / OS fallback) was not loaded");

        Phase previous = phase;
        int previousToggleFrame = pauseToggleFrame;
        try
        {
            foreach (Phase overlay in new[] { Phase.Upgrade, Phase.Defeat, Phase.DailyResult, Phase.Paused })
            {
                phase = overlay;
                if (CombatInputEnabled || ToggleCombatPause(Phase.Playing, 100))
                    throw new System.Exception($"Combat HUD input stayed active during {overlay}");
            }
            phase = Phase.Playing;
            pauseToggleFrame = -1;
            if (!ToggleCombatPause(Phase.Playing, 100) || phase != Phase.Paused ||
                ToggleCombatPause(Phase.Paused, 100) || phase != Phase.Paused ||
                !ToggleCombatPause(Phase.Paused, 101) || phase != Phase.Playing)
                throw new System.Exception("Pause accepted multiple input sources in one frame.");
        }
        finally
        {
            phase = previous;
            pauseToggleFrame = previousToggleFrame;
        }

        Rect fourth = UpgradeCardRect(4, 3, 1f);
        if (UpgradeCardsSettled(.48f, 4) || !UpgradeCardsSettled(.50f, 4) ||
            fourth.Overlaps(UpgradeBanishRect(fourth)) ||
            UpgradeCardRect(4, 2, 1f).Overlaps(fourth) ||
            PassiveHudBottom(158f, 7) != 234f)
            throw new System.Exception("Fourth offer, exclude button, or passive HUD geometry is incorrect.");

        int priorFps = targetFpsSetting;
        try
        {
            targetFpsSetting = 120;
            LoadAndApplyFrameRate();
            if (lastAppliedFps != 60 || BalanceOutcome(Phase.Playing, 599f, 600f).ExitCode != 1 ||
                BalanceOutcome(Phase.Playing, 600f, 600f).ExitCode != 0 ||
                BalanceOutcome(Phase.Defeat, 0f, 600f).ExitCode != 0)
                throw new System.Exception("Fixed test frame rate or balance exit code is incorrect.");
        }
        finally
        {
            targetFpsSetting = priorFps;
        }

        TestCollectionPointer();
        TestSaveCode();
    }
}
