using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Each story map gets its own hazard so the maps play differently, not only look different:
//   2맵 침수 갱도  - water puddles slow everyone, and a shock spreads through the whole puddle
//   3맵 수정 심장  - crystal spikes burst out of the floor after a short purple warning
//   4맵 폐기 공방  - runaway mine carts race along a marked lane and run over anything in it
//   5맵 균열 제어실 - the ceiling sheds rocks (see Hazards.cs)
// Endless cycles rocks, spikes and carts every three minutes after the second minute.
public sealed partial class CrystalSurvivor
{
    private enum StageHazard { None, Puddles, Spikes, Minecart, Rockfall }

    private StageHazard CurrentHazard
    {
        get
        {
            if (endlessMode)
            {
                if (elapsed < 120f) return StageHazard.None;
                int cycle = Mathf.FloorToInt((elapsed - 120f) / 180f) % 3;
                return cycle == 0 ? StageHazard.Rockfall : cycle == 1 ? StageHazard.Spikes : StageHazard.Minecart;
            }
            return chapter switch
            {
                1 => StageHazard.Puddles,
                2 => StageHazard.Spikes,
                3 => StageHazard.Minecart,
                4 => StageHazard.Rockfall,
                _ => StageHazard.None
            };
        }
    }

    private static string HazardBriefing(int map) => map switch
    {
        1 => "현장 경고: 물웅덩이에서는 모두 느려집니다. 물에 잠긴 적은 감전이 웅덩이 전체로 번집니다.",
        2 => "현장 경고: 바닥이 보랏빛으로 빛나면 곧 수정 가시가 솟습니다. 적도 함께 찔립니다.",
        3 => "현장 경고: 붉은 선이 깔리면 폭주 광차가 지나갑니다. 선 위의 모든 것을 칩니다.",
        4 => "현장 경고: 그림자가 커지는 곳에 돌이 떨어집니다. 적을 그 아래로 유인하세요.",
        FloodgateChapter => "현장 경고: 붉은 역류 구간에 들어가면 물살에 휩쓸립니다. 수문 표시 안에서 버티세요.",
        _ => "현장 경고: 특이 사항 없음. 수정을 모으며 장비를 익히세요."
    };

    // ---------- Water puddles ----------

    private sealed class Puddle { public Transform Root; public Vector3 At; public float Radius; }
    private readonly List<Puddle> puddles = new();
    private const int PuddleCount = 9;
    private float playerWaterFactor = 1f;
    private float puddleSplashClock;

    private void UpdatePuddles(float dt)
    {
        bool active = CurrentHazard == StageHazard.Puddles;
        for (int i = puddles.Count - 1; i >= 0; i--)
        {
            if (active && (puddles[i].At - actor.position).sqrMagnitude < 32f * 32f) continue;
            Release("puddle", puddles[i].Root);
            puddles.RemoveAt(i);
        }
        playerWaterFactor = 1f;
        if (!active)
        {
            foreach (Enemy enemy in enemies) enemy.InWater = false;
            return;
        }
        // Keep a handful of puddles around the player; new ones appear just beyond the screen edge.
        while (puddles.Count < PuddleCount)
        {
            Vector2 ring = Random.insideUnitCircle.normalized * Random.Range(puddles.Count < 3 ? 4f : 14f, 24f);
            SpawnPuddle(actor.position + new Vector3(ring.x, 0f, ring.y), Random.Range(1.7f, 2.8f));
        }
        Puddle under = PuddleAt(actor.position);
        if (under != null)
        {
            playerWaterFactor = .78f;
            puddleSplashClock -= dt;
            if (puddleSplashClock <= 0f && lastMovement.sqrMagnitude > .01f && FxReady)
            {
                puddleSplashClock = .12f;
                FxDust(actor.position, .5f, 2, new Color(.6f, .85f, 1f, .8f));
            }
        }
        foreach (Enemy enemy in enemies) enemy.InWater = enemy.Kind != 2 && PuddleAt(enemy.Root.position) != null;
    }

    private void SpawnPuddle(Vector3 at, float radius)
    {
        at.y = 0f;
        Transform root = PooledShape("puddle", "Water puddle", PrimitiveType.Cylinder, at + Vector3.up * .025f,
            new Vector3(radius * 2f, .01f, radius * 2f * Random.Range(.75f, 1f)), new Color(.16f, .42f, .52f));
        root.rotation = Quaternion.Euler(0f, Random.Range(0f, 180f), 0f);
        var renderer = root.GetComponent<Renderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (root.TryGetComponent<Collider>(out var collider)) collider.enabled = false;
        puddles.Add(new Puddle { Root = root, At = at, Radius = radius });
    }

