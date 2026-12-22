using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Dash, hurt blink, camera look-ahead, boss banner and chest card choices.
public sealed partial class CrystalSurvivor
{
    private const float DashCooldown = 3f;
    private const float DashDuration = .18f;
    private const float DashSpeed = 3.4f;
    private const float ChestTripleChance = .1f;

    private float dashReadyAt, dashUntil = -1f;
    private bool dashEndPending;
    private Vector3 dashDirection, lastMovement, lookAhead;
    private Renderer[] actorRenderers;
    private Transform actorRenderersFor;
    private string bannerTitle, bannerSubtitle;
    private Color bannerColor;
    private float bannerShownAt = -10f;
    private bool chestChoice, chestJackpotChoice, capturingUi;

    // Alt-tabbing out of a run pauses it instead of letting enemies keep hitting.
    private void OnApplicationFocus(bool focused)
    {
        if (!focused && phase == Phase.Playing && !smokeTesting && !capturingUi && !Application.isBatchMode) phase = Phase.Paused;
    }

    // Kill combo: kills less than 2.5 s apart chain up; milestones get a little celebration.
    private int combo;
    private float comboUntil, comboPopAt = -10f;

    private void CountCombo()
    {
        combo = elapsed < comboUntil ? combo + 1 : 1;
        comboUntil = elapsed + 2.5f;
        if (combo % 50 != 0) return;
        comboPopAt = Time.unscaledTime;
        PlaySfx(chimeSound, .5f, 0f);
        if (actor) FxSparkle(actor.position, 12, Gold, 1f);
    }

    private void DrawCombo()
    {
        if (combo < 10 || elapsed >= comboUntil) return;
        float left = Mathf.Clamp01((comboUntil - elapsed) / 2.5f);
        float pop = 1f + .35f * Mathf.Exp(-(Time.unscaledTime - comboPopAt) * 6f);
        Rect pill = new(406, guiSafeBounds.yMin + 52, 140, 30);
        Matrix4x4 saved = GUI.matrix;
        GUIUtility.ScaleAroundPivot(Vector2.one * pop, new Vector2(pill.center.x, pill.center.y) * guiScale + new Vector2(guiOffsetX, guiOffsetY));
        Card(pill, Fade(combo >= 100 ? Coral : Gold, .95f), 15);
        Label(pill, $"콤보 x{combo}", 15, Ink, true, TextAnchor.MiddleCenter);
        RoundFill(new Rect(pill.x + 14, pill.yMax - 6, (pill.width - 28) * left, 3), Fade(Ink, .6f), 1.5f);
        GUI.matrix = saved;
    }

    private void ResetMoves()
    {
        damageBySource.Clear();
        damageSource = null;
        combo = 0;
        comboUntil = 0f;
        dashReadyAt = 0f;
        dashUntil = -1f;
        dashEndPending = false;
        dashDirection = lastMovement = lookAhead = Vector3.zero;
        bannerShownAt = -10f;
        chestChoice = chestJackpotChoice = false;
    }

    private bool TryDash(Vector3 movement)
    {
        if (phase != Phase.Playing || elapsed < dashReadyAt) return false;
        Vector3 origin = actor.position;
        dashDirection = movement.sqrMagnitude > .01f ? movement.normalized : actor.forward;
        dashDirection.y = 0f;
        dashUntil = elapsed + DashDuration;
        dashEndPending = true;
        dashReadyAt = elapsed + DashCooldown * BenchmarkDashCooldownScale;
        PlaySfx(whooshSound, .55f, 0f);
        PlayEffect("dash", origin, 1.6f, () =>
        {
            if (FxReady) FxDash(origin, dashDirection, Sky);
            else PixelBurst(origin, Sky, 6, .6f);
        });
        OnPlayerDashed(origin);
        return true;
    }

    private bool Dashing => elapsed < dashUntil;
    private bool BannerVisible => bannerTitle != null && Time.unscaledTime - bannerShownAt < 1.8f;

    private void FinishDashIfDue()
    {
        if (!dashEndPending || Dashing) return;
        dashEndPending = false;
        OnPlayerDashEnded(actor.position);
    }

    private void BlinkPlayer()
    {
        if (!actorVisual) return;
        if (actorRenderersFor != actorVisual)
        {
            actorRenderers = actorVisual.GetComponentsInChildren<Renderer>(true);
            actorRenderersFor = actorVisual;
        }
        bool visible = hitFlash <= .02f || Mathf.FloorToInt(elapsed * 24f) % 2 == 0;
        if (Dashing) visible = true;
        foreach (Renderer part in actorRenderers)
            if (part) part.enabled = visible;
    }

