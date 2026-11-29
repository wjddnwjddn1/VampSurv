using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Combat feedback: object pooling, enemy hit flash and knockback, damage numbers,
// screen shake, hit stop and varied sound effects.
public sealed partial class CrystalSurvivor
{
    private const float CriticalChance = .08f;
    private const float CriticalMultiplier = 1.8f;
    private const int MaxDamageTexts = 48;
    private const int MaxPooledPerTag = 400;
    private static readonly string[] TintProperties = { "_BaseColor", "_Color", "baseColorFactor" };

    private sealed class DamageText
    {
        public Vector3 Position;
        public string Value;
        public float Amount;
        public float Born;
        public bool Critical;
    }

    private readonly Dictionary<string, Stack<Transform>> pool = new();
    private readonly List<DamageText> damageTexts = new();
    private readonly Dictionary<int, GUIStyle> labelStyles = new();
    private GUIStyle buttonStyle;
    private AudioSource sfxSource;
    private AudioClip killSound;
    private Vector3 cameraBase;
    private float shakeTime, shakeDuration, shakeStrength;
    private float hitStopUntil;
    private float lastKillSound, lastCollectSound;
    private int collectCombo;

    private Transform Rent(string tag, Func<Transform> create)
    {
        if (pool.TryGetValue(tag, out Stack<Transform> stack))
        {
            while (stack.Count > 0)
            {
                Transform reused = stack.Pop();
                if (!reused) continue;
                reused.gameObject.SetActive(true);
                return reused;
            }
        }
        return create();
    }

    private void Release(string tag, Transform item)
    {
        if (!item) return;
        if (!pool.TryGetValue(tag, out Stack<Transform> stack))
            pool.Add(tag, stack = new Stack<Transform>());
        if (stack.Count >= MaxPooledPerTag)
        {
            Remove(item);
            return;
        }
        item.gameObject.SetActive(false);
        stack.Push(item);
    }

    private void ReleaseEffect(Effect effect)
    {
        if (effect.Pool != null) Release(effect.Pool, effect.Root);
        else Remove(effect.Root);
    }

    private Transform PooledShape(string tag, string name, PrimitiveType type, Vector3 position, Vector3 scale, Color color)
    {
        Transform shape = Rent(tag, () => Shape(name, type, Vector3.zero, Vector3.one, color, null));
        shape.SetPositionAndRotation(position, Quaternion.identity);
        shape.localScale = scale;
        shape.GetComponent<Renderer>().sharedMaterial = Paint(color);
        return shape;
    }

    private Transform RentCircle(Vector3 position, Color color)
    {
        Transform circle = Rent("ring", () => MakeCircle(Vector3.zero, color));
        circle.SetPositionAndRotation(position, Quaternion.identity);
        circle.localScale = new Vector3(.28f, 1f, .28f);
        Material paint = Paint(color);
        foreach (Transform arc in circle) arc.GetComponent<Renderer>().sharedMaterial = paint;
        return circle;
    }

    private void ReactToHit(Enemy enemy, float dealt, bool critical)
    {
        FlashEnemy(enemy);
        Vector3 away = enemy.Root.position - actor.position;
        away.y = 0f;
        if (away.sqrMagnitude > .0001f)
        {
            float push = enemy.Kind == 2 ? .7f : enemy.Kind >= RammerKind ? 2.2f : 4.4f;
            enemy.Knock = Vector3.ClampMagnitude(enemy.Knock + away.normalized * push, 7f);
        }
        ShowDamage(enemy.Root.position, dealt, critical);
        Vector3 impact = enemy.Root.position + Vector3.up * .3f;
        Color enemyColor = enemy.Kind == 2 ? Gold : enemy.Kind == 1 ? new(.63f, .40f, .94f) : new(.92f, .43f, .44f);
        PlayEffect(critical ? "crit" : "hit", impact, critical ? 1.3f : .9f,
            () => EmitHitSparks(impact, away, critical, enemyColor));
    }

    private void FlashEnemy(Enemy enemy)
    {
        // Constantly-hit enemies (elites, bosses) would otherwise stay white; cap the flash rate.
        if (enemy.Flash > 0f || elapsed < enemy.FlashReadyAt) return;
        enemy.FlashReadyAt = elapsed + .07f + .14f;
        EnsureRenderers(enemy);
        {
            Material white = Paint(FlashWhite);
            for (int i = 0; i < enemy.Renderers.Length; i++)
            {
                Renderer renderer = enemy.Renderers[i];
                if (!renderer) continue;
                var flash = new Material[enemy.Materials[i].Length];
                for (int j = 0; j < flash.Length; j++) flash[j] = white;
                renderer.sharedMaterials = flash;
            }
        }
        enemy.Flash = .07f;
    }

