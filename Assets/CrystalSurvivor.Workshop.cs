using UnityEngine;

public sealed partial class CrystalSurvivor
{
    private const int RammerKind = 3;
    private const int SentinelKind = 4;
    private static readonly Color Copper = new(.69f, .34f, .19f);
    private static readonly Color Iron = new(.23f, .29f, .36f);
    private static readonly Color RelayBlue = new(.37f, .78f, .94f);
    private AudioClip ramWarningSound, sentinelWarningSound, bossWarningSound;

    private void MakeWorkshopAudio()
    {
        ramWarningSound = Tone("Rammer warning", 270, 480, .28f);
        sentinelWarningSound = Tone("Sentinel lock-on", 780, 470, .35f);
        bossWarningSound = Tone("Golem stomp warning", 180, 90, .48f);
    }

    private Transform AddLocalLandmark(Transform chunk, Vector2Int key, Vector3 position)
    {
        if (key != Vector2Int.zero && ((key.x + key.y * 2) & 3) == 2) return null;
        bool machinery = terrainTheme == 1 || terrainTheme == 3;
        var structure = new GameObject(machinery ? "Locally built pump station" : "Locally built survey beacon").transform;
        structure.SetParent(chunk, false);
        structure.localPosition = position + Vector3.down * .075f;
        structure.localRotation = Quaternion.Euler(0, machinery ? (position.x < 0f ? 0 : 180) : ((key.x + key.y) & 3) * 90, 0);
        if (machinery) BuildPumpStation(structure);
        else BuildSurveyBeacon(structure);
        return structure;
    }

    private void BuildPumpStation(Transform root)
    {
        Shape("Pump foundation", PrimitiveType.Cube, new(0, .09f, 0), new(2.4f, .18f, 1.48f), Ink, root);
        Shape("Motor casing", PrimitiveType.Cube, new(-.37f, .58f, 0), new(.95f, .81f, 1.06f), Iron, root);
        for (int i = 0; i < 3; i++)
            Shape("Cooling fin", PrimitiveType.Cube, new(-.67f + .27f * i, 1.02f, 0),
                new(.095f, .12f, .99f), Copper, root);
        Shape("Pressure tank", PrimitiveType.Cylinder, new(.52f, .61f, 0), new(.72f, .44f, .72f), Copper, root);
        Shape("Pipe elbow", PrimitiveType.Cube, new(.77f, 1.09f, 0), new(.75f, .20f, .20f), Iron, root);
        Shape("Outlet pipe", PrimitiveType.Cylinder, new(1.08f, .73f, 0), new(.24f, .38f, .24f), Iron, root);
        Shape("Pump readout", PrimitiveType.Cube, new(-.38f, .65f, .55f), new(.39f, .24f, .06f), RelayBlue, root);
    }

    private void BuildSurveyBeacon(Transform root)
    {
        Color lamp = terrainTheme >= 4 ? Mint : Gold;
        Shape("Beacon footing", PrimitiveType.Cylinder, new(0, .08f, 0), new(1.2f, .08f, 1.2f), Iron, root);
        for (int i = 0; i < 3; i++)
        {
            float angle = i * 120f * Mathf.Deg2Rad;
            var strut = Shape("Beacon strut", PrimitiveType.Cube,
                new(Mathf.Sin(angle) * .34f, .48f, Mathf.Cos(angle) * .34f), new(.10f, 1f, .11f), Copper, root);
            strut.rotation = Quaternion.Euler(22, i * 120f, 0);
        }
        Shape("Beacon stem", PrimitiveType.Cylinder, new(0, .76f, 0), new(.16f, .67f, .16f), Iron, root);
        var crystal = Shape("Beacon prism", PrimitiveType.Cube, new(0, 1.42f, 0), new(.46f, .46f, .46f), lamp, root);
        crystal.rotation = Quaternion.Euler(45, 45, 0);
    }

    private int ChooseEnemyKind(int difficulty, float wispChance)
    {
        float roll = Random.value;
        if (difficulty >= 3 && roll < .14f) return SentinelKind;
        if (difficulty >= 2 && roll < (difficulty >= 3 ? .32f : .19f)) return RammerKind;
        return (difficulty > 0 || elapsed > 23f) && Random.value < wispChance ? 1 : 0;
    }

    private void SpawnWorkshopEnemy(int kind, Vector3 position)
    {
        bool rammer = kind == RammerKind;
        var root = new GameObject(rammer ? "철갑 돌진충" : "수정 감시기").transform;
        root.position = position;
        var visual = new GameObject("Procedural model").transform;
        visual.SetParent(root, false);
        if (rammer) BuildRammer(visual);
        else BuildSentinel(visual);
        float health = (rammer ? 49f : 42f) + Mathf.Floor(elapsed / 24f) * 3f;
        enemies.Add(new Enemy
        {
            Kind = kind, Root = root, Visual = visual, Health = health, MaxHealth = health,
            Size = .66f, Speed = rammer ? 2.22f : 1.48f, SlamCooldown = rammer ? .9f : 1.35f
        });
    }

