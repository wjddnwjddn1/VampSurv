using System.Collections.Generic;
using UnityEngine;

public sealed partial class CrystalSurvivor
{
    private readonly Dictionary<Transform, List<Bounds>> propObstacles = new();

    private void BuildMineTerrain(Transform chunk, Vector2Int key)
    {
        var random = new System.Random(unchecked((62167 + terrainTheme * 32719 + key.x * 73856093) ^ key.y * 19349663));
        BuildBedrock(chunk, key, random);
        if (terrainTheme == FloodgateChapter && key == Vector2Int.zero) BuildSpillway(chunk);
        if (terrainTheme == 1) BuildDrainage(chunk);
        if (terrainTheme == 0 || terrainTheme == 3) BuildRailBed(chunk, random);

        float side = ((key.x ^ key.y) & 1) == 0 ? -1f : 1f;
        Vector3 main = new(side * (5.3f + (float)random.NextDouble()), 0f, terrainTheme == 3 ? 1.2f : 3.25f);
        if (terrainTheme == 1) main = new Vector3(side < 0f ? -1f : 6.4f, 0f, 4.65f);
        Vector3 outcrop = new(-side * (5.4f + (float)random.NextDouble()), 0f, -6.1f);
        BuildMineCluster(chunk, main, outcrop, random, key);
    }

    private void RetireMineChunk(Transform chunk)
    {
        propObstacles.Remove(chunk);
        Destroy(chunk.GetComponent<MeshFilter>().sharedMesh);
        Transform channel = chunk.Find("Drainage channel");
        if (channel) Destroy(channel.GetComponent<MeshFilter>().sharedMesh);
        Remove(chunk);
    }

    private void BuildBedrock(Transform chunk, Vector2Int key, System.Random random)
    {
        const int cells = 14;
        const int stride = cells + 1;
        float half = ChunkSide * .5f;
        float step = ChunkSide / cells;
        var vertices = new Vector3[stride * stride];
        var faces = new List<int>[floorMaterials.Length];
        for (int i = 0; i < faces.Length; i++) faces[i] = new List<int>();

        for (int z = 0; z <= cells; z++)
        for (int x = 0; x <= cells; x++)
        {
            bool interior = x > 0 && z > 0 && x < cells && z < cells;
            float jitterX = interior ? ((float)random.NextDouble() - .5f) * step * .85f : 0f;
            float jitterZ = interior ? ((float)random.NextDouble() - .5f) * step * .85f : 0f;
            float px = x * step - half + jitterX;
            float pz = z * step - half + jitterZ;
            float noise = Mathf.PerlinNoise((chunk.position.x + px) * .18f + 51f, (chunk.position.z + pz) * .18f + 32f);
            vertices[z * stride + x] = new Vector3(px, -.026f - noise * .13f, pz);
        }
        for (int z = 0; z < cells; z++)
        for (int x = 0; x < cells; x++)
        {
            int a = z * stride + x;
            int b = a + stride;
            if (random.Next(2) == 0)
            {
                AddRockFace(a, b, b + 1);
                AddRockFace(a, b + 1, a + 1);
            }
            else
            {
                AddRockFace(a, b, a + 1);
                AddRockFace(a + 1, b, b + 1);
            }
        }

        var mesh = new Mesh { name = $"Bedrock {key}", vertices = vertices, subMeshCount = faces.Length };
        for (int i = 0; i < faces.Length; i++) mesh.SetTriangles(faces[i], i);
        mesh.RecalculateNormals();
        chunk.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        chunk.gameObject.AddComponent<MeshRenderer>().sharedMaterials = floorMaterials;

        void AddRockFace(int a, int b, int c)
        {
            Vector3 point = (vertices[a] + vertices[b] + vertices[c]) / 3f + chunk.position;
            float broad = Mathf.PerlinNoise(point.x * .103f + 41f, point.z * .103f + 46f);
            float grain = (float)random.NextDouble() * .17f;
            int index = Mathf.Clamp(Mathf.FloorToInt((broad * .87f + grain) * faces.Length), 0, faces.Length - 1);
            faces[index].Add(a);
            faces[index].Add(b);
            faces[index].Add(c);
        }
    }

