using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;

// Plays sprite-sheet effects exported from PixelFX (or any tool that exports a PNG sheet).
//
// Drop sheets into Assets/Resources/Effects/. The file name picks the effect:
//   hit.png             frames in one row, square frames (columns = width / height)
//   explosion_8x2.png   8 columns by 2 rows
//   pickup_add.png      "_add" = additive (glowing) blending; can combine: rift_add_6x3.png
// Effect names the game plays: hit, crit, kill, boss_kill, explosion, pulse, lightning, resonance,
// frost, rift, slam, pickup, levelup, chest, dash, arena, player_hurt, heal, shield.
// A name without a sheet falls back to the built-in primitive effect, so sheets can be added one at a time.
public sealed partial class CrystalSurvivor
{
    private const float EffectFramesPerSecond = 18f;
    private static readonly Regex SheetGrid = new(@"^(.*)_(\d+)x(\d+)$");

    private sealed class EffectSheet
    {
        public Texture2D Texture;
        public Material Material;
        public int Columns, Rows;
        public bool Additive;
    }

    private sealed class SpriteEffect
    {
        public Transform Root;
        public Renderer Renderer;
        public EffectSheet Sheet;
        public float Age;
        public int Frame = -1;
    }

    private readonly Dictionary<string, EffectSheet> effectSheets = new();
    private readonly List<SpriteEffect> spriteEffects = new();
    private MaterialPropertyBlock spriteBlock;
    private Shader spriteShader;

    private void LoadEffectSheets()
    {
        spriteBlock = new MaterialPropertyBlock();
        spriteShader = Shader.Find("Crystal/PixelFxSprite");
        if (!spriteShader)
        {
            Debug.LogWarning("[CRYSTAL_FX] Crystal/PixelFxSprite shader missing; using built-in effects only.");
            return;
        }
        foreach (Texture2D texture in Resources.LoadAll<Texture2D>("Effects"))
            RegisterEffectSheet(texture);
        if (effectSheets.Count > 0) Debug.Log($"[CRYSTAL_FX] {effectSheets.Count} sprite effects: {string.Join(", ", effectSheets.Keys)}");
    }

    private void RegisterEffectSheet(Texture2D texture)
    {
        if (!spriteShader || !texture) return;
        string name = texture.name.ToLowerInvariant();
        int columns = 0, rows = 1;
        Match grid = SheetGrid.Match(name);
        if (grid.Success)
        {
            name = grid.Groups[1].Value;
            columns = Mathf.Max(1, int.Parse(grid.Groups[2].Value));
            rows = Mathf.Max(1, int.Parse(grid.Groups[3].Value));
        }
        bool additive = name.EndsWith("_add");
        if (additive) name = name.Substring(0, name.Length - 4);
        if (columns == 0) columns = Mathf.Max(1, texture.width / Mathf.Max(1, texture.height));

        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;
        var material = Owned(new Material(spriteShader) { name = $"PixelFX {name}", mainTexture = texture });
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        material.SetFloat("_ZTest", (float)(name.StartsWith("zone_") ? CompareFunction.LessEqual : CompareFunction.Always));
        effectSheets[name] = new EffectSheet { Texture = texture, Material = material, Columns = columns, Rows = rows, Additive = additive };
    }

    // Plays the named sprite sheet at a ground position. `size` is the effect's width in metres.
    // Returns false and runs `fallback` when no sheet with that name was loaded.
    private bool PlayEffect(string name, Vector3 position, float size, Action fallback = null)
    {
        if (name == "explosion")
            SpawnGroundDecal(DecalKind.Scorch, position, size * .34f, new Color(.14f, .10f, .09f, .58f * FxAlphaScale), 3.2f);
        else if (name == "frost")
            SpawnGroundDecal(DecalKind.Frost, position, size * .36f, new Color(.56f, .88f, 1f, .48f * FxAlphaScale), 3.4f);

        if (!effectSheets.TryGetValue(name, out EffectSheet sheet))
        {
            fallback?.Invoke();
            return false;
        }
        Transform root = Rent("fx", CreateSpriteQuad);
        root.position = position + Vector3.up * (size * .35f);
        root.rotation = view.transform.rotation;
        root.localScale = Vector3.one * size;
        var effect = new SpriteEffect { Root = root, Renderer = root.GetComponent<Renderer>(), Sheet = sheet };
        effect.Renderer.sharedMaterial = sheet.Material;
        ShowSpriteFrame(effect, 0);
        spriteEffects.Add(effect);
        return true;
    }