    private void BuildRammer(Transform root)
    {
        Shape("Carapace", PrimitiveType.Cube, new(0, .46f, -.06f), new(.89f, .51f, 1.05f), Iron, root);
        Shape("Copper shell", PrimitiveType.Cube, new(0, .71f, -.15f), new(.79f, .23f, .78f), Copper, root);
        Shape("Ram plate", PrimitiveType.Cube, new(0, .37f, .49f), new(.73f, .44f, .32f), Ink, root);
        Shape("Front visor", PrimitiveType.Cube, new(0, .47f, .666f), new(.45f, .081f, .06f), Gold, root);
        for (int side = -1; side <= 1; side += 2)
        {
            for (int leg = -1; leg <= 1; leg++)
            {
                var foot = Shape("Armored leg", PrimitiveType.Cube, new(side * .49f, .16f, leg * .29f),
                    new(.34f, .20f, .135f), Copper, root);
                foot.rotation = Quaternion.Euler(0, side * (14 + leg * 10), side * -19);
            }
            Shape("Ram tusk", PrimitiveType.Cube, new(side * .31f, .33f, .70f), new(.13f, .17f, .36f), Iron, root);
        }
    }

    private void BuildSentinel(Transform root)
    {
        Shape("Hover base", PrimitiveType.Cylinder, new(0, .46f, 0), new(.8f, .14f, .8f), Ink, root);
        Shape("Observation ring", PrimitiveType.Cylinder, new(0, .69f, 0), new(1.11f, .075f, 1.11f), Iron, root);
        var core = Shape("Focus crystal", PrimitiveType.Cube, new(0, .92f, 0),
            new(.47f, .47f, .47f), RelayBlue, root);
        core.rotation = Quaternion.Euler(45, 45, 0);
        for (int i = 0; i < 3; i++)
        {
            float angle = i * Mathf.PI * 2f / 3f;
            Shape("Sensor", PrimitiveType.Sphere, new(Mathf.Cos(angle) * .53f, .72f, Mathf.Sin(angle) * .53f),
                Vector3.one * .23f, Mint, root);
        }
    }

    private bool UpdateWorkshopEnemy(Enemy enemy, Vector3 pull, float dt)
    {
        bool rammer = enemy.Kind == RammerKind;
        enemy.SlamCooldown -= dt;
        if (enemy.DashRemaining > 0f)
        {
            float step = Mathf.Min(dt, enemy.DashRemaining);
            enemy.DashRemaining -= step;
            Vector3 from = enemy.Root.position;
            Vector3 movement = enemy.DashDirection * (9.5f * step);
            enemy.Root.position = MoveAroundProps(from, movement, enemy.Size * .68f);
            if ((enemy.Root.position - from - movement).sqrMagnitude > .04f) enemy.DashRemaining = 0f;
            movement = enemy.Root.position - from;
            float along = Mathf.Clamp01(Vector3.Dot(actor.position - from, movement) / Mathf.Max(.001f, movement.sqrMagnitude));
            if ((actor.position - (from + movement * along)).sqrMagnitude < 1.08f && enemy.AttackCooldown <= 0f)
            {
                enemy.AttackCooldown = .62f;
                DamagePlayer(17f);
            }
            return true;
        }
        if (enemy.Windup > 0f)
        {
            enemy.Windup -= dt;
            if (!rammer && pull.sqrMagnitude > .005f) enemy.Root.rotation = Quaternion.LookRotation(pull);
            if (enemy.Windup > 0f) return true;
            Remove(enemy.WarningRing);
            enemy.WarningRing = null;
            if (rammer)
            {
                enemy.DashRemaining = .43f;
                enemy.AttackCooldown = 0;
                return true;
            }
            Beam(enemy.Root.position, enemy.SlamTarget, RelayBlue);
            Ring(enemy.SlamTarget, 1.65f, RelayBlue);
            if ((actor.position - enemy.SlamTarget).sqrMagnitude <= 1.65f * 1.65f) DamagePlayer(14f);
            return true;
        }
        float attackRange = rammer ? 4.9f : 8.6f;
        if (enemy.SlamCooldown <= 0f && pull.sqrMagnitude <= attackRange * attackRange)
        {
            enemy.SlamCooldown = rammer ? 3.7f : 4.3f;
            enemy.Windup = rammer ? .58f : .82f;
            enemy.SlamTarget = actor.position;
            if (rammer)
            {
                enemy.DashDirection = pull.sqrMagnitude > .001f ? pull.normalized : enemy.Root.forward;
                enemy.Root.rotation = Quaternion.LookRotation(enemy.DashDirection);
                enemy.WarningRing = Shape("Charge lane", PrimitiveType.Cube,
                    enemy.Root.position + enemy.DashDirection * 2.05f + Vector3.up * .035f,
                    new(1.04f, .035f, 4.15f), Warning, null);
                enemy.WarningRing.rotation = enemy.Root.rotation;
                Sound(ramWarningSound);
            }
            else
            {
                enemy.WarningRing = MakeCircle(enemy.SlamTarget, Warning);
                enemy.WarningRing.localScale = new Vector3(1.65f, 1f, 1.65f);
                Sound(sentinelWarningSound);
            }
            return true;
        }
        bool holding = !rammer && pull.sqrMagnitude < 6.2f * 6.2f && pull.sqrMagnitude > 1.3f * 1.3f;
        // A sentinel that stops to hold its range still turns to keep the player in sight.
        if (holding && pull.sqrMagnitude > .005f)
            enemy.Root.rotation = Quaternion.Slerp(enemy.Root.rotation, Quaternion.LookRotation(pull), Mathf.Min(1f, dt * 10f));
        return holding;
    }

