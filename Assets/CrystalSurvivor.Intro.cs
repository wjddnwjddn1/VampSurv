using System;
using System.IO;
using UnityEngine;
using UnityEngine.Video;

// Opening film "광산의 심장" (Heart of the Mine). It plays once at launch, before the title
// menu, and any key, click, tap or gamepad button skips it. The file lives in
// StreamingAssets so Unity does not transcode it and every platform streams it by URL.
public sealed partial class CrystalSurvivor
{
    private const string IntroVideoFile = "Intro/heart_of_the_mine.mp4";
    private const float IntroSkipGrace = .35f;      // ignore the click that launched the game
    private const float IntroStallLimit = 4f;       // give up if the video never starts or freezes
    private const float IntroFade = .45f;

    private VideoPlayer introPlayer;
    private RenderTexture introTexture;
    private bool introActive;
    private bool introEnding;
    private float introStartedAt;
    private float introEndStartedAt;
    private float introLastProgressAt;
    private double introLastTime = -1;
    private bool introTesting;
    private bool introTestSawFrames;

    private static bool HasLaunchFlag(string flag) => Array.IndexOf(Environment.GetCommandLineArgs(), flag) >= 0;

    // Called from Awake after the menu is built. Tests and capture tools skip the film.
    private void BeginIntro()
    {
        introTesting = HasLaunchFlag("--crystal-intro-test");
        bool toolRun = Array.Exists(Environment.GetCommandLineArgs(),
            a => a.StartsWith("--crystal-", StringComparison.Ordinal) && a != "--crystal-intro-test");
        if (!introTesting && (toolRun || Application.isBatchMode)) return;

        introPlayer = gameObject.AddComponent<VideoPlayer>();
        introPlayer.playOnAwake = false;
        introPlayer.isLooping = false;
        introPlayer.skipOnDrop = true;
        introPlayer.waitForFirstFrame = true;
        introPlayer.source = VideoSource.Url;
        introPlayer.url = IntroUrl();
        introTexture = Owned(new RenderTexture(1920, 1080, 0, RenderTextureFormat.ARGB32) { name = "Intro film" });
        introPlayer.renderMode = VideoRenderMode.RenderTexture;
        introPlayer.targetTexture = introTexture;
        introPlayer.audioOutputMode = audioEnabled ? VideoAudioOutputMode.Direct : VideoAudioOutputMode.None;
        if (audioEnabled) introPlayer.SetDirectAudioVolume(0, Mathf.Clamp01(MasterVolume));
        introPlayer.loopPointReached += _ => EndIntro();
        introPlayer.errorReceived += (_, message) =>
        {
            Debug.LogWarning("Intro film could not play: " + message);
            EndIntro(true);
        };
        introPlayer.prepareCompleted += p => p.Play();
        introPlayer.Prepare();

        introActive = true;
        introEnding = false;
        introStartedAt = introLastProgressAt = Time.unscaledTime;
        if (introTesting) StartCoroutine(IntroTest());
    }

    private static string IntroUrl()
    {
        string path = Path.Combine(Application.streamingAssetsPath, IntroVideoFile).Replace('\\', '/');
        // Android and WebGL already give a URL (jar:file:// or http); desktop gives a plain path.
        return path.Contains("://") ? path : "file://" + path;
    }

    private static bool IntroSkipPressed()
    {
        if (Input.anyKeyDown) return true;   // keyboard, mouse buttons and gamepad buttons
        for (int i = 0; i < Input.touchCount; i++)
            if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
        return false;
    }

    // Returns true while the film owns the frame, so the menu does not react to the skip key.
    private bool UpdateIntro()
    {
        if (!introActive) return false;
        Time.timeScale = 1f;
        if (introEnding)
        {
            if (Time.unscaledTime - introEndStartedAt >= IntroFade) FinishIntro();
            return true;
        }

        double now = introPlayer ? introPlayer.time : 0;
        if (introPlayer && introPlayer.isPlaying && now > introLastTime + .001)
        {
            introLastTime = now;
            introLastProgressAt = Time.unscaledTime;
            if (now > .2) introTestSawFrames = true;
        }
        else if (Time.unscaledTime - introLastProgressAt > IntroStallLimit)
        {
            Debug.LogWarning("Intro film stalled; going straight to the menu.");
            EndIntro(true);
            return true;
        }

        if (Time.unscaledTime - introStartedAt > IntroSkipGrace && IntroSkipPressed()) EndIntro();
        return true;
    }

