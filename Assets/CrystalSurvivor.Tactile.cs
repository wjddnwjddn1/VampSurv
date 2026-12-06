using System;
using UnityEngine;

// Tactile Audio & Mobile Micro-Haptics:
// 1. Multi-layered procedural foley SFX (impact noise transient + sub-bass thump + crystal bell harmonics)
// 2. Android API 26+ VibrationEffect micro-haptics (14ms / 26ms / 45ms) with Settings ON/OFF toggle
public sealed partial class CrystalSurvivor
{
    private const string HapticsKey = "crystal-haptics";
    private int hapticsSetting = -1;
    private float lastHapticAt = -10f;
    private float lastHitThudAt = -10f;
    private AudioClip enemyHitSound, critHitSound;

    private bool HapticsEnabled
    {
        get
        {
            if (hapticsSetting < 0) hapticsSetting = PlayerPrefs.GetInt(HapticsKey, 1);
            return hapticsSetting != 0;
        }
    }

    private void ToggleHaptics()
    {
        hapticsSetting = HapticsEnabled ? 0 : 1;
        if (!ProgressFrozen)
        {
            PlayerPrefs.SetInt(HapticsKey, hapticsSetting);
            PlayerPrefs.Save();
        }
        PlaySfx(uiClickSound, .35f, .05f);
        if (HapticsEnabled) TriggerHaptic(18, 130);
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private static AndroidJavaObject androidVibrator;
    private static AndroidJavaClass vibrationEffectClass;
    private static bool androidVibratorInitialized;
#endif

    private void TriggerHaptic(int milliseconds = 18, int amplitude = 140)
    {
        if (!HapticsEnabled || smokeTesting || balanceTesting || capturingUi) return;
        if (Time.unscaledTime - lastHapticAt < .065f) return;
        lastHapticAt = Time.unscaledTime;

#if UNITY_ANDROID && !UNITY_EDITOR
        // Reference Handheld.Vibrate in unreachable branch so Unity auto-injects android.permission.VIBRATE in AndroidManifest.xml
        if (milliseconds < 0) Handheld.Vibrate();
        try
        {
            if (!androidVibratorInitialized)
            {
                androidVibratorInitialized = true;
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity != null)
                    androidVibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                vibrationEffectClass = new AndroidJavaClass("android.os.VibrationEffect");
            }
            if (androidVibrator != null && vibrationEffectClass != null)
            {
                int clampedMs = Mathf.Clamp(milliseconds, 8, 90);
                int clampedAmp = Mathf.Clamp(amplitude, 1, 255);
                using var effect = vibrationEffectClass.CallStatic<AndroidJavaObject>("createOneShot", (long)clampedMs, clampedAmp);
                androidVibrator.Call("vibrate", effect);
            }
        }
        catch
        {
            // Ignore devices without vibrator motor
        }
#endif
    }

    // ---------- Multi-Layer Foley & Impact Audio Synthesis ----------

    private void CreateLayeredCombatAudio()
    {
        // Enemy hit thud (short mineral punch + crisp transient click)
        enemyHitSound = BuildImpactClip("Layered hit thud", .052f, 210f, 68f, .38f, .55f, 1350f, .10f);
        // Critical hit crunch (deeper punch + bright crystalline overtone ring)
        critHitSound = BuildImpactClip("Layered crit crunch", .105f, 280f, 74f, .52f, .72f, 2280f, .36f);
        // Enemy kill shatter-pop (sub drop + crisp mineral crack + warm harmonic shimmer)
        killSound = BuildImpactClip("Layered kill pop", .115f, 340f, 82f, .56f, .62f, 1680f, .28f);
        // Player hurt heavy armor thump
        hitSound = BuildImpactClip("Layered player hurt", .23f, 175f, 42f, .78f, .85f, 420f, .14f);
        // Crystal XP gem chime (glassy fundamental + octave + 2.98x bell overtone)
        collectSound = BuildCrystalBellClip("Layered crystal gem", .125f, 587.3f, 987.8f);
        // Upgrade & Boss triumph layered fanfare
        upgradeSound = BuildCrystalBellClip("Layered upgrade chime", .30f, 440f, 1174.7f);
        bossSound = BuildImpactClip("Layered boss defeat", .52f, 360f, 55f, .75f, .80f, 1046.5f, .42f);
        // Heavy seismic explosion boom
        boomSound = BuildSeismicBoomClip("Layered boom", .38f);
        // Snappy high-voltage electric arc
        zapSound = BuildElectricZapClip("Layered zap", .095f);
        // Formant-swept air whoosh
        whooshSound = BuildAirWhooshClip("Layered whoosh", .20f);
        // Shimmering bell chime
        chimeSound = BuildCrystalBellClip("Layered chime", .26f, 880f, 1760f);
    }

    private void PlayHitImpactSound(bool critical)
    {
        if (critical) TriggerHaptic(14, 95);
        if (!audioEnabled || !sfxSource) return;
        float minGap = critical ? .045f : .065f;
        if (Time.unscaledTime - lastHitThudAt < minGap) return;
        lastHitThudAt = Time.unscaledTime;
        AudioClip clip = critical ? critHitSound : enemyHitSound;
        if (!clip) return;
        sfxSource.pitch = critical ? UnityEngine.Random.Range(.94f, 1.12f) : UnityEngine.Random.Range(.88f, 1.16f);
        sfxSource.PlayOneShot(clip, critical ? .44f : .24f);
    }

    private static float SoftClip(float x) => x / (1f + .48f * Mathf.Abs(x));