    private void BuildDrainage(Transform chunk)
    {
        const int steps = 8;
        var points = new Vector3[(steps + 1) * 2];
        var indices = new int[steps * 6];
        for (int i = 0; i <= steps; i++)
        {
            float z = i * (ChunkSide / steps) - ChunkSide * .5f;
            float phase = (chunk.position.z + z) * .26f;
            float center = 3.1f + Mathf.Sin(phase) * 1.35f + Mathf.Sin(phase * .43f) * .76f;
            float bank = .72f + Mathf.Sin(phase * .71f) * .23f;
            points[i * 2] = new Vector3(center - bank, -.018f, z);
            points[i * 2 + 1] = new Vector3(center + bank, -.018f, z);
            if (i == steps) continue;
            int a = i * 2;
            int f = i * 6;
            indices[f] = a;
            indices[f + 1] = a + 2;
            indices[f + 2] = a + 3;
            indices[f + 3] = a;
            indices[f + 4] = a + 3;
            indices[f + 5] = a + 1;
        }
        var mesh = new Mesh { name = "Drainage channel", vertices = points, triangles = indices };
        mesh.RecalculateNormals();
        var drain = new GameObject("Drainage channel");
        drain.transform.SetParent(chunk, false);
        drain.AddComponent<MeshFilter>().sharedMesh = mesh;
        drain.AddComponent<MeshRenderer>().sharedMaterial = Paint(new(.105f, .277f, .340f));
    }

    private void BuildRailBed(Transform chunk, System.Random random)
    {
        const float railZ = -2.45f;
        Color rust = new(.36f, .28f, .21f);
        Color wood = new(.24f, .182f, .139f);
        for (int i = 0; i < 12; i++)
        {
            float x = -11f + i * 2f;
            Transform sleeper = Shape("Rail sleeper", PrimitiveType.Cube, new(x, -.003f, railZ),
                new(.24f, .072f, 1.37f), wood, chunk);
            sleeper.localRotation = Quaternion.Euler(0, random.Next(-8, 9), 0);
        }
        for (int side = -1; side <= 1; side += 2)
            Shape("Mine track", PrimitiveType.Cube, new(0, .055f, railZ + side * .46f),
                new(ChunkSide, .075f, .065f), rust, chunk);
    }

    private void BuildMineCluster(Transform chunk, Vector3 main, Vector3 outcrop, System.Random random, Vector2Int key)
    {
        Transform structure = AddLocalLandmark(chunk, key, main);
        if (structure) RegisterSolidProp(chunk, structure);
        AddRockPatch(chunk, main, random, 2.6f, 4);
        AddRockPatch(chunk, outcrop, random, 2.2f, 5);

        int[] props = ThemeProps[terrainTheme];
        int propIndex = props[random.Next(props.Length)];
        GameObject regionalProp = propIndex < sceneryModels.Length ? sceneryModels[propIndex] : null;
        Vector3 side = new(main.x < 0f ? -1f : 1f, 0f, .25f);
        PlaceGroundedProp(lanternModel, main - side * 1.42f, .8f, chunk, random, Gold);
        if (regionalProp) PlaceGroundedProp(regionalProp, main + side * (structure ? 2.15f : .95f), .95f, chunk, random, Mint, true);
        if (terrainTheme == 0 && key == Vector2Int.zero)
            PlaceGroundedProp(chestModel, main + new Vector3(.4f, 0, 1.92f), .90f, chunk, random, Gold);

        PlaceGroundedProp(depositModel, outcrop, 1.22f, chunk, random, Mint, true);
        if (terrainTheme >= 2 && terrainTheme != 3 && sceneryModels.Length > 12)
        {
            GameObject crystalProp = sceneryModels[10 + random.Next(3)];
            if (crystalProp) PlaceGroundedProp(crystalProp, outcrop + new Vector3(1.25f, 0f, .64f), .75f, chunk, random, Mint);
        }
    }