    private Vector3 LookAhead(float dt)
    {
        lookAhead = Vector3.Lerp(lookAhead, lastMovement * 1.4f, 1f - Mathf.Exp(-3f * dt));
        return lookAhead;
    }

    private void ShowBanner(string title, string subtitle, Color? color = null)
    {
        bannerColor = color ?? Warning;
        bannerTitle = title;
        bannerSubtitle = subtitle;
        bannerShownAt = Time.unscaledTime;
    }

    // Shown near the top so it never covers the fight around the player.
    private void DrawBanner()
    {
        const float duration = 1.8f;
        float t = Time.unscaledTime - bannerShownAt;
        if (bannerTitle == null || t > duration) return;
        float slide = Mathf.Clamp01(t / .22f);
        float alpha = Mathf.Clamp01((duration - t) / .35f);
        float ease = 1f - (1f - slide) * (1f - slide);
        Rect pill = new(390, guiSafeBounds.yMin + 160 - (1f - ease) * 20f, 500, 70);
        Card(pill, Fade(Color.Lerp(new Color(.1f, .08f, .14f, .94f), bannerColor, .18f), alpha * ease), 35);
        RoundFill(new Rect(pill.x + 40, pill.y + 8, pill.width - 80, 4), Fade(bannerColor, alpha * ease), 2);
        Label(new Rect(pill.x, pill.y + 10, pill.width, 36), bannerTitle, 30, Fade(bannerColor, alpha * ease), true, TextAnchor.MiddleCenter);
        Label(new Rect(pill.x, pill.y + 42, pill.width, 22), bannerSubtitle, 14, Fade(Text, alpha * ease), false, TextAnchor.MiddleCenter);
    }

    private void DrawDashChip()
    {
        float left = Mathf.Max(0f, dashReadyAt - elapsed);
        float progress = 1f - left / DashCooldown;
        Rect chip = new(854, guiSafeBounds.yMax - 52, 152, 34);
        Card(chip, PanelColor, 17);
        RoundFill(new Rect(chip.x + 14, chip.y + chip.height - 6, chip.width - 28, 3), new Color(1f, 1f, 1f, .1f), 1.5f);
        RoundFill(new Rect(chip.x + 14, chip.y + chip.height - 6, (chip.width - 28) * progress, 3), Sky, 1.5f);
        Label(new Rect(chip.x, chip.y - 2, chip.width, chip.height), left > 0f ? $"대시  {left:0.0}초" : "대시 준비", 13,
            left > 0f ? Muted : Sky, true, TextAnchor.MiddleCenter);
    }

    // A chest offers three cards; sometimes it is a jackpot and grants all three.
    private void OpenChest()
    {
        StressMark("chest");
        var choices = new List<Offer>();
        foreach (Weapon weapon in weapons)
        {
            if (weapon.Level >= MaxWeaponLevel && !weapon.Evolved && passiveRanks[(int)Evolutions[(int)weapon.Attack].Partner] > 0
                && (!endlessMode || elapsed >= EndlessEvolveTime))
                choices.Insert(0, new Offer(OfferKind.Evolve, (int)weapon.Attack));
            else if (weapon.Level < MaxWeaponLevel) choices.Add(new Offer(OfferKind.WeaponLevel, (int)weapon.Attack));
        }
        for (int i = 0; i < passiveRanks.Length; i++)
            if (passiveRanks[i] > 0 && passiveRanks[i] < MaxPassiveLevel)
                choices.Add(new Offer(OfferKind.PassiveLevel, PackPassiveOffer(i, RollSoulstoneRarity())));
        choices.RemoveAll(choice => !IsRewardOfferAllowed(choice));
        int evolutions = choices.FindAll(c => c.Kind == OfferKind.Evolve).Count;
        for (int i = choices.Count - 1; i > evolutions; i--)
        {
            int swap = Random.Range(evolutions, i + 1);
            (choices[i], choices[swap]) = (choices[swap], choices[i]);
        }
        if (choices.Count > 3) choices.RemoveRange(3, choices.Count - 3);
        while (choices.Count < 3) choices.Add(new Offer(OfferKind.Heal, choices.Count));
        PlayEffect("chest", actor.position, 3f, () =>
        {
            if (FxReady) FxChest(actor.position);
            else PixelBurst(actor.position, Gold, 14, 1.2f);
        });
        PlayJingle(chestJingle, .6f);

        float midasMult = !HasCoreRelic(CoreRelic.MidasExtractor) ? 1f
            : CoreRelicRarity(CoreRelic.MidasExtractor) == SoulstoneRarity.Legendary ? 3.5f
            : CoreRelicRarity(CoreRelic.MidasExtractor) == SoulstoneRarity.Epic ? 3.0f : 2.5f;
        float tripleChance = ChestTripleChance * midasMult;
        if (Random.value < tripleChance && choices.TrueForAll(c => c.Kind != OfferKind.Heal))
        {
            // Applied one by one so a weapon can take two levels from one chest.
            foreach (Offer choice in choices) ApplyOffer(choice);
            ShowToast("대박!  보물상자 보상 3개를 모두 얻었어요");
            if (smokeTesting || balanceTesting || capturingUi) return;
            TriggerImpactFrame(-28f, .9f, .095f);
            TriggerHaptic(45, 240);
            offers.Clear();
            offers.AddRange(choices);
            upgradeShownAt = Time.unscaledTime;
            offerCursor = 0;
            lastCursorAxis = 0f;
            coreAwakeningChoice = false;
            milestoneCoreOfferActive = false;
            chestChoice = true;
            chestJackpotChoice = true;
            phase = Phase.Upgrade;
            return;
        }
        chestJackpotChoice = false;
        offers.Clear();
        offers.AddRange(choices);
        upgradeShownAt = Time.unscaledTime;
        offerCursor = -1;
        lastCursorAxis = 0f;
        coreAwakeningChoice = false;
        milestoneCoreOfferActive = false;
        chestChoice = true;
        phase = Phase.Upgrade;
    }