    private static AudioClip BuildImpactClip(string label, float seconds, float freqStart, float freqEnd,
        float bodyGain, float snapGain, float ringFreq, float ringGain)
    {
        const int rate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(rate * seconds));
        var data = new float[samples];
        var rng = new System.Random(label.GetHashCode() ^ 0x5bd1e995);
        float phase = 0f, ringPhase = 0f, lpNoise = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            // Exponential pitch drop for punchy drum/mineral body
            float pitchCurve = Mathf.Pow(1f - t, 1.8f);
            float freq = Mathf.Lerp(freqEnd, freqStart, pitchCurve);
            phase += freq * Mathf.PI * 2f / rate;
            float bodyEnv = Mathf.Min(1f, i / 18f) * Mathf.Pow(1f - t, 1.9f);
            float body = (Mathf.Sin(phase) + .32f * Mathf.Sin(phase * 2f)) * bodyEnv * bodyGain;

            // Filtered transient noise attack (first ~16ms)
            float rawNoise = (float)rng.NextDouble() * 2f - 1f;
            lpNoise += (rawNoise - lpNoise) * Mathf.Lerp(.68f, .18f, t);
            float snapEnv = Mathf.Exp(-t * 22f);
            float snap = lpNoise * snapEnv * snapGain;

            // Crystalline metallic overtone ring
            ringPhase += ringFreq * Mathf.PI * 2f / rate;
            float ringEnv = Mathf.Min(1f, i / 12f) * Mathf.Exp(-t * 7.5f);
            float ring = (Mathf.Sin(ringPhase) + .4f * Mathf.Sin(ringPhase * 2.76f)) * ringEnv * ringGain;

            data[i] = Mathf.Clamp(SoftClip((body + snap + ring) * 1.15f), -1f, 1f);
        }
        var clip = Owned(AudioClip.Create(label, samples, 1, rate, false));
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildCrystalBellClip(string label, float seconds, float f0, float f1)
    {
        const int rate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(rate * seconds));
        var data = new float[samples];
        var rng = new System.Random(label.GetHashCode());
        float p0 = 0f, p1 = 0f, p2 = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float f = Mathf.Lerp(f0, f1, Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t * 2.4f)));
            p0 += f * Mathf.PI * 2f / rate;
            p1 += f * 2.0f * Mathf.PI * 2f / rate;
            p2 += f * 2.98f * Mathf.PI * 2f / rate;
            float attack = Mathf.Min(1f, i / 14f);
            float env = attack * Mathf.Pow(1f - t, 1.65f);
            float click = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 55f) * .22f;
            float tone = (Mathf.Sin(p0) * .52f + Mathf.Sin(p1) * .26f + Mathf.Sin(p2) * .18f) * env;
            data[i] = Mathf.Clamp(SoftClip((tone + click) * .85f), -1f, 1f);
        }
        var clip = Owned(AudioClip.Create(label, samples, 1, rate, false));
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildSeismicBoomClip(string label, float seconds)
    {
        const int rate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(rate * seconds));
        var data = new float[samples];
        var rng = new System.Random(label.GetHashCode());
        float subPhase = 0f, rumble = 0f, crackle = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float subFreq = Mathf.Lerp(34f, 138f, Mathf.Pow(1f - t, 2.4f));
            subPhase += subFreq * Mathf.PI * 2f / rate;
            float sub = Mathf.Sin(subPhase) * Mathf.Pow(1f - t, 1.5f) * .78f;

            float n = (float)rng.NextDouble() * 2f - 1f;
            rumble += (n - rumble) * Mathf.Lerp(.22f, .05f, t);
            crackle += (n - crackle) * .65f;
            float blast = rumble * Mathf.Pow(1f - t, 1.3f) * .85f + crackle * Mathf.Exp(-t * 18f) * .45f;
            float attack = Mathf.Min(1f, i / 20f);
            data[i] = Mathf.Clamp(SoftClip((sub + blast) * attack * 1.15f), -1f, 1f);
        }
        var clip = Owned(AudioClip.Create(label, samples, 1, rate, false));
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildElectricZapClip(string label, float seconds)
    {
        const int rate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(rate * seconds));
        var data = new float[samples];
        var rng = new System.Random(label.GetHashCode());
        float carrier = 0f, mod = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            mod += 92f * Mathf.PI * 2f / rate;
            float freq = Mathf.Lerp(1850f, 360f, t) + Mathf.Sin(mod) * 420f;
            carrier += freq * Mathf.PI * 2f / rate;
            float buzz = Mathf.Sin(carrier) > 0f ? .45f : -.45f;
            float spark = ((float)rng.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 16f) * .55f;
            float env = Mathf.Min(1f, i / 8f) * (1f - t) * (1f - t);
            data[i] = Mathf.Clamp(SoftClip((buzz * .45f + spark) * env * 1.1f), -1f, 1f);
        }
        var clip = Owned(AudioClip.Create(label, samples, 1, rate, false));
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip BuildAirWhooshClip(string label, float seconds)
    {
        const int rate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(rate * seconds));
        var data = new float[samples];
        var rng = new System.Random(label.GetHashCode());
        float lp = 0f, hp = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float bell = Mathf.Sin(t * Mathf.PI);
            float n = (float)rng.NextDouble() * 2f - 1f;
            lp += (n - lp) * Mathf.Lerp(.14f, .48f, bell);
            hp += (lp - hp) * .06f;
            float bp = (lp - hp) * bell * .95f;
            data[i] = Mathf.Clamp(SoftClip(bp), -1f, 1f);
        }
        var clip = Owned(AudioClip.Create(label, samples, 1, rate, false));
        clip.SetData(data, 0);
        return clip;
    }
}
