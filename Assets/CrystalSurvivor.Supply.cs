using System;
using UnityEngine;

public sealed partial class CrystalSurvivor
{
    [SerializeField] private GameObject supplyFoxModel, supplyCartModel, riftIslandModel;

    private const float SupplyTime = 14f;
    private const float SupplyRadius = 2.1f;
    private Transform supplyCart, supplyFox, supplyRing, relayIsland;
    private Bounds supplyCartBounds;
    private Vector3 supplyFoxDestination;

    private void UpdateSupply(float dt)
    {
        if (!supplyCart)
        {
            if (endlessMode || chapter != 0 || elapsed < SupplyTime || !supplyCartModel || !supplyFoxModel)
                return;
            PlaceSupply();
        }

        Vector3 from = supplyFox.position;
        from.y = 0f;
        Vector3 stride = Vector3.ClampMagnitude(supplyFoxDestination - from, 4.2f * dt);
        Vector3 next = MoveAroundProps(from, stride, .24f);
        bool moving = (next - from).sqrMagnitude > .000001f;
        if (moving) supplyFox.rotation = Quaternion.LookRotation(next - from);
        supplyFox.position = next + Vector3.up * (moving ? .14f * Mathf.Abs(Mathf.Sin(elapsed * 15f)) : 0f);

        if (!supplyRing || (actor.position - supplyCart.position).sqrMagnitude > SupplyRadius * SupplyRadius) return;
        Remove(supplyRing);
        supplyRing = null;
        DropSpecial(PickupKind.Heal, actor.position);
        DropExperience(actor.position, 6);
        PlaySfx(chimeSound, .55f);
        FxShockwave(actor.position, 1.15f, Mint, .28f, .2f);
        ShowToast("보급 회수 · 회복 수정과 경험치 획득");
    }

    private void PlaceSupply()
    {
        Vector3 location = FindObjectiveSpace(actor.position + Vector3.forward * 8f);
        supplyCart = SpawnModel(supplyCartModel, location, 1.2f, null, Gold, false);
        supplyCart.name = "Mine supply vehicle";
        supplyCart.rotation = Quaternion.Euler(0f, 24f, 0f);

        Renderer[] parts = supplyCart.GetComponentsInChildren<Renderer>();
        supplyCartBounds = parts[0].bounds;
        foreach (Renderer part in parts) supplyCartBounds.Encapsulate(part.bounds);
        supplyCartBounds.Expand(new Vector3(-.26f, 0f, -.26f));
        AddBlobShadow(supplyCart, 2.2f);

        supplyRing = MakeCircle(location, Gold);
        supplyRing.SetParent(supplyCart, true);
        supplyRing.localScale = new Vector3(SupplyRadius, 1f, SupplyRadius);

        Vector3 side = (actor.position - location).normalized;
        if (side.sqrMagnitude < .01f) side = Vector3.back;
        supplyFoxDestination = location + side * 2.15f;
        Vector3 foxStart = location + side * 5.2f;
        if (PropOverlap(foxStart, .3f) > 0f) foxStart = supplyFoxDestination;
        supplyFox = SpawnModel(supplyFoxModel, foxStart, .72f, null, Copper, false);
        supplyFox.name = "Mine guide fox";
        supplyFox.rotation = Quaternion.LookRotation(-side);
        AddBlobShadow(supplyFox, 1.0f);
        ShowToast("안내 여우를 따라 보급 광차로 가세요");
    }

    private void DrawSupplyMarker()
    {
        if (!supplyRing || DrawEdgeMarker(supplyCart.position, "보급 광차", Gold)) return;
        Vector2 point = WorldToGui(supplyCart.position + Vector3.up * 1.8f, out bool visible);
        if (!visible) return;
        Rect label = new(point.x - 48f, point.y - 12f, 96f, 24f);
        Card(label, PanelColor, 9f);
        Label(label, "보급 광차", 14, Gold, true, TextAnchor.MiddleCenter);
    }

    private void ClearSupply()
    {
        Remove(supplyCart);
        Remove(supplyFox);
        supplyCart = supplyFox = supplyRing = null;
    }

    private void TestSampleModels(bool capture)
    {
        SelectChapter(0);
        Begin();
        elapsed = SupplyTime;
        UpdateSupply(.1f);
        if (!supplyCart || !supplyFox || !supplyRing)
            throw new Exception("The guide fox or supply vehicle did not appear");
        if (PropOverlap(supplyCart.position, .33f) <= 0f)
            throw new Exception("The supply vehicle did not block movement");
        if (capture) SavePreview("CrystalSurvivor-supply-fox.png");

        actor.position = supplyCart.position + Vector3.back * (SupplyRadius - .05f);
        int drops = pickups.Count;
        UpdateSupply(.1f);
        UpdateSupply(.1f);
        if (supplyRing || pickups.Count != drops + 2 || pickups[drops].Kind != PickupKind.Heal ||
            pickups[drops + 1].Kind != PickupKind.Experience)
            throw new Exception("The supply vehicle did not grant its one-time reward");
        Transform oldCart = supplyCart;
        Transform oldFox = supplyFox;

        SelectChapter(4);
        Begin();
        if (supplyCart || supplyFox || oldCart.gameObject.activeSelf || oldFox.gameObject.activeSelf || !relayIsland)
            throw new Exception("The supply event did not clear, or the floating rift island was missing");
        float height = relayIsland.localPosition.y;
        actor.position = relay.position;
        UpdateRelay(.45f);
        if (relayProgress <= 0f || relayIsland.localPosition.y >= height)
            throw new Exception("The rift island did not respond to stabilization");
        if (capture) SavePreview("CrystalSurvivor-rift-island.png");
    }
}
