using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// SNOMET Live Online Leaderboard (심층 무한 모드 & 오늘의 변칙 원정 TOP 20)
// Works identically across WebGL (same-origin https://www.snomet.kr) and Android APK / Desktop over HTTPS.
public sealed partial class CrystalSurvivor
{
    private const string LeaderboardBaseUrl = "https://www.snomet.kr/api/crystal-survivor";
    private const string NicknamePrefKey = "crystal-player-nickname";

    [Serializable]
    private sealed class LeaderboardEntryDto
    {
        public int rank;
        public string nickname;
        public string mode;
        public string difficulty;
        public int heroIndex;
        public string heroName;
        public int seconds;
        public int kills;
        public int level;
        public bool cleared;
        public int dailyDate;
        public string recordedAt;
    }

    [Serializable]
    private sealed class LeaderboardResponseDto
    {
        public bool ok;
        public bool duplicate;
        public int rank;
        public string message;
        public LeaderboardEntryDto[] entries;
    }

    [Serializable]
    private sealed class LeaderboardSubmitDto
    {
        public string runId;
        public string nickname;
        public string mode;
        public string difficulty;
        public int heroIndex;
        public int seconds;
        public int kills;
        public int level;
        public bool cleared;
        public int dailyDate;
    }

    private Phase leaderboardReturnPhase = Phase.Menu;
    private string leaderboardMode = "endless";
    private string leaderboardDiffFilter = "all";
    private string playerNickname;
    private string currentRunId = "";
    private bool runSubmittedToLeaderboard;
    private bool leaderboardCanSubmitCurrent;
    private bool leaderboardLoading;
    private string leaderboardStatusMessage = "";
    private bool leaderboardStatusSuccess = true;
    private Vector2 leaderboardScroll;
    private GUIStyle nicknameFieldStyle;
    private readonly List<LeaderboardEntryDto> leaderboardEntries = new();

    private static readonly (string Id, string Label)[] LeaderboardDiffTabs =
    {
        ("all", "전체"),
        ("hard", "어려움"),
        ("veryhard", "매우 어려움"),
        ("hell1", "지옥 1"),
        ("hell2", "지옥 2"),
        ("hell3", "지옥 3"),
        ("hell4", "지옥 4"),
        ("hell5", "지옥 5")
    };

    private string PlayerNickname
    {
        get
        {
            if (string.IsNullOrEmpty(playerNickname))
            {
                string saved = PlayerPrefs.GetString(NicknamePrefKey, "").Trim();
                if (string.IsNullOrEmpty(saved))
                {
                    saved = $"광부{UnityEngine.Random.Range(1000, 9999)}";
                    if (!ProgressFrozen)
                    {
                        PlayerPrefs.SetString(NicknamePrefKey, saved);
                        PlayerPrefs.Save();
                    }
                }
                playerNickname = saved;
            }
            return playerNickname;
        }
    }

    private void ResetLeaderboardRunId()
    {
        currentRunId = $"cs-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{UnityEngine.Random.Range(100000, 999999)}";
        runSubmittedToLeaderboard = false;
    }

    private void OpenLeaderboard(Phase returnPhase, bool prepareSubmit = false, bool forceDaily = false)
    {
        leaderboardReturnPhase = returnPhase;
        leaderboardMode = forceDaily ? "daily" : "endless";
        leaderboardDiffFilter = "all";
        leaderboardCanSubmitCurrent = prepareSubmit && Mathf.FloorToInt(elapsed) >= 5;
        leaderboardScroll = Vector2.zero;
        leaderboardStatusMessage = "";
        _ = PlayerNickname;
        phase = Phase.Leaderboard;
        if (!smokeTesting && !balanceTesting && !capturingUi)
            StartCoroutine(FetchLeaderboardCoroutine());
        else if (capturingUi)
            PopulateSampleLeaderboardForCapture();
    }

