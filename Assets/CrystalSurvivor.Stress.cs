using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Run the player with --crystal-stress-test to measure frame times with a full late-game field.
// Prints one line: CRYSTAL_STRESS avg=..ms p95=..ms max=..ms gc0=.. enemies=.. shots=..
public sealed partial class CrystalSurvivor
{
    // Systems append a word here when they do something rare, so the stress test can name what caused a spike.
    private string stressMarks = "";
    private bool stressTesting;

    private void StressMark(string what)
    {
        if (stressMarks.Length < 80) stressMarks += what + " ";
    }

    private IEnumerator StressTest()
    {
        stressTesting = true;
        capturingUi = true;
        audioEnabled = false;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = -1;
        yield return new WaitForSecondsRealtime(.5f);

        Begin(true);
        elapsed = 600f;
        nextBossTime = float.MaxValue;
        ApplyOffer(new Offer(OfferKind.NewWeapon, (int)Attack.Chain));
        ApplyOffer(new Offer(OfferKind.NewWeapon, (int)Attack.Pulse));
        ApplyOffer(new Offer(OfferKind.NewWeapon, (int)Attack.Fan));
        experience = 0;
        nextExperience = int.MaxValue / 2;

        var frames = new List<float>(4096);
        int gcStart = 0;
        string spikeMark = "", previousMark = "";
        float spike = 0f, spikeAt = 0f;
        bool spikeGc = false;
        int lastGc = System.GC.CollectionCount(0);
        int gc2Start = 0;
        float warmup = 3f, measure = 20f, clock = 0f;
        while (clock < warmup + measure)
        {
            if (phase != Phase.Playing) phase = Phase.Playing;
            hp = maxHp;
            experience = 0;
            for (int i = 0; enemies.Count < EnemyLimit && i < 10; i++)
            {
                smokeForceShooter = i % 6 == 0;
                SpawnEnemy(i % 3 == 0 ? 1 : 0, OffscreenEntry());
            }
            smokeForceShooter = false;
            float dt = Time.unscaledDeltaTime;
            clock += dt;
            if (clock >= warmup)
            {
                if (frames.Count == 0) { gcStart = System.GC.CollectionCount(0); gc2Start = System.GC.CollectionCount(2); }
                frames.Add(dt * 1000f);
                // This frame's time mostly covers the work of the previous Update, so blame its marks.
                int gcNow = System.GC.CollectionCount(0);
                if (dt > spike) { spike = dt; spikeMark = previousMark; spikeAt = clock - warmup; spikeGc = gcNow != lastGc; }
                lastGc = gcNow;
            }
            previousMark = stressMarks;
            stressMarks = "";
            yield return null;
        }

        int gcCount = System.GC.CollectionCount(0) - gcStart;
        frames.Sort();
        float sum = 0f;
        foreach (float ms in frames) sum += ms;
        float avg = frames.Count > 0 ? sum / frames.Count : 0f;
        float p95 = frames.Count > 0 ? frames[Mathf.Min(frames.Count - 1, Mathf.FloorToInt(frames.Count * .95f))] : 0f;
        float max = frames.Count > 0 ? frames[^1] : 0f;
        Debug.Log($"CRYSTAL_STRESS avg={avg:F2}ms p95={p95:F2}ms max={max:F2}ms frames={frames.Count} gc0={gcCount} " +
                  $"spike=[{spikeMark}] spikeAt={spikeAt:F2}s spikeGc={spikeGc} gc2={System.GC.CollectionCount(2) - gc2Start} enemies={enemies.Count} enemyShots={enemyShots.Count} pickups={pickups.Count} fx={ActiveFxCount} res={Screen.width}x{Screen.height}");
        Application.Quit(0);
    }
}
