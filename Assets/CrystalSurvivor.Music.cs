using UnityEngine;

// Background music, synthesized at start-up: a calm minor loop for exploring and a faster, darker loop
// for boss fights. The two cross-fade with the game state; M mutes them with the other sounds.
public sealed partial class CrystalSurvivor
{
    private AudioSource musicCalm, musicBoss;
    private const int MusicRate = 22050;

    // The samples are computed on a worker thread; the clips are made on the main thread once both are ready.
    private System.Threading.Tasks.Task<float[][]> musicJob;

    private void CreateMusic()
    {
        musicJob = System.Threading.Tasks.Task.Run(() => new[]
        {
            ComposeLoop("Mine theme", 100f, new[] { 57, 53, 48, 55 }, false),
            ComposeLoop("Boss theme", 132f, new[] { 50, 46, 45, 45 }, true)
        });
    }

    private void FinishMusic()
    {
        if (musicJob == null || !musicJob.IsCompleted) return;
        float[][] loops = musicJob.IsFaulted ? null : musicJob.Result;
        musicJob = null;
        if (loops == null) return;
        musicCalm = MakeMusicSource("Mine theme", loops[0]);
        musicBoss = MakeMusicSource("Boss theme", loops[1]);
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

    // Two passes over a four-chord progression (one bar each): bass, soft pad, an arpeggio and light percussion.
    private static float[] ComposeLoop(string label, float bpm, int[] roots, bool boss)
    {
        float beat = 60f / bpm;
        int bars = roots.Length * 2;
        int samples = Mathf.RoundToInt(MusicRate * beat * 4f * bars);
        var data = new float[samples];
        var random = new System.Random(label.GetHashCode());
        int[] minor = { 0, 3, 7, 10 };
        int[] major = { 0, 4, 7, 11 };
        for (int bar = 0; bar < bars; bar++)
        {
            int root = roots[bar % roots.Length];
            // Minor chords on the i and iv, major on the others, so the loop has a little lift.
            int[] chord = boss ? minor : (bar % roots.Length is 0 ? minor : major);
            float barStart = bar * beat * 4f;

            // Pad: the chord held for the whole bar with a slow swell.
            for (int n = 0; n < 3; n++)
                AddNote(data, barStart, beat * 4f, Midi(root + 12 + chord[n]), boss ? .035f : .045f, .5f, Wave.Sine);

            // Bass: root on each beat for the boss, on beats 1 and 3 otherwise.
            int bassHits = boss ? 8 : 2;
            for (int b = 0; b < bassHits; b++)
            {
                float length = beat * 4f / bassHits;
                int note = root - 12 + (boss && b % 2 == 1 ? 12 : 0);
                AddNote(data, barStart + b * length, length * .9f, Midi(note), boss ? .11f : .13f, .01f, boss ? Wave.Square : Wave.Triangle);
            }

            // Arpeggio in eighths; the second pass climbs an octave so the loop does not feel too short.
            int octave = bar >= roots.Length ? 24 : 12;
            for (int e = 0; e < 8; e++)
            {
                int tone = chord[(e * (boss ? 3 : 1)) % chord.Length];
                AddNote(data, barStart + e * beat * .5f, beat * .45f, Midi(root + octave + tone), boss ? .045f : .04f, .005f, Wave.Triangle);
            }

            // Percussion: a soft kick on the beat and a short noise hat on the off-beat.
            for (int b = 0; b < 4; b++)
            {
                if (boss || b % 2 == 0) AddKick(data, barStart + b * beat, boss ? .32f : .2f);
                AddHat(data, barStart + b * beat + beat * .5f, boss ? .05f : .03f, random);
            }
        }
        // Soft clip so stacked layers never crackle.
        for (int i = 0; i < samples; i++) data[i] = (float)System.Math.Tanh(data[i] * 1.4f) * .7f;
        return data;
    }

    private static void AddNote(float[] data, float start, float length, float frequency, float gain, float attack, Wave wave)
    {
        int from = Mathf.RoundToInt(start * MusicRate);
        int count = Mathf.RoundToInt(length * MusicRate);
        for (int i = 0; i < count; i++)
        {
            int index = (from + i) % data.Length; // wrap so the tail of the last bar rings into the first
            float t = i / (float)MusicRate;
            float envelope = Mathf.Min(1f, t / Mathf.Max(.002f, attack)) * Mathf.Pow(1f - i / (float)count, 1.5f);
            data[index] += Osc(wave, frequency * Mathf.PI * 2f * t) * envelope * gain;
        }
    }

    private static void AddKick(float[] data, float start, float gain)
    {
        int from = Mathf.RoundToInt(start * MusicRate);
        int count = Mathf.RoundToInt(.16f * MusicRate);
        float phase = 0f;
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)count;
            phase += Mathf.Lerp(120f, 45f, t) * Mathf.PI * 2f / MusicRate;
            data[(from + i) % data.Length] += Mathf.Sin(phase) * (1f - t) * (1f - t) * gain;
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
            float high = noise - last; // crude high-pass so it sounds like a hat, not a hiss
            last = noise;
            data[(from + i) % data.Length] += high * (1f - i / (float)count) * gain;
        }
    }

    private const float MusicVolume = .32f;

    private void UpdateMusic()
    {
        FinishMusic();
        if (!musicCalm || !musicBoss) return;
        bool playing = phase is Phase.Playing or Phase.Upgrade or Phase.Paused or Phase.Victory;
        bool boss = playing && (BossFight || enemies.Exists(e => e.Kind == 2));
        float master = audioEnabled ? MusicVolume : 0f;
        float calmTarget = boss ? 0f : master * (phase == Phase.Paused ? .45f : playing ? 1f : .7f);
        float bossTarget = boss ? master * (phase == Phase.Paused ? .45f : 1f) : 0f;
        float step = Time.unscaledDeltaTime * .8f;
        musicCalm.volume = Mathf.MoveTowards(musicCalm.volume, calmTarget, step);
        musicBoss.volume = Mathf.MoveTowards(musicBoss.volume, bossTarget, step);
    }
}