    private void PlaceGroundedProp(GameObject prefab, Vector3 position, float height, Transform parent,
        System.Random random, Color color, bool solid = false)
    {
        Transform prop = SpawnModel(prefab, position + Vector3.down * .06f, height, parent, color, false);
        prop.localRotation = Quaternion.Euler(0, random.Next(360), 0);
        PlayLoop(prop.GetComponentInChildren<Animation>(), "idle");
        if (solid) RegisterSolidProp(parent, prop);
    }

    private void RegisterSolidProp(Transform chunk, Transform prop)
    {
        Renderer[] renderers = prop.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        Vector3 size = bounds.size;
        bounds.size = new Vector3(size.x * .79f, size.y, size.z * .79f);
        if (!propObstacles.TryGetValue(chunk, out var list))
            propObstacles.Add(chunk, list = new List<Bounds>());
        list.Add(bounds);
    }

    private float PropOverlap(Vector3 point, float radius)
    {
        float overlap = supplyCart ? OverlapWith(supplyCartBounds, point, radius) : 0f;
        Vector2Int key = ChunkAt(point);
        for (int z = -1; z <= 1; z++)
        for (int x = -1; x <= 1; x++)
        {
            if (!terrain.TryGetValue(key + new Vector2Int(x, z), out Transform chunk) ||
                !propObstacles.TryGetValue(chunk, out var shapes)) continue;
            foreach (Bounds shape in shapes)
                overlap = Mathf.Max(overlap, OverlapWith(shape, point, radius));
        }
        return overlap;
    }

    private static float OverlapWith(Bounds shape, Vector3 point, float radius)
    {
        float px = shape.extents.x + radius - Mathf.Abs(shape.center.x - point.x);
        float pz = shape.extents.z + radius - Mathf.Abs(shape.center.z - point.z);
        return Mathf.Max(0f, Mathf.Min(px, pz));
    }

    private Vector3 MoveAroundProps(Vector3 position, Vector3 movement, float radius)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(movement.magnitude / .24f));
        Vector3 delta = movement / steps;
        for (int i = 0; i < steps; i++)
        {
            float current = PropOverlap(position, radius);
            float direct = PropOverlap(position + delta, radius);
            if (direct == 0f || (current > 0f && direct <= current))
            {
                position += delta;
                continue;
            }
            Vector3 sideways = new(delta.x, 0f, 0f);
            Vector3 lengthwise = new(0f, 0f, delta.z);
            if (PropOverlap(position + sideways, radius) <= current) position += sideways;
            if (PropOverlap(position + lengthwise, radius) <= current) position += lengthwise;
        }
        return position;
    }

    private Vector3 FindObjectiveSpace(Vector3 origin, float clearance = 2.25f, float step = 2.5f)
    {
        if (PropOverlap(origin, clearance) == 0f) return origin;
        for (float distance = step; distance <= 7.5f; distance += step)
        for (int i = 0; i < 8; i++)
        {
            float angle = i * Mathf.PI / 4f;
            Vector3 point = origin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
            if (PropOverlap(point, clearance) == 0f) return point;
        }
        return origin;
    }

    private void AddRockPatch(Transform parent, Vector3 center, System.Random random, float radius, int count)
    {
        Color stone = floorMaterials[2].color * .78f;
        for (int i = 0; i < count; i++)
        {
            float angle = (float)random.NextDouble() * Mathf.PI * 2f;
            float distance = radius * (.46f + (float)random.NextDouble() * .54f);
            float size = .23f + (float)random.NextDouble() * .55f;
            Vector3 position = center + new Vector3(Mathf.Cos(angle) * distance, -.075f, Mathf.Sin(angle) * distance);
            Transform stoneShape = Shape("Broken rock", PrimitiveType.Cube, position + Vector3.up * size * .18f,
                new(size, size * .53f, size * .72f), stone, parent);
            stoneShape.localRotation = Quaternion.Euler(17, random.Next(360), 22);
        }
    }
}
