using UnityEngine;

public sealed partial class CrystalSurvivor
{
    private const int RammerKind = 3;
    private const int SentinelKind = 4;
    private const float ChargeSpeed = 9.5f, ChargeDuration = .43f, ChargeRadius = 1.04f, ChargeWindup = .58f;
    private const float SentinelRadius = 1.65f, SentinelWindup = .82f;
    private static readonly Color Copper = new(.69f, .34f, .19f);
    private static readonly Color Iron = new(.23f, .29f, .36f);
    private static readonly Color RelayBlue = new(.37f, .78f, .94f);
    private AudioClip ramWarningSound, sentinelWarningSound, bossWarningSound;

    private void MakeWorkshopAudio()
    {
        ramWarningSound = BuildImpactClip("Rammer warning", .26f, 260f, 490f, .38f, .22f, 980f, .15f);
        sentinelWarningSound = BuildImpactClip("Sentinel lock-on", .32f, 820f, 460f, .34f, .18f, 1640f, .20f);
        bossWarningSound = BuildImpactClip("Golem stomp warning", .46f, 190f, 62f, .62f, .45f, 380f, .12f);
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
        if (pumpStationModel)
        {
            Transform station = SpawnModel(pumpStationModel, Vector3.zero, 1.55f, root, Iron, false);
            station.localScale = new Vector3(station.localScale.x * 1.25f, station.localScale.y, station.localScale.z * 1.15f);
            return;
        }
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
        if (surveyBeaconModel)
        {
            SpawnModel(surveyBeaconModel, Vector3.zero, 1.65f, root, Gold, false);
            return;
        }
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
        AddBlobShadow(root, 1.35f);
        float health = ((rammer ? 49f : 42f) + Mathf.Floor(elapsed / 24f) * 3f) * (endlessMode ? 1f + elapsed / 300f : 1f) * EnemyHealthScale;
        enemies.Add(new Enemy
        {
            Kind = kind, Root = root, Visual = visual, Health = health, MaxHealth = health,
            Size = .66f, Speed = (rammer ? 2.22f : 1.48f) + Mathf.Min(2.4f, elapsed / 220f) + EnemySpeedBonus,
            SlamCooldown = rammer ? .9f : 1.35f
        });
        MarkSeen(CollectionKind.Enemy, rammer ? "rammer" : "sentinel");
    }