    private void PopulateSampleLeaderboardForCapture()
    {
        leaderboardEntries.Clear();
        leaderboardEntries.Add(new LeaderboardEntryDto { rank = 1, nickname = "심연개척자", difficulty = "hell3", heroIndex = 1, heroName = "수정술사", seconds = 942, kills = 1840, level = 34, cleared = true });
        leaderboardEntries.Add(new LeaderboardEntryDto { rank = 2, nickname = "광산대장", difficulty = "hell2", heroIndex = 12, heroName = "수정 드워프", seconds = 905, kills = 1620, level = 31, cleared = true });
        leaderboardEntries.Add(new LeaderboardEntryDto { rank = 3, nickname = "모모탐험대", difficulty = "veryhard", heroIndex = 13, heroName = "모모", seconds = 901, kills = 1490, level = 29, cleared = true });
        leaderboardEntries.Add(new LeaderboardEntryDto { rank = 4, nickname = "번개장인", difficulty = "hard", heroIndex = 9, heroName = "드워프 기술자", seconds = 784, kills = 1120, level = 24, cleared = false });
        leaderboardStatusSuccess = true;
        leaderboardStatusMessage = "실시간 SNOMET 온라인 랭킹 서버 연결됨";
    }

    private IEnumerator FetchLeaderboardCoroutine()
    {
        if (leaderboardLoading) yield break;
        leaderboardLoading = true;
        leaderboardStatusMessage = "온라인 랭킹을 불러오는 중...";
        leaderboardStatusSuccess = true;

        int todayId = DailyDateId(DateTime.Today);
        string url = leaderboardMode == "daily"
            ? $"{LeaderboardBaseUrl}/ranking?mode=daily&dailyDate={todayId}"
            : $"{LeaderboardBaseUrl}/ranking?mode=endless&difficulty={UnityWebRequest.EscapeURL(leaderboardDiffFilter)}";

        using var req = UnityWebRequest.Get(url);
        req.timeout = 8;
        yield return req.SendWebRequest();
        leaderboardLoading = false;

        if (req.result != UnityWebRequest.Result.Success)
        {
            leaderboardStatusSuccess = false;
            leaderboardStatusMessage = "랭킹 서버에 연결하지 못했습니다. 네트워크 상태를 확인해 주세요.";
            yield break;
        }

        try
        {
            var resp = JsonUtility.FromJson<LeaderboardResponseDto>(req.downloadHandler.text);
            if (resp != null && resp.ok)
            {
                leaderboardEntries.Clear();
                if (resp.entries != null) leaderboardEntries.AddRange(resp.entries);
                leaderboardStatusSuccess = true;
                leaderboardStatusMessage = leaderboardEntries.Count == 0
                    ? "아직 등록된 기록이 없습니다. 첫 1위의 주인공이 되어 보세요!"
                    : $"상위 {leaderboardEntries.Count}명의 탐사 기록을 불러왔습니다.";
            }
            else
            {
                leaderboardStatusSuccess = false;
                leaderboardStatusMessage = !string.IsNullOrEmpty(resp?.message) ? resp.message : "랭킹 응답을 읽지 못했습니다.";
            }
        }
        catch
        {
            leaderboardStatusSuccess = false;
            leaderboardStatusMessage = "랭킹 데이터 파싱 중 오류가 발생했습니다.";
        }
    }

