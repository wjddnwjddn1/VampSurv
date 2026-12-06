using UnityEngine;

// Background music, synthesized at start-up on a worker thread:
// - 3 regional exploration themes (Cavern/Flooded, Molten/Workshop, Rift/Endless Abyss)
// - 2 boss battle themes (Guardian Phase 1 & Enraged / Final Boss Phase 2)
// Smoothly cross-faded with map theme and live boss phase; M mutes with other sounds.
public sealed partial class CrystalSurvivor
{
    private AudioSource[] musicThemes;
    private AudioSource musicBoss, musicBossFury;
    private const int MusicRate = 22050;
    private System.Threading.Tasks.Task<float[][]> musicJob;

    private enum MusicMood { Cavern, Molten, Abyss, Boss, BossFury }

    private void CreateMusic()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        StartCoroutine(CreateMusicWebGl());
#else
        musicJob = System.Threading.Tasks.Task.Run(() => new[]
        {
            ComposeLoop("Cavern theme", 100f, new[] { 57, 53, 48, 55 }, MusicMood.Cavern),
            ComposeLoop("Molten workshop theme", 112f, new[] { 50, 53, 46, 45 }, MusicMood.Molten),
            ComposeLoop("Rift abyss theme", 106f, new[] { 52, 48, 55, 50 }, MusicMood.Abyss),
            ComposeLoop("Boss theme", 132f, new[] { 50, 46, 45, 45 }, MusicMood.Boss),
            ComposeLoop("Boss fury theme", 148f, new[] { 50, 53, 49, 45 }, MusicMood.BossFury)
        });
#endif
    }

    private System.Collections.IEnumerator CreateMusicWebGl()
    {
        yield return null;
        float[] cavern = ComposeLoop("Cavern theme", 100f, new[] { 57, 53, 48, 55 }, MusicMood.Cavern);
        yield return null;
        float[] molten = ComposeLoop("Molten workshop theme", 112f, new[] { 50, 53, 46, 45 }, MusicMood.Molten);
        yield return null;
        float[] abyss = ComposeLoop("Rift abyss theme", 106f, new[] { 52, 48, 55, 50 }, MusicMood.Abyss);
        yield return null;
        float[] boss = ComposeLoop("Boss theme", 132f, new[] { 50, 46, 45, 45 }, MusicMood.Boss);
        yield return null;
        float[] bossFury = ComposeLoop("Boss fury theme", 148f, new[] { 50, 53, 49, 45 }, MusicMood.BossFury);
        ApplyMusicLoops(new[] { cavern, molten, abyss, boss, bossFury });
    }

    private void FinishMusic()
    {
        if (musicJob == null || !musicJob.IsCompleted) return;
        float[][] loops = musicJob.IsFaulted ? null : musicJob.Result;
        musicJob = null;
        if (loops == null || loops.Length < 5) return;
        ApplyMusicLoops(loops);
    }

    private void ApplyMusicLoops(float[][] loops)
    {
        musicThemes = new[]
        {
            MakeMusicSource("Cavern theme", loops[0]),
            MakeMusicSource("Molten workshop theme", loops[1]),
            MakeMusicSource("Rift abyss theme", loops[2])
        };
        musicBoss = MakeMusicSource("Boss theme", loops[3]);
        musicBossFury = MakeMusicSource("Boss fury theme", loops[4]);
    }

    private AudioSource MakeMusicSource(string label, float[] samples)
    {
        var clip = Owned(AudioClip.Create(label, samples.Length, 1, MusicRate, false));
        clip.SetData(samples, 0);
        var source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = true;
        source.playOnAwake = false;
        source.volume = 0f;
        source.Play();
        return source;
    }

    private static float Midi(int note) => 440f * Mathf.Pow(2f, (note - 69) / 12f);

    private static float[] ComposeLoop(string label, float bpm, int[] roots, MusicMood mood)
    {
        bool boss = mood is MusicMood.Boss or MusicMood.BossFury;
        bool fury = mood == MusicMood.BossFury;
        float beat = 60f / bpm;
        int bars = roots.Length * 2;
        int samples = Mathf.RoundToInt(MusicRate * beat * 4f * bars);
        var data = new float[samples];
        var random = new System.Random(label.GetHashCode());
        int[] minor = { 0, 3, 7, 10 };
        int[] major = { 0, 4, 7, 11 };
        int[] phrygian = { 0, 1, 7, 10 };

        for (int bar = 0; bar < bars; bar++)
        {
            int root = roots[bar % roots.Length];
            int[] chord = fury ? phrygian
                : boss ? minor
                : mood == MusicMood.Molten ? (bar % 2 == 0 ? minor : phrygian)
                : bar % roots.Length == 0 ? minor : major;
            float barStart = bar * beat * 4f;

            // Pad swell
            Wave padWave = mood == MusicMood.Abyss ? Wave.Triangle : Wave.Sine;
            for (int n = 0; n < 3; n++)
                AddNote(data, barStart, beat * 4f, Midi(root + 12 + chord[n]), boss ? .034f : .044f, .45f, padWave);

            // Bassline
            int bassHits = fury ? 8 : boss ? 8 : mood == MusicMood.Molten ? 4 : 2;
            for (int b = 0; b < bassHits; b++)
            {
                float length = beat * 4f / bassHits;
                int note = root - 12 + ((boss || mood == MusicMood.Molten) && b % 2 == 1 ? 12 : 0);
                Wave bassWave = boss || mood == MusicMood.Molten ? Wave.Square : Wave.Triangle;
                AddNote(data, barStart + b * length, length * .88f, Midi(note), boss ? .105f : .12f, .01f, bassWave);
            }

            // Melodic / Crystalline Arpeggio
            int steps = fury ? 16 : 8;
            int octave = bar >= roots.Length ? 24 : 12;
            for (int e = 0; e < steps; e++)
            {
                int stride = fury ? 3 : mood == MusicMood.Abyss ? 2 : (boss ? 3 : 1);
                int tone = chord[(e * stride) % chord.Length];
                float noteStart = barStart + e * (beat * 4f / steps);
                float noteLen = (beat * 4f / steps) * .85f;
                AddNote(data, noteStart, noteLen, Midi(root + octave + tone), fury ? .042f : .040f, .005f, Wave.Triangle);
                if (mood == MusicMood.Abyss && e % 2 == 0)
                    AddNote(data, noteStart, noteLen * 1.2f, Midi(root + octave + 12 + tone), .022f, .004f, Wave.Sine);
            }

            // Percussion
            for (int b = 0; b < 4; b++)
            {
                if (boss || mood == MusicMood.Molten || b % 2 == 0)
                    AddKick(data, barStart + b * beat, fury ? .36f : boss ? .30f : .19f);
                if (fury)
                    AddKick(data, barStart + b * beat + beat * .5f, .20f);
                AddHat(data, barStart + b * beat + beat * .5f, fury ? .06f : boss ? .048f : .028f, random);
                if (mood == MusicMood.Molten && b % 2 == 1)
                    AddHat(data, barStart + b * beat, .038f, random);
            }
        }

        for (int i = 0; i < samples; i++) data[i] = (float)System.Math.Tanh(data[i] * 1.4f) * .7f;
        return data;
    }

    private static void AddNote(float[] data, float start, float length, float frequency, float gain, float attack, Wave wave)
    {
        int from = Mathf.RoundToInt(start * MusicRate);
        int count = Mathf.RoundToInt(length * MusicRate);
        for (int i = 0; i < count; i++)
        {
            int index = (from + i) % data.Length;
            float t = i / (float)MusicRate;
            float envelope = Mathf.Min(1f, t / Mathf.Max(.002f, attack)) * Mathf.Pow(1f - i / (float)count, 1.5f);
            data[index] += Osc(wave, frequency * Mathf.PI * 2f * t) * envelope * gain;
        }
    }

    private static void AddKick(float[] data, float start, float gain)
    {
        int from = Mathf.RoundToInt(start * MusicRate);
        int count = Mathf.RoundToInt(.16f * MusicRate);
        float p = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)count;
            p += Mathf.Lerp(120f, 45f, t) * Mathf.PI * 2f / MusicRate;
            data[(from + i) % data.Length] += Mathf.Sin(p) * (1f - t) * (1f - t) * gain;
        }
    }

    private static void AddHat(float[] data, float start, float gain, System.Random random)
    {
        int from = Mathf.RoundToInt(start * MusicRate);
        int count = Mathf.RoundToInt(.04f * MusicRate);
        float last = 0f;
        for (int i = 0; i < count; i++)
        {
            float noise = (float)random.NextDouble() * 2f - 1f;
            float high = noise - last;
            last = noise;
            data[(from + i) % data.Length] += high * (1f - i / (float)count) * gain;
        }
    }

    private const float MusicVolume = .32f;

    private int ActiveExplorationThemeIndex()
    {
        bool pausedSettings = phase == Phase.Settings && settingsReturnPhase == Phase.Paused;
        if (!pausedSettings && phase is Phase.Menu or Phase.Loadout or Phase.Meta or Phase.Achievements or Phase.Collection or Phase.Skills or Phase.Settings or Phase.Leaderboard)
            return chapter is 2 or 3 ? 1 : chapter == RiftChapter ? 2 : 0;
        if (endlessMode || chapter == RiftChapter) return 2;
        if (chapter is 2 or 3) return 1;
        return 0;
    }

    private void UpdateMusic()
    {
        FinishMusic();
        if (musicThemes == null || !musicBoss || !musicBossFury) return;
        bool pausedSettings = phase == Phase.Settings && settingsReturnPhase == Phase.Paused;
        bool playing = phase is Phase.Playing or Phase.Upgrade or Phase.Paused or Phase.Victory || pausedSettings;
        Enemy liveBoss = playing ? enemies.Find(e => e.Kind == 2) : null;
        bool bossActive = playing && (BossFight || liveBoss != null);
        bool furyActive = bossActive && liveBoss != null && (liveBoss.Enraged || liveBoss == finalBoss || liveBoss.BossVariant == 2);

        float master = audioEnabled ? MusicVolume : 0f;
        float duck = (phase == Phase.Paused || pausedSettings) ? .45f : playing ? 1f : .7f;
        int activeTheme = ActiveExplorationThemeIndex();
        float step = Time.unscaledDeltaTime * .85f;

        for (int i = 0; i < musicThemes.Length; i++)
        {
            float target = !bossActive && i == activeTheme ? master * duck : 0f;
            if (target > .001f && !musicThemes[i].isPlaying) musicThemes[i].Play();
            musicThemes[i].volume = Mathf.MoveTowards(musicThemes[i].volume, target, step);
        }
        float bossTarget = bossActive && !furyActive ? master * duck : 0f;
        if (bossTarget > .001f && !musicBoss.isPlaying) musicBoss.Play();
        musicBoss.volume = Mathf.MoveTowards(musicBoss.volume, bossTarget, step);
        float furyTarget = furyActive ? master * duck : 0f;
        if (furyTarget > .001f && !musicBossFury.isPlaying) musicBossFury.Play();
        musicBossFury.volume = Mathf.MoveTowards(musicBossFury.volume, furyTarget, step);
    }
}