    private void EndIntro(bool immediate = false)
    {
        if (!introActive || introEnding) return;
        introEnding = true;
        introEndStartedAt = immediate ? Time.unscaledTime - IntroFade : Time.unscaledTime;
    }

    private void FinishIntro()
    {
        introActive = false;
        introEnding = false;
        if (introPlayer)
        {
            introPlayer.Stop();
            Destroy(introPlayer);
            introPlayer = null;
        }
        if (introTexture)
        {
            introTexture.Release();
            Destroy(introTexture);
            introTexture = null;
        }
        // Do not let the key that skipped the film also press a menu button this frame.
        Input.ResetInputAxes();
    }

    // Draws the film letterboxed over everything. Returns true while it is on screen.
    private bool DrawIntro()
    {
        if (!introActive) return false;
        if (Event.current.type != EventType.Repaint && Event.current.type != EventType.Layout)
        {
            // Swallow clicks so the menu underneath never sees them.
            if (Event.current.isMouse || Event.current.isKey) Event.current.Use();
            return true;
        }
        Matrix4x4 menuMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.identity;
        var screen = new Rect(0, 0, Screen.width, Screen.height);
        Color old = GUI.color;
        GUI.color = Color.black;
        GUI.DrawTexture(screen, Texture2D.whiteTexture);

        float fade = introEnding ? 1f - Mathf.Clamp01((Time.unscaledTime - introEndStartedAt) / IntroFade) : 1f;
        bool hasFrame = introPlayer && introPlayer.isPrepared && introLastTime > 0;
        if (hasFrame)
        {
            GUI.color = new Color(1f, 1f, 1f, fade);
            GUI.DrawTexture(screen, introTexture, ScaleMode.ScaleToFit, false);
        }
        GUI.color = old;
        GUI.matrix = menuMatrix;

        // Skip hint in the bottom-right corner of the safe area, in the menu's virtual coordinates.
        float pulse = .62f + .18f * Mathf.Sin(Time.unscaledTime * 2.4f);
        float hintAlpha = Mathf.Clamp01((Time.unscaledTime - introStartedAt) / .6f) * fade;
        Rect bounds = guiSafeBounds.width > 0 ? guiSafeBounds : guiScreenBounds;
        var pill = new Rect(bounds.xMax - 300, bounds.yMax - 74, 272, 46);
        RoundFill(pill, new Color(0f, 0f, 0f, .45f * hintAlpha), 23f);
        string hint = Input.touchSupported && Application.isMobilePlatform ? "화면을 터치해 건너뛰기" : "아무 키나 눌러 건너뛰기";
        Label(pill, hint, 18, new Color(1f, 1f, 1f, pulse * hintAlpha), true, TextAnchor.MiddleCenter);
        if (!hasFrame && !introEnding)
            Label(new Rect(bounds.x, bounds.center.y - 20, bounds.width, 40), "광산의 심장", 26,
                new Color(1f, .86f, .55f, .55f * hintAlpha), true, TextAnchor.MiddleCenter);
        return true;
    }

    // --crystal-intro-test: confirms the film decodes and advances, then that a skip reaches the menu.
    private System.Collections.IEnumerator IntroTest()
    {
        float deadline = Time.unscaledTime + 15f;
        while (introActive && !introTestSawFrames && Time.unscaledTime < deadline) yield return null;
        bool played = introTestSawFrames;
        // Let a few seconds play, then keep a screenshot so a person can check the picture and skip hint.
        float shotAt = Time.unscaledTime + 3f;
        while (played && introActive && Time.unscaledTime < shotAt) yield return null;
        string shot = Path.Combine(Application.persistentDataPath, "intro-test.png");
        ScreenCapture.CaptureScreenshot(shot);
        yield return new WaitForEndOfFrame();
        yield return null;
        Debug.Log("Intro test screenshot: " + shot);
        double at = introPlayer ? introPlayer.time : 0;
        EndIntro();
        float wait = Time.unscaledTime + 2f;
        while (introActive && Time.unscaledTime < wait) yield return null;
        bool reachedMenu = !introActive && phase == Phase.Menu;
        if (played && reachedMenu)
        {
            Debug.Log($"CRYSTAL_INTRO_PASS film advanced to {at:0.00}s and skipping returned to the menu");
            Application.Quit(0);
        }
        else
        {
            Debug.LogError($"CRYSTAL_INTRO_FAIL played={played} reachedMenu={reachedMenu}");
            Application.Quit(1);
        }
    }
}
