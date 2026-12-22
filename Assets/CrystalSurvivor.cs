using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

public sealed partial class CrystalSurvivor : MonoBehaviour
{
    [SerializeField] private Shader propShader;
    [SerializeField] private GameObject[] heroes = new GameObject[6];
    [SerializeField] private GameObject[] enemyModels = new GameObject[3];
    [SerializeField] private GameObject[] miteVariants = Array.Empty<GameObject>();
    [SerializeField] private GameObject[] wispVariants = Array.Empty<GameObject>();
    [SerializeField] private ActionClips[] actionClips = new ActionClips[5];

    [Serializable] private sealed class ActionClips
    {
        public AnimationClip[] clips;
    }
    [SerializeField] private GameObject depositModel;
    [SerializeField] private GameObject lanternModel;
    [SerializeField] private GameObject chestModel;
    [SerializeField] private GameObject[] sceneryModels = Array.Empty<GameObject>();

    private const float ChunkSide = 24f;
    private const float FirstBossTime = 70f;
    private const int RescueShardGoal = 12;
    private const float RescueCallTime = 4f;
    private static readonly Vector3[] RescuePowerLocation = { new(6.5f, 0f, -7.5f) };
    private const string OriginalCampaignKey = "campaign-cleared-maps";
    private const string CampaignKey = "expanded-campaign-cleared-maps";
    private const string EquippedGearKey = "equipped-gear";
    private const string DeepGearKey = "deep-guardian-reward";
    private const float SealHoldTime = 45f;
    private const int WorkshopKillGoal = 14;
    private const int DeepBossGoal = 3;
    private const int RiftChapter = 4;
    private const int FloodgateChapter = 5;
    private const float RelayHoldTime = 2.5f;
    private static readonly Vector3[] RelayLocations = { new(-7.5f, 0f, 6.5f), new(8f, 0f, 8f) };
    private static readonly Vector3[] RiftLocations = { new(-8f, 0f, 7f), new(7f, 0f, 9f), new(8f, 0f, -6.5f) };
    private static readonly Vector3 CameraOffset = new(0f, 21f, -17.62f);
    private static readonly Color Ink = new(0.035f, 0.053f, 0.083f);
    private static readonly Color Mint = new(0.39f, 0.95f, 0.77f);
    private static readonly Color Text = new(0.96f, 0.98f, 1f);
    private static readonly Color Muted = new(0.69f, 0.77f, 0.86f);
    private static readonly Color Gold = new(1f, 0.74f, 0.3f);
    private static readonly Color Warning = new(1f, 0.39f, 0.32f);

    private enum Phase { Menu, Loadout, Skills, Briefing, Playing, Upgrade, Paused, Defeat, RescueComplete, Victory, Meta, Achievements, DailyResult, Collection, Settings, Leaderboard }
    private enum RescueStep { Signal, Guardian, Lift }
    private sealed class Chapter
    {
        public readonly string Map, Title, Opening, Reply, Ending, Closing;
        public readonly Color Floor;

        public Chapter(string map, string title, string opening, string reply, string ending, string closing, Color floor)
        {
            Map = map; Title = title; Opening = opening; Reply = reply; Ending = ending; Closing = closing; Floor = floor;
        }
    }

    private static readonly Chapter[] Chapters =
    {
        new("입구 갱도", "꺼진 승강기",
            "갱도가 무너져 야간 근무 중이던 광부 세 명이 갇혔습니다.",
            "수정 12개를 모아 비상 발전기를 켜고, 구조 승강기를 호출하세요.",
            "광부 세 사람이 모두 지상으로 돌아왔습니다.",
            "구조된 광부가 말합니다. «침수 갱도 아래에서 펌프가 멈췄어요.»", new(.17f, .21f, .27f)),
        new("침수 갱도", "멈춰 버린 펌프",
            "펌프가 멈춘 뒤 수위가 오르고, 아래층의 신호도 끊겼습니다.",
            "두 중계기 안에 잠시 머물러 차례로 전원을 복구하세요.",
            "물이 빠지고 아래층으로 내려가는 통로가 열렸습니다.",
            "펌프 기록에 반복해서 같은 신호가 찍혀 있습니다. 발신지는 수정 심장입니다.", new(.115f, .235f, .255f)),
        new("수정 심장", "임시 봉쇄",
            "광산 깊은 곳에서 울리는 수정이 골렘들을 계속 깨우고 있습니다.",
            "봉쇄 장치가 충전되는 45초를 버티고, 깨어난 골렘을 쓰러뜨리세요.",
            "수정 심장이 잠잠해졌고, 지상 관제소와의 교신도 돌아왔습니다.",
            "되살아난 무전에서 작업 기록이 들립니다. 폐기 공방의 채굴기가 아직 돌아갑니다.", new(.24f, .16f, .263f)),
        new("폐기 공방", "멈추지 않는 채굴기",
            "버려진 채굴기가 움직일 때마다 철로를 따라서 새로운 괴물이 몰려옵니다.",
            "공방의 적 14마리를 처치해 통제 구역을 확보하세요.",
            "채굴기의 전력선이 끊기고 마지막 방의 격벽이 열렸습니다.",
            "격벽 너머의 세 균열이 광산 전체에 수정 에너지를 보내고 있습니다.", new(.273f, .198f, .15f)),
        new("균열 제어실", "광산의 마지막 신호",
            "세 균열의 진동이 겹치고 있습니다. 하나씩 안정화하면 근원을 봉쇄할 수 있습니다.",
            "세 표시 안에서 잠시 버티고, 깨어나는 수호 골렘 두 마리를 차례로 쓰러뜨리세요.",
            "세 균열이 모두 닫혔습니다. 지상에선 이제 누구나 구조 무전을 들을 수 있습니다.",
            "관제소가 심층 탐사를 승인했습니다. 저수 터널에서 비상 배수 신호가 올라옵니다.", new(.145f, .255f, .185f)),
        new("저수 터널", "역류하는 수문",
            "균열이 닫힌 뒤에도 저수 터널의 두 수문이 고장 나 물이 역류하고 있습니다.",
            "붉은 구간을 피해 두 수문을 닫고, 터널을 지키는 골렘을 쓰러뜨리세요.",
            "두 수문이 닫히고 비상 배수로가 열렸습니다.",
            "마지막 점검을 마쳤습니다. 관제소가 터널을 안전 구역으로 전환했습니다.", new(.14f, .24f, .32f))
    };
    private static readonly int[][] ThemeProps =
    {
        new[] { 0, 1, 2, 3, 4, 5, 7, 14, 15, 20, 21, 29, 31, 32, 34 },
        new[] { 6, 8, 12, 17, 18, 22, 26, 27, 30, 33 },
        new[] { 10, 11, 12, 13, 17, 18, 23, 24, 25, 30, 33 },
        new[] { 1, 4, 5, 6, 7, 14, 15, 21, 22, 29, 31, 32, 34 },
        new[] { 8, 11, 12, 13, 18, 22, 23, 24, 25, 27, 30, 32, 33 },
        new[] { 6, 8, 20, 23, 26, 27, 30, 31, 33 },
        new[] { 8, 10, 11, 12, 13, 23, 24, 25, 29, 30, 33, 34 }
    };
    private static readonly (string Name, string Bonus, string Requirement)[] Gear =
    {
        ("기본 장비", "추가 효과 없음", "기본 제공"),
        ("구조대 보호대", "최대 체력 +24", "1맵 클리어"),
        ("회수용 자석", "수정 흡수 범위 +1.5m", "2맵 클리어"),
        ("진동 완충화", "이동 속도 +12%", "3맵 클리어"),
        ("공방 점화 코일", "공격 빈도 +18%", "4맵 클리어"),
        ("균열 조율기", "공격력 +20%", "5맵 클리어"),
        ("심층 탐사 훈장", "최대 체력 +12 · 공격 빈도 +10%", "무한 모드 한 판에서 골렘 3마리 처치")
    };
    private enum Attack { Bolt, Fan, Pulse, Chain, Burst, Pierce, Mine, Resonance, Whip, Orbit }
    private const int DwarfModel = 9;
    private const int MomoModel = 10;
    private sealed class Hero
    {
        public readonly string Name, Power, Description;
        public readonly Color Color;
        public readonly float Health, Speed, Interval;
        public readonly Attack Attack;
        public readonly int SourceModel, MapsRequired;
        public readonly bool NeedsDeepMedal;
        public Hero(string name, string power, string description, Color color, float health, float speed, float interval,
            Attack attack, int sourceModel, int mapsRequired = 0, bool needsDeepMedal = false)
        {
            Name = name; Power = power; Description = description; Color = color;
            Health = health; Speed = speed; Interval = interval; Attack = attack;
            SourceModel = sourceModel; MapsRequired = mapsRequired; NeedsDeepMedal = needsDeepMedal;
        }
    }
    private static readonly Hero[] Roster =
    {
        new("정찰 광부", "수정 탄환", "가장 가까운 적에게 빠르게 발사", new Color(1f, .68f, .22f), 100, 5.5f, .41f, Attack.Bolt, 0),
        new("수정술사", "부채꼴 파편", "수정 세 발을 넓게 흩뿌림", new Color(.76f, .57f, 1f), 84, 5.1f, .69f, Attack.Fan, 1),
        new("동굴 수호자", "충격파", "가까이 다가온 적 모두를 타격", new Color(.43f, .9f, .61f), 142, 4.7f, .87f, Attack.Pulse, 2),
        new("전류 기술자", "연쇄 번개", "최대 세 마리에게 전류 전달", new Color(.36f, .77f, 1f), 91, 5.5f, .72f, Attack.Chain, 3),
        new("화로 대장장이", "화염 폭발", "탄환이 닿은 곳에서 범위 폭발", new Color(1f, .45f, .35f), 112, 5.35f, .75f, Attack.Burst, 4),
        new("수정 사수", "관통 사격", "일직선에 있는 적을 최대 네 마리까지 타격", new Color(.40f, .93f, 1f), 94, 5.6f, .79f, Attack.Pierce, 0, 2),
        new("공방 공병", "설치 지뢰", "적이 밟으면 주변까지 폭발", new Color(.98f, .82f, .30f), 126, 5.05f, 1.12f, Attack.Mine, 4, 4),
        new("균열 감시자", "공명 파동", "표적 주변의 적에게 피해를 주고 둔화", new Color(.85f, .62f, 1f), 118, 5.25f, .94f, Attack.Resonance, 2, 0, true),
        new("꼬마 광부", "충격파", "곡괭이를 휘둘러 가까운 적 모두를 타격", new Color(1f, .78f, .36f), 124, 5.2f, .84f, Attack.Pulse, 5),
        new("드워프 기술자", "연쇄 번개", "수정 배낭의 전류를 최대 세 마리에게 전달", new Color(.55f, .85f, 1f), 132, 4.9f, .76f, Attack.Chain, 6),
        new("동굴 사냥꾼", "수정 채찍", "앞쪽의 적을 넓게 휩쓸어 밀어냄", new Color(1f, .55f, .62f), 118, 5.35f, .95f, Attack.Whip, 7),
        new("수정 드루이드", "궤도 수정", "주위를 도는 수정이 닿는 적을 계속 타격", new Color(.50f, 1f, .70f), 104, 5.2f, 4.4f, Attack.Orbit, 8),
        new("수정 드워프", "충격파", "가까이 다가온 적 모두를 타격", new Color(.34f, .80f, .94f), 142, 4.7f, .87f, Attack.Pulse, DwarfModel),
        // Original bunny mascot made with Tripo3D (not based on any existing character design).
        new("모모", "통통 폭죽", "깡총 뛰어 던진 수정이 닿은 곳에서 터짐", new Color(.72f, .62f, 1f), 108, 5.7f, .74f, Attack.Burst, MomoModel)
    };

    private sealed class Enemy
    {
        public Transform Root, Visual;
        public int Kind;
        public float Health, MaxHealth, Speed, Size, AttackCooldown, Step, Windup, SlamCooldown, SlowTime;
        public Animation Motion;
        public Transform WarningRing;
        public Vector3 SlamTarget, DashDirection;
        public float DashRemaining;
        public Vector3 Knock;
        public float Flash, FlashReadyAt;
        public int StatusTint;
        public bool Elite, Shooter, Enraged, Treasure;
        public float TreasureLeft;
        public bool InWater;
        public float ShotCooldown, VolleyWindup, TraitTimer;
        public EliteTrait Trait;
        public float BurnTime, BurnDps, BurnClock, ShockTime, BleedTime, ReactionCooldown;
        public int BleedStacks, BossVariant;
        public string VariantName, BossTitle;
        public Transform ShooterOrb, FrostRig, BurnRig;
        public float FrostAnim;
        public Renderer[] Renderers;
        public Material[][] Materials;
    }
    private sealed class Pickup
    {
        public Transform Root, Crystal;
        public int Value;
        public float Age, Spin;
        public bool Pulling;
        public Vector3 Launch;
        public PickupKind Kind;
    }
    private sealed class Projectile { public Transform Root; public Vector3 Direction; public float Life, Hit, Radius; public bool Explosive, Evolved; public Color Color; public string Source; public ShotStyle Style; public SkillTag Tags; public int RicochetsLeft; public Enemy IgnoreEnemy; }
    private sealed class Mine { public Transform Root, Light; public float Age, Damage, Radius; public Color Color; public string Source; public SkillTag Tags; }
    private sealed class Effect { public Transform Root; public Vector3 Drift; public float Life, MaxLife, Radius; public bool Ring; public string Pool; }
    private readonly List<Enemy> enemies = new();
    private readonly List<Pickup> pickups = new();
    private readonly List<Projectile> shots = new();
    private readonly List<Mine> mines = new();
    private readonly List<Effect> effects = new();
    private readonly Dictionary<Color, Material> materials = new();
    private readonly Dictionary<Vector2Int, Transform> terrain = new();
    private readonly List<Vector2Int> retiredChunks = new();
    private Vector2Int terrainCenter;
    private int terrainRadius;
    private Material[] floorMaterials;

    private Phase phase;
    private int selection, experience, level, kills, nextExperience;
    private int lockedHeroPreview = -1;
    private int MenuHeroIndex => lockedHeroPreview >= 0 ? lockedHeroPreview : selection;
    private bool CanDeployMenuHero => IsHeroAvailable(MenuHeroIndex);
    private float hp, maxHp, elapsed, weaponTimer, spawnTimer, hitFlash, damageMultiplier, attackSpeed, collectionRange, stepClock;
    private float nextBossTime;
    private int bossesDefeated;
    private bool endlessMode, smokeTesting, legacyEndless, deepGearUnlocked;
    private int chapter, clearedChapters, equippedGear, terrainTheme = -1;
    private RescueStep rescueStep;
    private int rescuedShards;
    private Transform rescueLift, relay;
    private int relaysRestored;
    private float relayProgress;
    private float liftProgress;
    private Transform relayCore;
    private int recentExperience;
    private float experienceDisplayUntil;
    private Mesh experienceCrystalMesh;
    private float movementMultiplier;
    private Transform actor, actorVisual, world;
    private Animation actorMotion;
    private float poseLock;
    private Camera view;
    private AudioSource audioSource;
    private AudioClip collectSound, upgradeSound, hitSound, bossSound;
    private Font uiFont;
    private bool audioEnabled = true;
    private Color Accent => Roster[selection].Color;
    private bool EndlessUnlocked => legacyEndless || clearedChapters > RiftChapter;
    private Chapter CurrentChapter => Chapters[chapter];
    private Vector3[] SignalLocations => chapter switch
    {
        0 => RescuePowerLocation, 1 => RelayLocations, FloodgateChapter => FloodgateLocations, _ => RiftLocations
    };
    private float SignalHoldTime => chapter == 0 || chapter == FloodgateChapter ? 3.5f : RelayHoldTime;
    private int GuardianGoal => chapter == RiftChapter ? 2 : 1;

    private void Awake()
    {
        string[] args = Environment.GetCommandLineArgs();
        smokeTesting = Array.IndexOf(args, "--crystal-smoke-test") >= 0;
        bool uiCaptureRequested = Array.IndexOf(args, "--crystal-ui-capture") >= 0;
        bool skillCaptureRequested = Array.IndexOf(args, "--crystal-skill-capture") >= 0;
        bool runTestRequested = !smokeTesting && !uiCaptureRequested && !skillCaptureRequested;
        stressTesting = runTestRequested && Array.IndexOf(args, "--crystal-stress-test") >= 0;
        balanceTesting = runTestRequested && !stressTesting && Array.IndexOf(args, "--crystal-balance-test") >= 0;
        if (smokeTesting || balanceTesting) PlayerPrefs.Store = new MemorySaveStore();
        LoadAndApplyFrameRate(true);
        LoadSavedCampaign();
        Random.InitState(smokeTesting ? 62167 : Environment.TickCount);
        LoadSkills();
        // Tests always run on the original (Hard) tuning, whatever the player saved.
        if (smokeTesting || balanceTesting) gameDifficulty = Difficulty.Hard;
        else LoadDifficulty();
        InitMobilePlatform();
        world = new GameObject("Crystal Cavern").transform;
        MakeArena();
        uiFont = LoadInstalledUiFont(22);
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.playOnAwake = false;
        collectSfxSource = gameObject.AddComponent<AudioSource>();
        collectSfxSource.playOnAwake = false;
        killSound = Tone("Kill", 300, 140, .09f);
        experienceCrystalMesh = CreateExperienceCrystal();
        LoadEffectSheets();
        CreateParticleSystems();
        CreateFxKit();
        CreateEffectSounds();
        CreateMoreSounds();
        CreateLayeredCombatAudio();
        CreateMusic();
        AudioListener.volume = MasterVolume;
        MakeWorkshopAudio();
        ShowMenu();
        if (smokeTesting) StartCoroutine(SmokeTest());
        else if (uiCaptureRequested) StartCoroutine(CaptureUi());
        else if (skillCaptureRequested) StartCoroutine(CaptureSkill());
        else if (stressTesting) StartCoroutine(StressTest());
        else if (balanceTesting) StartCoroutine(BalanceTest());
        else if (Array.IndexOf(Environment.GetCommandLineArgs(), "--crystal-model-capture") >= 0) StartCoroutine(CaptureModels());
        else if (Array.IndexOf(Environment.GetCommandLineArgs(), "--crystal-carbon-capture") >= 0) StartCoroutine(CaptureCarbon());
        else if (Array.IndexOf(Environment.GetCommandLineArgs(), "--crystal-cartoon-capture") >= 0) StartCoroutine(CaptureCartoon());
        else if (Array.Exists(Environment.GetCommandLineArgs(), a => a.StartsWith("--crystal-portrait-bake", StringComparison.Ordinal)))
            StartCoroutine(BakeHeroPortraitsCoroutine());
    }

