using UnityEngine;
using Random = UnityEngine.Random;

// Per-weapon projectile looks: each weapon gets its own shape, flight and hit so attacks read differently.
public sealed partial class CrystalSurvivor
{
    private enum ShotStyle : byte { Orb, Crystal, Blade, Fireball }

    // Set by FireWeapon before it calls Shoot, like damageSource.
    private ShotStyle shotStyle;
    private bool shotEvolved;

    private static string ShotPool(ShotStyle style) => style switch
    {
        ShotStyle.Crystal => "shot_crystal",
        ShotStyle.Blade => "shot_blade",
        ShotStyle.Fireball => "shot_fire",
        _ => "shot"
    };

    private static ShotStyle StyleFor(Attack attack) => attack switch
    {
        Attack.Bolt => ShotStyle.Crystal,
        Attack.Fan => ShotStyle.Blade,
        Attack.Burst => ShotStyle.Fireball,
        _ => ShotStyle.Orb
    };

    private Transform SpawnStyledShot(ShotStyle style, Vector3 position, Vector3 direction, bool burst, Color tint)
    {
        string tag = ShotPool(style);
        switch (style)
        {
            case ShotStyle.Crystal:
            {
                Transform root = PooledShape(tag, "Crystal shot", PrimitiveType.Sphere, position,
                    shotEvolved ? new Vector3(.24f, .58f, .24f) : new Vector3(.16f, .44f, .16f), tint);
                if (experienceCrystalMesh) root.GetComponent<MeshFilter>().sharedMesh = experienceCrystalMesh;
                root.rotation = Quaternion.FromToRotation(Vector3.up, direction);
                SetShotGlow(root, shotEvolved ? Color.Lerp(tint, Gold, .45f) : tint);
                SetupShotTrail(root, shotEvolved ? Gold : tint, false);
                TuneTrail(root, .16f, shotEvolved ? .16f : .1f);
                if (FxReady) FxFlash(position, tint, .55f, .05f);
                return root;
            }
            case ShotStyle.Blade:
            {
                Transform root = PooledShape(tag, "Blade shot", PrimitiveType.Cube, position,
                    shotEvolved ? new Vector3(.62f, .05f, .2f) : new Vector3(.46f, .045f, .15f), tint);
                root.rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(0f, Random.Range(0f, 180f), 0f);
                SetShotGlow(root, tint);
                SetupShotTrail(root, tint, false);
                TuneTrail(root, .07f, shotEvolved ? .5f : .36f);
                return root;
            }
            case ShotStyle.Fireball:
            {
                Transform root = PooledShape(tag, "Fireball shot", PrimitiveType.Sphere, position,
                    Vector3.one * (shotEvolved ? .62f : .46f), tint);
                SetShotGlow(root, Color.Lerp(tint, new Color(1f, .55f, .15f), .5f));
                SetupShotTrail(root, new Color(1f, .45f, .12f), true);
                TuneTrail(root, .12f, shotEvolved ? .44f : .32f);
                if (FxReady) FxFlash(position, new Color(1f, .6f, .2f), .9f, .06f);
                return root;
            }
            default:
            {
                Transform root = PooledShape(tag, "Projectile", PrimitiveType.Sphere, position, Vector3.one * (burst ? .40f : .26f), tint);
                SetupShotTrail(root, tint, burst);
                SetShotGlow(root, tint);
                return root;
            }
        }
    }

    private static void TuneTrail(Transform root, float time, float width)
    {
        if (!root.TryGetComponent<TrailRenderer>(out var trail)) return;
        trail.time = time;
        trail.startWidth = width;
    }

    // Per-frame flight flourishes.
    private void AnimateShot(Projectile shot, float dt)
    {
        switch (shot.Style)
        {
            case ShotStyle.Blade:
                shot.Root.Rotate(0f, (shot.Evolved ? 1800f : 1300f) * dt, 0f, Space.World);
                break;
            case ShotStyle.Fireball:
                if (FxReady && Random.value < dt * 30f) FxEmbers(shot.Root.position, 1, new Color(1f, .5f, .15f), 1.2f, .3f);
                if (FxReady && Random.value < dt * 45f) FxTrailSmoke(shot.Root.position - shot.Direction * .3f, new Color(.62f, .58f, .55f), shot.Evolved ? .55f : .42f);
                break;
            case ShotStyle.Crystal:
                if (shot.Evolved && FxReady && Random.value < dt * 14f) FxSparkle(shot.Root.position, 1, Gold, .15f);
                break;
        }
    }

    // Hit flourishes for shots that do not explode.
    private void StyledHit(Projectile shot, Vector3 position)
    {
        if (!FxReady) return;
        Vector3 at = position + Vector3.up * .45f;
        switch (shot.Style)
        {
            case ShotStyle.Crystal:
                FxFlash(at, shot.Color, .7f, .05f);
                FxSparkle(at, shot.Evolved ? 6 : 3, shot.Evolved ? Gold : shot.Color, .35f);
                break;
            case ShotStyle.Blade:
            {
                Vector3 side = Vector3.Cross(Vector3.up, shot.Direction).normalized;
                Vector3 tilt = (side + shot.Direction * .45f).normalized * (shot.Evolved ? .75f : .55f);
                ShowPierceTrail(at - tilt, at + tilt, shot.Color);
                if (shot.Evolved) ShowPierceTrail(at - Vector3.Reflect(tilt, side), at + Vector3.Reflect(tilt, side), shot.Color);
                break;
            }
        }
    }

    // Extra layers on area and chain weapons as they level, so a level 5 or evolved weapon looks bigger than level 1.
    private void WeaponTierFx(Attack attack, Vector3 center, float radius, int level, bool evolved, Color color)
    {
        if (!FxReady || level < 3 && !evolved) return;
        Color accent = evolved ? Gold : Color.Lerp(color, Color.white, .35f);
        switch (attack)
        {
            case Attack.Pulse:
                // Level 3+: a second, later ripple. Evolved: a frost crown of sparkles on the rim.
                FxLater(.12f, () => FxShockwave(center, radius * .8f, accent, .3f, .2f));
                if (evolved)
                    for (int i = 0; i < 10; i++)
                    {
                        Vector3 rim = center + Quaternion.Euler(0f, i * 36f, 0f) * Vector3.forward * radius * .9f + Vector3.up * .3f;
                        FxSparkle(rim, 2, FrostBlue, .3f);
                    }
                break;
            case Attack.Chain:
                // Level 3+: small forks crackle off each struck enemy; evolved forks are gold and longer.
                int forks = evolved ? 3 : level >= 5 ? 2 : 1;
                Vector3 from = center + Vector3.up * .5f;
                for (int i = 0; i < forks; i++)
                {
                    Vector3 to = from + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * (evolved ? 1.6f : 1.1f);
                    FxLightning(from, to, accent, .06f);
                }
                break;
            case Attack.Resonance:
                // Level 3+: the field sucks in before it rings. Evolved: an outer gold echo.
                FxImplode(center + Vector3.up * .4f, radius * .9f, evolved ? 18 : 10, accent, .18f);
                if (evolved) FxLater(.16f, () => FxShockwave(center, radius * 1.15f, Gold, .36f, .22f));
                break;
        }
    }
}
