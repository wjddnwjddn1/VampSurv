using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class CrystalSurvivor
{
    private const float SpillLength = 8.5f;
    private const float SpillHalfWidth = 1.35f;
    private const float SpillLeadTime = 1.1f;
    private static readonly Vector3[] FloodgateLocations = { new(-6f, 0f, -7f), new(6.5f, 0f, 7f) };

    private Transform spillWarning;
    private float spillAt = 6f;

    private void BuildSpillway(Transform chunk)
    {
        Color water = new(.11f, .30f, .41f);
        Color stone = new(.24f, .35f, .42f);
        Shape("Spillway water", PrimitiveType.Cube, new(0f, -.016f, 0f),
            new(SpillLength * 2f, .02f, SpillHalfWidth * 2f), water, chunk);
        for (int side = -1; side <= 1; side += 2)
        {
            Shape("Spillway bank", PrimitiveType.Cube, new(0f, .015f, side * (SpillHalfWidth + .17f)),
                new(SpillLength * 2f, .06f, .34f), stone, chunk);
            for (int i = -2; i <= 2; i++)
                Shape("Bank marker", PrimitiveType.Cube, new(i * 3.4f, .045f, side * (SpillHalfWidth + .18f)),
                    new(.48f, .025f, .22f), Copper, chunk);
        }
    }

    private void UpdateFloodgate()
    {
        if (rescueStep != RescueStep.Signal)
        {
            if (spillWarning) ClearFloodgate();
            return;
        }
        if (elapsed < spillAt - SpillLeadTime) return;
        if (elapsed >= spillAt)
        {
            Remove(spillWarning);
            spillWarning = null;
            spillAt = elapsed + 8f;
            for (int i = -2; i <= 2; i++)
            {
                Vector3 source = Vector3.right * i * 3.15f;
                FxShockwave(source, 1.2f, Sky, .29f, .23f);
                FxEmbers(source + Vector3.up * .03f, 5, Sky, 2.8f);
            }
            PlaySfx(whooshSound, .58f);
            if (Mathf.Abs(actor.position.x) <= SpillLength && Mathf.Abs(actor.position.z) <= SpillHalfWidth)
                DamagePlayer(15f);
            return;
        }
        if (!spillWarning)
        {
            spillWarning = new GameObject("Spillway warning").transform;
            Vector3 a = new(-SpillLength, .085f, -SpillHalfWidth);
            Vector3 b = new(SpillLength, .085f, -SpillHalfWidth);
            Vector3 c = new(SpillLength, .085f, SpillHalfWidth);
            Vector3 d = new(-SpillLength, .085f, SpillHalfWidth);
            WarningStroke(spillWarning, a, b, .1f, Warning);
            WarningStroke(spillWarning, b, c, .1f, Warning);
            WarningStroke(spillWarning, c, d, .1f, Warning);
            WarningStroke(spillWarning, d, a, .1f, Warning);
            for (int i = -3; i <= 3; i++)
            {
                float x = 2.15f * i;
                WarningStroke(spillWarning, new(x - .45f, .075f, -.52f), new(x + .45f, .075f, .52f), .09f, Coral);
            }
            PlaySfx(bossWarningSound, .48f);
        }
    }

    private void ClearFloodgate()
    {
        Remove(spillWarning);
        spillWarning = null;
        spillAt = 6f;
    }

    private void TestFloodgate(bool capture)
    {
        SelectChapter(FloodgateChapter);
        Begin();
        if (!EndlessUnlocked || chapter != FloodgateChapter ||
            !terrain[Vector2Int.zero].Find("Spillway water") || !relay || !relay.Find("Floodgate valve"))
            throw new Exception("Floodgate map did not load after the campaign");

        Vector3 entry = actor.position;
        const float edgeMargin = .06f;
        float startingHealth = hp;
        elapsed = spillAt - .5f;
        actor.position = Vector3.forward * (SpillHalfWidth - edgeMargin);
        UpdateFloodgate();
        if (!spillWarning || hp != startingHealth)
            throw new Exception("Spillway did not warn before dealing damage");
        if (capture) SavePreview("CrystalSurvivor-map6-spillway.png");
        elapsed = spillAt;
        actor.position = Vector3.forward * (SpillHalfWidth + edgeMargin);
        UpdateFloodgate();
        if (hp != startingHealth || spillWarning)
            throw new Exception("Spillway hit outside the warning or left a stale warning");
        elapsed = spillAt;
        actor.position = Vector3.forward * (SpillHalfWidth - edgeMargin);
        UpdateFloodgate();
        if (hp != startingHealth - 15f)
            throw new Exception("Spillway did not hit inside the warning");

        Vector3 previous = entry;
        foreach (Vector3 _ in FloodgateLocations)
        {
            if (!HasFloodgateRoute(previous, relay.position))
                throw new Exception("Terrain blocked the route to a floodgate");
            previous = actor.position = relay.position;
            AdvanceRescue(SignalHoldTime);
        }
        Enemy guardian = enemies.Find(enemy => enemy.Kind == 2);
        if (guardian == null || rescueStep != RescueStep.Guardian)
            throw new Exception("Closing both floodgates did not summon the guardian");
        Hurt(guardian, 1000f);
        if (!rescueLift || !HasFloodgateRoute(previous, rescueLift.position))
            throw new Exception("Floodgate exit was missing or blocked");
        actor.position = rescueLift.position;
        AdvanceRescue(.01f);
        if (phase != Phase.RescueComplete || clearedChapters != Chapters.Length || !EndlessUnlocked)
            throw new Exception("Finishing the floodgate mission did not record completion");
    }

    private bool HasFloodgateRoute(Vector3 from, Vector3 to)
    {
        Vector2Int start = new(Mathf.RoundToInt(from.x * 2f), Mathf.RoundToInt(from.z * 2f));
        Vector2Int end = new(Mathf.RoundToInt(to.x * 2f), Mathf.RoundToInt(to.z * 2f));
        Vector2Int[] directions = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
        var visited = new HashSet<Vector2Int> { start };
        var pending = new Queue<Vector2Int>();
        pending.Enqueue(start);
        while (pending.Count > 0)
        {
            Vector2Int tile = pending.Dequeue();
            if (tile == end) return true;
            foreach (Vector2Int direction in directions)
            {
                Vector2Int next = tile + direction;
                if (Mathf.Abs(next.x) > 48 || Mathf.Abs(next.y) > 48 || !visited.Add(next)) continue;
                Vector3 position = new(next.x * .5f, 0f, next.y * .5f);
                if (PropOverlap(position, .33f) <= 0f) pending.Enqueue(next);
            }
        }
        return false;
    }
}