    private Puddle PuddleAt(Vector3 position)
    {
        foreach (Puddle puddle in puddles)
        {
            Vector3 d = position - puddle.At;
            d.y = 0f;
            if (d.sqrMagnitude < puddle.Radius * puddle.Radius * .8f) return puddle;
        }
        return null;
    }

    // A shock on an enemy standing in water reaches everyone else in that puddle.
    private bool spreadingShock;

    private void SpreadShockThroughWater(Enemy source, float duration)
    {
        if (spreadingShock || !source.InWater) return;
        Puddle puddle = PuddleAt(source.Root.position);
        if (puddle == null) return;
        spreadingShock = true;
        int reached = 0;
        foreach (Enemy enemy in enemies)
        {
            if (enemy == source || !enemy.InWater || enemy.ShockTime > 0f) continue;
            Vector3 d = enemy.Root.position - puddle.At;
            d.y = 0f;
            if (d.sqrMagnitude > puddle.Radius * puddle.Radius) continue;
            ApplyShock(enemy, duration);
            if (FxReady && reached++ < 6) FxLightning(source.Root.position + Vector3.up * .2f, enemy.Root.position + Vector3.up * .2f, ShockYellow, .06f);
        }
        if (FxReady) FxShockwave(puddle.At, puddle.Radius, ShockYellow, .25f, .12f);
        spreadingShock = false;
    }

    // ---------- Mine carts ----------

    private sealed class Cart { public Transform Lane, Body; public Vector3 From, Direction; public float Clock; public bool HitPlayer; public HashSet<Enemy> Hit; }
    private readonly List<Cart> carts = new();
    private float nextCartTime;
    private const float CartWarn = 1.6f;
    private const float CartSpeed = 24f;
    private const float CartLength = 46f;
    private const float CartPlayerDamage = 18f;
    private const float CartEnemyDamage = 90f;

    private void UpdateCarts(float dt)
    {
        if (!BossFight && CurrentHazard == StageHazard.Minecart && elapsed >= nextCartTime && elapsed >= (endlessMode ? 0f : 35f))
        {
            nextCartTime = elapsed + Mathf.Lerp(12f, 7f, Mathf.Clamp01(elapsed / 600f)) * Random.Range(.85f, 1.15f);
            LaunchCart();
            if (!hazardHintShown && !smokeTesting && !capturingUi)
            {
                hazardHintShown = true;
                ShowToast("폭주 광차! 붉은 선에서 벗어나고, 적을 선 위로 모으세요");
            }
        }
        for (int i = carts.Count - 1; i >= 0; i--)
        {
            Cart cart = carts[i];
            cart.Clock += dt;
            if (cart.Clock < CartWarn)
            {
                // The lane blinks faster as the cart gets close.
                bool on = Mathf.Repeat(cart.Clock * Mathf.Lerp(4f, 14f, cart.Clock / CartWarn), 1f) < .6f;
                cart.Lane.gameObject.SetActive(on);
                continue;
            }
            cart.Lane.gameObject.SetActive(true);
            if (!cart.Body)
            {
                cart.Body = Rent("cart_lp", () => BuildLowPolyCart(null, Vector3.zero));
                cart.Body.position = cart.From;
                cart.Body.rotation = Quaternion.LookRotation(cart.Direction);
                PlaySfx(rumbleSound, .55f, .3f);
            }
            float travelled = (cart.Clock - CartWarn) * CartSpeed;
            Vector3 at = cart.From + cart.Direction * travelled;
            cart.Body.position = at;
            if (FxReady && Random.value < dt * 40f) FxEmbers(at + Vector3.up * .1f - cart.Direction * .8f, 1, Gold, 2f, .4f);
            RunOver(cart, at);
            if (phase != Phase.Playing) return;
            if (travelled < CartLength) continue;
            Release("cart_lane", cart.Lane);
            Release("cart_lp", cart.Body);
            carts.RemoveAt(i);
        }
    }

