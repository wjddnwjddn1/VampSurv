using UnityEngine;

// More synthesized sounds: each weapon gets its own fire sound, and level-ups, chests, bosses,
// crystal clusters, rockfall and the menus get their own cues. Everything is generated at start-up.
public sealed partial class CrystalSurvivor
{
    private AudioClip crystalShotSound, bladeShotSound, fireShotSound, pierceSound, mineSound, resonanceSound,
        levelUpJingle, chestJingle, evolveJingle, victorySound, defeatSound, reviveSound, buySound,
        uiClickSound, enemyShotSound, volleyChargeSound, enrageSound, shatterSound, eliteSound, rumbleSound;

    private enum Wave { Sine, Triangle, Square }

    private void CreateMoreSounds()
    {
        crystalShotSound = BuildImpactClip("Crystal shot", .068f, 1850f, 1080f, .24f, .32f, 2650f, .18f);
        bladeShotSound = Mix("Blade shot", Noise("Blade air", .1f, .55f, .55f), Synth("Blade ring", Wave.Sine, 2600, 2300, .08f, .14f));
        fireShotSound = BuildImpactClip("Fire shot", .17f, 230f, 72f, .42f, .68f, 680f, .10f);
        pierceSound = BuildImpactClip("Pierce", .13f, 2250f, 340f, .26f, .45f, 3100f, .16f);
        mineSound = BuildImpactClip("Mine set", .05f, 880f, 520f, .22f, .30f, 1760f, .14f);
        resonanceSound = Mix("Resonance", Synth("Hum low", Wave.Sine, 260, 300, .3f, .3f), Synth("Hum high", Wave.Sine, 520, 600, .3f, .15f));

        levelUpJingle = Arpeggio("Level up", new[] { 523f, 659f, 784f, 1047f }, .07f, .22f, Wave.Triangle);
        chestJingle = Arpeggio("Chest", new[] { 392f, 523f, 659f, 784f, 1047f, 1319f }, .06f, .32f, Wave.Triangle);
        evolveJingle = Arpeggio("Evolve", new[] { 523f, 784f, 1047f, 1568f, 2093f }, .08f, .4f, Wave.Square);
        victorySound = Arpeggio("Victory", new[] { 523f, 659f, 784f, 1047f, 784f, 1047f }, .11f, .45f, Wave.Triangle);
        defeatSound = Arpeggio("Defeat", new[] { 392f, 330f, 262f, 196f }, .14f, .4f, Wave.Triangle);
        reviveSound = Arpeggio("Revive", new[] { 262f, 392f, 523f, 784f }, .09f, .35f, Wave.Sine);
        buySound = Arpeggio("Buy", new[] { 784f, 1175f }, .06f, .15f, Wave.Triangle);

        uiClickSound = Synth("UI click", Wave.Triangle, 760, 980, .035f, .25f);
        enemyShotSound = Synth("Enemy shot", Wave.Sine, 520, 330, .1f, .3f);
        volleyChargeSound = Synth("Volley charge", Wave.Square, 110, 420, .6f, .1f);
        enrageSound = Mix("Enrage", Noise("Growl", .55f, .06f, 1.3f), Synth("Growl tone", Wave.Square, 95, 60, .55f, .12f));
        shatterSound = Mix("Shatter", Noise("Glass", .25f, .7f, .7f), Arpeggio("Glass ring", new[] { 1760f, 2349f, 2637f }, .03f, .12f, Wave.Sine));
        eliteSound = Synth("Elite", Wave.Square, 230, 170, .35f, .14f);
        rumbleSound = Noise("Rumble", .7f, .03f, 1.6f);
    }

    private static float Osc(Wave wave, float phase)
    {
        float p = phase / (Mathf.PI * 2f) % 1f;
        return wave switch
        {
            Wave.Triangle => 1f - 4f * Mathf.Abs(p - .5f),
            Wave.Square => p < .5f ? .6f : -.6f,
            _ => Mathf.Sin(phase)
        };
    }

