using System;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

public sealed partial class CrystalSurvivor
{
    private Material additiveParticleMaterial, alphaParticleMaterial;
    private ParticleSystem hitSparks, killShards, levelParticles;
    private Transform groundCollisionPlane;
    private Transform levelPillar;
    private MeshRenderer levelPillarRenderer;
    private Light levelPillarLight;
    private MaterialPropertyBlock levelPillarTint;
    private Vector3 levelPillarOrigin;
    private float levelPillarAge = .6f;

    private void CreateParticleSystems()
    {
        Shader shader = Shader.Find("Crystal/Particle");
        if (!shader)
        {
            Debug.LogWarning("Crystal/Particle is unavailable.");
            return;
        }

        if (!groundCollisionPlane)
        {
            groundCollisionPlane = new GameObject("Particle Ground Plane").transform;
            groundCollisionPlane.SetParent(transform, false);
            groundCollisionPlane.position = new Vector3(0f, .03f, 0f);
            groundCollisionPlane.rotation = Quaternion.identity;
        }

        additiveParticleMaterial = MakeParticleMaterial(shader, BlendMode.One);
        additiveParticleMaterial.SetColor("_Color", new Color(2.2f, 2.2f, 2.2f, 1f));
        alphaParticleMaterial = MakeParticleMaterial(shader, BlendMode.OneMinusSrcAlpha);
        hitSparks = CreateEmitter("Hit sparks", 400, additiveParticleMaterial, ParticleSystemRenderMode.Stretch, 0f);
        ConfigureSparkTrails(hitSparks, additiveParticleMaterial);

        killShards = CreateEmitter("Kill shards", 600, alphaParticleMaterial, ParticleSystemRenderMode.Billboard, .92f);
        if (experienceCrystalMesh)
        {
            var shardRenderer = killShards.GetComponent<ParticleSystemRenderer>();
            shardRenderer.renderMode = ParticleSystemRenderMode.Mesh;
            shardRenderer.mesh = experienceCrystalMesh;
            shardRenderer.enableGPUInstancing = true;
        }
        var rotation = killShards.rotationOverLifetime;
        rotation.enabled = true;
        rotation.separateAxes = true;
        rotation.x = new ParticleSystem.MinMaxCurve(-Mathf.PI * 2.5f, Mathf.PI * 2.5f);
        rotation.y = new ParticleSystem.MinMaxCurve(-Mathf.PI * 3.0f, Mathf.PI * 3.0f);
        rotation.z = new ParticleSystem.MinMaxCurve(-Mathf.PI * 2.5f, Mathf.PI * 2.5f);
        ConfigureGroundBounce(killShards, .44f, .32f);

        levelParticles = CreateEmitter("Level up sparks", 120, additiveParticleMaterial, ParticleSystemRenderMode.Billboard, 0f);
        ConfigureParticleTurbulence(levelParticles, .55f, 1.3f, .5f);
        CreateLevelPillar();
    }

    private void ConfigureGroundBounce(ParticleSystem system, float bounce, float dampen)
    {
        if (!system || !groundCollisionPlane) return;
        var col = system.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.Planes;
        col.SetPlane(0, groundCollisionPlane);
        col.bounce = bounce;
        col.dampen = dampen;
        col.lifetimeLoss = .05f;
    }

    private static void ConfigureParticleTurbulence(ParticleSystem system, float strength, float frequency, float scroll)
    {
        if (!system) return;
        var noise = system.noise;
        noise.enabled = true;
        noise.strength = strength;
        noise.frequency = frequency;
        noise.scrollSpeed = scroll;
        noise.damping = true;
        noise.quality = ParticleSystemNoiseQuality.Medium;
    }

