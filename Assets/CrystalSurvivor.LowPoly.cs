using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

// Low-poly models built in code: flat-shaded meshes (faceted spheres, prisms) put together into
// a trial miner character and map props (rocks, mine carts, crystal clumps).
// The miner is a trial next to the existing heroes; run --crystal-model-capture to compare them.
public sealed partial class CrystalSurvivor
{
    private readonly Dictionary<string, Mesh> lowPolyMeshes = new();
    private bool modelShowcase;

    // ---------- meshes ----------

    // Every triangle gets its own vertices so normals are per face: that is what makes it look low-poly.
    private static Mesh FlatMesh(string name, List<Vector3> corners, List<int> triangles)
    {
        var vertices = new Vector3[triangles.Count];
        var indices = new int[triangles.Count];
        for (int i = 0; i < triangles.Count; i++)
        {
            vertices[i] = corners[triangles[i]];
            indices[i] = i;
        }
        var mesh = Owned(new Mesh { name = name, vertices = vertices, triangles = indices });
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Icosahedron, optionally with each corner pushed in or out for a rough rock.
    private Mesh FacetBall(float roughness, int seed)
    {
        string key = $"ball{roughness:F2}_{seed}";
        if (lowPolyMeshes.TryGetValue(key, out Mesh cached)) return cached;
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var corners = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1)
        };
        var random = new System.Random(seed);
        for (int i = 0; i < corners.Count; i++)
            corners[i] = corners[i].normalized * .5f * (1f + ((float)random.NextDouble() - .5f) * roughness);
        var triangles = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1
        };
        return lowPolyMeshes[key] = FlatMesh(key, corners, triangles);
    }

    // An n-sided prism from y=0 to y=1, with the top scaled by taper (taper 0 makes a cone).
    private Mesh Prism(int sides, float taper)
    {
        string key = $"prism{sides}_{taper:F2}";
        if (lowPolyMeshes.TryGetValue(key, out Mesh cached)) return cached;
        var corners = new List<Vector3>();
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            corners.Add(new Vector3(Mathf.Cos(a) * .5f, 0f, Mathf.Sin(a) * .5f));
        }
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            corners.Add(new Vector3(Mathf.Cos(a) * .5f * taper, 1f, Mathf.Sin(a) * .5f * taper));
        }
        int bottom = corners.Count; corners.Add(Vector3.zero);
        int top = corners.Count; corners.Add(Vector3.up);
        var triangles = new List<int>();
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            triangles.AddRange(new[] { i, sides + i, j, j, sides + i, sides + j });
            triangles.AddRange(new[] { bottom, i, j });
            triangles.AddRange(new[] { top, sides + j, sides + i });
        }
        return lowPolyMeshes[key] = FlatMesh(key, corners, triangles);
    }

    // A unit box (side 1, y from 0 to 1) whose faces line up with the local axes, so non-uniform scale keeps it square.
    private Mesh Box()
    {
        if (lowPolyMeshes.TryGetValue("box", out Mesh cached)) return cached;
        var corners = new List<Vector3>();
        for (int y = 0; y <= 1; y++)
        {
            corners.Add(new Vector3(-.5f, y, -.5f)); corners.Add(new Vector3(.5f, y, -.5f));
            corners.Add(new Vector3(.5f, y, .5f)); corners.Add(new Vector3(-.5f, y, .5f));
        }
        var triangles = new List<int>
        {
            0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6,
            0, 4, 5, 0, 5, 1, 1, 5, 6, 1, 6, 2, 2, 6, 7, 2, 7, 3, 3, 7, 4, 3, 4, 0
        };
        return lowPolyMeshes["box"] = FlatMesh("box", corners, triangles);
    }

    private Transform Part(string name, Mesh mesh, Vector3 position, Vector3 scale, Color color, Transform parent, Vector3 euler = default)
    {
        var part = new GameObject(name).transform;
        part.SetParent(parent, false);
        part.localPosition = position;
        part.localRotation = Quaternion.Euler(euler);
        part.localScale = scale;
        part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        part.gameObject.AddComponent<MeshRenderer>().sharedMaterial = Paint(color);
        return part;
    }

    private static Transform Pivot(string name, Vector3 position, Transform parent)
    {
        var pivot = new GameObject(name).transform;
        pivot.SetParent(parent, false);
        pivot.localPosition = position;
        return pivot;
    }

    // ---------- trial character: chibi miner ----------

    private static readonly Color Skin = new(1f, .8f, .64f);
    private static readonly Color Overall = new(.27f, .45f, .78f);
    private static readonly Color Leather = new(.45f, .29f, .18f);
    private static readonly Color HelmetYellow = new(1f, .78f, .25f);

    // About 1.75 m tall like the other heroes; big head, short limbs, helmet lamp and a pickaxe on the back.
    private Transform BuildLowPolyMiner(Transform parent, Vector3 position, Color accent)
    {
        var root = new GameObject("Low-poly miner").transform;
        root.SetParent(parent, false);
        root.localPosition = position;
        var rig = root.gameObject.AddComponent<LowPolyRig>();

        Mesh limb = Prism(6, .85f), body = Prism(8, .78f), ball = FacetBall(0f, 1);
        // Legs swing from the hips.
        for (int side = -1; side <= 1; side += 2)
        {
            Transform hip = Pivot(side < 0 ? "Left hip" : "Right hip", new Vector3(side * .15f, .55f, 0f), root);
            Part("Leg", limb, new Vector3(0f, -.42f, 0f), new Vector3(.2f, .42f, .22f), Overall, hip);
            Part("Boot", Prism(6, .9f), new Vector3(0f, -.55f, .04f), new Vector3(.26f, .16f, .34f), Leather, hip);
            if (side < 0) rig.LeftLeg = hip; else rig.RightLeg = hip;
        }
        Transform torso = Pivot("Torso", new Vector3(0f, .52f, 0f), root);
        rig.Torso = torso;
        Part("Body", body, Vector3.zero, new Vector3(.56f, .52f, .44f), Overall, torso);
        Part("Belt", Prism(8, 1f), new Vector3(0f, .08f, 0f), new Vector3(.6f, .08f, .48f), Leather, torso);
        Part("Buckle", Box(), new Vector3(0f, .1f, .23f), new Vector3(.09f, .05f, .03f), Gold, torso);
        Part("Scarf", Prism(8, .9f), new Vector3(0f, .46f, 0f), new Vector3(.46f, .08f, .4f), accent, torso);
        // Arms swing from the shoulders, opposite to the legs.
        for (int side = -1; side <= 1; side += 2)
        {
            Transform shoulder = Pivot(side < 0 ? "Left shoulder" : "Right shoulder", new Vector3(side * .34f, .44f, 0f), torso);
            Part("Arm", limb, new Vector3(0f, -.36f, 0f), new Vector3(.15f, .36f, .16f), Overall, shoulder);
            Part("Glove", ball, new Vector3(0f, -.4f, 0f), Vector3.one * .17f, Leather, shoulder);
            if (side < 0) rig.LeftArm = shoulder; else rig.RightArm = shoulder;
        }
        Transform head = Pivot("Head", new Vector3(0f, .56f, 0f), torso);
        rig.Head = head;
        Part("Face", ball, new Vector3(0f, .27f, 0f), new Vector3(.56f, .5f, .52f), Skin, head);
        for (int side = -1; side <= 1; side += 2)
            Part("Eye", Prism(6, 1f), new Vector3(side * .1f, .29f, .245f), new Vector3(.06f, .04f, .03f), Ink, head, new Vector3(90f, 0f, 0f));
        Part("Nose", ball, new Vector3(0f, .23f, .27f), Vector3.one * .08f, new Color(1f, .66f, .55f), head);
        Part("Helmet", Prism(8, .7f), new Vector3(0f, .4f, 0f), new Vector3(.62f, .26f, .58f), HelmetYellow, head);
        Part("Brim", Prism(8, 1f), new Vector3(0f, .38f, .02f), new Vector3(.7f, .04f, .68f), new Color(.88f, .66f, .2f), head);
        // A plain warm lamp, not glowing, so it does not wash out the face.
        Part("Lamp", Prism(8, 1f), new Vector3(0f, .5f, .27f), new Vector3(.13f, .05f, .13f), new Color(1f, .95f, .72f), head, new Vector3(90f, 0f, 0f));
        // Pickaxe held in the right hand, head up and forward so it reads from the top-down camera.
        Transform pick = Pivot("Pickaxe", new Vector3(0f, -.4f, .02f), rig.RightArm);
        pick.localRotation = Quaternion.Euler(70f, 0f, 0f);
        Part("Handle", limb, new Vector3(0f, -.15f, 0f), new Vector3(.08f, .75f, .08f), Leather, pick);
        // Two short, thick, curved-down prongs read as a pickaxe rather than a spear.
        Part("Pick head", Prism(6, .35f), new Vector3(.03f, .6f, 0f), new Vector3(.16f, .26f, .15f), Iron, pick, new Vector3(0f, 0f, -110f));
        Part("Pick head", Prism(6, .35f), new Vector3(-.03f, .6f, 0f), new Vector3(.16f, .22f, .15f), Iron, pick, new Vector3(0f, 0f, 110f));
        Part("Collar", ball, new Vector3(0f, .58f, 0f), Vector3.one * .12f, accent, pick);
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        return root;
    }

    // Walk cycle from how fast the model moves, idle bob when still.
    private sealed class LowPolyRig : MonoBehaviour
    {
        public Transform LeftLeg, RightLeg, LeftArm, RightArm, Torso, Head;
        private Vector3 last;
        private float phase, speed;

        private void Start() => last = transform.position;

        private void Update()
        {
            float dt = Mathf.Max(Time.deltaTime, .0001f);
            Vector3 moved = transform.position - last;
            moved.y = 0f;
            last = transform.position;
            speed = Mathf.Lerp(speed, Mathf.Clamp01(moved.magnitude / dt / 4f), dt * 10f);
            phase += dt * Mathf.Lerp(2f, 11f, speed);
            float swing = Mathf.Sin(phase) * 38f * speed;
            if (LeftLeg) LeftLeg.localRotation = Quaternion.Euler(swing, 0f, 0f);
            if (RightLeg) RightLeg.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            if (LeftArm) LeftArm.localRotation = Quaternion.Euler(-swing * .8f, 0f, -8f);
            if (RightArm) RightArm.localRotation = Quaternion.Euler(swing * .8f, 0f, 8f);
            float bob = Mathf.Abs(Mathf.Sin(phase)) * .05f * speed + Mathf.Sin(phase * .5f) * .012f * (1f - speed);
            if (Torso) Torso.localPosition = new Vector3(0f, .52f + bob, 0f);
            if (Head) Head.localRotation = Quaternion.Euler(Mathf.Sin(phase * .5f) * 3f, 0f, 0f);
        }
    }

    // ---------- props ----------

    private Transform BuildLowPolyRock(Transform parent, Vector3 position, float size, Color color, int seed)
    {
        Transform rock = Part("Low-poly rock", FacetBall(.45f, seed), position + Vector3.up * size * .3f,
            new Vector3(size, size * .75f, size * .9f), color, parent, new Vector3(0f, seed * 37f % 360f, 0f));
        return rock;
    }

    private Transform BuildLowPolyCart(Transform parent, Vector3 position)
    {
        var root = new GameObject("Low-poly mine cart").transform;
        root.SetParent(parent, false);
        root.localPosition = position;
        // An open tub: a floor and four walls, so the ore sits inside it.
        Color wood = new(.42f, .3f, .2f);
        Mesh slab = Box();
        Part("Floor", slab, new Vector3(0f, .28f, 0f), new Vector3(1.05f, .08f, 1.4f), wood * .8f, root);
        for (int side = -1; side <= 1; side += 2)
        {
            Part("Side wall", slab, new Vector3(side * .47f, .3f, 0f), new Vector3(.1f, .5f, 1.4f), wood, root);
            Part("End wall", slab, new Vector3(0f, .3f, side * .65f), new Vector3(1.04f, .5f, .1f), wood, root);
            Part("Band", slab, new Vector3(side * .48f, .78f, 0f), new Vector3(.13f, .06f, 1.44f), Iron, root);
            Part("Band", slab, new Vector3(0f, .78f, side * .66f), new Vector3(1.08f, .06f, .13f), Iron, root);
        }
        for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                Part("Wheel", Prism(8, 1f), new Vector3(x * .5f, .2f, z * .5f), new Vector3(.36f, .1f, .36f), Ink, root, new Vector3(0f, 0f, 90f));
        for (int i = 0; i < 4; i++)
        {
            Transform ore = Part("Ore", Prism(6, 0f), new Vector3(Random.Range(-.25f, .25f), .45f, Random.Range(-.35f, .35f)),
                new Vector3(.25f, .4f, .25f), i % 2 == 0 ? Gold : Mint, root, new Vector3(Random.Range(-25f, 25f), 0f, Random.Range(-25f, 25f)));
            if (i % 2 == 1) SetShotGlow(ore, Mint);
        }
        return root;
    }

    private Transform BuildLowPolyCrystals(Transform parent, Vector3 position, Color color, int count)
    {
        var root = new GameObject("Low-poly crystals").transform;
        root.SetParent(parent, false);
        root.localPosition = position;
        for (int i = 0; i < count; i++)
        {
            float a = i * 137f;
            float height = Random.Range(.6f, 1.3f);
            Part("Shard", Prism(6, .15f), Quaternion.Euler(0f, a, 0f) * Vector3.forward * (i == 0 ? 0f : .28f),
                new Vector3(.32f, height, .32f), color, root, new Vector3(i == 0 ? 0f : 22f, a, 0f));
        }
        BuildLowPolyRock(root, Vector3.zero, .7f, new Color(.25f, .27f, .33f), count);
        return root;
    }

    // ---------- comparison capture ----------

    // --crystal-model-capture: one screenshot with the current hero beside the trial miner, plus the new props.
    private IEnumerator CaptureModels()
    {
        capturingUi = true;
        audioEnabled = false;
        yield return new WaitForSecondsRealtime(.6f);
        Begin(true);
        enemies.ForEach(e => Remove(e.Root));
        enemies.Clear();
        nextBossTime = nextTreasureTime = nextRockfall = float.MaxValue;
        phase = Phase.Paused;
        modelShowcase = true;
        Time.timeScale = 1f;
        var stage = new GameObject("Model lineup").transform;
        stage.position = actor.position;
        Transform miner = BuildLowPolyMiner(stage, new Vector3(1.6f, 0f, 0f), Accent);
        // Match the current hero's on-screen height so the two compare fairly.
        var heroBounds = new Bounds(actorVisual.position, Vector3.zero);
        foreach (Renderer renderer in actorVisual.GetComponentsInChildren<Renderer>()) heroBounds.Encapsulate(renderer.bounds);
        // The current heroes are drawn smaller than their bounds suggest (big helmet seen from above), so trim a little more.
        miner.localScale = Vector3.one * Mathf.Clamp(heroBounds.size.y / 1.75f * .72f, .3f, 1.2f);
        miner.localRotation = Quaternion.Euler(0f, 200f, 0f);
        BuildLowPolyCart(stage, new Vector3(-3.4f, 0f, 1.2f)).localRotation = Quaternion.Euler(0f, 30f, 0f);
        BuildLowPolyCrystals(stage, new Vector3(3.8f, 0f, 1.6f), Mint, 5);
        BuildLowPolyCrystals(stage, new Vector3(-1.4f, 0f, 2.6f), new Color(.78f, .45f, 1f), 4);
        for (int i = 0; i < 3; i++)
            BuildLowPolyRock(stage, new Vector3(-4.5f + i * 1.2f, 0f, -1.8f), .7f + i * .25f, new Color(.36f, .33f, .38f), i + 3);
        actorVisual.localRotation = Quaternion.Euler(0f, 160f, 0f);
        float savedSize = view.orthographicSize;
        Vector3 savedCamera = view.transform.position;
        view.orthographicSize = 4.2f;
        view.transform.position = actor.position + CameraOffset * .6f + new Vector3(0f, .4f, 1.3f);
        yield return new WaitForSecondsRealtime(.6f);
        ScreenCapture.CaptureScreenshot("CrystalSurvivor-models.png");
        yield return new WaitForSecondsRealtime(.6f);
        Debug.Log("CRYSTAL_MODELS_PASS");
        modelShowcase = false;
        view.orthographicSize = savedSize;
        view.transform.position = savedCamera;
        Destroy(stage.gameObject);
        Application.Quit(0);
    }

    private void TestLowPoly()
    {
        var root = new GameObject("Low-poly test").transform;
        Transform miner = BuildLowPolyMiner(root, Vector3.zero, Accent);
        int parts = miner.GetComponentsInChildren<MeshRenderer>().Length;
        if (parts < 20) throw new System.Exception("Low-poly miner is missing parts");
        var bounds = new Bounds(miner.position, Vector3.zero);
        foreach (Renderer renderer in miner.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(renderer.bounds);
        if (bounds.size.y < 1.3f || bounds.size.y > 2.1f) throw new System.Exception($"Low-poly miner height is off: {bounds.size.y:F2}");
        if (FacetBall(.45f, 3).triangles.Length != 60) throw new System.Exception("Facet ball mesh is wrong");
        BuildLowPolyCart(root, Vector3.right * 3f);
        Destroy(root.gameObject);
    }
}