    private static readonly Color FlashWhite = new(.86f, .86f, .86f);

    private static void EnsureRenderers(Enemy enemy)
    {
        if (enemy.Renderers == null)
        {
            enemy.Renderers = enemy.Visual.GetComponentsInChildren<Renderer>(true);
            enemy.Materials = new Material[enemy.Renderers.Length][];
            for (int i = 0; i < enemy.Renderers.Length; i++)
                enemy.Materials[i] = enemy.Renderers[i].sharedMaterials;
        }
    }

    private static void RestoreEnemyMaterials(Enemy enemy)
    {
        if (enemy.Renderers == null) return;
        for (int i = 0; i < enemy.Renderers.Length; i++)
            if (enemy.Renderers[i]) enemy.Renderers[i].sharedMaterials = enemy.Materials[i];
    }

    // Runs for every enemy each frame, before any per-kind behaviour, so flashes,
    // knockback, slows and the hit squash recover even while an enemy is winding up.
    private void UpdateEnemyFeedback(Enemy enemy, float dt)
    {
        // Elites shed a slow trickle of gold motes so they stand out in a crowd.
        if (enemy.Elite && Random.value < dt * 6f) FxSparkle(enemy.Root.position, 1, Gold, enemy.Size);
        if (enemy.Flash > 0f)
        {
            enemy.Flash -= dt;
            if (enemy.Flash <= 0f) RestoreEnemyMaterials(enemy);
        }
        if (enemy.Knock.sqrMagnitude > .0004f)
        {
            enemy.Root.position = MoveAroundProps(enemy.Root.position, enemy.Knock * dt, enemy.Size * .68f);
            enemy.Knock *= Mathf.Exp(-9f * dt);
        }
        else enemy.Knock = Vector3.zero;
        enemy.SlowTime = Mathf.Max(0f, enemy.SlowTime - dt);
        enemy.Visual.localScale = Vector3.Lerp(enemy.Visual.localScale, Vector3.one, dt * 13);
    }

    private void ShowDamage(Vector3 position, float amount, bool critical)
    {
        // Rapid hits on the same spot add up into one number instead of stacking.
        for (int i = damageTexts.Count - 1; i >= Mathf.Max(0, damageTexts.Count - 12); i--)
        {
            DamageText recent = damageTexts[i];
            if (Time.unscaledTime - recent.Born > .18f || (recent.Position - position).sqrMagnitude > .6f) continue;
            recent.Amount += amount;
            recent.Value = Mathf.CeilToInt(recent.Amount).ToString();
            recent.Critical |= critical;
            recent.Born = Time.unscaledTime;
            return;
        }
        if (damageTexts.Count >= MaxDamageTexts) damageTexts.RemoveAt(0);
        Vector2 jitter = Random.insideUnitCircle * .25f;
        damageTexts.Add(new DamageText
        {
            Position = position + new Vector3(jitter.x, 0f, jitter.y),
            Value = Mathf.CeilToInt(amount).ToString(),
            Amount = amount,
            Born = Time.unscaledTime,
            Critical = critical
        });
    }

    private void DrawDamageNumbers(float scale, float offsetX, float offsetY)
    {
        const float lifetime = .7f;
        for (int i = damageTexts.Count - 1; i >= 0; i--)
        {
            DamageText text = damageTexts[i];
            float t = (Time.unscaledTime - text.Born) / lifetime;
            if (t >= 1f)
            {
                if (Event.current.type == EventType.Repaint) damageTexts.RemoveAt(i);
                continue;
            }
            Vector3 screen = view.WorldToScreenPoint(text.Position + Vector3.up * (1.1f + t * .9f));
            if (screen.z < 0f) continue;
            float x = (screen.x - offsetX) / scale;
            float y = (Screen.height - screen.y - offsetY) / scale;
            float pop = t < .15f ? 1f + (1f - t / .15f) * .45f : 1f;
            int size = Mathf.RoundToInt((text.Critical ? 26 : 17) * pop);
            float alpha = 1f - t * t;
            Color color = text.Critical ? Gold : Text;
            color.a = alpha;
            Rect rect = new(x - 60, y - 20, 120, 40);
            Label(new Rect(rect.x + 2, rect.y + 2, rect.width, rect.height), text.Value, size,
                new Color(0f, 0f, 0f, alpha * .75f), true, TextAnchor.MiddleCenter);
            Label(rect, text.Value, size, color, true, TextAnchor.MiddleCenter);
        }
    }

    private const string ShakeKey = "crystal-shake";
    private int shakeSetting = -1;

    private bool ShakeEnabled
    {
        get
        {
            if (shakeSetting < 0) shakeSetting = PlayerPrefs.GetInt(ShakeKey, 1);
            return shakeSetting != 0;
        }
    }