    private void BuildRammer(Transform root)
    {
        if (rammerModel)
        {
            SpawnModel(rammerModel, Vector3.zero, 1.04f, root, Copper, false);
            return;
        }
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
        if (sentinelModel)
        {
            SpawnModel(sentinelModel, Vector3.up * .18f, 1.15f, root, RelayBlue, false);
            return;
        }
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
        if (enemy.ShockTime > 0f) return true;
        bool rammer = enemy.Kind == RammerKind;
        enemy.SlamCooldown -= dt;
        if (enemy.DashRemaining > 0f)
        {
            float step = Mathf.Min(dt, enemy.DashRemaining);
            enemy.DashRemaining -= step;
            Vector3 from = enemy.Root.position;
            Vector3 movement = enemy.DashDirection * (ChargeSpeed * step);
            enemy.Root.position = MoveAlongChargeLane(from, movement, enemy.Size * .68f);
            if ((enemy.Root.position - from - movement).sqrMagnitude > .0001f) enemy.DashRemaining = 0f;
            movement = enemy.Root.position - from;
            float along = Mathf.Clamp01(Vector3.Dot(actor.position - from, movement) / Mathf.Max(.001f, movement.sqrMagnitude));
            if ((actor.position - (from + movement * along)).sqrMagnitude < ChargeRadius * ChargeRadius && enemy.AttackCooldown <= 0f)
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
            if (enemy.Windup > 0f)
            {
                float progress = 1f - enemy.Windup / (rammer ? ChargeWindup : SentinelWindup);
                UpdateWarning(enemy.WarningRing, progress, rammer);
                if (!rammer) UpdateSentinelFall(enemy.WarningRing.GetChild(0), progress);
                return true;
            }
            Remove(enemy.WarningRing);
            enemy.WarningRing = null;
            if (rammer)
            {
                enemy.DashRemaining = ChargeDuration;
                enemy.AttackCooldown = 0;
                Vector3 start = enemy.Root.position;
                Vector3 direction = enemy.DashDirection;
                PlayEffect("ram_charge", start, 2f, () =>
                {
                    FxDust(start, .55f, 7, new Color(.59f, .46f, .35f));
                    FxLater(.12f, () => FxDust(start + direction * 1.2f, .46f, 5, Copper));
                });
                return true;
            }
            Vector3 target = enemy.SlamTarget;
            PlayEffect("sentinel_strike", target, SentinelRadius * 2f, () =>
            {
                FxShockwave(target, SentinelRadius, RelayBlue, .24f, .16f);
                FxDust(target, SentinelRadius * .52f, 8, Sky);
                FxEmbers(target, 7, RelayBlue, 2.7f);
                FxFlash(target, RelayBlue, 1.15f, .07f);
            });
            PlaySfx(boomSound, .36f, .22f);
            Vector3 displacement = actor.position - target;
            displacement.y = 0f;
            if (displacement.sqrMagnitude <= SentinelRadius * SentinelRadius) DamagePlayer(14f);
            return true;
        }
        float attackRange = rammer ? 4.9f : 8.6f;
        if (enemy.SlamCooldown <= 0f && pull.sqrMagnitude <= attackRange * attackRange)
        {
            enemy.SlamCooldown = rammer ? 3.7f : 4.3f;
            enemy.Windup = rammer ? ChargeWindup : SentinelWindup;
            if (rammer)
            {
                enemy.DashDirection = pull.sqrMagnitude > .001f ? pull.normalized : enemy.Root.forward;
                enemy.Root.rotation = Quaternion.LookRotation(enemy.DashDirection);
                enemy.WarningRing = CreateChargeWarning(enemy.Root.position, enemy.Root.rotation);
                Sound(ramWarningSound);
            }
            else
            {
                enemy.SlamTarget = new Vector3(actor.position.x, 0f, actor.position.z);
                enemy.WarningRing = CreateTargetWarning(enemy.SlamTarget, SentinelRadius, true);
                const float diameter = .40f;
                Transform shot = Shape("Falling charge", PrimitiveType.Sphere, Vector3.up * 4.4f,
                    new Vector3(diameter / SentinelRadius, .63f, diameter / SentinelRadius), RelayBlue, enemy.WarningRing);
                shot.SetAsFirstSibling();
                shot.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                SetShotGlow(shot, RelayBlue);
                shot.gameObject.SetActive(false);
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

    private Vector3 MoveAlongChargeLane(Vector3 position, Vector3 movement, float radius)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt(movement.magnitude / .16f));
        Vector3 stride = movement / steps;
        for (int i = 0; i < steps; i++)
        {
            float current = PropOverlap(position, radius);
            float next = PropOverlap(position + stride, radius);
            if (next > current) break;
            position += stride;
        }
        return position;
    }

    private Transform CreateChargeWarning(Vector3 position, Quaternion facing)
    {
        var root = new GameObject("Charge warning").transform;
        root.SetPositionAndRotation(position, facing);
        float reach = ChargeSpeed * ChargeDuration;
        for (int side = -1; side <= 1; side += 2)
        {
            WarningStroke(root, new(side * ChargeRadius, .08f, 0), new(side * ChargeRadius, .08f, reach), .09f, Warning);
            for (int i = 0; i < 7; i++)
            {
                float start = Mathf.PI * (i / 7f - .5f);
                float end = Mathf.PI * ((i + 1) / 7f - .5f);
                float z = side < 0 ? 0f : reach;
                WarningStroke(root,
                    new(Mathf.Sin(start) * ChargeRadius, .08f, z + side * Mathf.Cos(start) * ChargeRadius),
                    new(Mathf.Sin(end) * ChargeRadius, .08f, z + side * Mathf.Cos(end) * ChargeRadius), .09f, Warning);
            }
        }
        var marker = new GameObject("Warning progress").transform;
        marker.SetParent(root, false);
        WarningStroke(marker, new(-.49f, .085f, 0), new(0f, .085f, .35f), .12f, Gold);
        WarningStroke(marker, new(.49f, .085f, 0), new(0f, .085f, .35f), .12f, Gold);
        return root;
    }

    private Material warningFillMaterial;

    private Transform CreateTargetWarning(Vector3 position, float radius, bool sentinel)
    {
        Transform root = MakeCircle(position, Warning);
        root.name = sentinel ? "Sentinel reticle" : "Golem slam warning";
        root.localScale = new Vector3(radius, 1f, radius);
        if (softAlpha)
        {
            if (!warningFillMaterial)
            {
                warningFillMaterial = Owned(new Material(softAlpha) { mainTexture = Texture2D.whiteTexture });
                warningFillMaterial.SetFloat("_UseVertexTint", 0f);
                warningFillMaterial.SetColor("_Color", new Color(Warning.r, Warning.g * .7f, Warning.b * .7f, .10f));
            }
            Transform fill = Shape("Impact area", PrimitiveType.Cylinder, Vector3.up * .024f,
                new Vector3(2f, .004f, 2f), Warning, root);
            Renderer renderer = fill.GetComponent<Renderer>();
            renderer.sharedMaterial = warningFillMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        var marker = new GameObject("Warning progress").transform;
        marker.SetParent(root, false);
        if (!sentinel)
        {
            Transform innerRing = MakeCircle(Vector3.zero, Coral);
            innerRing.SetParent(marker, false);
            innerRing.localPosition = Vector3.up * .025f;
            return root;
        }
        for (int i = 0; i < 4; i++)
        {
            Vector3 side = Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward;
            WarningStroke(marker, side * .29f + Vector3.up * .07f, side * .75f + Vector3.up * .07f,
                .055f, Gold);
        }
        UpdateWarning(root, 0f, false);
        return root;
    }

    private void UpdateSentinelFall(Transform shot, float progress)
    {
        const float castPortion = .21f;
        if (progress < castPortion) return;
        float fall = Mathf.InverseLerp(castPortion, 1f, progress);
        shot.localPosition = Vector3.up * Mathf.Lerp(4.4f, .18f, fall * fall);
        if (shot.gameObject.activeSelf) return;
        shot.gameObject.SetActive(true);
        SetupShotTrail(shot, RelayBlue, true);
    }

    private void WarningStroke(Transform parent, Vector3 from, Vector3 to, float width, Color color)
    {
        Vector3 delta = to - from;
        Transform line = Shape("Warning stroke", PrimitiveType.Cube, (from + to) * .5f,
            new(width, .025f, delta.magnitude + .04f), color, parent);
        line.localRotation = Quaternion.LookRotation(delta);
    }

    private static void UpdateWarning(Transform root, float progress, bool charge)
    {
        if (!root) return;
        Transform marker = root.GetChild(root.childCount - 1);
        if (charge) marker.localPosition = Vector3.forward * (ChargeSpeed * ChargeDuration - .35f) * progress;
        else marker.localScale = new Vector3(Mathf.Lerp(1.18f, .44f, progress), 1f, Mathf.Lerp(1.18f, .44f, progress));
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
        Vector3 lockedOrigin = rammer.Root.position;
        rammer.Knock = Vector3.right;
        UpdateEnemyFeedback(rammer, .1f);
        if (rammer.Root.position != lockedOrigin)
            throw new System.Exception("Rammer moved sideways during the charge warning");
        actor.position = origin + Vector3.right * (ChargeRadius + .08f);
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
        Transform warning = sentinel.WarningRing;
        Transform reticle = sentinel.WarningRing.Find("Warning progress");
        Transform fallingShot = warning.Find("Falling charge");
        if (!fallingShot || fallingShot.gameObject.activeSelf || warning.localScale.x != SentinelRadius)
            throw new System.Exception("Sentinel attack did not show its full impact radius before the projectile appeared");
        Vector3 impactCenter = warning.position;
        float startScale = reticle.localScale.x;
        UpdateWorkshopEnemy(sentinel, actor.position - sentinel.Root.position, .25f);
        float high = fallingShot.position.y;
        if (reticle.localScale.x >= startScale || !fallingShot.gameObject.activeInHierarchy)
            throw new System.Exception("Sentinel reticle did not contract while the projectile fell");
        actor.position = impactCenter + Vector3.right * (SentinelRadius + .08f);
        UpdateWorkshopEnemy(sentinel, actor.position - sentinel.Root.position, .40f);
        if (warning.position != impactCenter || fallingShot.position.y >= high || hp != health)
            throw new System.Exception("The landing area moved, or the projectile did not descend before dealing damage");
        if (capture) SavePreview("CrystalSurvivor-enemy-drop-warning.png");
        UpdateWorkshopEnemy(sentinel, actor.position - sentinel.Root.position, .18f);
        if (hp != health || sentinel.WarningRing || fallingShot.gameObject.activeInHierarchy)
            throw new System.Exception("The sentinel hit outside the marked area or left a projectile after impact");

        sentinel.SlamCooldown = 0f;
        UpdateWorkshopEnemy(sentinel, actor.position - sentinel.Root.position, .01f);
        actor.position = sentinel.SlamTarget - Vector3.right * (SentinelRadius - .08f);
        UpdateWorkshopEnemy(sentinel, actor.position - sentinel.Root.position, .83f);
        if (hp != health - 14f || sentinel.WarningRing) throw new System.Exception("The sentinel missed inside the marked area");
        sentinel.SlamCooldown = 0f;
        UpdateWorkshopEnemy(sentinel, actor.position - sentinel.Root.position, .01f);
        warning = sentinel.WarningRing;
        if (!warning || !warning.gameObject.activeSelf)
            throw new System.Exception("Warning was missing before the enemy died");
        Hurt(sentinel, 1000f);
        if (sentinel.WarningRing || warning.gameObject.activeSelf || enemies.Contains(sentinel))
            throw new System.Exception("A telegraph remained after the enemy died");
        Pickup reward = pickups.FindLast(p => p.Kind == PickupKind.Experience); // a random loot drop may follow the crystal
        if (reward.Value != 3 || reward.Crystal.GetComponent<MeshFilter>().sharedMesh != experienceCrystalMesh)
            throw new System.Exception("The higher-value mineral drop was missing");
        if (!ramWarningSound || !sentinelWarningSound || !bossWarningSound)
            throw new System.Exception("Workshop audio cues failed to load");
    }
}