    private static void ConfigureSparkTrails(ParticleSystem system, Material trailMat)
    {
        if (!system || !trailMat) return;
        var trails = system.trails;
        trails.enabled = true;
        trails.mode = ParticleSystemTrailMode.PerParticle;
        trails.ratio = .28f;
        trails.lifetime = .16f;
        trails.minVertexDistance = .08f;
        trails.dieWithParticles = true;
        trails.widthOverTrail = new ParticleSystem.MinMaxCurve(.35f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
        var rend = system.GetComponent<ParticleSystemRenderer>();
        rend.trailMaterial = trailMat;
    }

    private static Material MakeParticleMaterial(Shader shader, BlendMode destination)
    {
        var material = Owned(new Material(shader));
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)destination);
        return material;
    }

    private ParticleSystem CreateEmitter(string label, int capacity, Material material, ParticleSystemRenderMode mode, float gravity)
    {
        var emitter = new GameObject(label);
        emitter.transform.SetParent(transform, false);
        var system = emitter.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = system.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = capacity;
        main.gravityModifier = gravity;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = system.emission;
        emission.enabled = false;
        var shape = system.shape;
        shape.enabled = false;

        var size = system.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
        var color = system.colorOverLifetime;
        color.enabled = true;
        var fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.9f, .3f), new GradientAlphaKey(0f, 1f) });
        color.color = new ParticleSystem.MinMaxGradient(fade);
        var renderer = emitter.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = mode;
        renderer.velocityScale = .04f;
        renderer.lengthScale = 1.25f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        system.Play();
        return system;
    }

    private void EmitHitSparks(Vector3 position, Vector3 direction, bool critical, Color enemyColor)
    {
        if (!hitSparks) return;
        Vector3 toward = direction.sqrMagnitude > .001f ? direction.normalized : actor.forward;
        int count = critical ? Random.Range(12, 17) : Random.Range(6, 9);
        for (int i = 0; i < count; i++)
        {
            Vector3 velocity = Quaternion.Euler(0, Random.Range(-60f, 60f), 0) * toward;
            velocity.y = Random.Range(.05f, .46f);
            hitSparks.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity.normalized * (critical ? Random.Range(4f, 8f) : Random.Range(3f, 6f)),
                startLifetime = critical ? Random.Range(.18f, .28f) : Random.Range(.12f, .20f),
                startSize = Random.Range(.08f, .14f) * (critical ? 1.4f : 1f),
                startColor = critical ? Color.Lerp(Gold, Color.white, i / (float)count) :
                    Color.Lerp(Color.white, enemyColor, i / (float)count)
            }, 1);
        }
    }

    private void ClearCombatParticles()
    {
        if (hitSparks) hitSparks.Clear();
        if (killShards) killShards.Clear();
        if (levelParticles) levelParticles.Clear();
        if (levelPillar) levelPillar.gameObject.SetActive(false);
        if (levelPillarLight) levelPillarLight.enabled = false;
        levelPillarAge = .6f;
    }

    private void EmitKillShards(Vector3 origin, int kind, bool elite, Color? customColor = null)
    {
        if (!killShards) return;
        bool boss = kind == 2;
        int count = boss ? 40 : elite ? 20 : Random.Range(10, 15);
        Color enemyColor = customColor ?? (kind == 1 ? new(.63f, .40f, .94f) : new(.92f, .43f, .44f));
        for (int i = 0; i < count; i++)
        {
            float angle = Random.Range(0f, 360f);
            float tilt = Random.Range(0f, boss ? 30f : 13f);
            Vector3 direction = Quaternion.Euler(0f, angle, 0f) * (Quaternion.Euler(tilt, 0f, 0f) * Vector3.up);
            Color color = boss ? (customColor ?? Gold) : Color.Lerp(enemyColor, elite ? Gold : Color.white, Random.value * .30f);
            killShards.Emit(new ParticleSystem.EmitParams
            {
                position = origin + Vector3.up * .22f,
                velocity = direction * (boss ? Random.Range(6f, 10f) : Random.Range(4f, 7f)),
                startLifetime = boss ? .8f : elite ? .5f : Random.Range(.35f, .5f),
                startSize = Random.Range(.10f, .18f) * (boss ? 1.8f : elite ? 1.3f : 1f),
                startColor = color
            }, 1);
        }
        if (boss) EmitHitSparks(origin + Vector3.up * .65f, actor.forward, true, Gold);
    }

    private void CreateLevelPillar()
    {
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Level up pillar";
        quad.transform.SetParent(transform, false);
        if (quad.TryGetComponent<Collider>(out var collider)) Destroy(collider);
        levelPillar = quad.transform;
        levelPillarRenderer = quad.GetComponent<MeshRenderer>();
        levelPillarRenderer.sharedMaterial = additiveParticleMaterial;
        levelPillarRenderer.shadowCastingMode = ShadowCastingMode.Off;
        levelPillarRenderer.receiveShadows = false;
        levelPillarTint = new MaterialPropertyBlock();
        quad.SetActive(false);

        levelPillarLight = new GameObject("Level up light").AddComponent<Light>();
        levelPillarLight.transform.SetParent(transform, false);
        levelPillarLight.type = LightType.Point;
        levelPillarLight.color = Gold;
        levelPillarLight.range = 6f;
        levelPillarLight.shadows = LightShadows.None;
        levelPillarLight.enabled = false;
    }

    private void LevelUpPillar(Vector3 origin)
    {
        if (!levelPillar) return;
        levelPillarOrigin = origin;
        levelPillarAge = 0f;
        levelPillar.gameObject.SetActive(true);
        levelPillarLight.enabled = true;
        levelPillarLight.transform.position = origin + Vector3.up * 1.3f;
        MoveLevelPillar(0f);
        Ring(origin, 2.4f, Gold);
        for (int i = 0; i < 30; i++)
        {
            Vector2 offset = Random.insideUnitCircle * .70f;
            levelParticles.Emit(new ParticleSystem.EmitParams
            {
                position = origin + new Vector3(offset.x, .2f, offset.y),
                velocity = new Vector3(offset.x, Random.Range(4f, 8f), offset.y),
                startLifetime = Random.Range(.6f, .9f),
                startSize = .12f,
                startColor = Color.Lerp(Gold, Color.white, Random.value * .65f)
            }, 1);
        }
    }

    private void MoveLevelPillar(float dt)
    {
        if (!levelPillar || levelPillarAge >= .6f) return;
        levelPillarAge += dt;
        if (levelPillarAge >= .6f)
        {
            levelPillar.gameObject.SetActive(false);
            levelPillarLight.enabled = false;
            return;
        }
        float height = Mathf.Max(.01f, 6f * Mathf.Clamp01(levelPillarAge / .15f));
        levelPillar.position = levelPillarOrigin + Vector3.up * (height * .5f);
        float yaw = view.transform.eulerAngles.y;
        levelPillar.rotation = Quaternion.Euler(0f, yaw, 0f);
        levelPillar.localScale = new Vector3(1.2f, height, 1f);
        levelPillarTint.SetFloat("_UseVertexTint", 0f);
        levelPillarTint.SetFloat("_Pillar", 1f);
        levelPillarTint.SetColor("_Color", new Color(Gold.r * 1.6f, Gold.g * 1.6f, Gold.b * 1.6f, 1f - levelPillarAge / .6f));
        levelPillarRenderer.SetPropertyBlock(levelPillarTint);
        levelPillarLight.intensity = 3f * (1f - Mathf.Clamp01(levelPillarAge / .4f));
        levelPillarLight.enabled = levelPillarAge < .4f;
    }

    private void TestParticles()
    {
        if (!hitSparks || !killShards || !levelParticles || !additiveParticleMaterial || !alphaParticleMaterial)
            throw new Exception("The shared particle emitters or shader could not initialize.");
        if (hitSparks.main.maxParticles != 400 || killShards.main.maxParticles != 600 ||
            hitSparks.main.simulationSpace != ParticleSystemSimulationSpace.World ||
            hitSparks.GetComponent<ParticleSystemRenderer>().renderMode != ParticleSystemRenderMode.Stretch)
            throw new Exception("The shared particle emitter settings did not match the FX specification.");
        Begin();
        SpawnEnemy(0, actor.position + Vector3.right * 3f);
        Enemy target = enemies[^1];
        target.Health = 1000f;
        Hurt(target, 5f);
        int emitted = hitSparks.particleCount;
        if (emitted < 6) throw new Exception("A hit without a sheet did not emit sparks.");
        var hit = new Texture2D(64, 16) { name = "hit" };
        var critical = new Texture2D(64, 16) { name = "crit" };
        RegisterEffectSheet(hit);
        RegisterEffectSheet(critical);
        Hurt(target, 5f);
        if (hitSparks.particleCount != emitted || spriteEffects.Count == 0)
            throw new Exception("A hit sheet did not suppress the fallback sparks.");
        ClearSpriteEffects();
        effectSheets.Clear();
        Destroy(hit);
        Destroy(critical);
        Shoot(Vector3.right, 1f);
        Transform shot = shots[^1].Root;
        if (!shot.TryGetComponent<TrailRenderer>(out var trail) || !trail.emitting)
            throw new Exception("The projectile did not get a trail.");
        trail.AddPosition(shot.position);
        Begin();
        Shoot(Vector3.right, 1f);
        if (shots[^1].Root != shot || trail.positionCount != 0)
            throw new Exception("The reused projectile had stale trail points.");
        if (!view.GetComponent<CrystalBloom>() || !view.allowHDR)
            throw new Exception("The HDR camera bloom component was missing.");
        LevelUpPillar(actor.position);
        if (!levelPillar.gameObject.activeSelf || levelParticles.particleCount != 30)
            throw new Exception("The level up pillar or particles did not start.");
        MoveLevelPillar(.65f);
        if (levelPillar.gameObject.activeSelf || levelPillarLight.enabled)
            throw new Exception("The level up pillar or light did not expire.");
    }
}