    private void TestWorkshopAssets(bool capture)
    {
        Begin(true);
        if (!terrain[Vector2Int.zero].Find("Locally built survey beacon"))
            throw new System.Exception("Survey beacon did not spawn in the deep mine");
        SelectChapter(3);
        Begin();
        if (!terrain[Vector2Int.zero].Find("Locally built pump station"))
            throw new System.Exception("Pump station did not spawn in the workshop");
        Transform centerChunk = terrain[Vector2Int.zero];
        Bounds obstacle = propObstacles[centerChunk][0];
        Vector3 approach = new(obstacle.max.x + 1f, 0f, obstacle.center.z);
        Vector3 stopped = MoveAroundProps(approach, Vector3.left * 4f, .33f);
        if (stopped.x < obstacle.max.x || stopped.x >= approach.x)
            throw new System.Exception("The solid pump did not block player movement");
        var centerGround = centerChunk.GetComponent<MeshFilter>().sharedMesh;
        var neighborGround = terrain[Vector2Int.right].GetComponent<MeshFilter>().sharedMesh;
        int stride = Mathf.RoundToInt(Mathf.Sqrt(centerGround.vertexCount));
        Vector3[] centerVertices = centerGround.vertices;
        Vector3[] neighborVertices = neighborGround.vertices;
        for (int row = 0; row < stride; row++)
            if (Mathf.Abs(centerVertices[row * stride + stride - 1].y - neighborVertices[row * stride].y) > .0001f)
                throw new System.Exception("Neighboring terrain sections do not meet");
        if (!centerChunk.Find("Rail sleeper")) throw new System.Exception("Workshop track bed failed");
        Vector3 origin = actor.position;
        SpawnEnemy(RammerKind, origin + Vector3.forward * 3f);
        Enemy rammer = enemies[^1];
        rammer.SlamCooldown = 0f;
        UpdateWorkshopEnemy(rammer, origin - rammer.Root.position, .01f);
        if (!rammer.WarningRing || rammer.Windup <= 0f) throw new System.Exception("Rammer warning failed");
        if (capture) SavePreview("CrystalSurvivor-workshop-assets.png");
        actor.position = origin + Vector3.right * 2.5f;
        float health = hp;
        UpdateWorkshopEnemy(rammer, actor.position - rammer.Root.position, .61f);
        UpdateWorkshopEnemy(rammer, actor.position - rammer.Root.position, .43f);
        if (hp != health || rammer.Root.position.z >= origin.z || rammer.WarningRing)
            throw new System.Exception("Rammer did not follow its announced lane or could not be dodged");

        SpawnEnemy(SentinelKind, actor.position + Vector3.forward * 5f);
        Enemy sentinel = enemies[^1];
        sentinel.SlamCooldown = 0f;
        UpdateWorkshopEnemy(sentinel, actor.position - sentinel.Root.position, .01f);
        if (!sentinel.WarningRing || sentinel.Windup <= 0f) throw new System.Exception("Sentinel warning failed");
        UpdateWorkshopEnemy(sentinel, actor.position - sentinel.Root.position, .85f);
        if (hp != health - 14f || sentinel.WarningRing) throw new System.Exception("Sentinel attack failed");
        sentinel.SlamCooldown = 0f;
        UpdateWorkshopEnemy(sentinel, actor.position - sentinel.Root.position, .01f);
        Transform warning = sentinel.WarningRing;
        if (!warning || !warning.gameObject.activeSelf)
            throw new System.Exception("Warning was missing before the enemy died");
        Hurt(sentinel, 1000f);
        if (sentinel.WarningRing || warning.gameObject.activeSelf || enemies.Contains(sentinel))
            throw new System.Exception("A telegraph remained after the enemy died");
        Pickup reward = pickups[^1];
        if (reward.Value != 3 || reward.Crystal.GetComponent<MeshFilter>().sharedMesh != experienceCrystalMesh)
            throw new System.Exception("The higher-value mineral drop was missing");
        if (!ramWarningSound || !sentinelWarningSound || !bossWarningSound)
            throw new System.Exception("Workshop audio cues failed to load");
    }
}