    private void LaunchCart()
    {
        // The lane passes close to the player, at a random angle.
        Vector3 direction = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
        Vector3 side = Vector3.Cross(Vector3.up, direction);
        Vector3 center = actor.position + side * Random.Range(-1.5f, 1.5f) + lastMovement * 1.5f;
        center.y = 0f;
        Vector3 from = center - direction * CartLength * .5f;
        Transform lane = PooledShape("cart_lane", "Cart lane", PrimitiveType.Cube, center + Vector3.up * .03f,
            new Vector3(1.9f, .01f, CartLength), new Color(.75f, .16f, .14f));
        lane.rotation = Quaternion.LookRotation(direction);
        lane.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (lane.TryGetComponent<Collider>(out var collider)) collider.enabled = false;
        carts.Add(new Cart { Lane = lane, From = from, Direction = direction, Hit = new HashSet<Enemy>() });
        StressMark("cart");
        PlaySfx(eliteSound, .4f, .3f);
    }

    private void RunOver(Cart cart, Vector3 at)
    {
        string saved = damageSource;
        damageSource = "광차";
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            if (i >= enemies.Count) continue;
            Enemy enemy = enemies[i];
            if (cart.Hit.Contains(enemy)) continue;
            Vector3 d = enemy.Root.position - at;
            d.y = 0f;
            float reach = 1.1f + enemy.Size * .5f;
            if (d.sqrMagnitude > reach * reach) continue;
            cart.Hit.Add(enemy);
            enemy.Knock = Vector3.ClampMagnitude(enemy.Knock + (cart.Direction * 6f + Vector3.Cross(Vector3.up, cart.Direction) * Mathf.Sign(Vector3.Dot(d, Vector3.Cross(Vector3.up, cart.Direction)) + .01f) * 4f), 9f);
            Hurt(enemy, enemy.Kind == 2 ? CartEnemyDamage * 1.5f : CartEnemyDamage);
        }
        damageSource = saved;
        if (cart.HitPlayer) return;
        Vector3 p = actor.position - at;
        p.y = 0f;
        if (p.sqrMagnitude > 1.15f * 1.15f) return;
        cart.HitPlayer = true;
        DamagePlayer(CartPlayerDamage);
    }

    // ---------- Shared reset ----------

    private bool hazardHintShown;

    private void ResetStage()
    {
        foreach (Puddle puddle in puddles) Release("puddle", puddle.Root);
        puddles.Clear();
        foreach (Cart cart in carts)
        {
            Release("cart_lane", cart.Lane);
            if (cart.Body) Release("cart_lp", cart.Body);
        }
        carts.Clear();
        nextCartTime = endlessMode ? 0f : 35f;
        hazardHintShown = false;
        playerWaterFactor = 1f;
    }

    private void UpdateStage(float dt)
    {
        UpdatePuddles(dt);
        UpdateCarts(dt);
    }

    private void TestStage()
    {
        int savedChapter = chapter;
        chapter = 1;
        Begin();
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        UpdateStage(.01f);
        if (puddles.Count != PuddleCount) throw new System.Exception("Puddles did not appear in the flooded map");
        puddles.ForEach(p => Release("puddle", p.Root));
        puddles.Clear();
        SpawnPuddle(actor.position + Vector3.forward * 6f, 2.6f);
        for (int i = 0; i < PuddleCount - 1; i++) SpawnPuddle(actor.position + Vector3.back * 25f + Vector3.right * i * 6f, 1.7f);
        SpawnEnemy(0, actor.position + Vector3.forward * 6f);
        SpawnEnemy(0, actor.position + Vector3.forward * 6.8f);
        UpdateStage(.01f);
        if (!enemies[0].InWater || !enemies[1].InWater) throw new System.Exception("Enemies in a puddle were not marked wet");
        ApplyShock(enemies[0], .5f);
        if (enemies[1].ShockTime <= 0f) throw new System.Exception("Shock did not spread through the water");

        chapter = 3;
        Begin();
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        if (CurrentHazard != StageHazard.Minecart) throw new System.Exception("Workshop map has no mine carts");
        elapsed = 40f;
        nextCartTime = elapsed;
        UpdateStage(.01f);
        if (carts.Count != 1) throw new System.Exception("Mine cart did not launch");
        Cart cart = carts[0];
        SpawnEnemy(0, cart.From + cart.Direction * 10f);
        Enemy victim = enemies[^1];
        victim.Health = victim.MaxHealth = 10f;
        float health = hp;
        hitFlash = 0f;
        actor.position = cart.From + cart.Direction * 20f;
        for (int step = 0; step < 200 && carts.Count > 0 && phase == Phase.Playing; step++)
        {
            hitFlash = 0f;
            UpdateCarts(.02f);
        }
        if (enemies.Contains(victim)) throw new System.Exception("Mine cart did not run over the enemy");
        if (hp >= health) throw new System.Exception("Mine cart did not hit the player in its lane");
        chapter = savedChapter;
    }
}