    private void TestMoves()
    {
        Begin();
        Vector3 start = actor.position;
        if (!TryDash(Vector3.right)) throw new System.Exception("Dash did not start");
        if (TryDash(Vector3.right)) throw new System.Exception("Dash ignored its cooldown");
        float before = hp;
        hitFlash = 0f;
        DamagePlayer(5f);
        if (hp != before) throw new System.Exception("Dash did not avoid damage");
        Tick(.1f, Vector3.zero);
        if (actor.position.x - start.x < .5f) throw new System.Exception("Dash did not move the player");

        SpawnEnemy(2, actor.position + Vector3.forward * 12f);
        if (bannerTitle == null || Time.unscaledTime - bannerShownAt > .5f) throw new System.Exception("Boss banner did not show");
    }

    // Edge markers for bosses and chests that are off screen, so the player knows where to go.
    private void DrawOffscreenMarkers()
    {
        DrawSupplyMarker();
        DrawBenchmarkMarkers();
        int drawn = 0;
        foreach (Enemy enemy in enemies)
            if (enemy.Kind == 2 && drawn < 3 && DrawEdgeMarker(enemy.Root.position, "보스", Warning)) drawn++;
            else if (enemy.Treasure && drawn < 4 && DrawEdgeMarker(enemy.Root.position, "보물", Gold)) drawn++;
        foreach (Pickup pickup in pickups)
            if (pickup.Kind == PickupKind.Chest && drawn < 5 && DrawEdgeMarker(pickup.Root.position, "상자", Gold)) drawn++;
    }

    private bool DrawEdgeMarker(Vector3 world, string title, Color color)
    {
        Vector2 point = WorldToGui(world + Vector3.up * .4f, out bool visible);
        float left = guiSafeBounds.xMin + 70f, right = guiSafeBounds.xMax - 70f;
        float top = guiSafeBounds.yMin + 124f, bottom = guiSafeBounds.yMax - 125f;
        // Hide the marker while any part of the target is still on screen.
        bool inside = visible && point.x > guiSafeBounds.xMin - 30f && point.x < guiSafeBounds.xMax + 30f
            && point.y > guiSafeBounds.yMin + 40f && point.y < guiSafeBounds.yMax + 30f;
        if (inside) return false;
        Vector2 center = new(640f, 387f);
        Vector2 offset = point - center;
        if (!visible) offset = -offset;
        if (offset.sqrMagnitude < 1f) offset = Vector2.up;
        float fit = Mathf.Min(
            Mathf.Abs(offset.x) > .01f ? ((offset.x > 0 ? right : left) - center.x) / offset.x : float.MaxValue,
            Mathf.Abs(offset.y) > .01f ? ((offset.y > 0 ? bottom : top) - center.y) / offset.y : float.MaxValue);
        Vector2 edge = center + offset * Mathf.Max(0f, fit);
        string arrow = Mathf.Abs(offset.x) * .56f > Mathf.Abs(offset.y)
            ? (offset.x > 0 ? "▶" : "◀")
            : (offset.y > 0 ? "▼" : "▲");
        int meters = Mathf.CeilToInt(Vector3.Distance(actor.position, world));
        float pulse = .85f + Mathf.Sin(Time.unscaledTime * 6f) * .15f;
        Rect pill = new(edge.x - 52f, edge.y - 14f, 104f, 28f);
        Card(pill, Fade(PanelColor, pulse), 14);
        RoundFill(new Rect(pill.x + 4f, pill.y + 4f, 20f, 20f), color, 10);
        Label(new Rect(pill.x + 4f, pill.y + 4f, 20f, 20f), arrow, 11, Ink, true, TextAnchor.MiddleCenter);
        Label(new Rect(pill.x + 28f, pill.y, 72f, 28f), $"{title} {meters}m", 13, Text, true, TextAnchor.MiddleCenter);
        return true;
    }