    // A sweep from one pitch to another with a fast attack and a smooth fade.
    private static AudioClip Synth(string label, Wave wave, float from, float to, float seconds, float gain)
    {
        const int rate = 22050;
        int samples = Mathf.Max(1, Mathf.RoundToInt(rate * seconds));
        var data = new float[samples];
        float phase = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            phase += Mathf.Lerp(from, to, t) * Mathf.PI * 2f / rate;
            data[i] = Osc(wave, phase) * Mathf.Min(1f, t * 40f) * (1f - t) * (1f - t) * gain;
        }
        var clip = Owned(AudioClip.Create(label, samples, 1, rate, false));
        clip.SetData(data, 0);
        return clip;
    }

    // Notes played one after another, each ringing on under the next.
    private static AudioClip Arpeggio(string label, float[] notes, float step, float tail, Wave wave)
    {
        const int rate = 22050;
        int samples = Mathf.RoundToInt(rate * (step * notes.Length + tail));
        var data = new float[samples];
        for (int n = 0; n < notes.Length; n++)
        {
            int start = Mathf.RoundToInt(rate * step * n);
            int length = Mathf.RoundToInt(rate * (step + tail));
            for (int i = 0; i < length && start + i < samples; i++)
            {
                float t = i / (float)length;
                float phase = notes[n] * Mathf.PI * 2f * i / rate;
                data[start + i] += Osc(wave, phase) * Mathf.Min(1f, t * 60f) * (1f - t) * (1f - t) * .22f;
            }
        }
        for (int i = 0; i < samples; i++) data[i] = Mathf.Clamp(data[i], -1f, 1f);
        var clip = Owned(AudioClip.Create(label, samples, 1, rate, false));
        clip.SetData(data, 0);
        return clip;
    }

    private static AudioClip Mix(string label, AudioClip a, AudioClip b)
    {
        int samples = Mathf.Max(a.samples, b.samples);
        var mixed = new float[samples];
        var part = new float[a.samples];
        a.GetData(part, 0);
        for (int i = 0; i < part.Length; i++) mixed[i] += part[i];
        part = new float[b.samples];
        b.GetData(part, 0);
        for (int i = 0; i < part.Length; i++) mixed[i] += part[i];
        for (int i = 0; i < samples; i++) mixed[i] = Mathf.Clamp(mixed[i], -1f, 1f);
        var clip = Owned(AudioClip.Create(label, samples, 1, a.frequency, false));
        clip.SetData(mixed, 0);
        return clip;
    }

    // Jingles keep their pitch so the melody stays in tune.
    private void PlayJingle(AudioClip clip, float volume = .6f)
    {
        if (!audioEnabled || !clip || !audioSource) return;
        audioSource.pitch = 1f;
        audioSource.PlayOneShot(clip, volume);
    }

    // Weapon fire sounds are quiet and rate-limited so several weapons together do not get noisy.
    private void PlayWeaponSound(Attack attack)
    {
        switch (attack)
        {
            case Attack.Bolt: PlaySfx(crystalShotSound, .3f, .09f); break;
            case Attack.Fan: PlaySfx(bladeShotSound, .32f, .12f); break;
            case Attack.Burst: PlaySfx(fireShotSound, .42f, .15f); break;
            case Attack.Pierce: PlaySfx(pierceSound, .3f, .15f); break;
            case Attack.Mine: PlaySfx(mineSound, .35f, .15f); break;
            case Attack.Resonance: PlaySfx(resonanceSound, .35f, .2f); break;
        }
    }

    // Clicks for OnGUI buttons, at most one per frame.
    private int lastClickFrame = -1;

    private void PlayClick()
    {
        if (Time.frameCount == lastClickFrame) return;
        lastClickFrame = Time.frameCount;
        PlayJingle(uiClickSound, .5f);
    }
}