    private Transform CreateSpriteQuad()
    {
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "PixelFX";
        if (quad.TryGetComponent<Collider>(out var collider)) Destroy(collider);
        var renderer = quad.GetComponent<Renderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return quad.transform;
    }

    private void ShowSpriteFrame(SpriteEffect effect, int frame)
    {
        if (effect.Frame == frame) return;
        effect.Frame = frame;
        EffectSheet sheet = effect.Sheet;
        int column = frame % sheet.Columns;
        int row = frame / sheet.Columns;
        float width = 1f / sheet.Columns, height = 1f / sheet.Rows;
        spriteBlock.Clear();
        spriteBlock.SetTexture("_MainTex", sheet.Texture);
        spriteBlock.SetVector("_MainTex_ST", new Vector4(width, height, column * width, 1f - (row + 1) * height));
        spriteBlock.SetColor("_Color", new Color(1f, 1f, 1f, FxAlphaScale));
        effect.Renderer.SetPropertyBlock(spriteBlock);
    }

    private void MoveSpriteEffects(float dt)
    {
        for (int i = spriteEffects.Count - 1; i >= 0; i--)
        {
            SpriteEffect effect = spriteEffects[i];
            effect.Age += dt;
            int frame = Mathf.FloorToInt(effect.Age * EffectFramesPerSecond);
            if (frame >= effect.Sheet.Columns * effect.Sheet.Rows || !effect.Root)
            {
                Release("fx", effect.Root);
                spriteEffects.RemoveAt(i);
                continue;
            }
            effect.Root.rotation = view.transform.rotation;
            ShowSpriteFrame(effect, frame);
        }
    }

    private void ClearSpriteEffects()
    {
        foreach (SpriteEffect effect in spriteEffects) Release("fx", effect.Root);
        spriteEffects.Clear();
    }

    private Renderer AttachGroundEffectSheet(string name, Transform parent, float diameter)
    {
        if (string.IsNullOrEmpty(name) || !effectSheets.TryGetValue(name, out EffectSheet sheet)) return null;
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = $"PixelFX Ground {name}";
        if (quad.TryGetComponent<Collider>(out var col)) Destroy(col);
        Transform t = quad.transform;
        t.SetParent(parent, false);
        t.localPosition = new Vector3(0f, .034f, 0f);
        t.localRotation = Quaternion.Euler(90f, 0f, 0f);
        t.localScale = new Vector3(diameter, diameter, 1f);
        var renderer = quad.GetComponent<Renderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sharedMaterial = sheet.Material;
        UpdateGroundEffectSheet(renderer, name, 0f);
        return renderer;
    }

    private void UpdateGroundEffectSheet(Renderer renderer, string name, float age, float fps = 14f)
    {
        if (!renderer || string.IsNullOrEmpty(name) || !effectSheets.TryGetValue(name, out EffectSheet sheet)) return;
        int total = Mathf.Max(1, sheet.Columns * sheet.Rows);
        int frame = Mathf.FloorToInt(age * fps) % total;
        int column = frame % sheet.Columns;
        int row = frame / sheet.Columns;
        float width = 1f / sheet.Columns, height = 1f / sheet.Rows;
        spriteBlock.Clear();
        spriteBlock.SetTexture("_MainTex", sheet.Texture);
        spriteBlock.SetVector("_MainTex_ST", new Vector4(width, height, column * width, 1f - (row + 1) * height));
        spriteBlock.SetColor("_Color", new Color(1f, 1f, 1f, FxAlphaScale));
        renderer.SetPropertyBlock(spriteBlock);
    }
}
