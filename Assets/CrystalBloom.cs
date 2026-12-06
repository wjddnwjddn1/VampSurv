using UnityEngine;

[RequireComponent(typeof(Camera))]
public sealed class CrystalBloom : MonoBehaviour
{
    private const string PreferenceKey = "crystal-bloom";
    private readonly RenderTexture[] pyramid = new RenderTexture[4];
    private Material material;

    public bool Available => material;
    public bool IsOn { get; private set; }
    public float LowHealthEffect { get; set; }
    public float ImpactStrength { get; set; }
    public Vector2 ImpactDirection { get; set; } = new(0.7071f, 0.7071f);
    public Vector4 ShockwaveWarp { get; set; } = Vector4.zero;

    private void Awake()
    {
        Shader shader = Shader.Find("Crystal/Bloom");
        if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ||
            !shader || !shader.isSupported)
        {
            enabled = false;
            return;
        }
        material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        material.SetVector("_BloomSettings", new Vector4(1f, .5f, .6f, 0f));
        material.SetVector("_VfxScreenParams", Vector4.zero);
        IsOn = PlayerPrefs.GetInt(PreferenceKey, 1) != 0;
    }

    public void Toggle()
    {
        if (!Available) return;
        IsOn = !IsOn;
        PlayerPrefs.SetInt(PreferenceKey, IsOn ? 1 : 0);
        PlayerPrefs.Save();
    }

    public void ReloadPreference()
    {
        if (!Available) return;
        IsOn = PlayerPrefs.GetInt(PreferenceKey, 1) != 0;
    }

    private static RenderTexture RentTexture(int width, int height)
    {
        return RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
    }

    private void OnRenderImage(RenderTexture source, RenderTexture target)
    {
        bool hasScreenFx = LowHealthEffect > .002f || ImpactStrength > .002f || ShockwaveWarp.w > .0005f;
        if (!material || (!IsOn && !hasScreenFx))
        {
            Graphics.Blit(source, target);
            return;
        }

        Vector2 dir = ImpactDirection.sqrMagnitude > .001f ? ImpactDirection.normalized : new Vector2(.7071f, .7071f);
        material.SetVector("_VfxScreenParams", new Vector4(LowHealthEffect, ImpactStrength, dir.x, dir.y));
        material.SetVector("_ShockwaveWarp", ShockwaveWarp);

        if (!IsOn)
        {
            material.SetVector("_BloomSettings", new Vector4(1f, .5f, 0f, 0f));
            material.SetTexture("_BloomTex", Texture2D.blackTexture);
            Graphics.Blit(source, target, material, 3);
            material.SetVector("_BloomSettings", new Vector4(1f, .5f, .6f, 0f));
            return;
        }

        RenderTexture upsampled = null;
        try
        {
            RenderTexture previous = source;
            for (int i = 0; i < pyramid.Length; i++)
            {
                pyramid[i] = RentTexture(Mathf.Max(1, previous.width / 2), Mathf.Max(1, previous.height / 2));
                Graphics.Blit(previous, pyramid[i], material, i == 0 ? 0 : 1);
                previous = pyramid[i];
            }
            RenderTexture small = pyramid[^1];
            for (int i = pyramid.Length - 2; i >= 0; i--)
            {
                RenderTexture next = RentTexture(pyramid[i].width, pyramid[i].height);
                material.SetTexture("_BloomTex", pyramid[i]);
                Graphics.Blit(small, next, material, 2);
                if (upsampled) RenderTexture.ReleaseTemporary(upsampled);
                upsampled = small = next;
            }
            material.SetTexture("_BloomTex", small);
            Graphics.Blit(source, target, material, 3);
        }
        finally
        {
            material.SetTexture("_BloomTex", null);
            if (upsampled) RenderTexture.ReleaseTemporary(upsampled);
            for (int i = 0; i < pyramid.Length; i++)
            {
                if (pyramid[i]) RenderTexture.ReleaseTemporary(pyramid[i]);
                pyramid[i] = null;
            }
        }
    }

    private void OnDestroy()
    {
        if (material) Destroy(material);
    }
}
