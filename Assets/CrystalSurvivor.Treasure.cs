using UnityEngine;
using Random = UnityEngine.Random;

// Treasure wisp: now and then a golden wisp shows up, keeps away from the player and leaves after a while.
// Catch it before it escapes and it drops a chest. It never hurts the player.
public sealed partial class CrystalSurvivor
{
    private const float TreasureLife = 15f;
    private const float TreasureFleeRange = 8.5f;
    private float nextTreasureTime;
    private bool spawningTreasure;

    private float FirstTreasureTime => endlessMode ? 90f : 120f;

    private void ResetTreasure() => nextTreasureTime = FirstTreasureTime;

    private void UpdateTreasure(float dt)
    {
        if (!BossFight && elapsed >= nextTreasureTime && !enemies.Exists(e => e.Treasure))
        {
            nextTreasureTime = elapsed + Random.Range(150f, 200f);
            SpawnTreasure(OffscreenEntry());
        }
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            Enemy enemy = enemies[i];
            if (!enemy.Treasure) continue;
            enemy.TreasureLeft -= dt;
            if (FxReady && Random.value < dt * 28f) FxSparkle(enemy.Root.position + Vector3.up * .6f, 1, Gold, .48f);
            if (enemy.TreasureLeft > 0f) continue;
            Vector3 at = enemy.Root.position;
            if (FxReady)
            {
                FxFlash(at + Vector3.up * .6f, Gold, 1.6f, .12f);
                FxSparkle(at + Vector3.up * .6f, 12, Gold, .8f);
            }
            Remove(enemy.Root);
            enemies.RemoveAt(i);
            ShowToast("보물 위습이 도망쳤습니다");
        }
    }

    private void SpawnTreasure(Vector3 position)
    {
        StressMark("treasure");
        spawningTreasure = true;
        GameObject savedOverride = enemyPrefabOverride;
        GameObject goldWisp = FindModel(wispVariants, "wisp-gold");
        if (goldWisp) enemyPrefabOverride = goldWisp;
        SpawnEnemy(1, position);
        enemyPrefabOverride = savedOverride;
        spawningTreasure = false;
        Enemy treasure = enemies[^1];
        treasure.Treasure = true;
        MarkSeen(CollectionKind.Enemy, "treasure");
        treasure.TreasureLeft = TreasureLife;
        treasure.MaxHealth = treasure.Health = (60f + elapsed * .35f) * EnemyHealthScale;
        treasure.Speed = 3.9f;
        treasure.Root.name = "Treasure Wisp";
        treasure.Root.localScale = Vector3.one * 1.25f;
        Transform orb = Shape("Treasure Orb", PrimitiveType.Sphere, Vector3.up * 1.2f, Vector3.one * .26f, Gold, treasure.Root);
        orb.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        SetShotGlow(orb, Gold);
        if (!smokeTesting && !capturingUi) ShowToast("보물 위습 등장! 도망가기 전에 잡으면 상자를 줍니다");
        PlaySfx(chimeSound, .5f, 0f);
    }

    // Run away when the player is close, otherwise drift sideways around them.
    private static Vector3 TreasureSteer(Enemy enemy, Vector3 pull)
    {
        pull.y = 0f;
        float distance = pull.magnitude;
        Vector3 toward = distance > .001f ? pull / distance : Vector3.forward;
        Vector3 side = new(-toward.z, 0f, toward.x);
        if (Mathf.Sin(enemy.Step * .05f) < 0f) side = -side;
        if (distance < TreasureFleeRange) return -toward + side * .45f;
        if (distance > TreasureFleeRange + 6f) return toward * .6f + side * .5f;
        return side * .8f;
    }

    private void DropTreasure(Vector3 origin)
    {
        DropSpecial(PickupKind.Chest, origin);
        for (int i = 0; i < 6; i++)
        {
            Vector2 scatter = Random.insideUnitCircle * .75f;
            DropExperience(origin + new Vector3(scatter.x, 0f, scatter.y), 3);
        }
        PlayJingle(chestJingle, .5f);
        if (FxReady)
        {
            FxCoins(origin + Vector3.up * .5f, 22);
            FxSparkle(origin + Vector3.up * .55f, 16, Gold, 1.1f);
        }
    }

    private void TestTreasure()
    {
        Begin(true);
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        SpawnTreasure(actor.position + Vector3.forward * 3f);
        Enemy treasure = enemies[^1];
        if (!treasure.Treasure || treasure.Shooter) throw new System.Exception("Treasure wisp did not spawn");
        float before = (treasure.Root.position - actor.position).sqrMagnitude;
        float health = hp;
        MoveEnemies(.3f);
        if ((treasure.Root.position - actor.position).sqrMagnitude <= before) throw new System.Exception("Treasure wisp did not flee");
        treasure.Root.position = actor.position;
        hitFlash = 0f;
        MoveEnemies(.05f);
        if (hp != health) throw new System.Exception("Treasure wisp hurt the player");
        int chests = pickups.FindAll(p => p.Kind == PickupKind.Chest).Count;
        Hurt(treasure, 100000f);
        if (pickups.FindAll(p => p.Kind == PickupKind.Chest).Count != chests + 1) throw new System.Exception("Treasure wisp did not drop a chest");

        SpawnTreasure(actor.position + Vector3.forward * 12f);
        enemies[^1].TreasureLeft = .01f;
        UpdateTreasure(.05f);
        if (enemies.Exists(e => e.Treasure)) throw new System.Exception("Treasure wisp did not escape");
    }
}