    private static AudioClip Tone(string label, float low, float high, float seconds)
    {
        const int sampleRate = 22050;
        int samples = Mathf.RoundToInt(sampleRate * seconds);
        var data = new float[samples];
        float angle = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / (float)samples;
            angle += Mathf.Lerp(low, high, t) * Mathf.PI * 2 / sampleRate;
            data[i] = Mathf.Sin(angle) * Mathf.Min(1f, t * 25f) * (1f - t) * (1f - t) * .45f;
        }
        var clip = Owned(AudioClip.Create(label, samples, 1, sampleRate, false));
        clip.SetData(data, 0);
        return clip;
    }

    private void Sound(AudioClip clip)
    {
        if (audioEnabled) audioSource.PlayOneShot(clip);
    }

    private void MakeArena()
    {
        var cameraObject = new GameObject("Cavern camera");
        view = cameraObject.AddComponent<Camera>();
        view.allowHDR = true;
        cameraObject.AddComponent<CrystalBloom>();
        cameraObject.AddComponent<AudioListener>();
        view.transform.SetPositionAndRotation(CameraOffset, Quaternion.Euler(50f, 0f, 0f));
        view.orthographic = true;
        view.clearFlags = CameraClearFlags.SolidColor;
        view.backgroundColor = Ink;
        view.farClipPlane = 95;
        RenderSettings.ambientLight = new Color(.49f, .59f, .73f);

        var light = new GameObject("Mine lights").AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = new Color(.84f, .9f, 1f);
        light.intensity = 1.3f;
        light.shadows = LightShadows.Soft;
        light.shadowStrength = .52f;
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowDistance = 52f;
        light.transform.rotation = Quaternion.Euler(53, -35, 0);
        var rim = new GameObject("Warm bounce").AddComponent<Light>();
        rim.type = LightType.Directional;
        rim.color = new Color(1f, .62f, .38f);
        rim.intensity = .53f;
        rim.transform.rotation = Quaternion.Euler(44, 140, 0);

        view.orthographicSize = 9.9f;
        SetTerrainTheme(chapter);
    }

    private void SetTerrainTheme(int theme)
    {
        if (terrainTheme == theme) return;
        terrainTheme = theme;
        Color floor = theme < Chapters.Length ? Chapters[theme].Floor : new Color(.14f, .20f, .29f);
        floorMaterials = new[] { Paint(floor * .77f), Paint(floor * .86f), Paint(floor * .94f), Paint(floor), Paint(floor * 1.07f), Paint(floor * 1.14f) };
        foreach (Transform chunk in terrain.Values) RetireMineChunk(chunk);
        terrain.Clear();
        terrainRadius = 0;
        RefreshTerrain(Vector3.zero);
    }

    private Vector2Int ChunkAt(Vector3 position)
    {
        return new Vector2Int(Mathf.FloorToInt(position.x / ChunkSide + .5f),
            Mathf.FloorToInt(position.z / ChunkSide + .5f));
    }

    private void RefreshTerrain(Vector3 position)
    {
        Vector2Int center = ChunkAt(position);
        int radius = Mathf.Max(1, Mathf.CeilToInt(view.orthographicSize * view.aspect / ChunkSide));
        if (center == terrainCenter && radius == terrainRadius) return;
        terrainCenter = center;
        terrainRadius = radius;

        foreach (var pair in terrain)
            if (Mathf.Abs(pair.Key.x - center.x) > radius || Mathf.Abs(pair.Key.y - center.y) > radius)
                retiredChunks.Add(pair.Key);
        foreach (Vector2Int key in retiredChunks)
        {
            RetireMineChunk(terrain[key]);
            terrain.Remove(key);
        }
        retiredChunks.Clear();

        for (int z = center.y - radius; z <= center.y + radius; z++)
        for (int x = center.x - radius; x <= center.x + radius; x++)
        {
            Vector2Int key = new(x, z);
            if (!terrain.ContainsKey(key)) terrain.Add(key, CreateChunk(key));
        }
    }

    private Transform CreateChunk(Vector2Int key)
    {
        var chunk = new GameObject($"Mine section {key.x}, {key.y}").transform;
        chunk.SetParent(world, false);
        chunk.position = new Vector3(key.x * ChunkSide, 0, key.y * ChunkSide);
        BuildMineTerrain(chunk, key);
        return chunk;
    }

    private void FollowPlayer(float dt)
    {
        Vector3 target = actor.position + CameraOffset + LookAhead(dt);
        cameraBase = Vector3.Lerp(cameraBase, target, 1f - Mathf.Exp(-10 * dt));
        view.transform.position = cameraBase + (balanceTesting ? Vector3.zero : ShakeOffset(dt));
        RefreshTerrain(cameraBase - CameraOffset);
    }

    private Material Paint(Color color)
    {
        if (materials.TryGetValue(color, out Material cached)) return cached;
        var material = Owned(new Material(propShader ? propShader : Shader.Find("Standard")) { color = color });
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", .21f);
        materials.Add(color, material);
        return material;
    }

    private Transform Shape(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Color color, Transform parent)
    {
        var obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = pos;
        obj.transform.localScale = scale;
        obj.GetComponent<Renderer>().sharedMaterial = Paint(color);
        if (obj.TryGetComponent<Collider>(out var collider)) Destroy(collider);
        return obj.transform;
    }

    private Transform Rock(Vector3 pos, float size, Transform parent, Color color)
    {
        var rock = Shape("Facet", PrimitiveType.Cube, pos + Vector3.up * size * .27f,
            new(size * .72f, size * .68f, size * .64f), color, parent);
        rock.localRotation = Quaternion.Euler(25, Random.Range(0, 180), 31);
        return rock;
    }

    private Transform SpawnModel(GameObject prefab, Vector3 position, float height, Transform parent, Color fallback, bool human)
    {
        Transform root = new GameObject(prefab ? prefab.name : human ? "Miner" : "Crystal").transform;
        root.SetParent(parent, false);
        root.localPosition = position;
        if (!prefab)
        {
            if (human)
            {
                Shape("Suit", PrimitiveType.Cube, new(0, height * .38f, 0), new(height * .47f, height * .45f, height * .34f), fallback, root);
                Shape("Helmet", PrimitiveType.Sphere, new(0, height * .73f, 0), Vector3.one * height * .56f, fallback, root);
                Shape("Visor", PrimitiveType.Cube, new(0, height * .72f, height * .22f), new(height * .35f, height * .15f, height * .12f), Ink, root);
            }
            else Rock(Vector3.zero, height, root, fallback);
            return root;
        }

        GameObject model = Instantiate(prefab, root);
        ApplyToon(model.transform);
        float carbonYaw = CarbonYaw(prefab.name);
        if (carbonYaw != 0f) model.transform.localRotation = Quaternion.Euler(0f, carbonYaw, 0f) * model.transform.localRotation;
        AliasCarbonClips(model.GetComponentInChildren<Animation>(true));
        var renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0) return root;
        height *= ModelHeightScale(prefab.name);
        bool meshBounds = UsesMeshBounds(prefab.name);
        Bounds bounds = ModelBounds(renderers[0], meshBounds);
        foreach (var renderer in renderers) bounds.Encapsulate(ModelBounds(renderer, meshBounds));
        float scale = height / Mathf.Max(.01f, bounds.size.y);
        Vector3 offset = bounds.center - root.position;
        model.transform.localScale *= scale;
        model.transform.localPosition -= new Vector3(offset.x, bounds.min.y - root.position.y, offset.z) * scale;
        return root;
    }

    private Transform SpawnHero(Vector3 position, float height, int heroIndex)
    {
        Hero hero = Roster[heroIndex];
        GameObject model = hero.SourceModel < heroes.Length ? heroes[hero.SourceModel] : null;
        Transform visual = SpawnModel(model, position, height, actor, hero.Color, true);
        AddBlobShadow(visual, height);
        if (hero.MapsRequired == 0 && !hero.NeedsDeepMedal || hero.SourceModel >= 7) return visual;

        var properties = new MaterialPropertyBlock();
        Color tint = Color.Lerp(Color.white, hero.Color, .52f);
        foreach (Renderer renderer in visual.GetComponentsInChildren<Renderer>(true))
        {
            Material[] slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                Material material = slots[i];
                if (!material) continue;
                string property = Array.Find(TintProperties, material.HasProperty);
                if (property == null) continue;
                properties.Clear();
                properties.SetColor(property, material.GetColor(property) * tint);
                renderer.SetPropertyBlock(properties, i);
            }
        }

        Transform mount = new GameObject("Specialist equipment").transform;
        mount.SetParent(visual, false);
        mount.localRotation = Quaternion.Euler(0f, -90f, 0f);
        bool isToon = model && model.name.StartsWith("toon-", StringComparison.Ordinal);
        if (isToon)
        {
            mount.localScale = Vector3.one * (height * .26f);
            mount.localPosition = new Vector3(0f, height * .82f, 0f);
            for (int i = -1; i <= 1; i++)
            {
                if (hero.Attack == Attack.Mine && i == 0) continue;
                var crest = Shape("Specialist crystal", PrimitiveType.Sphere,
                    new(i * .42f, .62f + (i == 0 ? .18f : 0f), -.10f),
                    new(.16f, .30f, .16f), hero.Color, mount);
                if (experienceCrystalMesh) crest.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
                crest.localRotation = Quaternion.Euler(0f, 45f, i * -20f);
            }
            return visual;
        }

        mount.localScale = Vector3.one * height;

        switch (hero.Attack)
        {
            case Attack.Pierce:
                Shape("Sight housing", PrimitiveType.Cube, new(0, .79f, .22f),
                    new(.43f, .16f, .14f), Ink, mount);
                Shape("Crystal sights", PrimitiveType.Cube, new(0, .805f, .30f),
                    new(.36f, .07f, .075f), hero.Color, mount);
                break;
            case Attack.Mine:
                Shape("Tool belt", PrimitiveType.Cube, new(0, .38f, 0),
                    new(.55f, .10f, .45f), Ink, mount);
                for (int i = -1; i <= 1; i += 2)
                {
                    Shape("Charge pack", PrimitiveType.Cylinder, new(i * .28f, .46f, .02f),
                        new(.16f, .15f, .16f), hero.Color, mount);
                    Shape("Charge cap", PrimitiveType.Cube, new(i * .28f, .61f, .02f),
                        new(.13f, .06f, .12f), Ink, mount);
                }
                break;
            case Attack.Resonance:
                for (int i = -1; i <= 1; i++)
                {
                    var shard = Shape("Crown shard", PrimitiveType.Cube,
                        new(i * .13f, .98f + (i == 0 ? .11f : 0f), .08f),
                        new(.10f, .18f, .10f), hero.Color, mount);
                    shard.localRotation = Quaternion.Euler(0, 45, i * -24);
                }
                break;
        }

        string jointName = hero.Attack == Attack.Mine ? "Waist" : "Head";
        Transform[] bones = visual.GetComponentsInChildren<Transform>(true);
        Transform joint = Array.Find(bones, t => t.name == jointName)
            ?? (hero.Attack == Attack.Mine ? Array.Find(bones, t => t.name == "Spine02") : null);
        if (joint) mount.SetParent(joint, true);
        return visual;
    }

    private void ShowMenu()
    {
        LeaveDailyRun();
        EndArena();
        ResetActors();
        view.transform.position = cameraBase = CameraOffset;
        SetTerrainTheme(chapter);
        RefreshTerrain(Vector3.zero);
        actor = new GameObject("Miner pivot").transform;
        actorVisual = SpawnHero(new Vector3(5.75f, 0, .75f), 4.1f, MenuHeroIndex);
        actorVisual.rotation = Quaternion.Euler(0, -75, 0);
        actorMotion = actorVisual.GetComponentInChildren<Animation>();
        PlayLoop(actorMotion, "idle");
        phase = Phase.Menu;
    }

    private void Begin(bool endless = false, DailyChallenge? expedition = null)
    {
        EnterDailyRun(expedition);
        lockedHeroPreview = -1;
        ResetActors();
        // Clear the menu's and last run's garbage now, while the screen changes, rather than mid-fight.
        System.GC.Collect();
        view.transform.position = cameraBase = CameraOffset;
        SetTerrainTheme(endless ? Chapters.Length : chapter);
        RefreshTerrain(Vector3.zero);
        actor = new GameObject("Player").transform;
        actorVisual = SpawnHero(Vector3.zero, HeroHeight, selection);
        actorVisual.localRotation = Quaternion.Euler(0f, 90f, 0f);
        Transform marker = MakeCircle(Vector3.zero, Accent);
        marker.name = "Player marker";
        marker.SetParent(actor, false);
        marker.localScale = new Vector3(.56f, 1f, .56f);
        actorMotion = actorVisual.GetComponentInChildren<Animation>();
        int source = Roster[selection].SourceModel;
        if (actorMotion && source < actionClips.Length && actionClips[source]?.clips is AnimationClip[] clips)
        {
            foreach (AnimationClip clip in clips)
                if (clip && !actorMotion.GetClip(clip.name))
                    actorMotion.AddClip(clip, clip.name);
        }
        PlayLoop(actorMotion, "idle");
        poseLock = 0;
        maxHp = hp = Roster[selection].Health + (equippedGear == 1 ? 24f : equippedGear == 6 ? 12f : 0f);
        elapsed = hitFlash = stepClock = nextAchievementCheck = 0;
        ResetMoves();
        weaponTimer = .15f;
        spawnTimer = RefillSpawnSeconds * SpawnIntervalScale;
        damageMultiplier = equippedGear == 5 ? 1.2f : 1f;
        attackSpeed = equippedGear == 4 ? 1.18f : equippedGear == 6 ? 1.1f : 1f;
        collectionRange = equippedGear == 2 ? 4.15f : 2.65f;
        movementMultiplier = equippedGear == 3 ? 1.12f : 1f;
        kills = experience = 0;
        level = 1;
        nextExperience = 4;
        nextBossTime = FirstBossTime;
        bossesDefeated = 0;
        endlessMode = endless;
        ResetSurvival();
        rescueStep = RescueStep.Signal;
        rescuedShards = 0;
        relaysRestored = 0;
        relayProgress = 0;
        liftProgress = 0f;
        recentExperience = 0;
        experienceDisplayUntil = 0f;
        toastText = null;
        ResetRunSkills();
        ResetArsenal();
        ResetSoulstoneRun();
        ApplyMeta();
        ResetCollectionRun();
        ResetHazards();
        ResetStage();
        ResetTreasure();
        ResetBenchmarkRun();
        ResetLeaderboardRunId();
        if (!endlessMode && (chapter is 1 or RiftChapter or FloodgateChapter)) PlaceRelay();
        phase = Phase.Playing;
        ApplyDailyStart();
        SpawnEnemy(0, new(3.5f, 0, 2.3f));
        SpawnEnemy(0, new(-4.5f, 0, 3f));
    }

    private static void Remove(Transform root)
    {
        if (!root) return;
        root.gameObject.SetActive(false);
        Destroy(root.gameObject);
    }

    private readonly List<Transform> dyingBodies = new();

    private void ResetActors()
    {
        ClearCombatParticles();
        ClearFxKit();
        ClearVfxPlus();
        ClearImpacts();
        ClearCartoon();
        ClearSoulZones();
        Remove(actor);
        Remove(rescueLift);
        rescueLift = null;
        Remove(relay);
        relay = null;
        relayIsland = null;
        ClearSupply();
        ClearFloodgate();
        foreach (var e in enemies)
        {
            ReleaseEnemyVfxAttachments(e);
            Remove(e.WarningRing);
            Remove(e.Root);
        }
        foreach (var gem in pickups) Remove(gem.Root);
        foreach (var body in dyingBodies) Remove(body);
        dyingBodies.Clear();
        foreach (var shot in shots) ReleaseShot(shot.Root, ShotPool(shot.Style));
        ClearEnemyShots();
        ClearClusters();
        ClearBenchmarkActors();
        ResetHazards();
        ResetStage();
        pendingSplits.Clear();
        ClearWeaponTrails();
        foreach (var mine in mines) Remove(mine.Root);
        foreach (var effect in effects) ReleaseEffect(effect);
        ClearSpriteEffects();
        damageTexts.Clear();
        enemies.Clear();
        pickups.Clear();
        shots.Clear();
        mines.Clear();
        effects.Clear();
    }

    private void Update()
    {
        if (modelShowcase || balanceTesting) return;
        bool paused = phase is Phase.Paused or Phase.Upgrade or Phase.Victory || (phase == Phase.Settings && settingsReturnPhase == Phase.Paused);
        Time.timeScale = paused ? 0f : Time.unscaledTime < hitStopUntil ? .06f : 1f;
        view.orthographicSize = Mathf.Max(9.9f, 14.6f / view.aspect);
        if (Input.GetKeyDown(KeyCode.M) && !saveModalOpen) audioEnabled = !audioEnabled;
        UpdateDynamicFrameRate();
        PollTouchControls();
        UpdateMusic();
        UpdateScreenPostVfx(Time.unscaledDeltaTime);
        if (pauseToggleFrame == Time.frameCount) return;
        if (phase == Phase.Menu)
        {
            if (TryDailyShortcut()) return;
            if (Input.GetKeyDown(KeyCode.A))
            {
                OpenAchievements();
                return;
            }
            RefreshTerrain(Vector3.zero);
            actorVisual.Rotate(0f, 13 * Time.deltaTime, 0f);
            // A and D also feed the Horizontal axis, so holding the shortcuts must not move the hero selection.
            if (!Input.GetKey(KeyCode.A) && !Input.GetKey(KeyCode.D)) UpdateMenuGamepad();
            if (phase == Phase.Briefing && !CanDeployMenuHero) phase = Phase.Menu;
            if (phase != Phase.Menu) return;
            for (int i = 0; i < Roster.Length && i < 10; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha0 + (i + 1) % 10))) PreviewHero(i);
            for (int i = 0; i < Chapters.Length; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.F1 + i))) SelectChapter(i);
            if (Input.GetKeyDown(KeyCode.D)) CycleDifficulty();
            if (CanDeployMenuHero)
            {
                if (Input.GetKeyDown(KeyCode.Return) || GamepadPausePressed()) phase = Phase.Briefing;
                else if (EndlessUnlocked && Input.GetKeyDown(KeyCode.E)) Begin(true);
            }
            if (phase == Phase.Menu && Input.GetKeyDown(KeyCode.R)) OpenLoadoutMenu();
            if (phase == Phase.Menu && Input.GetKeyDown(KeyCode.T)) OpenCollection();
            if (phase == Phase.Menu && Input.GetKeyDown(KeyCode.U)) OpenMetaMenu();
            if (phase == Phase.Menu && Input.GetKeyDown(KeyCode.L)) OpenLeaderboard(Phase.Menu);
            if (phase == Phase.Menu && Input.GetKeyDown(KeyCode.G)) OpenSettingsMenu(Phase.Menu);
            return;
        }
        if (phase == Phase.Leaderboard)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed())
                phase = leaderboardReturnPhase;
            return;
        }
        if (phase == Phase.Settings)
        {
            if (saveModalOpen)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed())
                    saveModalOpen = false;
            }
            else if (Input.GetKeyDown(KeyCode.G) || Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed())
                CloseSettingsScreen();
            else UpdateSettingsNavigation();
            return;
        }
        if (phase == Phase.Collection)
        {
            if (Input.GetKeyDown(KeyCode.T) || Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed())
                phase = Phase.Menu;
            else if (Input.GetKeyDown(KeyCode.JoystickButton2)) OpenSkillsFrom(Phase.Collection);
            else UpdateCollectionScroll();
            return;
        }
        if (phase == Phase.Skills)
        {
            if (Input.GetKeyDown(KeyCode.T) || Input.GetKeyDown(KeyCode.G) || Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed())
            {
                skillLoadoutMessage = null;
                phase = skillsReturnPhase;
            }
            else UpdateSkillsNavigation();
            return;
        }
        if (phase == Phase.Loadout)
        {
            for (int i = 0; i < Gear.Length && i < 9; i++)
                if (Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) { EquipGear(i); loadoutCursor = i; }
            if (Input.GetKeyDown(KeyCode.G) || Input.GetKeyDown(KeyCode.JoystickButton2)) OpenSkillsFrom(Phase.Loadout);
            else if (Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed()) phase = Phase.Menu;
            else UpdateLoadoutNavigation();
            return;
        }
        if (phase == Phase.Meta)
        {
            if (Input.GetKeyDown(KeyCode.U) || Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed()) phase = Phase.Menu;
            else UpdateMetaNavigation();
            return;
        }
        if (phase == Phase.Achievements)
        {
            if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed())
                phase = Phase.Menu;
            else UpdateAchievementScroll();
            return;
        }
        if (phase == Phase.Briefing)
        {
            if (Input.GetKeyDown(KeyCode.Return) || GamepadConfirmPressed()) Begin();
            if (Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed()) phase = Phase.Menu;
            return;
        }
        if (phase == Phase.Upgrade)
        {
            if (!UpgradeCardsSettled(Time.unscaledTime - upgradeShownAt, offers.Count)) return;
            if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.JoystickButton4))
                replaceSkillCursor = (replaceSkillCursor + 1) % Mathf.Max(1, DynamicRunSkillLimit);
            for (int i = 0; i < offers.Count && i < 4; i++)
            {
                if (!Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1 + i))) continue;
                ChooseUpgrade(i);
                return;
            }
            if (Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.JoystickButton3)) Reroll();
            else if (Input.GetKeyDown(KeyCode.G) || Input.GetKeyDown(KeyCode.JoystickButton1)) SkipLevelUp();
            else UpdateOfferCursor();
            return;
        }
        if (phase == Phase.DailyResult)
        {
            UpdateDailyResult();
            return;
        }
        if (phase == Phase.Defeat)
        {
            if (Input.GetKeyDown(KeyCode.Return) || GamepadConfirmPressed()) Begin(endlessMode);
            if (Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed()) ShowMenu();
            return;
        }
        if (phase == Phase.Victory)
        {
            if (Input.GetKeyDown(KeyCode.Return) || GamepadConfirmPressed()) ContinueAfterVictory();
            if (Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed()) ShowMenu();
            return;
        }
        if (phase == Phase.RescueComplete)
        {
            if (Input.GetKeyDown(KeyCode.Return) || GamepadConfirmPressed()) NextAfterEnding();
            else if (chapter >= RiftChapter && Input.GetKeyDown(KeyCode.E)) Begin(true);
            else if (Input.GetKeyDown(KeyCode.Escape) || GamepadBackPressed()) ShowMenu();
            return;
        }
        if ((phase is Phase.Playing or Phase.Paused) &&
            (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P) || GamepadPausePressed()))
        {
            ToggleCombatPause(phase, Time.frameCount);
            return;
        }
        if (phase == Phase.Paused)
        {
            if (GamepadConfirmPressed()) ToggleCombatPause(Phase.Paused, Time.frameCount);
            else if (GamepadBackPressed()) ShowMenu();
            return;
        }
        if (!CombatInputEnabled) return;
        if (Input.GetKeyDown(KeyCode.Tab)) ToggleAimMode();

        Vector3 movement = Vector3.zero;
        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) movement.z += 1;
        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) movement.z -= 1;
        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) movement.x += 1;
        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) movement.x -= 1;
        if (movement.sqrMagnitude > 0f) movement = movement.normalized;
        else if (touchMoveVector.sqrMagnitude > 0f) movement = touchMoveVector;
        else
        {
            Vector3 stick = GamepadStick();
            if (stick.sqrMagnitude > 0f) { gamepadActive = true; touchControlsActive = false; }
            movement = stick;
        }
        if (Input.GetKeyDown(KeyCode.Space) || touchDashQueued || GamepadDashPressed())
            TryDash(movement.normalized);
        Tick(Time.deltaTime, movement);
    }

    private void Tick(float dt, Vector3 movement)
    {
        float dashTime = Mathf.Clamp(dashUntil - elapsed, 0f, dt);
        elapsed += dt;
        ExpireShield();
        if (CheckDailySurvival()) return;
        if (!dailyRun.HasValue) UpdateAchievementClock();
        hitFlash = Mathf.Max(0, hitFlash - dt);
        if (Regeneration > 0f && hp > 0f) hp = Mathf.Min(maxHp, hp + Regeneration * BenchmarkHealScale * dt);
        lastMovement = movement;
        if (dashTime > 0f)
        {
            MovePlayer(dashDirection, dashTime, DashSpeed);
            KeepInsideArena();
        }
        FinishDashIfDue();
        if (phase != Phase.Playing) return;
        float walkTime = dt - dashTime;
        if (walkTime > 0f && movement.sqrMagnitude > .01f) MovePlayer(movement, walkTime, 1f);
        else stepClock += walkTime * 3f;
        bool moving = dashTime > 0f || movement.sqrMagnitude > .01f;
        poseLock -= dt;
        if (actorMotion)
        {
            if (poseLock <= 0) PlayLoop(actorMotion, moving ? "run" : "idle");
        }
        else
        {
            actorVisual.localPosition = Vector3.up * (Mathf.Abs(Mathf.Sin(stepClock)) * (moving ? .075f : .025f));
            actorVisual.localRotation = Quaternion.Euler(0, 90f, Mathf.Sin(stepClock) * (moving ? 4f : 0f));
        }

        KeepInsideArena();
        BlinkPlayer();
        FollowPlayer(dt);
        if (!endlessMode && AdvanceRescue(dt)) return;
        if (!endlessMode && chapter == FloodgateChapter)
        {
            UpdateFloodgate();
            if (phase != Phase.Playing) return;
        }
        RemoveDistantEnemies();
        RetryDeferredCoreReactions();
        if (endlessMode) UpdateSurvival();
        UpdateWaves(dt);
        UpdateSupply(dt);
        UpdateClusters(dt);
        UpdateBenchmarkSystems(dt, moving);
        if (phase != Phase.Playing) return;
        UpdateHazards(dt);
        UpdateStage(dt);
        UpdateTreasure(dt);
        if (phase != Phase.Playing) return;
        UpdateEliteTraits(dt);
        UpdateWeapons(dt);
        if (phase != Phase.Playing) return;
        UpdateSkills();
        if (phase != Phase.Playing) return;
        UpdatePendingEchoes();
        if (phase != Phase.Playing) return;
        UpdateSoulZones(dt);
        if (phase != Phase.Playing) return;
        AnimateProposalLandmarks(dt);
        UpdateCartoon(dt);
        UpdateDashAfterimages(dt);
        UpdateDecalsAndBoulders(dt);
        if (phase != Phase.Playing) return;
        MoveShots(dt);
        if (phase != Phase.Playing) return;
        MoveEnemyShots(dt);
        if (phase != Phase.Playing) return;
        MoveMines(dt);
        if (phase != Phase.Playing) return;
        UpdateStatuses(dt);
        if (phase != Phase.Playing) return;
        UpdateBleedStatuses(dt);
        if (phase != Phase.Playing) return;
        FlushCoreBlasts();
        if (phase != Phase.Playing) return;
        MoveEnemies(dt);
        if (phase != Phase.Playing) return;
        MovePickups(dt);
        MoveEffects(dt);
    }

    private void MovePlayer(Vector3 direction, float dt, float speedMultiplier)
    {
        float boost = (elapsed < overdriveUntil ? 1.25f : 1f) * speedMultiplier * DailyMoveScale;
        float distance = Roster[selection].Speed * MoveScale * playerWaterFactor * boost * dt;
        actor.position = MoveAroundProps(actor.position, direction * distance, .33f);
        actor.rotation = Quaternion.LookRotation(direction);
        stepClock += dt * 15f;
    }

    private bool AdvanceRescue(float dt)
    {
        if (rescueStep == RescueStep.Signal)
        {
            bool ready = chapter switch
            {
                0 => ChargeRescueGenerator(dt),
                1 or RiftChapter or FloodgateChapter => UpdateRelay(dt),
                2 => elapsed >= SealHoldTime,
                _ => kills >= WorkshopKillGoal
            };
            if (ready)
            {
                rescueStep = RescueStep.Guardian;
                SpawnEnemy(2, FindObjectiveSpace(actor.position + Vector3.forward * 9f));
            }
        }
        if (rescueStep != RescueStep.Lift) return false;
        if ((actor.position - rescueLift.position).sqrMagnitude > 1.85f * 1.85f)
        {
            if (liftProgress > 0f && chapter == 0) SetProgressRing(rescueLift, 0f);
            liftProgress = 0f;
            return false;
        }
        if (chapter == 0)
        {
            liftProgress += dt;
            SetProgressRing(rescueLift, liftProgress / RescueCallTime);
            if (liftProgress < RescueCallTime) return false;
        }

        if (FinishDailyRun(true)) return true;
        if (clearedChapters <= chapter)
        {
            clearedChapters = chapter + 1;
            if (!ProgressFrozen)
            {
                PlayerPrefs.SetInt(CampaignKey, clearedChapters);
                PlayerPrefs.Save();
            }
        }
        PayShards(true);
        PlayAction(actorMotion, actorMotion && actorMotion.GetClip("cheer") ? "cheer" : "jump");
        Sound(bossSound);
        PlaySfx(victorySound, .6f, 0f);
        phase = Phase.RescueComplete;
        return true;
    }

    private bool ChargeRescueGenerator(float dt)
    {
        if (rescuedShards < RescueShardGoal) return false;
        if (relaysRestored > 0) return true;
        if (!relay) PlaceRelay();
        return UpdateRelay(dt);
    }

    private void PlaceRelay()
    {
        relay = MakeCircle(FindObjectiveSpace(SignalLocations[relaysRestored]), new(.27f, .36f, .42f));
        relay.name = $"Relay {relaysRestored + 1}";
        relay.localScale = new Vector3(1.8f, 1f, 1.8f);
        relayIsland = null;
        if (chapter == RiftChapter && riftIslandModel)
        {
            relayIsland = SpawnModel(riftIslandModel, Vector3.up * .85f, 1.3f, relay, Sky, false);
            relayCore = Shape("Rift beacon", PrimitiveType.Sphere, Vector3.up * 1.44f, Vector3.one * .35f, Iron, relayIsland);
            AttachRiftIslandOrbits(relayIsland);
        }
        else if (chapter == FloodgateChapter)
        {
            relayCore = Shape("Floodgate valve", PrimitiveType.Cylinder, new(0, 1.15f, 0), new(.66f, .11f, .66f), Gold, relay);
            if (floodgateValveModel)
            {
                var holder = new GameObject("Floodgate model holder").transform;
                holder.SetParent(relay, false);
                holder.localScale = new Vector3(1f / 1.8f, 1f, 1f / 1.8f);
                SpawnModel(floodgateValveModel, Vector3.zero, 1.12f, holder, Copper, false);
            }
            else
            {
                Shape("Floodgate stand", PrimitiveType.Cylinder, new(0, .31f, 0), new(.41f, .31f, .41f), Iron, relay);
            }
        }
        else
        {
            relayCore = Shape("Relay beacon", PrimitiveType.Sphere, new(0, 1.58f, 0), Vector3.one * .38f, Iron, relay);
            if (relayTowerModel)
            {
                var holder = new GameObject("Relay tower holder").transform;
                holder.SetParent(relay, false);
                holder.localScale = new Vector3(1f / 1.8f, 1f, 1f / 1.8f);
                SpawnModel(relayTowerModel, Vector3.zero, 1.52f, holder, RelayBlue, false);
            }
            else
            {
                Shape("Relay post", PrimitiveType.Cylinder, new(0, .62f, 0), new(.48f, .62f, .48f), Ink, relay);
            }
        }
    }

    private bool UpdateRelay(float dt)
    {
        if (!relay) return true;
        if ((actor.position - relay.position).sqrMagnitude > 1.8f * 1.8f)
        {
            relayProgress = 0f;
            UpdateRelayVisual(0f);
            return false;
        }
        relayProgress += dt;
        UpdateRelayVisual(relayProgress / SignalHoldTime);
        if (relayProgress < SignalHoldTime) return false;

        Sound(upgradeSound);
        Ring(relay.position, 2.35f, Mint);
        Remove(relay);
        relay = null;
        relayProgress = 0f;
        relaysRestored++;
        if (relaysRestored == SignalLocations.Length) return true;
        PlaceRelay();
        return false;
    }

    private void UpdateRelayVisual(float progress)
    {
        progress = Mathf.Clamp01(progress);
        SetProgressRing(relay, progress);
        relayCore.GetComponent<Renderer>().sharedMaterial = Paint(progress > 0f ? Mint : chapter == FloodgateChapter ? Gold : Iron);
        if (chapter == FloodgateChapter)
            relayCore.localScale = new Vector3(.66f + progress * .12f, .11f, .66f + progress * .12f);
        else
            relayCore.localScale = Vector3.one * (.46f + progress * .24f);
        if (relayIsland)
            relayIsland.localPosition = Vector3.up * (.85f + Mathf.Sin(elapsed * 2.5f) * .07f - progress * .46f);
    }

    private void SetProgressRing(Transform ring, float progress)
    {
        Material ready = Paint(Mint);
        Material inactive = Paint(new(.27f, .36f, .42f));
        int lit = Mathf.CeilToInt(Mathf.Clamp01(progress) * 24);
        for (int i = 0; i < 24; i++)
            ring.GetChild(i).GetComponent<Renderer>().sharedMaterial = i < lit ? ready : inactive;
    }

    private bool IsChapterAvailable(int index) => index >= 0 && index < Chapters.Length && index <= clearedChapters;

    private bool IsGearAvailable(int index)
    {
        if (index < 0 || index >= Gear.Length) return false;
        return index == Gear.Length - 1 ? deepGearUnlocked : index <= clearedChapters;
    }

    private void EquipGear(int index)
    {
        if (!IsGearAvailable(index)) return;
        equippedGear = index;
        if (ProgressFrozen) return;
        PlayerPrefs.SetInt(EquippedGearKey, index);
        PlayerPrefs.Save();
    }

    private void SelectChapter(int index)
    {
        if (!IsChapterAvailable(index) || index == chapter) return;
        chapter = index;
        ShowMenu();
    }

    private void NextAfterEnding()
    {
        if (chapter + 1 < Chapters.Length)
        {
            SelectChapter(chapter + 1);
            phase = Phase.Briefing;
            return;
        }
        ShowMenu();
    }

    private void OpenRescueLift()
    {
        rescueStep = RescueStep.Lift;
        float travel = chapter == 0 ? 22f : 9f;
        Vector3 location = FindObjectiveSpace(actor.position + Vector3.forward * travel);
        rescueLift = MakeCircle(location, chapter == 0 ? new(.27f, .36f, .42f) : Mint);
        rescueLift.name = "Rescue lift";
        rescueLift.localScale = new Vector3(1.85f, 1f, 1.85f);
        if (rescueLiftModel)
        {
            var holder = new GameObject("Lift model holder").transform;
            holder.SetParent(rescueLift, false);
            holder.localScale = new Vector3(1f / 1.85f, 1f, 1f / 1.85f);
            SpawnModel(rescueLiftModel, Vector3.zero, 1.65f, holder, Mint, false);
        }
        else
        {
            Shape("Lift platform", PrimitiveType.Cylinder, new(0, .025f, 0),
                new(1.62f, .025f, 1.62f), new(.17f, .33f, .36f), rescueLift);
            for (int side = -1; side <= 1; side += 2)
            {
                Shape("Lift guide", PrimitiveType.Cube, new(side * .81f, .72f, 0),
                    new(.12f, 1.44f, .22f), Ink, rescueLift);
                Shape("Guide light", PrimitiveType.Sphere, new(side * .81f, 1.49f, 0),
                    Vector3.one * .26f, Mint, rescueLift);
            }
        }
    }

    private Vector3 OffscreenEntry()
    {
        float angle = Random.Range(0f, Mathf.PI * 2);
        Vector3 direction = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        float halfWidth = view.orthographicSize * view.aspect;
        float halfDepth = view.orthographicSize / Mathf.Sin(50f * Mathf.Deg2Rad);
        float distance = Mathf.Min(halfWidth / Mathf.Max(.01f, Mathf.Abs(direction.x)),
            halfDepth / Mathf.Max(.01f, Mathf.Abs(direction.z))) + Random.Range(1.4f, 3.8f);
        Vector3 position = view.transform.position - CameraOffset + direction * distance;
        position.y = 0;
        return position;
    }

    private void RemoveDistantEnemies()
    {
        float limit = Mathf.Max(42f, view.orthographicSize * view.aspect + 16f);
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            var enemy = enemies[i];
            if ((enemy.Root.position - actor.position).sqrMagnitude <= limit * limit) continue;
            ReleaseEnemyVfxAttachments(enemy);
            Remove(enemy.WarningRing);
            enemy.WarningRing = null;
            if (enemy.Kind == 2)
            {
                enemy.Root.position = FindObjectiveSpace(OffscreenEntry());
                enemy.Windup = 0;
                continue;
            }
            Remove(enemy.Root);
            enemies.RemoveAt(i);
        }
    }

    private void SpawnEnemy(int kind, Vector3 position)
    {
        if (DailyWispCrossfire && kind != 2 && !spawningTreasure) kind = 1;
        if (kind is RammerKind or SentinelKind)
        {
            SpawnWorkshopEnemy(kind, position);
            return;
        }
        bool boss = kind == 2;
        int bossVariant = 0;
        string bossTitle = null;
        GameObject bossPrefab = boss ? SelectBossPrefab(out bossVariant, out bossTitle) : null;
        if (boss) ShowBanner("보스 등장!", $"{bossTitle}이(가) 다가옵니다");
        var root = new GameObject(boss ? bossTitle : kind == 1 ? "Wisp" : "Mite").transform;
        root.position = position;
        float health = boss
            ? (endlessMode ? 225 + bossesDefeated * 72 : 165 + chapter * 25 + bossesDefeated * 30)
            : ((kind == 1 ? 29 : 22) + Mathf.Floor(elapsed / 24f) * 3) * (endlessMode ? 1f + elapsed / 300f : 1f);
        health *= EnemyHealthScale;
        float size = boss ? 1.1f : .41f;
        GameObject[] variants = kind == 0 ? miteVariants : wispVariants;
        GameObject prefab = boss ? bossPrefab
            : enemyPrefabOverride ? enemyPrefabOverride
            : variants.Length > 0 && Random.value < .62f
            ? variants[Random.Range(0, variants.Length)]
            : enemyModels[kind];
        Transform visual = SpawnModel(prefab, Vector3.zero, boss ? 3.25f : kind == 1 ? .92f : .79f, root,
            boss ? Warning : kind == 1 ? new Color(.63f,.40f,.94f) : new Color(.92f,.43f,.44f), false);
        AddBlobShadow(root, boss ? 2.6f : kind == 1 ? 1.05f : 1.0f);
        if (boss)
        {
            Color ringCol = bossVariant == 2 ? GravityViolet : bossVariant == 1 ? Lava : Warning;
            Transform bossRing = MakeCircle(Vector3.zero, ringCol);
            bossRing.name = "Boss marker";
            bossRing.SetParent(root, false);
            bossRing.localScale = new Vector3(1.35f, 1f, 1.35f);
        }
        Animation motion = visual.GetComponentInChildren<Animation>();
        PlayLoop(motion, "walk");
        if (!boss)
            foreach (Renderer part in visual.GetComponentsInChildren<Renderer>(true))
                part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        enemies.Add(new Enemy
        {
            Root = root, Visual = visual, Motion = motion, SlamCooldown = 3.4f,
            Kind = kind, Size = size, Health = health, MaxHealth = health,
            BossVariant = bossVariant, BossTitle = bossTitle, VariantName = prefab ? prefab.name : null,
            Speed = (boss ? 1.55f : kind == 1 ? 3.05f : 1.93f) + Mathf.Min(2.8f, elapsed / 205f) + (boss ? 0f : EnemySpeedBonus)
        });
        if (!spawningTreasure) MarkSeen(CollectionKind.Enemy, boss ? $"boss-{bossVariant}" : prefab ? prefab.name : kind == 0 ? "mite" : "wisp");
        if (!boss && ShouldSpawnShooter(kind)) MarkShooter(enemies[enemies.Count - 1]);
    }

    private Enemy Nearest(Vector3 from, float range, HashSet<Enemy> visited = null)
    {
        Enemy chosen = null;
        float best = range * range;
        foreach (var enemy in enemies)
        {
            if (visited != null && visited.Contains(enemy)) continue;
            float distance = (from - enemy.Root.position).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            chosen = enemy;
        }
        return chosen;
    }

    private void Fire(Enemy target) => FireWeapon(weapons[0], target);

    private readonly List<(Enemy Enemy, float Distance)> pierceHits = new();

    private void Pierce(Vector3 direction, float damage = 30f, int maxTargets = 4, Color? tint = null)
    {
        Color color = tint ?? Accent;
        const float reach = 14.6f;
        Vector3 origin = actor.position;
        var hits = pierceHits;
        hits.Clear();
        foreach (Enemy enemy in enemies)
        {
            Vector3 offset = enemy.Root.position - origin;
            float distance = Vector3.Dot(offset, direction);
            float width = enemy.Size + .21f;
            if (distance >= 0f && distance <= reach && (offset - direction * distance).sqrMagnitude <= width * width)
                hits.Add((enemy, distance));
        }
        hits.Sort((left, right) => left.Distance.CompareTo(right.Distance));
        int hitCount = Mathf.Min(maxTargets, hits.Count);
        float end = hitCount > 0 ? hits[hitCount - 1].Distance : reach;
        Vector3 beamEnd = origin + direction * Mathf.Max(end, .1f);
        ShowPierceTrail(origin, beamEnd, color);
        if (shotEvolved) ShowPierceTrail(origin + Vector3.up * .08f, beamEnd + Vector3.up * .08f, Gold);
        if (FxReady)
        {
            Vector3 lift = Vector3.up * .45f;
            FxFlash(origin + direction * .5f + lift, color, .9f, .05f);
            FxFlash(beamEnd + lift, color, .7f, .06f);
            for (float d = 1.5f; d < end; d += 2f) FxSparkle(origin + direction * d + lift, 1, color, .12f);
        }
        for (int i = 0; i < hitCount; i++)
        {
            Enemy victim = hits[i].Enemy;
            if (!enemies.Contains(victim)) continue;
            if (FxReady) EmitHitSparks(victim.Root.position + Vector3.up * .3f, direction, false, color);
            else PixelBurst(victim.Root.position, color, 4, .38f);
            Hurt(victim, damage);
        }
    }

    private void PlaceMine(Vector3 target, float damage = 45f, float radius = 2.65f, Color? tint = null)
    {
        Color color = tint ?? Accent;
        Vector3 toss = Vector3.ClampMagnitude(target - actor.position, 3.25f);
        toss.y = 0f;
        // Slide the throw around solid props so a mine never lands inside a pump or beacon.
        Vector3 position = MoveAroundProps(actor.position, toss, .4f);
        if (PropOverlap(position, .3f) > 0f) position = actor.position;
        var root = new GameObject("Workshop mine").transform;
        root.position = position;
        if (mineChargeModel)
            SpawnModel(mineChargeModel, Vector3.zero, .34f, root, Copper, false);
        else
            Shape("Mine casing", PrimitiveType.Cylinder, new(0, .085f, 0),
                new(.70f, .085f, .70f), Ink, root);
        var lamp = Shape("Arming light", PrimitiveType.Cube, new(0, .24f, 0),
            Vector3.one * .17f, color, root);
        mines.Add(new Mine { Root = root, Light = lamp, Damage = damage, Radius = radius, Color = color, Source = damageSource, Tags = currentDamageTags });
        if (FxReady)
        {
            FxDust(position, .6f, 4, new Color(.55f, .5f, .42f));
            FxShockwave(position, .75f, color, .25f, .12f);
        }
    }

    private void MoveMines(float dt)
    {
        for (int i = mines.Count - 1; i >= 0; i--)
        {
            Mine mine = mines[i];
            mine.Age += dt;
            if (mine.Age < .37f) continue;
            mine.Light.localRotation = Quaternion.Euler(0, mine.Age * 190f, 0);
            Vector3 center = mine.Root.position;
            if (mine.Age < 5f && Nearest(center, 1.55f) == null) continue;
            float blast = mine.Radius;
            Color color = mine.Color;
            damageSource = mine.Source;
            currentDamageTags = mine.Tags;
            AreaHit(center, blast, mine.Damage, color, showRing: false);
            AreaBurn(center, blast, mine.Damage * .25f);
            damageSource = null;
            currentDamageTags = SkillTag.None;
            PlaySfx(boomSound, .7f);
            PlayEffect("explosion", center, blast * AreaScale * 2f, () =>
            {
                if (FxReady) FxExplosion(center, blast * AreaScale, color);
                else
                {
                    Ring(center, blast * AreaScale, color);
                    PixelBurst(center, color, 12, 1.25f);
                }
            });
            Shake(.14f, .13f);
            Remove(mine.Root);
            mines.RemoveAt(i);
        }
    }

    private void Shoot(Vector3 direction, float damage, bool burst = false, float radius = 2.15f, Color? color = null)
    {
        Color tint = color ?? Accent;
        var root = SpawnStyledShot(shotStyle, actor.position + direction * .35f + Vector3.up * .48f, direction, burst, tint);
        shots.Add(new Projectile { Root = root, Direction = direction, Life = .85f, Hit = damage, Explosive = burst, Radius = radius, Color = tint,
            Source = damageSource, Style = shotStyle, Evolved = shotEvolved, Tags = currentDamageTags,
            RicochetsLeft = !burst && HasCoreRelic(CoreRelic.RicochetPrism)
                ? (CoreRelicRarity(CoreRelic.RicochetPrism) == SoulstoneRarity.Legendary ? 2 : 1) : 0 });
    }

    private void MoveShots(float dt)
    {
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var shot = shots[i];
            shot.Life -= dt;
            Vector3 start = shot.Root.position;
            Vector3 move = shot.Direction * 17f * dt;
            shot.Root.position += move;
            AnimateShot(shot, dt);
            Enemy impact = null;
            float nearest = float.PositiveInfinity;
            float impactFraction = 1f;
            foreach (var e in enemies)
            {
                if (e == shot.IgnoreEnemy) continue;
                Vector3 delta = e.Root.position - start;
                delta.y = 0;
                float fraction = Mathf.Clamp01(Vector3.Dot(delta, move) / Mathf.Max(.001f, move.sqrMagnitude));
                float range = e.Size + .34f;
                float miss = (delta - move * fraction).sqrMagnitude;
                if (miss < range * range && delta.sqrMagnitude < nearest)
                {
                    impact = e;
                    nearest = delta.sqrMagnitude;
                    // Where the shot first enters this enemy's hit circle, so it can be compared with a prop contact.
                    impactFraction = Mathf.Max(0f, fraction - Mathf.Sqrt(range * range - miss) / Mathf.Max(.001f, move.magnitude));
                }
            }
            // Solid props stop shots. Walk the segment so a fast shot cannot skip a thin prop,
            // and let whichever comes first along the path (prop or enemy) take the hit.
            float propFraction = ShotPropFraction(start, move);
            if (propFraction <= 1f && (impact == null || propFraction < impactFraction))
            {
                Vector3 wall = start + move * propFraction;
                shot.Root.position = wall;
                wall.y = 0f;
                if (shot.Explosive)
                {
                    damageSource = shot.Source;
                    currentDamageTags = shot.Tags;
                    AreaHit(wall, shot.Radius, shot.Hit, shot.Color, showRing: false);
                    AreaBurn(wall, shot.Radius, shot.Hit * .25f);
                    damageSource = null;
                    currentDamageTags = SkillTag.None;
                    PlaySfx(boomSound, .55f);
                    float blast = shot.Radius * AreaScale;
                    Color tint = shot.Color;
                    PlayEffect("explosion", wall, blast * 2f, () =>
                    {
                        FxFlash(wall, tint, blast * .70f, .075f);
                        FxShockwave(wall, blast, tint, .28f, .3f);
                    });
                }
                else if (FxReady) FxSparkle(wall + Vector3.up * .45f, 4, shot.Color, .3f);
                ReleaseShot(shot.Root, ShotPool(shot.Style));
                shots.RemoveAt(i);
                continue;
            }
            if (impact != null)
            {
                damageSource = shot.Source;
                currentDamageTags = shot.Tags;
                if (shot.Explosive)
                {
                    Vector3 position = impact.Root.position;
                    float blast = shot.Radius;
                    AreaHit(position, blast, shot.Hit, shot.Color, showRing: false);
                    AreaBurn(position, blast, shot.Hit * .25f);
                    PlaySfx(boomSound, .55f);
                    PlayEffect("explosion", position, blast * AreaScale * 2f, () =>
                    {
                        SpawnImpact(position, ImpactStyle.Ember, blast * AreaScale);
                        FxFlash(position, shot.Color, blast * AreaScale * .70f, .075f);
                        FxShockwave(position, blast * AreaScale, shot.Color, .28f, .3f);
                        FxLater(.06f, () => FxSmoke(position, 4, new Color(.3f, .3f, .25f), blast * .5f));
                    });
                    Shake(.1f, .1f);
                }
                else
                {
                    Vector3 struck = impact.Root.position;
                    Hurt(impact, shot.Hit);
                    StyledHit(shot, struck);
                    if (TryRicochetShot(shot, impact, struck))
                    {
                        damageSource = null;
                        currentDamageTags = SkillTag.None;
                        continue;
                    }
                }
                damageSource = null;
                currentDamageTags = SkillTag.None;
            }
            if (impact == null && HitClusterByShot(shot.Root.position)) shot.Life = 0f;
            if (shot.Life > 0 && impact == null) continue;
            ReleaseShot(shot.Root, ShotPool(shot.Style));
            shots.RemoveAt(i);
        }
    }

    // First point (0..1 along move) where a shot touches a solid prop, or 2 when the path is clear.
    private float ShotPropFraction(Vector3 start, Vector3 move)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(move.magnitude / .2f));
        for (int step = 1; step <= steps; step++)
        {
            float t = (float)step / steps;
            if (PropOverlap(start + move * t, .12f) > 0f) return t;
        }
        return 2f;
    }

    private void AreaHit(Vector3 center, float range, float damage, Color color, bool showRing = true)
    {
        range *= AreaScale;
        if (showRing) Ring(center, range, color);
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            if ((enemies[i].Root.position - center).sqrMagnitude < range * range) Hurt(enemies[i], damage);
        }
        HitClusters(center, range);
    }

    private void Hurt(Enemy enemy, float damage)
    {
        bool critical = Random.value < CritChance;
        float dealt = damage * DamageScale * BenchmarkDamageMultiplier(enemy) * SoulstoneTagMultiplier(currentDamageTags, enemy) * (critical ? CriticalMultiplier + soulCritDamageBonus : 1f);
        CountDamage(Mathf.Min(dealt, Mathf.Max(0f, enemy.Health)));
        enemy.Health -= dealt;
        enemy.Visual.localScale = enemy.Kind == 2 ? new Vector3(1.08f, .92f, 1.08f)
            : critical ? new Vector3(1.26f, .72f, 1.26f) : new Vector3(1.16f, .80f, 1.16f);
        ReactToHit(enemy, dealt, critical);
        OnBenchmarkHit(enemy, dealt, critical);
        if (!enemies.Contains(enemy)) return;
        if (enemy.Health > 0)
        {
            ApplySoulstoneOnHitProcs(enemy);
            return;
        }
        kills++;
        CountCombo();
        Vector3 origin = enemy.Root.position;
        OnBenchmarkKill(enemy, origin);
        Color burst = VariantShardColor(enemy);
        PlayEffect(enemy.Kind == 2 ? "boss_kill" : "kill", origin, enemy.Kind == 2 ? 4f : .85f, () =>
        {
            Spark(origin, burst, enemy.Kind == 2 ? 2f : .63f);
            EmitKillShards(origin, enemy.Kind, enemy.Elite, burst);
            FxKill(origin, enemy.Kind, enemy.Elite, burst);
        });
        PlayKillSound();
        DropExperience(origin, enemy.Kind == 2 ? 8 : enemy.Elite ? 5 : enemy.Kind >= RammerKind ? 3 : enemy.Kind == 1 ? 2 : 1);
        DropLoot(enemy, origin);
        if (enemy.Elite) OnEliteKilled(enemy, origin);
        ReleaseEnemyVfxAttachments(enemy, true);
        Remove(enemy.WarningRing);
        enemy.WarningRing = null;
        if (enemy.Kind == 2)
        {
            bossesDefeated++;
            UnlockHeroExclusiveMastery();
            Sound(bossSound);
            Shake(.45f, .32f);
            HitStop(.12f);
            TriggerImpactFrame(Random.Range(24f, 44f), 1f, .10f);
            TriggerShockwaveWarp(origin, .42f, .028f);
            TriggerHaptic(45, 245);
            SpawnGroundDecal(DecalKind.Crater, origin, 2.2f, new Color(.48f, .42f, .38f, .82f), 4.2f);
            if (PlayAction(enemy.Motion, "fall", 1f, 1.8f))
            {
                // Kept in a list so a restart within the fall animation still clears the body.
                dyingBodies.RemoveAll(body => !body);
                dyingBodies.Add(enemy.Root);
                Destroy(enemy.Root.gameObject, 1.15f);
            }
            else
            {
                // Some Tripo remakes ship without a fall clip; tip the body over in code instead of popping it out.
                dyingBodies.RemoveAll(body => !body);
                dyingBodies.Add(enemy.Root);
                if (enemy.Motion) enemy.Motion.Stop();
                // Removal runs on real time: the final boss kill freezes timeScale on the victory screen.
                StartCoroutine(Topple(enemy.Visual, .55f, enemy.Root));
            }
        }
        else Remove(enemy.Root);
        enemies.Remove(enemy);
        if (enemy.Kind != 2) return;
        OnBossDefeated(enemy);
        if (endlessMode && bossesDefeated >= DeepBossGoal && !deepGearUnlocked && !balanceTesting && !dailyRun.HasValue)
        {
            deepGearUnlocked = true;
            if (!ProgressFrozen)
            {
                PlayerPrefs.SetInt(DeepGearKey, 1);
                PlayerPrefs.Save();
            }
        }
        if (!endlessMode && rescueStep == RescueStep.Guardian)
        {
            if (bossesDefeated >= GuardianGoal) OpenRescueLift();
            else SpawnEnemy(2, FindObjectiveSpace(OffscreenEntry()));
        }
    }

    private void MoveEnemies(float dt)
    {
        for (int i = 0; i < enemies.Count; i++)
        {
            Enemy enemy = enemies[i];
            UpdateEnemyFeedback(enemy, dt);
            if (enemy.Kind == 2 && enemy.Enraged && FxReady && Random.value < dt * 16f)
                FxEmbers(enemy.Root.position + Vector3.up * 1.1f, 1, Warning, 2.8f);
            Vector3 pull = actor.position - enemy.Root.position;
            if (enemy.Kind == 2 && (UpdateBossVolley(enemy, dt) || UpdateBossSlam(enemy, pull, dt)))
            {
                if (phase != Phase.Playing) return;
                continue;
            }
            if (enemy.Kind is RammerKind or SentinelKind && UpdateWorkshopEnemy(enemy, pull, dt))
            {
                if (phase is Phase.Defeat or Phase.DailyResult) return;
                continue;
            }
            Vector3 direction = enemy.Treasure ? TreasureSteer(enemy, pull) : enemy.Shooter ? ShooterSteer(enemy, pull, dt) : pull.normalized;
            for (int j = 0; j < enemies.Count; j++)
            {
                if (i == j) continue;
                Vector3 away = enemy.Root.position - enemies[j].Root.position;
                float limit = enemy.Size + enemies[j].Size;
                float d = away.sqrMagnitude;
                if (d > .0001f && d < limit * limit) direction += away.normalized * .55f * (1f - Mathf.Sqrt(d) / limit);
            }

            float speed = enemy.Speed * DailyEnemySpeedScale * StatusSpeedFactor(enemy) * EliteSpeedFactor(enemy, dt) * (enemy.InWater ? .7f : 1f);
            enemy.Root.position = MoveAroundProps(enemy.Root.position,
                Vector3.ClampMagnitude(direction, 1.1f) * speed * dt, enemy.Size * .68f);
            if (pull.sqrMagnitude > .005f) enemy.Root.rotation = Quaternion.LookRotation(pull);
            enemy.Step += dt * (enemy.Kind == 2 ? 8 : 13) * StatusSpeedFactor(enemy);
            if (enemy.Motion) PlayLoop(enemy.Motion, "walk");
            else if (enemy.Kind == 1 || (enemy.Kind == 2 && enemy.BossVariant == 2))
            {
                float lift = enemy.Kind == 2 ? .28f : .30f;
                enemy.Visual.localPosition = Vector3.up * (Mathf.Sin(enemy.Step * .42f) * .13f + lift);
                enemy.Visual.localRotation = Quaternion.Euler(Mathf.Sin(enemy.Step * .31f) * 4f, 0f, Mathf.Cos(enemy.Step * .42f) * 5f);
            }
            else if (enemy.Kind == 2 && enemy.BossVariant == 1)
            {
                // Grounded heavy march for Magma Colossus
                enemy.Visual.localPosition = Vector3.up * (Mathf.Abs(Mathf.Sin(enemy.Step * .65f)) * .07f);
                enemy.Visual.localRotation = Quaternion.Euler(Mathf.Cos(enemy.Step * .65f) * 2.5f, 0f, Mathf.Sin(enemy.Step * .65f) * 4f);
            }
            else
            {
                enemy.Visual.localPosition = Vector3.up * (Mathf.Abs(Mathf.Sin(enemy.Step)) * .11f);
                enemy.Visual.localRotation = Quaternion.Euler(Mathf.Cos(enemy.Step) * 4f, 0f, Mathf.Sin(enemy.Step) * 7f);
            }
            if (enemy.Treasure) continue;
            enemy.AttackCooldown -= dt;
            float contact = enemy.Size + .45f;
            if (pull.sqrMagnitude > contact * contact || enemy.AttackCooldown > 0 || hitFlash > .09f) continue;
            enemy.AttackCooldown = .72f;
            DamagePlayer((enemy.Kind == 2 ? 23 : enemy.Kind == 1 ? 13 : 10) + (endlessMode ? elapsed / 60f : 0f));
            if (phase is Phase.Defeat or Phase.DailyResult) return;
        }
    }

    private bool UpdateBossSlam(Enemy enemy, Vector3 pull, float dt)
    {
        const float radius = 2.35f, windup = .83f;
        enemy.SlamCooldown -= dt;
        if (enemy.Windup > 0)
        {
            enemy.Windup -= dt;
            if (enemy.Windup > 0)
            {
                UpdateWarning(enemy.WarningRing, 1f - enemy.Windup / windup, false);
                return true;
            }
            Remove(enemy.WarningRing);
            enemy.WarningRing = null;
            Vector3 slam = enemy.SlamTarget;
            PlayEffect("slam", slam, radius * 2f, () =>
            {
                if (FxReady) FxSlam(slam, radius, Warning);
                else Ring(slam, radius, Warning);
            });
            Shake(.18f, .16f);
            if ((actor.position - enemy.SlamTarget).sqrMagnitude < radius * radius)
                DamagePlayer(29f);
            return true;
        }
        if (enemy.SlamCooldown > 0 || pull.sqrMagnitude > 7f * 7f) return false;
        enemy.SlamCooldown = 4.3f;
        enemy.Windup = windup;
        enemy.SlamTarget = actor.position;
        if (pull.sqrMagnitude > .005f) enemy.Root.rotation = Quaternion.LookRotation(pull);
        enemy.WarningRing = CreateTargetWarning(enemy.SlamTarget, radius, false);
        Sound(bossWarningSound);
        PlayAction(enemy.Motion, "slash", 0f, 1.45f);
        return true;
    }

    private void DamagePlayer(float amount)
    {
        ExpireShield();
        if (hitFlash > .09f || phase != Phase.Playing || elapsed < dashUntil + .05f || elapsed < graceUntil) return;
        amount *= EnemyDamageScale * DailyDamageTakenScale;
        if (soulArmorReduction > 0f && !smokeTesting) amount *= 1f - soulArmorReduction;
        if (shieldCharge > 0f)
        {
            float blocked = Mathf.Min(amount, shieldCharge);
            shieldCharge -= blocked;
            amount -= blocked;
            PixelBurst(actor.position, Mint, 7, .8f);
            if (amount <= 0f)
            {
                hitFlash = .13f;
                return;
            }
        }
        hp = Mathf.Max(0, hp - amount);
        hitFlash = .32f + BenchmarkExtraInvuln;
        Sound(hitSound);
        Shake(.22f, .2f);
        HitStop(.045f);
        TriggerHaptic(32, 210);
        PlayEffect("player_hurt", actor.position, 1.6f, () =>
        {
            FxFlash(actor.position, Coral, 1.4f, .08f);
            EmitHitSparks(actor.position + Vector3.up * .4f, Vector3.zero, false, Coral);
        });
        if (hp > 0)
        {
            if (PlayAction(actorMotion, "hurt")) poseLock = .36f;
            return;
        }
        if (TryRevive()) return;
        if (!PlayAction(actorMotion, "fall", 1f, 1.6f) && actorVisual)
        {
            if (actorMotion) actorMotion.Stop();
            StartCoroutine(Topple(actorVisual, .5f));
        }
        if (!FinishDailyRun(false))
        {
            phase = Phase.Defeat;
            RecordSurvivalTime();
            PayShards(false);
        }
        PlaySfx(defeatSound, .6f, 0f);
    }

    // Code fallback for models without a "fall" clip: tip forward onto the ground and sink a little.
    private System.Collections.IEnumerator Topple(Transform body, float duration, Transform removeAfter = null)
    {
        if (!body) yield break;
        Quaternion start = body.localRotation;
        Vector3 origin = body.localPosition;
        float startedAt = Time.unscaledTime;
        while (body && body.gameObject.activeInHierarchy)
        {
            float t = Time.unscaledTime - startedAt;
            float k = Mathf.SmoothStep(0f, 1f, t / duration);
            // Pitch around the parent's right axis, before the model's yaw correction, so it falls forward.
            body.localRotation = Quaternion.AngleAxis(80f * k, Vector3.right) * start;
            body.localPosition = origin + Vector3.down * (.12f * k);
            if (t >= duration) break;
            yield return null;
        }
        if (!removeAfter || !removeAfter.gameObject.activeInHierarchy) yield break;
        float remaining = 1.15f - (Time.unscaledTime - startedAt);
        if (remaining > 0f) yield return new WaitForSecondsRealtime(remaining);
        if (!removeAfter || !removeAfter.gameObject.activeInHierarchy) yield break;
        dyingBodies.Remove(removeAfter);
        Remove(removeAfter);
    }

    private static readonly Dictionary<EntityId, string> activeLoopClip = new();

    private static bool PlayAction(Animation animation, string name, float startTime = 0f, float speed = 1f)
    {
        if (!animation || !animation.GetClip(name)) return false;
        activeLoopClip.Remove(animation.GetEntityId());
        AnimationState state = animation[name];
        state.wrapMode = WrapMode.ClampForever;
        state.speed = speed;
        state.time = startTime > 0f && state.length > startTime + .5f ? startTime : 0f;
        animation.CrossFade(name, .075f);
        return true;
    }

    private static void PlayLoop(Animation animation, string name)
    {
        if (!animation || !animation.GetClip(name)) return;
        EntityId id = animation.GetEntityId();
        if (animation.IsPlaying(name) && activeLoopClip.TryGetValue(id, out string current) && current == name)
            return;
        if (activeLoopClip.Count > 512) activeLoopClip.Clear();
        activeLoopClip[id] = name;
        animation[name].wrapMode = WrapMode.Loop;
        animation.CrossFade(name, .12f);
    }

    private void MovePickups(float dt)
    {
        for (int i = pickups.Count - 1; i >= 0; i--)
        {
            Pickup gem = pickups[i];
            gem.Age += dt;
            // Never despawn Boss/Elite Treasure Chests when kiting far away; recycle distant XP gems into overflow bank
            if (gem.Kind != PickupKind.Chest && (gem.Root.position - actor.position).sqrMagnitude > 64f * 64f)
            {
                int savedVal = gem.Kind == PickupKind.Experience ? gem.Value : 0;
                Remove(gem.Root);
                pickups.RemoveAt(i);
                if (savedVal > 0 && !smokeTesting && !balanceTesting)
                    DropExperience(actor.position + Random.onUnitSphere is var u ? new Vector3(u.x, 0f, u.z).normalized * 14f : Vector3.forward * 14f, savedVal);
                continue;
            }
            if (!gem.Pulling && gem.Age < .35f)
                gem.Root.position += gem.Launch * (dt * (1f - gem.Age / .35f));
            gem.Spin += dt * (gem.Value >= 3 ? 57f : 88f);
            Vector3 destination = actor.position + Vector3.up * .3f;
            float distance = Vector3.Distance(gem.Root.position, destination);
            // Smart Heal (DRG: Survivor benchmark): keep healing crystals on ground when HP is already 100% full
            bool canMagnet = gem.Kind != PickupKind.Heal || hp < maxHp - .05f;
            if (canMagnet) gem.Pulling |= distance < collectionRange * MagnetScale;
            if (gem.Pulling && (gem.Kind != PickupKind.Heal || hp < maxHp - .05f))
                gem.Root.position = Vector3.MoveTowards(gem.Root.position, destination, dt * 12f * BenchmarkPickupSpeedScale);
            float settle = Mathf.Sin(Mathf.PI * Mathf.Clamp01(gem.Age / .3f)) * .25f;
            if (gem.Kind == PickupKind.Chest)
            {
                gem.Crystal.localPosition = Vector3.up * (settle + Mathf.Sin(gem.Spin * .04f) * .04f);
                gem.Crystal.localRotation = Quaternion.Euler(0f, gem.Spin * .45f, 0f);
                if (Random.value < dt * 3.5f) FxSparkle(gem.Root.position + Vector3.up * .35f, 1, Gold, .55f);
            }
            else
            {
                gem.Crystal.localPosition = Vector3.up * (settle + Mathf.Sin(gem.Spin * .024f) * .03f);
                gem.Crystal.localRotation = Quaternion.Euler(12f, gem.Spin, 16f);
            }
            if (distance > .43f) continue;
            if (gem.Kind == PickupKind.Heal && hp >= maxHp - .05f) continue;
            if (gem.Kind != PickupKind.Experience)
            {
                Remove(gem.Root);
                pickups.RemoveAt(i);
                CollectSpecial(gem);
                if (phase != Phase.Playing) return;
                continue;
            }
            int gained = DailyExperience(gem.Value);
            experience += gained;
            recentExperience = elapsed < experienceDisplayUntil ? recentExperience + gained : gained;
            experienceDisplayUntil = elapsed + 1.3f;
            if (!endlessMode && chapter == 0 && rescueStep == RescueStep.Signal) rescuedShards += gem.Value;
            Remove(gem.Root);
            pickups.RemoveAt(i);
            PlayCollectSound();
            PlayEffect("pickup", actor.position, .9f, () => FxSparkle(actor.position, 1, Mint, .3f));
            if (experience < nextExperience || phase == Phase.Upgrade) continue;
            RollOffers();
            phase = Phase.Upgrade;
            PlayJingle(levelUpJingle, .55f);
            return;
        }
    }

    private const int MaxLooseGems = 200;
    private Pickup overflowGem;

    private void DropExperience(Vector3 origin, int value)
    {
        // Past the gem cap, new experience piles into one big gem instead of adding objects.
        if (pickups.Count >= MaxLooseGems)
        {
            if (overflowGem != null && pickups.Contains(overflowGem))
            {
                overflowGem.Value += value;
                return;
            }
            DropExperience(origin, value, true);
            return;
        }
        DropExperience(origin, value, false);
    }

    private void DropExperience(Vector3 origin, int value, bool overflow)
    {
        Color color = value >= 8 || overflow ? Gold : value >= 3 ? new(.76f, .54f, 1f) :
            value == 2 ? new(.39f, .77f, 1f) : Mint;
        float size = overflow ? .62f : value >= 8 ? .51f : value >= 3 ? .36f : value == 2 ? .28f : .20f;
        var root = new GameObject("Experience crystal").transform;
        root.position = origin + Vector3.up * .21f;
        Transform crystal = Shape("Faceted mineral", PrimitiveType.Sphere, Vector3.zero,
            new(size * .72f, size * 1.24f, size * .72f), color, root);
        var mesh = crystal.GetComponent<MeshFilter>();
        mesh.sharedMesh = experienceCrystalMesh;
        if (value >= 3 || overflow)
        {
            Transform side = Shape("Mineral facet", PrimitiveType.Sphere, new(size * .53f, -.015f, 0),
                new(size * .35f, size * .68f, size * .4f), Color.Lerp(color, Text, .29f), crystal);
            side.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
            side.localScale = new Vector3(.45f, .58f, .53f);
            side.localPosition = new Vector3(.58f, -.14f, 0);
        }
        Vector2 scatter = Random.insideUnitCircle * 1.1f;
        var gem = new Pickup { Root = root, Crystal = crystal, Value = value, Spin = Random.Range(0f, 360f),
            Launch = new Vector3(scatter.x, 0f, scatter.y) };
        pickups.Add(gem);
        if (overflow) overflowGem = gem;
    }

    private static Mesh CreateExperienceCrystal()
    {
        Vector3[] points = { Vector3.up * .66f, Vector3.down * .56f,
            new(.48f, 0f, 0f), new(0f, 0f, .48f), new(-.48f, 0f, 0f), new(0f, 0f, -.48f) };
        var vertices = new List<Vector3>(24);
        for (int i = 0; i < 4; i++)
        {
            Vector3 edge = points[2 + i];
            Vector3 next = points[2 + (i + 1) % 4];
            vertices.Add(points[0]); vertices.Add(next); vertices.Add(edge);
            vertices.Add(points[1]); vertices.Add(edge); vertices.Add(next);
        }
        var triangles = new int[vertices.Count];
        for (int i = 0; i < triangles.Length; i++) triangles[i] = i;
        var mesh = Owned(new Mesh { name = "Faceted experience crystal", vertices = vertices.ToArray(), triangles = triangles });
        mesh.RecalculateNormals();
        return mesh;
    }

    private void ChooseUpgrade(int choice)
    {
        if (phase != Phase.Upgrade) return;
        if (chestJackpotChoice)
        {
            chestJackpotChoice = chestChoice = false;
            if (experience >= nextExperience) RollOffers();
            else phase = Phase.Playing;
            return;
        }
        if (choice < 0 || choice >= offers.Count) return;
        milestoneCoreOfferActive = false;
        ApplyOffer(offers[choice]);
        if (chestChoice || coreAwakeningChoice)
        {
            chestChoice = false;
            coreAwakeningChoice = false;
            if (experience >= nextExperience) RollOffers();
            else phase = Phase.Playing;
            return;
        }
        experience -= nextExperience;
        level++;
        if (level >= 3 && !dailyRun.HasValue) UnlockHeroExclusiveMastery();
        nextExperience += endlessMode ? 3 + level / 3 + level * level / 50 : 3 + level / 4;
        PlayEffect("levelup", actor.position, 3f, () =>
        {
            LevelUpPillar(actor.position);
            FxSparkle(actor.position, 18, Gold, 1.1f);
            FxLater(.1f, () => FxShockwave(actor.position, 3.2f, Gold, .4f, .35f));
        });
        if (experience >= nextExperience)
        {
            RollOffers();
            return;
        }
        phase = Phase.Playing;
    }

    private void Ring(Vector3 position, float radius, Color color)
    {
        if (FxReady)
        {
            FxShockwave(position, radius, color);
            return;
        }
        var root = RentCircle(position, color);
        effects.Add(new Effect { Root = root, Life = .28f, MaxLife = .28f, Radius = radius, Ring = true, Pool = "ring" });
    }

    private Transform MakeCircle(Vector3 position, Color color)
    {
        var root = new GameObject("Shockwave").transform;
        root.position = position;
        const int segments = 24;
        for (int i = 0; i < segments; i++)
        {
            float angle = i * 2 * Mathf.PI / segments;
            var shard = Shape("Arc", PrimitiveType.Cube, new(Mathf.Sin(angle), .055f, Mathf.Cos(angle)),
                new(.20f, .05f, .065f), color, root);
            shard.localRotation = Quaternion.Euler(0, i * 360f / segments, 0);
        }
        return root;
    }

    private void Spark(Vector3 position, Color color, float radius = 2f)
    {
        Transform root = Rent("shards", () =>
        {
            var shards = new GameObject("Hit shards").transform;
            for (int i = 0; i < 5; i++)
            {
                float angle = i * 72 * Mathf.Deg2Rad;
                Rock(new Vector3(Mathf.Sin(angle), .7f, Mathf.Cos(angle)) * .33f, .22f, shards, color);
            }
            return shards;
        });
        root.SetPositionAndRotation(position, Quaternion.identity);
        Material paint = Paint(color);
        foreach (Transform shard in root) shard.GetComponent<Renderer>().sharedMaterial = paint;
        root.localScale = new Vector3(.28f, 1f, .28f);
        effects.Add(new Effect { Root = root, Life = .2f, MaxLife = .2f, Radius = radius, Ring = true, Pool = "shards" });
    }

    private void PixelBurst(Vector3 position, Color color, int count, float spread)
    {
        for (int i = 0; i < count; i++)
        {
            float angle = i * (Mathf.PI * 2f / count);
            Vector3 outward = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            float size = .095f + (i % 3) * .048f;
            Transform chip = PooledShape("spark", "Pixel spark", PrimitiveType.Cube,
                position + outward * (.24f * spread) + Vector3.up * .55f,
                new(size, size, .04f), i % 3 == 0 ? Color.Lerp(color, Color.white, .72f) : color);
            chip.rotation = view.transform.rotation;
            float life = .14f + (i % 3) * .05f;
            effects.Add(new Effect
            {
                Root = chip, Life = life, MaxLife = life, Pool = "spark",
                Drift = outward * (spread * 2.9f) + Vector3.up * (.35f + i % 3 * .35f)
            });
        }
    }

    private void Beam(Vector3 from, Vector3 to, Color color)
    {
        Vector3 delta = to - from;
        var root = PooledShape("beam", "Lightning", PrimitiveType.Cube, (from + to) / 2 + Vector3.up * .55f,
            new(.12f, .08f, Mathf.Max(.08f, delta.magnitude)), color);
        if (delta.sqrMagnitude > .001f) root.rotation = Quaternion.LookRotation(delta);
        effects.Add(new Effect { Root = root, Life = .115f, MaxLife = .115f, Pool = "beam" });
    }

    private void MoveEffects(float dt)
    {
        MoveLevelPillar(dt);
        MoveFxKit(dt);
        MoveWeaponTrails(dt);
        MoveImpacts(dt);
        MoveSpriteEffects(dt);
        for (int i = effects.Count - 1; i >= 0; i--)
        {
            var effect = effects[i];
            effect.Life -= dt;
            effect.Root.position += effect.Drift * dt;
            if (effect.Ring)
            {
                float t = 1 - effect.Life / effect.MaxLife;
                float radius = Mathf.Lerp(.28f, effect.Radius, Mathf.Clamp01(t * 1.6f));
                effect.Root.localScale = new Vector3(radius, 1f, radius);
            }
            if (effect.Life > 0) continue;
            ReleaseEffect(effect);
            effects.RemoveAt(i);
        }
    }

    private bool IsHeroAvailable(int index)
    {
        if (index < 0 || index >= Roster.Length) return false;
        if (TestBuild && !smokeTesting) return true; // smoke tests still check the real locks
        if (!IsHeroOwned(index)) return false;
        if (HeroUnlocks[index].Shards > 0) return true;
        Hero hero = Roster[index];
        return clearedChapters >= hero.MapsRequired && (!hero.NeedsDeepMedal || deepGearUnlocked);
    }

    private void Select(int i)
    {
        if (!IsHeroAvailable(i)) return;
        bool alreadyShown = i == MenuHeroIndex && phase == Phase.Menu && actorVisual;
        lockedHeroPreview = -1;
        selection = i;
        if (!alreadyShown) ShowMenu();
    }

    private void PreviewHero(int index)
    {
        if (IsHeroAvailable(index)) Select(index);
        else if (lockedHeroPreview != index)
        {
            lockedHeroPreview = index;
            ShowMenu();
        }
    }

    private void OnGUI()
    {
        if (modelShowcase) return;
        if (balanceTesting && Event.current.type is not (EventType.Layout or EventType.Repaint)) return;
        GetGuiLayout(out float scale, out Vector2 offset, out guiSafeBounds);
        GUI.matrix = Matrix4x4.TRS(new Vector3(offset.x, offset.y, 0), Quaternion.identity, Vector3.one * scale);
        guiScale = scale;
        guiOffsetX = offset.x;
        guiOffsetY = offset.y;
        guiScreenBounds = new Rect(-offset / scale, new Vector2(Screen.width, Screen.height) / scale);
        if (phase == Phase.Menu) { DrawMenu(); return; }
        if (phase == Phase.Loadout) { DrawLoadout(); return; }
        if (phase == Phase.Meta) { DrawMetaShop(); return; }
        if (phase == Phase.Achievements) { DrawAchievements(); return; }
        if (phase == Phase.Collection) { DrawCollection(); return; }
        if (phase == Phase.Skills) { DrawSkillLoadout(); return; }
        if (phase == Phase.Settings) { DrawSettingsScreen(); return; }
        if (phase == Phase.Leaderboard) { DrawLeaderboardScreen(); return; }
        if (phase == Phase.Briefing) { DrawBriefing(); return; }
        if (phase == Phase.RescueComplete) { DrawRescueEnding(); return; }

        float lowHealth = phase == Phase.Playing && hp > 0f && hp < maxHp * .3f
            ? (1f - hp / (maxHp * .3f)) * (.35f + .25f * Mathf.Sin(Time.unscaledTime * 7f)) : 0f;
        DrawHurtVignette(Mathf.Max(hitFlash / .32f, lowHealth));
        DrawDamageNumbers(scale, offset.x, offset.y);
        DrawCasualHud();
        if (phase == Phase.DailyResult) { DrawDailyResult(); return; }
        DrawDailyHud();
        if (!endlessMode) DrawRescueObjective();
        if (phase == Phase.Playing)
        {
            DrawBanner();
            DrawMobileControls();
        }
        if (phase == Phase.Upgrade) DrawCasualUpgrades();
        if (phase == Phase.Paused)
        {
            Panel("일시 정지", "전열을 가다듬고 다시 광산으로 복귀하세요.");
            if (Button(new(432, 364, 132, 50), "계속하기", Mint, Ink)) phase = Phase.Playing;
            if (Button(new(574, 364, 132, 50), "환경 설정", new(.19f, .24f, .33f), Gold)) OpenSettingsMenu(Phase.Paused);
            if (Button(new(716, 364, 132, 50), "본부로 귀환", new(.19f, .24f, .33f), Text)) ShowMenu();
            if (view.TryGetComponent<CrystalBloom>(out var bloom) && bloom.Available &&
                Button(new(286, 464, 110, 38), bloom.IsOn ? "빛번짐 ON" : "빛번짐 OFF", new(.19f,.24f,.33f), bloom.IsOn ? Mint : Text))
                bloom.Toggle();
            if (Button(new(404, 464, 110, 38), ShakeEnabled ? "흔들림 ON" : "흔들림 OFF", new(.19f,.24f,.33f), ShakeEnabled ? Mint : Text))
                ToggleShake();
            if (Button(new(522, 464, 110, 38), FxOpacityLabel, new(.19f,.24f,.33f), FxOpacityIndex > 0 ? Gold : Text))
                CycleFxOpacity();
            if (Button(new(640, 464, 110, 38), DamageNumberLabel, new(.19f,.24f,.33f), DamageNumberMode > 0 ? Gold : Text))
                CycleDamageNumberMode();
            if (Button(new(758, 464, 110, 38), audioEnabled ? $"음량 {Mathf.RoundToInt(MasterVolume * 100)}%" : "음소거", new(.19f,.24f,.33f), Text))
            {
                if (!audioEnabled) audioEnabled = true;
                else CycleVolume();
            }
            if (Button(new(876, 464, 110, 38), $"{TargetFps} FPS", new(.19f,.24f,.33f), TargetFps >= 120 ? Mint : Text))
                CycleTargetFps();
            DrawPauseBuild();
        }
        if (phase == Phase.Victory) DrawVictory();
        if (phase == Phase.Defeat) DrawRunSummaryScreen(false);
    }

    private void DrawMenu()
    {
        Fill(new(guiScreenBounds.xMin, guiScreenBounds.yMin, 690 - guiScreenBounds.xMin, guiScreenBounds.height), new(.032f,.049f,.076f,.96f));
        Fill(new(690, guiScreenBounds.yMin, 1, guiScreenBounds.height), new(.31f,.47f,.50f,.55f));
        if (menuLogo) GUI.DrawTexture(new Rect(58, 34, 88, 88), menuLogo, ScaleMode.ScaleToFit, true);
        float titleX = menuLogo ? 158f : 62f;
        Label(new(titleX, 31, 500, 24), "CRYSTAL SURVIVOR  ·  SOULSTONE EDITION", 18, Mint, true);
        Label(new(titleX - 4f, 56, 510, 76), "수정 광산", 62, Text, true);
        Label(new(62, 138, 606, 26), "14인의 탐사대원 · 6슬롯 액티브와 무제한 패시브로 심연을 돌파하세요.", 16, Muted);
        for (int i = 0; i < Roster.Length; i++)
        {
            Hero h = Roster[i];
            bool available = IsHeroAvailable(i);
            bool selected = MenuHeroIndex == i;
            int col = i % 2;
            int line = i / 2;
            Rect row = new(62 + col * 286, 170 + line * 47, 276, 42);
            Color background = selected ? h.Color : new Color(.10f, .14f, .21f);
            Color foreground = selected ? Ink : available ? Text : Muted;
            if (Button(row, "", background, foreground)) PreviewHero(i);
            Rect iconBox = new(row.x + 5, row.y + 4, 34, 34);
            RoundFill(iconBox, selected ? new Color(.06f, .09f, .15f, .85f) : Fade(h.Color, available ? .22f : .08f), 9f);
            if (!DrawIcon($"portrait_{i}", new Rect(iconBox.x + 1, iconBox.y + 1, 32, 32), available ? 1f : .42f))
            {
                Texture2D heroBadge = GetHeroGlyphIcon(i);
                if (heroBadge)
                {
                    Color prev = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, available ? 1f : .4f);
                    GUI.DrawTexture(new Rect(row.x + 6, row.y + 6, 30, 30), heroBadge, ScaleMode.ScaleToFit, true);
                    GUI.color = prev;
                }
            }
            Label(new(row.x + 45, row.y + 3, 195, 20), h.Name, 15, foreground, true);
            string sub = available ? $"{HeroClassSpecs[i].Archetype} · {h.Power}" : HeroLockText(i);
            Label(new(row.x + 45, row.y + 22, 224, 17), sub, 11, selected ? Ink : Muted);
            DrawHeroStamp(row, i);
            DrawHeroFeatStars(row, i);
        }
        DrawDifficultyPicker();
        bool canDeploy = CanDeployMenuHero;
        if (Button(new(62, 565, 250, 59), "스토리 출격", Mint, Ink, canDeploy)) phase = Phase.Briefing;
        if (Button(new(330, 565, 170, 59), "", Gold, Ink)) OpenMetaMenu();
        Label(new(330, 571, 170, 25), "영구 강화", 18, Ink, true, TextAnchor.MiddleCenter);
        Label(new(330, 596, 170, 20), $"수정 조각 {ShardBank:N0}", 13, Ink, false, TextAnchor.MiddleCenter);
        if (Button(new(510, 565, 106, 59), "업적", new(.19f,.24f,.33f), Text)) OpenAchievements();
        if (EndlessUnlocked)
        {
            if (Button(new(62, 638, 250, 44), "심층 무한 모드", new(.19f,.24f,.33f), Text, canDeploy)) Begin(true);
            if (BestSurvival > 0f) Label(new(62, 688, 250, 22), $"{DifficultyName}  ·  최고 생존 {Clock(BestSurvival)}", 13, Mint, true, TextAnchor.MiddleCenter);
        }
        else Label(new(62, 638, 265, 44), "5구역 클리어 후 심층 무한 모드 해금", 15, Muted);
        if (Button(new(330, 638, 67, 44), "장비", new(.19f,.24f,.33f), Text))
            OpenLoadoutMenu();
        if (!smokeTesting && !balanceTesting && Button(new(403, 638, 67, 44), "도감", new(.19f,.24f,.33f), Text))
            OpenCollection();
        if (!smokeTesting && !balanceTesting && Button(new(476, 638, 67, 44), "랭킹", new(.19f,.24f,.33f), Gold))
            OpenLeaderboard(Phase.Menu);
        if (Button(new(549, 638, 67, 44), "설정", new(.19f,.24f,.33f), TargetFps >= 120 ? Mint : Text))
            OpenSettingsMenu(Phase.Menu);
        Card(new(744, 298, 480, 402), new(.035f,.055f,.09f,.95f), 20f);
        DrawMenuHeroDetails(MenuHeroIndex);
        Label(new(766, 478, 436, 22), "스토리 맵 선택", 15, Mint, true);
        for (int i = 0; i < Chapters.Length; i++)
        {
            bool available = IsChapterAvailable(i);
            Rect row = new(766, 502 + i * 30, 436, 24);
            var background = i == chapter ? new Color(.18f,.33f,.35f) : new Color(.11f,.16f,.23f);
            if (available)
            {
                if (Button(row, "", background, Text)) SelectChapter(i);
            }
            else Fill(row, background);
            Label(new(row.x + 15, row.y, 304, row.height), $"{i + 1}맵  {Chapters[i].Map}",
                19, available ? Text : Muted, i == chapter);
            string status = i < clearedChapters ? "클리어" : available ? (i == chapter ? "선택됨" : "입장 가능") : "잠김";
            Label(new(row.x + 318, row.y, 103, row.height), status, 15, available ? Mint : Muted,
                false, TextAnchor.MiddleRight);
        }
        DrawDailyButton(new(744, 28, 480, 112));
    }

    private void DrawLoadout() => DrawEnhancedLoadout();

    private void DrawBriefing()
    {
        Fill(guiScreenBounds, new(.018f,.027f,.049f,.86f));
        Card(new(256, 162, 768, 392), new(.06f,.104f,.15f), 24f);
        RoundFill(new(298, 192, 184, 30), new(.11f, .22f, .27f), 15f);
        Label(new(298, 192, 184, 30), $"{chapter + 1}구역 · {CurrentChapter.Map}", 14, Mint, true, TextAnchor.MiddleCenter);
        Label(new(492, 192, 220, 30), "지상 관제소 브리핑", 14, Fade(Text, .7f), true);
        Label(new(832, 192, 148, 30), DifficultyName, 15, Gold, true, TextAnchor.MiddleRight);
        Label(new(298, 232, 684, 58), CurrentChapter.Title, 42, Text, true);
        Label(new(298, 300, 684, 52), CurrentChapter.Opening, 20, Text, wrap: true);
        Label(new(298, 356, 684, 50), CurrentChapter.Reply, 18, Muted, wrap: true);
        RoundFill(new(298, 412, 684, 34), new(.12f, .17f, .24f), 10f);
        Label(new(312, 412, 656, 34), HazardBriefing(chapter), 14, Gold);
        if (Button(new(298, 468, 240, 54), "작전 시작", Mint, Ink)) Begin();
        if (Button(new(552, 468, 168, 54), "대원 선택으로", new(.19f,.24f,.33f), Text)) phase = Phase.Menu;
    }

    private void DrawRescueObjective()
    {
        string preparation = chapter switch
        {
            0 => relay ? "비상 발전기 가동" : $"비상 전원용 수정   {Mathf.Min(rescuedShards, RescueShardGoal)}/{RescueShardGoal}",
            1 => $"중계기 복구   {relaysRestored}/{RelayLocations.Length}",
            2 => $"봉쇄 장치 충전   {Mathf.CeilToInt(Mathf.Max(0, SealHoldTime - elapsed))}초",
            3 => $"공방의 적 처치   {Mathf.Min(kills, WorkshopKillGoal)}/{WorkshopKillGoal}",
            FloodgateChapter => $"수문 차단   {relaysRestored}/{FloodgateLocations.Length}",
            _ => $"균열 안정화   {relaysRestored}/{RiftLocations.Length}"
        };
        string destination = chapter switch
        {
            0 => "구조 승강기", 1 => "배수로 출구", 2 => "임시 봉쇄 장치",
            3 => "채굴기 차단기", FloodgateChapter => "비상 배수구", _ => "최종 봉쇄 장치"
        };
        string bossName = chapter is 2 or 3 && magmaBossModel ? "용암 거신"
            : chapter == RiftChapter && bossesDefeated >= 1 && riftBossModel ? "균열 집정관"
            : "수정 골렘";
        string goal = rescueStep switch
        {
            RescueStep.Signal => preparation,
            RescueStep.Guardian => $"{bossName} 처치   {bossesDefeated}/{GuardianGoal}",
            _ => liftProgress > 0f ? "승강기 호출 중" : $"{destination}까지   {Mathf.CeilToInt(Vector3.Distance(actor.position, rescueLift.position))}m"
        };
        string radio = rescueStep switch
        {
            RescueStep.Signal when chapter == 0 && relay => "발전기 원 안에 머물러 비상 전원을 켜세요.",
            RescueStep.Signal when chapter == 0 => "적이 떨어뜨린 수정을 모아 발전기를 찾으세요.",
            RescueStep.Signal when chapter == 1 => "관제소  |  중계기 표시 안에서 잠시 버티세요.",
            RescueStep.Signal when chapter == 2 => "관제소  |  충전이 끝날 때까지 버티세요.",
            RescueStep.Signal when chapter == 3 => "관제소  |  채굴기 주변을 확보하세요.",
            RescueStep.Signal when chapter == FloodgateChapter => "수문 안에서 버티고 붉은 역류 구간을 피하세요.",
            RescueStep.Signal => "관제소  |  표시 안에서 각 균열을 안정화하세요.",
            RescueStep.Guardian => $"관제소  |  {bossName}이(가) 깨어났습니다.",
            RescueStep.Lift when chapter == 0 => "승강기 원 안에서 구조 승강기를 호출하세요.",
            RescueStep.Lift when chapter == 1 => "관제소  |  배수로가 열렸습니다. 아래층으로 가세요.",
            RescueStep.Lift when chapter == 3 => "관제소  |  차단기까지 가서 채굴기를 멈추세요.",
            RescueStep.Lift when chapter == FloodgateChapter => "관제소  |  비상 배수구로 이동하세요.",
            RescueStep.Lift when chapter == 4 => "관제소  |  최종 봉쇄 장치로 가서 균열을 닫으세요.",
            _ => "관제소  |  장치까지 가서 수정 심장을 봉쇄하세요."
        };
        float left = guiSafeBounds.xMin;
        float y = guiSafeBounds.yMax - (ShowTouchOverlay ? 390f : 122f);
        Fill(new(left + 26, y, 380, 96), new(.029f,.045f,.073f,.93f));
        Fill(new(left + 26, y, 4, 96), Mint);
        Label(new(left + 44, y + 6, 340, 23), $"{CurrentChapter.Map}   ·   단계 {(int)rescueStep + 1}/3", 14, Mint, true);
        Label(new(left + 44, y + 29, 340, 32), goal, 22, Text, true);
        Label(new(left + 44, y + 62, 340, 24), radio, 14, Muted);

        Transform target = rescueStep == RescueStep.Lift ? rescueLift : relay;
        if (!target) return;
        Vector2 point = WorldToGui(target.position + Vector3.up * 1.6f, out _);
        float markerX = Mathf.Clamp(point.x, left + 88, guiSafeBounds.xMax - 90);
        float markerY = Mathf.Clamp(point.y, guiSafeBounds.yMin + 124, guiSafeBounds.yMax - 145);
        Rect marker = new(markerX - 81, markerY - 13, 162, 27);
        Fill(marker, Ink);
        string markerTitle = chapter switch
        {
            0 => "비상 발전기", RiftChapter => $"균열 {relaysRestored + 1}",
            FloodgateChapter => $"수문 {relaysRestored + 1}", _ => $"중계기 {relaysRestored + 1}"
        };
        string arrow = point.x < markerX ? "◀ " : point.x > markerX ? "▶ " : point.y < markerY ? "▲ " : point.y > markerY ? "▼ " : "";
        int meters = Mathf.CeilToInt(Vector3.Distance(actor.position, target.position));
        Label(marker, $"{arrow}{(relay ? markerTitle : destination)}   {meters}m", 14, relay ? Gold : Mint, true, TextAnchor.MiddleCenter);
    }

    private void DrawRescueEnding()
    {
        Fill(guiScreenBounds, new(.018f,.027f,.049f,.84f));
        Fill(new(292, 174, 696, 371), new(.06f,.104f,.15f));
        bool final = chapter == Chapters.Length - 1;
        Label(new(332, 202, 460, 32), $"{chapter + 1}맵  {CurrentChapter.Map}   ·   작전 종료", 19, Mint, true);
        Label(new(802, 202, 146, 32), DifficultyName, 15, Mint, true, TextAnchor.MiddleRight);
        Label(new(330, 236, 620, 66), chapter == RiftChapter ? "광산 봉쇄 완료" : CurrentChapter.Title, 42, Text, true);
        Label(new(332, 307, 616, 46), CurrentChapter.Ending, 20, Text, wrap: true);
        Label(new(332, 356, 616, 54), CurrentChapter.Closing, 20, Muted, wrap: true);
        string reward = chapter switch
        {
            1 => $"{Gear[chapter + 1].Name} · 수정 사수",
            3 => $"{Gear[chapter + 1].Name} · 공방 공병",
            RiftChapter => $"{Gear[chapter + 1].Name} · 저수 터널 · 심층 무한 생존",
            FloodgateChapter => "저수 터널 복구 완료",
            _ => Gear[chapter + 1].Name
        };
        int skillCount = 0;
        foreach (var skill in SkillCatalog)
            if (skill.Maps == chapter + 1) skillCount++;
        string skillReward = skillCount > 0 ? $" · 공용 스킬 {skillCount}종" : "";
        Label(new(332, 404, 616, 26), final ? $"{reward}   ·   {ShardLine}" : $"클리어 보상   {reward}{skillReward}   ·   {ShardLine}", 14, Mint, true);
        if (final)
        {
            if (Button(new(332, 435, 266, 54), "심층 무한 모드", Mint, Ink)) Begin(true);
            if (Button(new(614, 435, 242, 54), "본부로 귀환", new(.19f,.24f,.33f), Text)) ShowMenu();
        }
        else if (chapter == RiftChapter)
        {
            if (Button(new(332, 435, 174, 54), "다음 구역으로", Mint, Ink)) NextAfterEnding();
            if (Button(new(518, 435, 198, 54), "심층 무한 모드", Mint, Ink)) Begin(true);
            if (Button(new(728, 435, 150, 54), "본부로 귀환", new(.19f,.24f,.33f), Text)) ShowMenu();
        }
        else
        {
            if (Button(new(332, 435, 266, 54), "다음 구역으로", Mint, Ink)) NextAfterEnding();
            if (Button(new(614, 435, 242, 54), "본부로 귀환", new(.19f,.24f,.33f), Text)) ShowMenu();
        }
    }

    private void Panel(string title, string body)
    {
        Fill(guiScreenBounds, new(.018f,.027f,.049f,.79f));
        Card(new(414,225,452,227), PanelColor, 24);
        Label(new(426,242,428,66), title, 42, Text, true, TextAnchor.MiddleCenter);
        Label(new(426,304,428,38), body, 18, Muted, false, TextAnchor.MiddleCenter);
    }

    // Full-screen overlays and hairlines stay square; every other box is drawn rounded.
    private static void Fill(Rect rect, Color color)
    {
        bool square = rect.width >= 1280f || rect.height >= 720f || Mathf.Min(rect.width, rect.height) < 4f;
        if (!square)
        {
            RoundFill(rect, color, Mathf.Min(14f, Mathf.Min(rect.width, rect.height) * .5f));
            return;
        }
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private static void Bar(Rect rect, float ratio, Color color)
    {
        Fill(rect, new(.21f,.27f,.35f));
        rect.width *= Mathf.Clamp01(ratio);
        Fill(rect, color);
    }

    private void Label(Rect rect, string label, int size, Color color, bool strong = false, TextAnchor anchor = TextAnchor.MiddleLeft, bool wrap = false)
    {
        int key = size | (strong ? 1 << 10 : 0) | (wrap ? 1 << 11 : 0) | ((int)anchor << 12);
        if (!labelStyles.TryGetValue(key, out GUIStyle style))
        {
            style = new GUIStyle(GUI.skin.label)
            {
                font = uiFont,
                fontSize = size,
                alignment = anchor,
                wordWrap = wrap,
                fontStyle = strong ? FontStyle.Bold : FontStyle.Normal
            };
            labelStyles.Add(key, style);
        }
        style.normal.textColor = color;
        if (wrap) label = WrapWords(label, style, rect.width);
        GUI.Label(rect, label, style);
    }

    private bool Button(Rect rect, string label, Color background, Color foreground, bool enabled = true)
    {
        if (!enabled)
        {
            RoundFill(rect, new(.19f, .24f, .33f), Mathf.Min(rect.height * .5f, 22f));
            Label(rect, label, 20, Muted, true, TextAnchor.MiddleCenter);
            return false;
        }
        bool hover = rect.Contains(Event.current.mousePosition);
        float radius = Mathf.Min(rect.height * .5f, 22f);
        Rect face = new(rect.x, rect.y - (hover ? 2f : 0f), rect.width, rect.height);
        RoundFill(new Rect(rect.x, rect.y + 4f, rect.width, rect.height), Shadow, radius);
        RoundFill(face, hover ? Color.Lerp(background, Text, .15f) : background, radius);
        var style = buttonStyle ??= new GUIStyle(GUIStyle.none)
        {
            font = uiFont,
            fontSize = 20,
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold
        };
        style.normal.textColor = foreground;
        style.hover.textColor = foreground;
        style.active.textColor = foreground;
        bool clicked = GUI.Button(face, label, style);
        if (clicked) PlayClick();
        return clicked;
    }

    private void SavePreview(string file)
    {
        const int width = 1280, height = 720;
        var target = RenderTexture.GetTemporary(width, height, 24);
        var previous = RenderTexture.active;
        var previousTarget = view.targetTexture;
        var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
        try
        {
            view.targetTexture = target;
            view.Render();
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            // Keep test screenshots out of the shipped build root.
            string folder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Captures");
            System.IO.Directory.CreateDirectory(folder);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, file), texture.EncodeToPNG());
        }
        finally
        {
            view.targetTexture = previousTarget;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Destroy(texture);
        }
    }

    private System.Collections.IEnumerator SmokeTest()
    {
        yield return null;
        clearedChapters = 0;
        chapter = 0;
        equippedGear = 0;
        legacyEndless = false;
        deepGearUnlocked = false;
        equippedSkills[0] = equippedSkills[1] = -1;
        selection = 0;
        effectSheets.Clear();
        ShowMenu();
        bool capture = Array.IndexOf(Environment.GetCommandLineArgs(), "--crystal-capture") >= 0;
        if (capture)
        {
            yield return new WaitForEndOfFrame();
            SavePreview("CrystalSurvivor-menu.png");
            Begin();
            for (int i = 0; i < 7; i++)
            {
                float angle = i * .82f;
                SpawnEnemy(i % 2, new Vector3(Mathf.Sin(angle) * 7.6f, 0, Mathf.Cos(angle) * 5.7f));
            }
            SpawnEnemy(2, new(0, 0, 6.5f));
            yield return new WaitForSecondsRealtime(.35f);
            yield return new WaitForEndOfFrame();
            SavePreview("CrystalSurvivor-preview.png");
        }
        try
        {
            if (!IsChapterAvailable(0) || IsChapterAvailable(1) || EndlessUnlocked || !IsGearAvailable(0) || IsGearAvailable(1))
                throw new Exception("Fresh campaign lock state failed");
            if (!IsHeroAvailable(4) || IsHeroAvailable(5) || IsHeroAvailable(6) || IsHeroAvailable(7))
                throw new Exception("Fresh character locks failed");
            if (!IsSkillAvailable(0) || !IsSkillAvailable(1) || IsSkillAvailable(2) || IsSkillAvailable(11))
                throw new Exception("Fresh skill locks failed");
            Select(5);
            if (selection != 0) throw new Exception("A locked character could be selected");
            SelectChapter(4);
            EquipGear(6);
            if (chapter != 0 || equippedGear != 0) throw new Exception("Locked map or gear selection failed");
            TestDwarfRig(capture);
            for (int i = 0; i < Roster.Length; i++)
            {
                if (!IsHeroAvailable(i) || Roster[i].SourceModel == DwarfModel) continue;
                Select(i);
                Begin();
                if (!actorVisual || hp != Roster[i].Health) throw new Exception("Character selection failed");
                if (!actorMotion || !actorMotion.GetClip("idle") || !actorMotion.GetClip("run") || !actorMotion.GetClip("hurt"))
                    throw new Exception("Tripo animation import failed for " + Roster[i].Name);
                if (!actorMotion.IsPlaying("idle")) throw new Exception("Idle animation failed for " + Roster[i].Name);
                weaponTimer = 1;
                Tick(.1f, Vector3.right);
                if (actor.position.x <= 0) throw new Exception("Movement failed");
                if (Vector3.Dot(actorVisual.TransformDirection(Vector3.left), Vector3.right) < .99f)
                    throw new Exception("The imported model did not face the movement direction");
                if (!actorMotion.IsPlaying("run")) throw new Exception("Run animation failed for " + Roster[i].Name);
                if (shots.Count == 0 && ActiveFxCount == 0 && orbitRings.Count == 0)
                {
                    var close = enemies[0];
                    close.Root.position = actor.position + Vector3.right * 1.5f;
                    weaponTimer = 0;
                    Tick(.01f, Vector3.zero);
                }
                if (shots.Count == 0 && ActiveFxCount == 0 && orbitRings.Count == 0) throw new Exception("Auto attack failed");
            }
            for (int i = 0; i < 4; i++)
            {
                SpawnEnemy(0, actor.position);
                Hurt(enemies[^1], 1000);
            }
            MovePickups(.1f);
            if (phase != Phase.Upgrade) throw new Exception("Experience upgrade failed");
            if (offers.Count != 3) throw new Exception("Level-up did not offer three choices");
            ChooseUpgrade(0);
            if (phase != Phase.Playing || level != 2) throw new Exception("The level-up choice was not applied");
            experience = nextExperience;
            phase = Phase.Upgrade;
            RollOffers();
            int skillRank = SkillRank(1);
            ApplySkillUpgrade(1);
            if (SkillRank(1) != skillRank + 1) throw new Exception("The level-up skill was not learned");
            ChooseUpgrade(0);
            if (phase != Phase.Playing || level != 3) throw new Exception("Upgrade selection failed");
            // Enough experience for two levels at once must chain straight into a second level-up.
            experience = nextExperience + (nextExperience + 3 + (level + 1) / 4);
            phase = Phase.Upgrade;
            RollOffers();
            ChooseUpgrade(0);
            if (phase != Phase.Upgrade || level != 4) throw new Exception("Overflow experience did not chain a second level-up");
            ChooseUpgrade(0);
            if (phase != Phase.Playing || level != 5) throw new Exception("Chained level-up did not finish");
            Begin();
            var initialSections = terrain.Count;
            spawnTimer = 1000;
            for (int i = 0; i < 26; i++) Tick(.5f, new Vector3(-1, 0, 1).normalized);
            if (actor.position.x >= -42 || actor.position.z <= 42 || !terrain.ContainsKey(ChunkAt(actor.position)))
                throw new Exception("Unbounded traversal failed");
            if (terrain.ContainsKey(Vector2Int.zero) || terrain.Count != initialSections ||
                Vector3.Distance(actor.position + CameraOffset + lookAhead, view.transform.position) > 1f)
                throw new Exception("Terrain streaming or camera following failed");

            ShowMenu();
            phase = Phase.Briefing;
            Begin();
            elapsed = FirstBossTime + 1;
            Tick(.01f, Vector3.zero);
            if (rescueStep != RescueStep.Signal || enemies.Exists(e => e.Kind == 2))
                throw new Exception("Story boss spawned before the power was restored");
            for (int i = 0; i < RescueShardGoal; i++)
            {
                SpawnEnemy(0, actor.position);
                Hurt(enemies[^1], 1000);
                MovePickups(.01f);
                if (phase == Phase.Upgrade) ChooseUpgrade(0);
            }
            Tick(.01f, Vector3.zero);
            if (!relay || enemies.Exists(e => e.Kind == 2) || rescueLift)
                throw new Exception("Rescue skipped the generator");
            actor.position = relay.position;
            AdvanceRescue(SignalHoldTime);
            var guardian = enemies.Find(e => e.Kind == 2);
            if (guardian == null || rescueStep != RescueStep.Guardian)
                throw new Exception("Story shard progression failed");
            Hurt(guardian, 1000);
            if (rescueStep != RescueStep.Lift || !rescueLift || phase != Phase.Playing)
                throw new Exception("Story lift failed to open");
            if (capture) SavePreview("CrystalSurvivor-rescue.png");
            actor.position = rescueLift.position;
            Tick(.01f, Vector3.zero);
            if (phase != Phase.Playing || liftProgress <= 0f)
                throw new Exception("Rescue ended before the lift arrived");
            AdvanceRescue(RescueCallTime);
            if (phase != Phase.RescueComplete || !IsChapterAvailable(1) || IsChapterAvailable(2) || EndlessUnlocked ||
                !IsGearAvailable(1) || IsGearAvailable(2))
                throw new Exception("First map ending or second map unlock failed");
            if (!IsSkillAvailable(2) || !IsSkillAvailable(3) || IsSkillAvailable(4))
                throw new Exception("First map skill rewards failed");

            NextAfterEnding();
            if (phase != Phase.Briefing || chapter != 1 || terrainTheme != 1)
                throw new Exception("Second map briefing or terrain failed");
            EquipGear(1);
            Begin();
            if (maxHp != Roster[selection].Health + 24f) throw new Exception("Armor effect failed");
            actor.position = relay.position;
            AdvanceRescue(RelayHoldTime / 2f);
            if (relaysRestored != 0 || relayProgress <= 0f)
                throw new Exception("Relay charging failed");
            if (relay.GetChild(0).GetComponent<Renderer>().sharedMaterial != Paint(Mint) ||
                relay.GetChild(23).GetComponent<Renderer>().sharedMaterial == Paint(Mint))
                throw new Exception("The relay ring did not display partial progress");
            if (capture) SavePreview("CrystalSurvivor-relay-progress.png");
            actor.position = Vector3.zero;
            AdvanceRescue(.01f);
            if (relayProgress != 0f) throw new Exception("Relay progress did not reset outside the ring");
            if (relay.GetChild(0).GetComponent<Renderer>().sharedMaterial == Paint(Mint))
                throw new Exception("The relay ring did not clear its progress");
            for (int i = 0; i < RelayLocations.Length; i++)
            {
                actor.position = relay.position;
                AdvanceRescue(RelayHoldTime);
            }
            guardian = enemies.Find(e => e.Kind == 2);
            if (relaysRestored != RelayLocations.Length || rescueStep != RescueStep.Guardian || guardian == null)
                throw new Exception("Relay objective did not spawn the second map boss");
            if (capture) SavePreview("CrystalSurvivor-map2.png");
            Hurt(guardian, 1000);
            actor.position = rescueLift.position;
            Tick(.01f, Vector3.zero);
            if (phase != Phase.RescueComplete || !IsChapterAvailable(2) || EndlessUnlocked)
                throw new Exception("Second map ending or third map unlock failed");
            if (!IsHeroAvailable(5) || IsHeroAvailable(6)) throw new Exception("Marksman unlock failed");

            NextAfterEnding();
            if (phase != Phase.Briefing || chapter != 2 || terrainTheme != 2)
                throw new Exception("Third map briefing or terrain failed");
            EquipGear(2);
            Begin();
            if (collectionRange != 4.15f) throw new Exception("Magnet effect failed");
            elapsed = SealHoldTime - .1f;
            Tick(.01f, Vector3.zero);
            if (rescueStep != RescueStep.Signal) throw new Exception("Seal finished before its timer");
            Tick(.1f, Vector3.zero);
            guardian = enemies.Find(e => e.Kind == 2);
            if (rescueStep != RescueStep.Guardian || guardian == null)
                throw new Exception("Seal did not trigger the third map guardian");
            if (capture) SavePreview("CrystalSurvivor-map3.png");
            Hurt(guardian, 1000);
            actor.position = rescueLift.position;
            Tick(.01f, Vector3.zero);
            if (phase != Phase.RescueComplete || !IsChapterAvailable(3) || EndlessUnlocked)
                throw new Exception("Third map ending or fourth map unlock failed");

            NextAfterEnding();
            if (phase != Phase.Briefing || chapter != 3 || terrainTheme != 3)
                throw new Exception("Fourth map briefing or terrain failed");
            EquipGear(3);
            Begin();
            if (movementMultiplier != 1.12f) throw new Exception("Boots effect failed");
            for (int i = 0; i < WorkshopKillGoal - 1; i++)
            {
                SpawnEnemy(0, new(12f, 0f, 9f));
                Hurt(enemies[^1], 1000);
            }
            Tick(.01f, Vector3.zero);
            if (rescueStep != RescueStep.Signal) throw new Exception("Workshop finished before its kill goal");
            SpawnEnemy(0, new(12f, 0f, 9f));
            Hurt(enemies[^1], 1000);
            Tick(.01f, Vector3.zero);
            guardian = enemies.Find(e => e.Kind == 2);
            if (guardian == null || rescueStep != RescueStep.Guardian)
                throw new Exception("Workshop kill goal failed");
            if (capture) SavePreview("CrystalSurvivor-map4.png");
            Hurt(guardian, 1000);
            actor.position = rescueLift.position;
            Tick(.01f, Vector3.zero);
            if (phase != Phase.RescueComplete || !IsChapterAvailable(4) || EndlessUnlocked || !IsGearAvailable(4))
                throw new Exception("Fourth map ending, gear reward or fifth map unlock failed");
            if (!IsHeroAvailable(6) || IsHeroAvailable(7)) throw new Exception("Engineer unlock failed");

            NextAfterEnding();
            if (phase != Phase.Briefing || chapter != 4 || terrainTheme != 4)
                throw new Exception("Fifth map briefing or terrain failed");
            EquipGear(4);
            Begin();
            if (attackSpeed != 1.18f) throw new Exception("Coil effect failed");
            for (int i = 0; i < RiftLocations.Length; i++)
            {
                actor.position = relay.position;
                AdvanceRescue(RelayHoldTime);
            }
            guardian = enemies.Find(e => e.Kind == 2);
            if (relaysRestored != RiftLocations.Length || rescueStep != RescueStep.Guardian || guardian == null)
                throw new Exception("Final rift objective failed");
            if (capture) SavePreview("CrystalSurvivor-map5.png");
            Hurt(guardian, 1000);
            guardian = enemies.Find(e => e.Kind == 2);
            if (guardian == null || bossesDefeated != 1 || rescueLift)
                throw new Exception("Second guardian did not spawn before extraction");
            Hurt(guardian, 1000);
            actor.position = rescueLift.position;
            Tick(.01f, Vector3.zero);
            if (phase != Phase.RescueComplete || !EndlessUnlocked || !IsGearAvailable(5) || IsGearAvailable(6))
                throw new Exception("Final ending, gear reward or endless unlock failed");
            if (!IsSkillAvailable(10) || IsSkillAvailable(11))
                throw new Exception("Final map skill rewards failed");
            ShowMenu();
            SelectChapter(0);
            if (chapter != 0 || !EndlessUnlocked) throw new Exception("Earlier map replay or permanent unlock failed");

            EquipGear(5);
            Begin(true);
            if (!endlessMode || rescueLift || relay || terrainTheme != Chapters.Length || damageMultiplier != 1.2f)
                throw new Exception("Endless run did not reset the campaign state");
            elapsed = nextBossTime;
            Tick(.01f, Vector3.zero);
            var boss = enemies.Find(e => e.Kind == 2);
            if (boss == null) throw new Exception("Boss spawn failed");
            Hurt(boss, 1000);
            int previousEnemies = enemies.Count;
            elapsed = 91f;
            spawnTimer = 0;
            Tick(.01f, Vector3.zero);
            if (phase != Phase.Playing || enemies.Count <= previousEnemies || bossesDefeated != 1)
                throw new Exception("Run did not continue after 90 seconds");
            elapsed = nextBossTime;
            Tick(.01f, Vector3.zero);
            boss = enemies.Find(e => e.Kind == 2);
            if (boss == null) throw new Exception("Recurring boss failed");
            Hurt(boss, 1000);
            if (deepGearUnlocked) throw new Exception("Deep gear unlocked before the third endless boss");
            elapsed = nextBossTime;
            Tick(.01f, Vector3.zero);
            boss = enemies.Find(e => e.Kind == 2);
            if (boss == null) throw new Exception("Third endless boss failed to spawn");
            Hurt(boss, 1000);
            if (!IsGearAvailable(6) || !IsHeroAvailable(7)) throw new Exception("Deep rewards failed");
            EquipGear(6);
            Begin();
            if (maxHp != Roster[selection].Health + 12f || attackSpeed != 1.1f)
                throw new Exception("Deep gear effect failed");
            hp = 1;
            MoveEnemies(.01f);
            enemies[0].Root.position = actor.position;
            MoveEnemies(.01f);
            if (phase != Phase.Defeat) throw new Exception("Lose condition failed");
            TestSpecialistCombat(capture);
            TestCommonSkills();
            TestCombatImpacts(capture);
            TestCartoonContent();
            TestFeedbackAndPixelFx();
            TestProgression();
            TestCollection();
            TestMoves();
            TestRanged();
            TestEnemyShotRevive();
            TestClusters();
            TestEliteTraits();
            TestStatuses();
            TestMeta();
            TestHazards();
            TestTreasure();
            TestStage();
            TestLowPoly();
            TestParticles();
            TestFxKit();
            TestSurvival();
            TestWorkshopAssets(capture);
            TestSampleModels(capture);
            TestFloodgate(capture);
            TestDifficulty();
            TestRoguelikeUnlocks();
            TestLadder();
            TestHeroFeats();
            TestSoulstoneAndTripoAssets();
            TestMobileControls();
            TestDailyExpedition();
            TestBenchmarkSystems();
            Debug.Log("CRYSTAL_SMOKE_PASS character facing, rescue generator and extraction, mineral drops, relay ring, first-run skill picks, solid props, enemy projectile flight and impact bounds, enemy warning removal, maps and unlocks, daily expedition");
            Application.Quit(0);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Application.Quit(1);
        }
    }

    private void TestDwarfRig(bool capture)
    {
        int index = Array.FindIndex(Roster, hero => hero.SourceModel == DwarfModel);
        Select(index);
        Begin();
        var skin = actorVisual.GetComponentInChildren<SkinnedMeshRenderer>();
        if (selection != index || !skin || skin.bones.Length < 17 || !actorMotion ||
            !actorMotion.IsPlaying("idle"))
            throw new Exception("Dwarf selection, rig or idle failed");

        weaponTimer = 1f;
        Tick(.10f, Vector3.right);
        if (!actorMotion.IsPlaying("run") || actor.position.x <= 0f)
            throw new Exception("Dwarf run failed");
        Enemy target = enemies[0];
        target.Root.position = actor.position + Vector3.right * 1.5f;
        float enemyHealth = target.Health;
        Fire(target);
        if (!actorMotion.IsPlaying("slash") || target.Health >= enemyHealth)
            throw new Exception("Dwarf attack did not animate and damage the target");
        Transform arm = Array.Find(skin.bones, bone =>
            bone && (bone.name.StartsWith("UpperArm.R", StringComparison.Ordinal) || bone.name == "R_Upperarm"));
        if (!arm) throw new Exception("Dwarf arm bone was missing");
        // The Tripo crystal dwarf only ships Idle/Run/Attack, so hurt and jump are aliases and are not checked here.
        // Sample the attack at two points: the arm must actually swing, not just start from a bent pose.
        actorMotion.Play("slash", PlayMode.StopAll);
        AnimationState slash = actorMotion["slash"];
        slash.weight = 1f;
        slash.time = slash.length * .1f;
        actorMotion.Sample();
        Quaternion windup = arm.localRotation;
        slash.time = slash.length * .5f;
        actorMotion.Sample();
        if (Quaternion.Angle(arm.localRotation, windup) < 10f)
            throw new Exception("Dwarf attack did not swing the arm");
        if (capture)
        {
            Vector3 cameraPosition = view.transform.position;
            float cameraSize = view.orthographicSize;
            view.transform.position = actor.position + Vector3.up * .85f + CameraOffset.normalized * 8f;
            view.orthographicSize = 2.6f;
            SavePreview("CrystalSurvivor-dwarf-attack.png");
            view.orthographicSize = cameraSize;
            view.transform.position = cameraPosition;
        }
    }

    private void TestSpecialistCombat(bool capture)
    {
        EquipGear(0);
        for (int index = 5; index < Roster.Length; index++)
        {
            if (Roster[index].SourceModel >= 5) continue; // the Carbon miner and the Tripo dwarves are starter heroes, not specialists
            Select(index);
            Begin();
            if (selection != index || !actorMotion || !actorMotion.IsPlaying("idle") || !actorMotion.GetClip("shoot") ||
                !Array.Exists(actorVisual.GetComponentsInChildren<Transform>(), t => t.name == "Specialist equipment"))
                throw new Exception("Specialist visuals or animations failed");
            weaponTimer = 1;
            Tick(.02f, Vector3.right);
            if (!actorMotion.IsPlaying("run")) throw new Exception("Specialist run failed");
            var first = enemies[0];
            var second = enemies[1];
            Vector3 origin = actor.position;
            first.Root.position = origin + Vector3.right * 2f;
            second.Root.position = origin + Vector3.right * 4f;
            if (index == 7)
            {
                SpawnEnemy(1, origin + new Vector3(3f, 0f, 1.25f));
                second = enemies[^1];
            }
            Fire(first);
            switch (Roster[index].Attack)
            {
                case Attack.Pierce:
                    if (first.Health > 0f || second.Health > 0f) throw new Exception("Piercing hit only one target");
                    break;
                case Attack.Mine:
                    if (mines.Count != 1) throw new Exception("Engineer did not place a mine");
                    MoveMines(.2f);
                    if (mines.Count != 1 || first.Health <= 0f) throw new Exception("Mine detonated before arming");
                    MoveMines(.2f);
                    if (mines.Count != 0 || first.Health > 0f || second.Health > 0f)
                        throw new Exception("Mine did not detonate on proximity");
                    break;
                case Attack.Resonance:
                    if (second.Health >= second.MaxHealth || second.SlowTime <= 0f)
                        throw new Exception("Resonance did not damage and slow a nearby enemy");
                    break;
            }
            if (!effects.Exists(effect => effect.Root.name == "Pixel spark") && ActiveFxCount == 0)
                throw new Exception("Specialist pixel effect failed");
            if (capture) SavePreview($"CrystalSurvivor-specialist-{index + 1}.png");
        }
    }
}