    private void ToggleShake()
    {
        shakeSetting = ShakeEnabled ? 0 : 1;
        PlayerPrefs.SetInt(ShakeKey, shakeSetting);
        PlayerPrefs.Save();
    }

    private void Shake(float duration, float strength)
    {
        if (!ShakeEnabled && !smokeTesting) return;
        if (strength < shakeStrength * (shakeTime / Mathf.Max(.001f, shakeDuration))) return;
        shakeDuration = shakeTime = duration;
        shakeStrength = strength;
    }

    private Vector3 ShakeOffset(float dt)
    {
        if (shakeTime <= 0f) return Vector3.zero;
        shakeTime = Mathf.Max(0f, shakeTime - Mathf.Max(dt, Time.unscaledDeltaTime * .5f));
        float fade = shakeTime / Mathf.Max(.001f, shakeDuration);
        Vector2 jitter = Random.insideUnitCircle * (shakeStrength * fade);
        return new Vector3(jitter.x, 0f, jitter.y);
    }

    private void HitStop(float seconds)
    {
        if (smokeTesting) return;
        hitStopUntil = Mathf.Max(hitStopUntil, Time.unscaledTime + seconds);
    }

    private void PlayKillSound()
    {
        if (!audioEnabled || Time.unscaledTime - lastKillSound < .05f) return;
        lastKillSound = Time.unscaledTime;
        sfxSource.pitch = Random.Range(.85f, 1.2f);
        sfxSource.PlayOneShot(killSound, .7f);
    }

    private void PlayCollectSound()
    {
        collectCombo = Time.unscaledTime - lastCollectSound < .45f ? Mathf.Min(collectCombo + 1, 14) : 0;
        lastCollectSound = Time.unscaledTime;
        if (!audioEnabled) return;
        audioSource.pitch = 1f + collectCombo * .045f;
        audioSource.PlayOneShot(collectSound);
    }

    private void TestFeedbackAndPixelFx()
    {
        Begin();
        Vector3 origin = actor.position;
        SpawnEnemy(0, origin + Vector3.right * 2f);
        Enemy target = enemies[^1];
        target.Health = target.MaxHealth = 10000f;
        Hurt(target, 5f);
        if (target.Flash <= 0f || damageTexts.Count == 0 || target.Knock.x <= 0f)
            throw new Exception("Hit flash, damage number or knockback failed");
        float knock = target.Knock.magnitude;
        UpdateEnemyFeedback(target, .1f);
        if (target.Knock.magnitude >= knock) throw new Exception("Knockback did not settle");
        UpdateEnemyFeedback(target, .1f);
        if (target.Flash > 0f || target.Renderers.Length > 0 && target.Renderers[0].sharedMaterial == Paint(Color.white))
            throw new Exception("Hit flash did not restore the enemy materials");

        Shoot(Vector3.right, 1f);
        Transform pooled = shots[^1].Root;
        int pooledCount = shots.Count;
        Begin();
        if (shots.Count != 0 || pooled.gameObject.activeSelf) throw new Exception("Projectiles were not returned to the pool");
        Shoot(Vector3.right, 1f);
        if (shots[^1].Root != pooled || pooledCount != 1) throw new Exception("The projectile pool was not reused");

        if (!spriteShader) throw new Exception("The PixelFX sprite shader was not included in the build");
        var sheet = new Texture2D(64, 16) { name = "smoke_test" };
        RegisterEffectSheet(sheet);
        if (!effectSheets.TryGetValue("smoke_test", out EffectSheet registered) || registered.Columns != 4 || registered.Rows != 1)
            throw new Exception("Sprite sheet frame layout was not detected");
        var grid = new Texture2D(64, 32) { name = "smoke_grid_add_4x2" };
        RegisterEffectSheet(grid);
        if (!effectSheets.TryGetValue("smoke_grid", out registered) || registered.Columns != 4 || registered.Rows != 2 || !registered.Additive)
            throw new Exception("Sprite sheet name options were not read");
        bool fallbackRan = false;
        if (!PlayEffect("smoke_test", origin, 1f, () => fallbackRan = true) || fallbackRan || spriteEffects.Count != 1)
            throw new Exception("A registered sprite effect did not play");
        MoveSpriteEffects(.1f);
        if (spriteEffects.Count != 1) throw new Exception("Sprite effect ended too early");
        MoveSpriteEffects(1f);
        if (spriteEffects.Count != 0) throw new Exception("Sprite effect did not finish");
        if (PlayEffect("missing_effect", origin, 1f, () => fallbackRan = true) || !fallbackRan)
            throw new Exception("A missing sprite sheet did not fall back to the built-in effect");
        effectSheets.Clear();
    }
}