    private IEnumerator SubmitLeaderboardCoroutine()
    {
        if (leaderboardLoading) yield break;
        string cleanNick = SanitizeNickname(playerNickname);
        if (cleanNick.Length < 2)
        {
            leaderboardStatusSuccess = false;
            leaderboardStatusMessage = "닉네임은 한글·영문·숫자 2~12자로 입력해 주세요.";
            yield break;
        }
        playerNickname = cleanNick;
        if (!ProgressFrozen)
        {
            PlayerPrefs.SetString(NicknamePrefKey, playerNickname);
            PlayerPrefs.Save();
        }

        bool isDailyRun = dailyRun.HasValue;
        var dto = new LeaderboardSubmitDto
        {
            runId = string.IsNullOrEmpty(currentRunId) ? $"cs-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-fallback" : currentRunId,
            nickname = playerNickname,
            mode = isDailyRun ? "daily" : "endless",
            difficulty = isDailyRun ? "hard" : DifficultyId,
            heroIndex = Mathf.Clamp(selection, 0, Roster.Length - 1),
            seconds = Mathf.Clamp(Mathf.FloorToInt(elapsed), 5, 86400),
            kills = Mathf.Clamp(kills, 0, 999999),
            level = Mathf.Clamp(level, 1, 9999),
            cleared = isDailyRun ? dailyCleared : survivalWon,
            dailyDate = isDailyRun ? DailyDateId(dailyRun.Value.Date) : 0
        };

        leaderboardMode = dto.mode;
        leaderboardDiffFilter = "all";
        leaderboardLoading = true;
        leaderboardStatusSuccess = true;
        leaderboardStatusMessage = "탐험 기록을 서버에 등록하는 중...";

        byte[] body = Encoding.UTF8.GetBytes(JsonUtility.ToJson(dto));
        using var req = new UnityWebRequest($"{LeaderboardBaseUrl}/ranking-submit", UnityWebRequest.kHttpVerbPOST);
        req.uploadHandler = new UploadHandlerRaw(body);
        req.downloadHandler = new DownloadHandlerBuffer();
        req.SetRequestHeader("Content-Type", "application/json");
        req.timeout = 8;
        yield return req.SendWebRequest();
        leaderboardLoading = false;

        if (req.result != UnityWebRequest.Result.Success)
        {
            // Try reading JSON error message even on 400/429
            LeaderboardResponseDto errResp = null;
            try { errResp = JsonUtility.FromJson<LeaderboardResponseDto>(req.downloadHandler?.text ?? ""); } catch { }
            leaderboardStatusSuccess = false;
            leaderboardStatusMessage = !string.IsNullOrEmpty(errResp?.message)
                ? errResp.message
                : "기록 등록에 실패했습니다. 잠시 후 다시 시도해 주세요.";
            yield break;
        }

        try
        {
            var resp = JsonUtility.FromJson<LeaderboardResponseDto>(req.downloadHandler.text);
            if (resp != null && resp.ok)
            {
                runSubmittedToLeaderboard = true;
                leaderboardEntries.Clear();
                if (resp.entries != null) leaderboardEntries.AddRange(resp.entries);
                leaderboardStatusSuccess = true;
                leaderboardStatusMessage = resp.rank > 0
                    ? $"기록 등록 완료! 현재 {resp.rank}위에 이름을 올렸습니다!"
                    : "기록 등록이 완료되었습니다!";
                PlaySfx(buySound, .55f, .05f);
                TriggerHaptic(28, 190);
            }
            else
            {
                leaderboardStatusSuccess = false;
                leaderboardStatusMessage = !string.IsNullOrEmpty(resp?.message) ? resp.message : "기록 등록 응답 오류";
            }
        }
        catch
        {
            leaderboardStatusSuccess = false;
            leaderboardStatusMessage = "응답 처리 중 오류가 발생했습니다.";
        }
    }

    private static string SanitizeNickname(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var sb = new StringBuilder(12);
        foreach (char c in raw.Trim())
        {
            if (char.IsLetterOrDigit(c) || c is '_' or '-' or '#')
            {
                sb.Append(c);
                if (sb.Length >= 12) break;
            }
        }
        return sb.ToString();
    }

    private static string LeaderboardDiffLabel(string diffId) => diffId switch
    {
        "easy" => "쉬움",
        "hard" => "어려움",
        "veryhard" => "매우 어려움",
        "hell1" => "지옥 1",
        "hell2" => "지옥 2",
        "hell3" => "지옥 3",
        "hell4" => "지옥 4",
        "hell5" => "지옥 5",
        _ => diffId ?? "어려움"
    };

    private static int LeaderboardDiffIndex(string diffId) => diffId switch
    {
        "easy" => 0,
        "hard" => 1,
        "veryhard" => 2,
        "hell1" => 3,
        "hell2" => 4,
        "hell3" => 5,
        "hell4" => 6,
        "hell5" => 7,
        _ => 1
    };