    // Damage report: who did the work this run, shown on the result screens.
    private readonly Dictionary<string, float> damageBySource = new();
    private string damageSource;

    private void CountDamage(float amount)
    {
        if (amount <= 0f) return;
        string key = damageSource ?? "기타";
        damageBySource.TryGetValue(key, out float total);
        damageBySource[key] = total + amount;
    }

    private void DrawDamageReport()
    {
        if (damageBySource.Count == 0) return;
        var rows = new List<KeyValuePair<string, float>>(damageBySource);
        foreach (Weapon weapon in weapons)
        {
            string name = weapon.Evolved ? Evolutions[(int)weapon.Attack].Name : WeaponName(weapon.Attack);
            if (!damageBySource.ContainsKey(name)) rows.Add(new KeyValuePair<string, float>(name, 0f));
        }
        rows.Sort((a, b) => b.Value.CompareTo(a.Value));
        int count = Mathf.Min(5, rows.Count);
        float sum = 0f;
        foreach (var row in rows) sum += row.Value;
        Rect card = new(414, 466, 452, 48 + count * 30);
        Card(card, PanelColor, 20);
        Label(new Rect(card.x + 22, card.y + 10, 300, 24), "피해 기여", 15, Fade(Text, .8f), true);
        for (int i = 0; i < count; i++)
        {
            float y = card.y + 40 + i * 30;
            float share = rows[i].Value / Mathf.Max(1f, sum);
            Color bar = i == 0 ? Gold : Color.Lerp(Mint, Sky, i / 3f);
            Label(new Rect(card.x + 22, y, 130, 24), rows[i].Key, 14, Text, true);
            RoundFill(new Rect(card.x + 156, y + 7, 200, 10), new Color(0f, 0f, 0f, .35f), 5);
            if (share > 0f) RoundFill(new Rect(card.x + 156, y + 7, Mathf.Max(10f, 200 * share), 10), bar, 5);
            Label(new Rect(card.x + 362, y, 70, 24), $"{Mathf.RoundToInt(share * 100)}%", 14, Muted, true, TextAnchor.MiddleRight);
        }
    }

    // Gamepad and keyboard cursor support (legacy input axes, so any XInput pad works).
    private int offerCursor = -1;
    private float lastCursorAxis;

    private static Vector3 GamepadStick()
    {
        Vector3 stick = new(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"));
        return stick.sqrMagnitude < .04f ? Vector3.zero : Vector3.ClampMagnitude(stick, 1f);
    }

    private void UpdateOfferCursor()
    {
        if (offers.Count == 0 || Time.unscaledTime - upgradeShownAt < .35f) return;
        float axis = Input.GetAxisRaw("Horizontal");
        int step = axis > .5f && lastCursorAxis <= .5f ? 1 : axis < -.5f && lastCursorAxis >= -.5f ? -1 : 0;
        lastCursorAxis = axis;
        if (step != 0)
            offerCursor = offerCursor < 0 ? (step > 0 ? 0 : offers.Count - 1) : (offerCursor + step + offers.Count) % offers.Count;
        bool confirm = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.JoystickButton0);
        if (!confirm) return;
        if (offerCursor < 0) offerCursor = 0;
        else ChooseUpgrade(offerCursor);
    }

    // Master volume, cycled from the pause menu and remembered between runs.
    private const string VolumeKey = "crystal-volume";
    private static readonly float[] VolumeSteps = { 1f, .7f, .4f, .15f };
    private static float MasterVolume => PlayerPrefs.GetFloat(VolumeKey, 1f);

    private void CycleVolume()
    {
        int index = 0;
        for (int i = 0; i < VolumeSteps.Length; i++)
            if (Mathf.Abs(VolumeSteps[i] - MasterVolume) < .01f) index = i;
        float next = VolumeSteps[(index + 1) % VolumeSteps.Length];
        PlayerPrefs.SetFloat(VolumeKey, next);
        PlayerPrefs.Save();
        AudioListener.volume = next;
    }
}