    private void DrawLeaderboardScreen()
    {
        Fill(guiScreenBounds, new(.016f, .025f, .046f, .92f));
        Rect panel = new(150, 36, 980, 648);
        Card(panel, new(.055f, .095f, .148f), 22f);

        Label(new(192, 54, 420, 40), "온라인 랭킹  TOP 20", 33, Text, true);
        Label(new(194, 94, 520, 22), "웹 플레이어와 모바일 앱 유저가 함께 경쟁하는 실시간 순위표입니다.", 13, Muted);

        // Mode Tabs (심층 무한 / 오늘의 변칙 원정 / 새로고침)
        bool isEndlessTab = leaderboardMode == "endless";
        if (Button(new(724, 58, 148, 38), "심층 무한 모드", isEndlessTab ? Mint : new(.14f, .20f, .29f), isEndlessTab ? Ink : Text, !leaderboardLoading))
        {
            leaderboardMode = "endless";
            leaderboardScroll = Vector2.zero;
            if (!capturingUi) StartCoroutine(FetchLeaderboardCoroutine());
        }
        if (Button(new(880, 58, 148, 38), "오늘의 원정", !isEndlessTab ? Gold : new(.14f, .20f, .29f), !isEndlessTab ? Ink : Text, !leaderboardLoading))
        {
            leaderboardMode = "daily";
            leaderboardScroll = Vector2.zero;
            if (!capturingUi) StartCoroutine(FetchLeaderboardCoroutine());
        }
        if (Button(new(1036, 58, 54, 38), "↻", new(.16f, .24f, .35f), Mint, !leaderboardLoading))
        {
            if (!capturingUi) StartCoroutine(FetchLeaderboardCoroutine());
        }

        // Nickname & Optional Run Submit Bar
        Rect subBar = new(190, 124, 900, 52);
        RoundFill(subBar, new(.085f, .135f, .21f), 14f);
        Label(new(208, 136, 82, 28), "내 닉네임", 14, Mint, true);

        if (nicknameFieldStyle == null)
        {
            nicknameFieldStyle = new GUIStyle(GUI.skin.textField)
            {
                font = uiFont,
                fontSize = 15,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 10, 4, 4)
            };
            nicknameFieldStyle.normal.textColor = Text;
            nicknameFieldStyle.focused.textColor = Gold;
            nicknameFieldStyle.hover.textColor = Text;
            nicknameFieldStyle.normal.background = Texture2D.blackTexture;
            nicknameFieldStyle.focused.background = Texture2D.blackTexture;
            nicknameFieldStyle.hover.background = Texture2D.blackTexture;
        }
        Rect nickBg = new(290, 132, 184, 36);
        RoundFill(nickBg, new(.03f, .05f, .09f), 8f);
        playerNickname = GUI.TextField(new(nickBg.x + 2, nickBg.y + 2, nickBg.width - 4, nickBg.height - 4), PlayerNickname, 12, nicknameFieldStyle);

        if (leaderboardCanSubmitCurrent && !runSubmittedToLeaderboard)
        {
            string runSummary = dailyRun.HasValue
                ? $"오늘의 원정 · {Clock(elapsed)} · {kills}처치"
                : $"{DifficultyName} · {Clock(elapsed)} · {kills}처치";
            Label(new(488, 136, 360, 28), $"이번 기록: {runSummary}", 13, Gold, true);
            if (Button(new(866, 131, 210, 38), "이번 기록 등록하기", Gold, Ink, !leaderboardLoading))
                StartCoroutine(SubmitLeaderboardCoroutine());
        }
        else if (runSubmittedToLeaderboard)
        {
            Label(new(492, 136, 580, 28), "이번 탐험 기록이 온라인 랭킹에 등록되었습니다!", 13, Mint, true);
        }
        else
        {
            Label(new(492, 136, 580, 28), "심층 무한 모드 또는 오늘의 변칙 원정 종료 화면에서 기록을 등록할 수 있습니다.", 12, Muted);
        }

        // Difficulty Filter Row (Endless mode) or Daily Date Banner
        float tableTop = 224f;
        if (isEndlessTab)
        {
            for (int i = 0; i < LeaderboardDiffTabs.Length; i++)
            {
                bool active = leaderboardDiffFilter == LeaderboardDiffTabs[i].Id;
                Rect tab = new(190 + i * 113, 184, 106, 30);
                if (Button(tab, LeaderboardDiffTabs[i].Label, active ? Mint : new(.12f, .17f, .26f), active ? Ink : Muted, !leaderboardLoading) && !active)
                {
                    leaderboardDiffFilter = LeaderboardDiffTabs[i].Id;
                    leaderboardScroll = Vector2.zero;
                    if (!capturingUi) StartCoroutine(FetchLeaderboardCoroutine());
                }
            }
        }
        else
        {
            DailyChallenge today = GetDailyChallenge(DateTime.Today);
            Rect dBanner = new(190, 184, 900, 30);
            RoundFill(dBanner, new(.11f, .17f, .26f), 10f);
            Label(dBanner, $"오늘의 변칙 원정 ({DateTime.Today:yyyy-MM-dd})  ·  {today.Map}  ·  {Roster[today.Hero].Name}  ·  {DailyRuleText[(int)today.Rule]}",
                13, Gold, true, TextAnchor.MiddleCenter);
        }

        // Table Header
        Rect header = new(190, tableTop, 900, 30);
        RoundFill(header, new(.09f, .14f, .22f), 8f);
        Label(new(204, tableTop, 64, 30), "순위", 13, Muted, true);
        Label(new(280, tableTop, 180, 30), "닉네임", 13, Muted, true);
        Label(new(470, tableTop, 190, 30), "탐사대원", 13, Muted, true);
        Label(new(670, tableTop, 118, 30), isEndlessTab ? "난이도" : "달성 여부", 13, Muted, true, TextAnchor.MiddleCenter);
        Label(new(802, tableTop, 100, 30), "생존 시간", 13, Muted, true, TextAnchor.MiddleRight);
        Label(new(912, tableTop, 90, 30), "처치 수", 13, Muted, true, TextAnchor.MiddleRight);
        Label(new(1008, tableTop, 66, 30), "레벨", 13, Muted, true, TextAnchor.MiddleRight);

        // Entries List (Scrollable)
        Rect listViewport = new(190, tableTop + 36, 900, 344);
        float rowH = 38f;
        float contentH = Mathf.Max(listViewport.height, leaderboardEntries.Count * rowH);
        leaderboardScroll = GUI.BeginScrollView(listViewport, leaderboardScroll, new Rect(0, 0, 882, contentH));
        for (int i = 0; i < leaderboardEntries.Count; i++)
        {
            LeaderboardEntryDto e = leaderboardEntries[i];
            float ry = i * rowH;
            bool isMe = string.Equals(e.nickname, playerNickname, StringComparison.OrdinalIgnoreCase);
            RoundFill(new Rect(0, ry + 2, 882, 34), isMe ? new Color(.14f, .25f, .31f, .92f) : i % 2 == 0 ? new Color(.08f, .12f, .19f, .82f) : new Color(.065f, .10f, .165f, .82f), 8f);

            Color rankCol = e.rank == 1 ? Gold : e.rank == 2 ? new Color(.82f, .88f, .96f) : e.rank == 3 ? new Color(.92f, .62f, .42f) : Muted;
            Label(new Rect(14, ry + 2, 60, 34), e.rank <= 3 ? $"★ {e.rank}위" : $"{e.rank}위", 14, rankCol, true);
            Label(new Rect(90, ry + 2, 180, 34), e.nickname ?? "-", 14, isMe ? Mint : Text, isMe);

            int hIdx = Mathf.Clamp(e.heroIndex, 0, Roster.Length - 1);
            DrawIcon($"portrait_{hIdx}", new Rect(280, ry + 5, 28, 28), 1f);
            Label(new Rect(314, ry + 2, 150, 34), !string.IsNullOrEmpty(e.heroName) ? e.heroName : Roster[hIdx].Name, 13, Text);

            if (isEndlessTab)
            {
                int dIdx = LeaderboardDiffIndex(e.difficulty);
                Rect dPill = new(480, ry + 8, 114, 22);
                RoundFill(dPill, Fade(DifficultyColor(dIdx), .25f), 11f);
                Label(dPill, LeaderboardDiffLabel(e.difficulty), 12, DifficultyColor(dIdx), true, TextAnchor.MiddleCenter);
            }
            else
            {
                Rect cPill = new(480, ry + 8, 114, 22);
                RoundFill(cPill, e.cleared ? new Color(.12f, .28f, .24f) : new Color(.22f, .14f, .16f), 11f);
                Label(cPill, e.cleared ? "달성 완료" : "도전 중", 12, e.cleared ? Mint : Coral, true, TextAnchor.MiddleCenter);
            }

            Label(new Rect(612, ry + 2, 100, 34), Clock(e.seconds), 14, e.cleared ? Mint : Text, true, TextAnchor.MiddleRight);
            Label(new Rect(722, ry + 2, 90, 34), $"{e.kills:N0}", 14, Gold, false, TextAnchor.MiddleRight);
            Label(new Rect(818, ry + 2, 54, 34), $"Lv.{e.level}", 13, Muted, false, TextAnchor.MiddleRight);
        }
        GUI.EndScrollView();

        if (!string.IsNullOrEmpty(leaderboardStatusMessage))
            Label(new(392, 620, 696, 36), leaderboardStatusMessage, 13, leaderboardStatusSuccess ? Mint : Coral, true, TextAnchor.MiddleRight);

        if (Button(new(190, 616, 184, 44), "돌아가기", Mint, Ink))
            phase = leaderboardReturnPhase;
    }
}
