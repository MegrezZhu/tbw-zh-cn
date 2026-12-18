using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TBWSimplifiedChinese
{
    /// <summary>
    /// Non-destructive runtime UI overlays for ending credits illustrations whose English
    /// text is baked directly into Texture2D artwork. Zero original game artwork is bundled
    /// or redistributed; all background patches are generated procedurally in memory using
    /// bilinear corner gradients and feathered alpha edges, and toggle live with F9.
    /// </summary>
    public static class CreditsImageOverlay
    {
        public const string OverlayRootName = "TBW_ZhCreditsOverlay";
        public const string OverlayTextObjectName = "TBW_ZhCreditsOverlayText";

        private struct ClipLine
        {
            public float Nx, Ny, C, YMin, YMax;
            public ClipLine(float nx, float ny, float c, float yMin, float yMax)
            {
                Nx = nx; Ny = ny; C = c; YMin = yMin; YMax = yMax;
            }
        }

        private class AnnulusDef
        {
            public float Cx, Cy, Rx, Ry, RIn, ROut, Feather;
            public uint ColorRgb;
            public ClipLine[] Clips;
        }

        private class PatchDef
        {
            public float X0, Y0, X1, Y1, RotDeg;
            public bool HasBg;
            public uint Tl, Tr, Bl, Br;
            public float Feather;
            public int Noise;
            public float PadX, PadY;
            public FontRole Role;
            public uint FgRgb;
            public TextAlignmentOptions Align;
            public float MaxFs;
            public float LineSpacing;
            public bool Wrap;
            public string Text;
        }

        private class ImageOverlaySpec
        {
            public float RefW, RefH;
            public AnnulusDef[] Annuli;
            public PatchDef[] Patches;
        }

        private static readonly Dictionary<string, ImageOverlaySpec> _specs = BuildSpecs();
        private static readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>(StringComparer.Ordinal);

        public static int SupportedSpriteCount { get { return _specs.Count; } }

        private static Color32 ToColor32(uint rgb, byte a)
        {
            return new Color32((byte)((rgb >> 16) & 0xFFu), (byte)((rgb >> 8) & 0xFFu), (byte)(rgb & 0xFFu), a);
        }

        private static Color ToColor(uint rgb)
        {
            return new Color(((rgb >> 16) & 0xFFu) / 255f, ((rgb >> 8) & 0xFFu) / 255f, (rgb & 0xFFu) / 255f, 1f);
        }

        private static bool HasLoadedCreditsScene()
        {
            int count = SceneManager.sceneCount;
            for (int i = 0; i < count; i++)
            {
                Scene sc = SceneManager.GetSceneAt(i);
                if (sc.isLoaded && !string.IsNullOrEmpty(sc.name) &&
                    sc.name.IndexOf("credit", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        public static void RefreshAll()
        {
            try
            {
                if (!HasLoadedCreditsScene()) return;

                Image[] images = Resources.FindObjectsOfTypeAll<Image>();
                if (images == null) return;

                bool showZh = Plugin.IsChinese;
                for (int i = 0; i < images.Length; i++)
                {
                    Image img = images[i];
                    if (img == null || img.gameObject == null) continue;
                    Scene sc = img.gameObject.scene;
                    if (!sc.IsValid() || !sc.isLoaded) continue;

                    Sprite sp = img.overrideSprite != null ? img.overrideSprite : img.sprite;
                    if (sp == null || string.IsNullOrEmpty(sp.name)) continue;

                    ImageOverlaySpec spec;
                    if (!_specs.TryGetValue(sp.name, out spec)) continue;

                    Transform existing = img.transform.Find(OverlayRootName);
                    if (!showZh)
                    {
                        if (existing != null && existing.gameObject.activeSelf)
                        {
                            existing.gameObject.SetActive(false);
                        }
                        continue;
                    }

                    if (existing == null)
                    {
                        BuildOverlay(img, sp.name, spec);
                    }
                    else
                    {
                        if (!existing.gameObject.activeSelf)
                        {
                            existing.gameObject.SetActive(true);
                        }
                        CreditsOverlayFitter fitter = existing.GetComponent<CreditsOverlayFitter>();
                        if (fitter != null) fitter.ForceRefresh();
                    }
                }
            }
            catch (Exception ex)
            {
                if (Plugin.Log != null)
                {
                    Plugin.Log.LogWarning("CreditsImageOverlay.RefreshAll error: " + ex.Message);
                }
            }
        }

        private static Sprite GetOrCreatePatchSprite(string key, int texW, int texH, PatchDef p, float patchRefW, float patchRefH)
        {
            Sprite cached;
            if (_spriteCache.TryGetValue(key, out cached) && cached != null) return cached;

            Texture2D tex = new Texture2D(texW, texH, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.HideAndDontSave;

            Color32 tl = ToColor32(p.Tl, 255);
            Color32 tr = ToColor32(p.Tr, 255);
            Color32 bl = ToColor32(p.Bl, 255);
            Color32 br = ToColor32(p.Br, 255);

            float fxFrac = (p.Feather > 0f && patchRefW > 1f) ? (p.Feather / patchRefW) : 0f;
            float fyFrac = (p.Feather > 0f && patchRefH > 1f) ? (p.Feather / patchRefH) : 0f;
            System.Random rng = p.Noise > 0 ? new System.Random(1337 + texW * 31 + texH * 17 + key.GetHashCode()) : null;

            Color32[] pixels = new Color32[texW * texH];
            for (int y = 0; y < texH; y++)
            {
                // Unity Texture2D y=0 is bottom; spec colors use v=0 at top, v=1 at bottom.
                float v = 1f - (texH > 1 ? (float)y / (float)(texH - 1) : 0f);
                float edgeY = Mathf.Min(v, 1f - v);
                float ay = fyFrac > 0f ? Mathf.Clamp01(edgeY / fyFrac) : 1f;
                for (int x = 0; x < texW; x++)
                {
                    float u = texW > 1 ? (float)x / (float)(texW - 1) : 0f;
                    float edgeX = Mathf.Min(u, 1f - u);
                    float ax = fxFrac > 0f ? Mathf.Clamp01(edgeX / fxFrac) : 1f;

                    float rf = (tl.r * (1f - u) + tr.r * u) * (1f - v) + (bl.r * (1f - u) + br.r * u) * v;
                    float gf = (tl.g * (1f - u) + tr.g * u) * (1f - v) + (bl.g * (1f - u) + br.g * u) * v;
                    float bf = (tl.b * (1f - u) + tr.b * u) * (1f - v) + (bl.b * (1f - u) + br.b * u) * v;

                    if (rng != null)
                    {
                        int n = rng.Next(-p.Noise, p.Noise + 1);
                        rf = Mathf.Clamp(rf + n, 0f, 255f);
                        gf = Mathf.Clamp(gf + n, 0f, 255f);
                        bf = Mathf.Clamp(bf + n, 0f, 255f);
                    }

                    byte a = (byte)Mathf.RoundToInt(255f * ax * ay);
                    pixels[y * texW + x] = new Color32((byte)rf, (byte)gf, (byte)bf, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, texW, texH), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _spriteCache[key] = sp;
            return sp;
        }

        private static Sprite GetOrCreateAnnulusSprite(string key, AnnulusDef an, float refW)
        {
            Sprite cached;
            if (_spriteCache.TryGetValue(key, out cached) && cached != null) return cached;

            const int size = 256;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.HideAndDontSave;

            Color32 col = ToColor32(an.ColorRgb, 255);
            float half = (size - 1) * 0.5f;
            float featherNorm = an.Feather / Mathf.Max(16f, an.Rx * refW);
            Color32[] pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                // Unity y=0 is bottom -> top-left normalized dy = (half - y) / half -> iy = cy - dy_up * ry
                float dyDown = (half - y) / half;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dist = Mathf.Sqrt(dx * dx + dyDown * dyDown);
                    if (dist < an.RIn - featherNorm || dist > an.ROut + featherNorm) continue;

                    float ain = featherNorm > 0f ? Mathf.Clamp01((dist - an.RIn) / featherNorm + 0.5f) : (dist >= an.RIn ? 1f : 0f);
                    float aout = featherNorm > 0f ? Mathf.Clamp01((an.ROut - dist) / featherNorm + 0.5f) : (dist <= an.ROut ? 1f : 0f);
                    float a = ain * aout;

                    if (an.Clips != null && an.Clips.Length > 0)
                    {
                        float ix = an.Cx + dx * an.Rx;
                        float iy = an.Cy + dyDown * an.Ry;
                        for (int c = 0; c < an.Clips.Length; c++)
                        {
                            ClipLine cl = an.Clips[c];
                            if (iy >= cl.YMin && iy <= cl.YMax)
                            {
                                float val = cl.Nx * ix + cl.Ny * iy - cl.C;
                                if (val <= 0f) { a = 0f; break; }
                                if (val < 0.0015f) a *= (val / 0.0015f);
                            }
                        }
                    }

                    if (a > 0.004f)
                    {
                        pixels[y * size + x] = new Color32(col.r, col.g, col.b, (byte)Mathf.RoundToInt(255f * a));
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);

            Sprite sp = Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _spriteCache[key] = sp;
            return sp;
        }

        private static void BuildOverlay(Image parentImg, string spriteName, ImageOverlaySpec spec)
        {
            GameObject root = new GameObject(OverlayRootName, typeof(RectTransform), typeof(CanvasGroup));
            RectTransform rootRt = root.GetComponent<RectTransform>();
            rootRt.SetParent(parentImg.transform, false);
            rootRt.localScale = Vector3.one;
            rootRt.localRotation = Quaternion.identity;

            CanvasGroup cg = root.GetComponent<CanvasGroup>();
            cg.interactable = false;
            cg.blocksRaycasts = false;
            cg.alpha = parentImg.color.a;

            List<FittedItem> fittedItems = new List<FittedItem>();

            if (spec.Annuli != null)
            {
                for (int i = 0; i < spec.Annuli.Length; i++)
                {
                    AnnulusDef an = spec.Annuli[i];
                    GameObject go = new GameObject("Annulus_" + i, typeof(RectTransform), typeof(Image));
                    RectTransform rt = go.GetComponent<RectTransform>();
                    rt.SetParent(rootRt, false);
                    rt.localScale = Vector3.one;
                    rt.anchorMin = new Vector2(an.Cx - an.Rx, 1f - (an.Cy + an.Ry));
                    rt.anchorMax = new Vector2(an.Cx + an.Rx, 1f - (an.Cy - an.Ry));
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;

                    Image aImg = go.GetComponent<Image>();
                    aImg.sprite = GetOrCreateAnnulusSprite(spriteName + ":an:" + i, an, spec.RefW);
                    aImg.type = Image.Type.Simple;
                    aImg.preserveAspect = false;
                    aImg.raycastTarget = false;
                    aImg.color = Color.white;
                }
            }

            if (spec.Patches != null)
            {
                bool prevSuppress = TranslationManager.SuppressHook;
                TranslationManager.SuppressHook = true;
                try
                {
                    for (int i = 0; i < spec.Patches.Length; i++)
                    {
                        PatchDef p = spec.Patches[i];
                        GameObject pGo = new GameObject("Patch_" + i, typeof(RectTransform));
                        RectTransform pRt = pGo.GetComponent<RectTransform>();
                        pRt.SetParent(rootRt, false);
                        pRt.localScale = Vector3.one;
                        float cx = (p.X0 + p.X1) * 0.5f;
                        float cy = 1f - (p.Y0 + p.Y1) * 0.5f;
                        pRt.anchorMin = new Vector2(cx, cy);
                        pRt.anchorMax = new Vector2(cx, cy);
                        pRt.pivot = new Vector2(0.5f, 0.5f);
                        pRt.anchoredPosition = Vector2.zero;
                        pRt.localEulerAngles = new Vector3(0f, 0f, p.RotDeg);

                        if (p.HasBg)
                        {
                            float prw = (p.X1 - p.X0) * spec.RefW;
                            float prh = (p.Y1 - p.Y0) * spec.RefH;
                            int tw = p.Noise >= 10 ? 160 : Mathf.Clamp(Mathf.RoundToInt(prw * 0.5f), 16, 128);
                            int th = p.Noise >= 10 ? 64 : Mathf.Clamp(Mathf.RoundToInt(prh * 0.5f), 16, 128);
                            Image bgImg = pGo.AddComponent<Image>();
                            bgImg.sprite = GetOrCreatePatchSprite(spriteName + ":p:" + i, tw, th, p, prw, prh);
                            bgImg.type = Image.Type.Simple;
                            bgImg.preserveAspect = false;
                            bgImg.raycastTarget = false;
                            bgImg.color = Color.white;
                        }

                        TextMeshProUGUI tmp = null;
                        RectTransform tRt = null;
                        if (!string.IsNullOrEmpty(p.Text))
                        {
                            GameObject tGo = new GameObject(OverlayTextObjectName, typeof(RectTransform), typeof(TextMeshProUGUI));
                            tRt = tGo.GetComponent<RectTransform>();
                            tRt.SetParent(pRt, false);
                            tRt.localScale = Vector3.one;
                            tRt.anchorMin = Vector2.zero;
                            tRt.anchorMax = Vector2.one;
                            tRt.offsetMin = Vector2.zero;
                            tRt.offsetMax = Vector2.zero;

                            tmp = tGo.GetComponent<TextMeshProUGUI>();
                            TMP_FontAsset font = FontPatch.GetChineseFontForRole(p.Role);
                            if (font != null)
                            {
                                tmp.font = font;
                                if (font.material != null) tmp.fontSharedMaterial = font.material;
                                if (p.Text.IndexOf("<s>", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    // TMP 2.x draws <s> strikethrough using the primary font's '_' glyph.
                                    string missingStrike;
                                    font.TryAddCharacters("_", out missingStrike, false);
                                }
                            }
                            tmp.color = ToColor(p.FgRgb);
                            tmp.alignment = p.Align;
                            tmp.richText = true;
                            tmp.enableWordWrapping = p.Wrap;
                            tmp.overflowMode = TextOverflowModes.Overflow;
                            tmp.enableAutoSizing = true;
                            tmp.fontSizeMin = 4f;
                            tmp.fontSizeMax = p.MaxFs;
                            tmp.lineSpacing = p.LineSpacing;
                            tmp.margin = Vector4.zero;
                            tmp.extraPadding = false;
                            tmp.raycastTarget = false;
                            tmp.text = p.Text;
                        }

                        FittedItem fi = new FittedItem();
                        fi.PatchRt = pRt;
                        fi.TextRt = tRt;
                        fi.Tmp = tmp;
                        fi.WFrac = p.X1 - p.X0;
                        fi.HFrac = p.Y1 - p.Y0;
                        fi.PadXFrac = p.PadX;
                        fi.PadYFrac = p.PadY;
                        fi.MaxFs = p.MaxFs;
                        fittedItems.Add(fi);
                    }
                }
                finally
                {
                    TranslationManager.SuppressHook = prevSuppress;
                }
            }

            CreditsOverlayFitter fitter = root.AddComponent<CreditsOverlayFitter>();
            fitter.Init(parentImg, rootRt, cg, spec.RefH, fittedItems.ToArray());
            fitter.ForceRefresh();

            if (Plugin.Log != null)
            {
                Plugin.Log.LogInfo("CreditsImageOverlay attached to sprite: " + spriteName);
            }
        }

        private class FittedItem
        {
            public RectTransform PatchRt;
            public RectTransform TextRt;
            public TextMeshProUGUI Tmp;
            public float WFrac, HFrac, PadXFrac, PadYFrac, MaxFs;
        }

        private class CreditsOverlayFitter : MonoBehaviour
        {
            private Image _parentImg;
            private RectTransform _rootRt;
            private CanvasGroup _cg;
            private float _refH;
            private FittedItem[] _items;
            private Rect _lastRect;
            private float _lastAlpha = -1f;
            private bool _initialized;

            public void Init(Image parentImg, RectTransform rootRt, CanvasGroup cg, float refH, FittedItem[] items)
            {
                _parentImg = parentImg;
                _rootRt = rootRt;
                _cg = cg;
                _refH = refH > 1f ? refH : 1000f;
                _items = items;
                _initialized = true;
            }

            public void ForceRefresh()
            {
                _lastRect = new Rect(float.NaN, float.NaN, float.NaN, float.NaN);
                _lastAlpha = -1f;
                UpdateIfNeeded();
            }

            private void LateUpdate()
            {
                if (_initialized) UpdateIfNeeded();
            }

            private void OnRectTransformDimensionsChange()
            {
                if (_initialized) UpdateIfNeeded();
            }

            private void UpdateIfNeeded()
            {
                if (_parentImg == null || _rootRt == null) return;

                if (_cg != null)
                {
                    float a = _parentImg.color.a;
                    if (!Mathf.Approximately(a, _lastAlpha))
                    {
                        _cg.alpha = a;
                        _lastAlpha = a;
                    }
                }

                RectTransform prt = _parentImg.rectTransform;
                Rect r = _parentImg.GetPixelAdjustedRect();
                if (r.width <= 0.5f || r.height <= 0.5f) return;

                Sprite sp = _parentImg.overrideSprite != null ? _parentImg.overrideSprite : _parentImg.sprite;
                if (sp != null && _parentImg.preserveAspect && sp.rect.width > 0.5f && sp.rect.height > 0.5f)
                {
                    float spRatio = sp.rect.width / sp.rect.height;
                    float rRatio = r.width / r.height;
                    if (spRatio > rRatio)
                    {
                        float oldH = r.height;
                        r.height = r.width / spRatio;
                        r.y += (oldH - r.height) * prt.pivot.y;
                    }
                    else
                    {
                        float oldW = r.width;
                        r.width = r.height * spRatio;
                        r.x += (oldW - r.width) * prt.pivot.x;
                    }
                }

                if (r == _lastRect) return;
                _lastRect = r;

                _rootRt.anchorMin = prt.pivot;
                _rootRt.anchorMax = prt.pivot;
                _rootRt.pivot = Vector2.zero;
                _rootRt.anchoredPosition = new Vector2(r.x, r.y);
                _rootRt.sizeDelta = new Vector2(r.width, r.height);

                float scale = r.height / _refH;
                if (_items == null) return;
                for (int i = 0; i < _items.Length; i++)
                {
                    FittedItem fi = _items[i];
                    if (fi.PatchRt != null)
                    {
                        fi.PatchRt.sizeDelta = new Vector2(fi.WFrac * r.width, fi.HFrac * r.height);
                    }
                    if (fi.TextRt != null)
                    {
                        float px = fi.PadXFrac * r.width;
                        float py = fi.PadYFrac * r.height;
                        fi.TextRt.offsetMin = new Vector2(px, py);
                        fi.TextRt.offsetMax = new Vector2(-px, -py);
                    }
                    if (fi.Tmp != null)
                    {
                        float maxFs = Mathf.Max(5f, fi.MaxFs * scale);
                        fi.Tmp.fontSizeMax = maxFs;
                        fi.Tmp.fontSizeMin = Mathf.Min(maxFs, 4f);
                    }
                }
            }
        }

        private static Dictionary<string, ImageOverlaySpec> BuildSpecs()
        {
            Dictionary<string, ImageOverlaySpec> d = new Dictionary<string, ImageOverlaySpec>(StringComparer.OrdinalIgnoreCase);

            d["credits_rion_reactor"] = new ImageOverlaySpec
            {
                RefW = 872f, RefH = 1289f,
                Patches = new PatchDef[]
                {
                    new PatchDef { X0 = 0.0880f, Y0 = 0.0440f, X1 = 0.9050f, Y1 = 0.1840f, RotDeg = 0.00f, HasBg = true, Tl = 0xC6C6C5u, Tr = 0xC9C9C8u, Bl = 0xC7C8C7u, Br = 0xC9C9C8u, Feather = 5f, Noise = 3, PadX = 0.0100f, PadY = 0.0080f, Role = FontRole.HeavyDisplay, FgRgb = 0x2D2E2Cu, Align = TextAlignmentOptions.MidlineLeft, MaxFs = 66f, LineSpacing = 2.6f, Wrap = false, Text = "反应堆 CEO 里克·加登\n意外身亡，享年 56 岁" },
                    new PatchDef { X0 = 0.0950f, Y0 = 0.6090f, X1 = 0.8950f, Y1 = 0.6360f, RotDeg = 0.00f, HasBg = true, Tl = 0xE0E0E0u, Tr = 0xE2E2E2u, Bl = 0xE0E0E0u, Br = 0xE2E2E2u, Feather = 3f, Noise = 2, PadX = 0.0050f, PadY = 0.0020f, Role = FontRole.TacticalSans, FgRgb = 0x383938u, Align = TextAlignmentOptions.MidlineLeft, MaxFs = 23f, LineSpacing = -2.0f, Wrap = false, Text = "今年早些时候，理查德·加登在 DEFEX 防务展发表主旨演讲" },
                    new PatchDef { X0 = 0.0920f, Y0 = 0.6520f, X1 = 0.9080f, Y1 = 0.9800f, RotDeg = 0.00f, HasBg = true, Tl = 0xE0E0E0u, Tr = 0xE3E3E2u, Bl = 0xE2E2E2u, Br = 0xE2E3E2u, Feather = 5f, Noise = 3, PadX = 0.0100f, PadY = 0.0080f, Role = FontRole.TacticalSans, FgRgb = 0x2D2E2Cu, Align = TextAlignmentOptions.TopLeft, MaxFs = 30f, LineSpacing = 10.4f, Wrap = true, Text = "<b>警方称</b>这是一起“起初失手、最终得逞的自杀”：里克·加登昨晚被发现死于萨米娅的度假别墅。\n这位声名扫地的亿万富翁的遗体被发现悬吊在六楼阳台下方的藤蔓中，似乎企图跳楼轻生，却被植物的荆棘死死缠住。\n法医初步报告估计，他在坠落后仍存活了 10 至 12 小时，最终因失血过多身亡。一根勒住喉咙的藤蔓似乎阻止了他呼救，" },
                }
            };
            d["credits_rion_chapel"] = new ImageOverlaySpec
            {
                RefW = 780f, RefH = 803f,
                Patches = new PatchDef[]
                {
                    new PatchDef { X0 = 0.0900f, Y0 = 0.9300f, X1 = 0.8350f, Y1 = 0.9820f, RotDeg = 0.00f, HasBg = true, Tl = 0xF4F4F4u, Tr = 0xF4F4F4u, Bl = 0xF4F4F4u, Br = 0xF4F4F4u, Feather = 3f, Noise = 2, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.TacticalSans, FgRgb = 0xFFFFFFu, Align = TextAlignmentOptions.TopLeft, MaxFs = 24f, LineSpacing = -1.3f, Wrap = false, Text = "" },
                    new PatchDef { X0 = 0.8200f, Y0 = 0.9300f, X1 = 0.9220f, Y1 = 0.9490f, RotDeg = 0.00f, HasBg = true, Tl = 0xF5F5F5u, Tr = 0xF5F5F5u, Bl = 0xF5F5F5u, Br = 0xF5F5F5u, Feather = 2f, Noise = 0, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.TacticalSans, FgRgb = 0xFFFFFFu, Align = TextAlignmentOptions.TopLeft, MaxFs = 24f, LineSpacing = -1.3f, Wrap = false, Text = "" },
                    new PatchDef { X0 = 0.0950f, Y0 = 0.5660f, X1 = 0.8420f, Y1 = 0.7100f, RotDeg = 0.00f, HasBg = true, Tl = 0x5D4257u, Tr = 0x654C5Fu, Bl = 0x5D4256u, Br = 0x644B5Eu, Feather = 4f, Noise = 2, PadX = 0.0200f, PadY = 0.0120f, Role = FontRole.BoldUI, FgRgb = 0xFFFFFFu, Align = TextAlignmentOptions.MidlineLeft, MaxFs = 52f, LineSpacing = 5.2f, Wrap = false, Text = "首席牧师长取消\n一切公开露面" },
                    new PatchDef { X0 = 0.0900f, Y0 = 0.7420f, X1 = 0.9220f, Y1 = 0.9420f, RotDeg = 0.00f, HasBg = true, Tl = 0xF4F4F4u, Tr = 0xF5F5F5u, Bl = 0xF4F4F4u, Br = 0xF5F5F5u, Feather = 4f, Noise = 2, PadX = 0.0080f, PadY = 0.0080f, Role = FontRole.TacticalSans, FgRgb = 0x1E1F1Eu, Align = TextAlignmentOptions.TopLeft, MaxFs = 27f, LineSpacing = 6.5f, Wrap = true, Text = "就在同意接受外国媒体两年来首次专访的几天后，圣堂新闻办公室突然撤回了邀请，并取消了首席牧师长里希特此后所有的公开露面。\n目前尚不清楚一向负责替圣堂出面发布坏消息的第三牧师长费尔戈，是否会代为出席" },
                }
            };
            d["credits_dall_front"] = new ImageOverlaySpec
            {
                RefW = 1233f, RefH = 638f,
                Patches = new PatchDef[]
                {
                    new PatchDef { X0 = 0.8220f, Y0 = 0.0240f, X1 = 0.9550f, Y1 = 0.0490f, RotDeg = 0.00f, HasBg = true, Tl = 0xE8E8E8u, Tr = 0xE8E8E8u, Bl = 0xE8E8E8u, Br = 0xE8E8E8u, Feather = 2f, Noise = 0, PadX = 0.0030f, PadY = 0.0010f, Role = FontRole.TacticalSans, FgRgb = 0x3A3A3Au, Align = TextAlignmentOptions.MidlineRight, MaxFs = 15f, LineSpacing = -2.0f, Wrap = false, Text = "© 珍·凯伦摄影" },
                    new PatchDef { X0 = 0.0560f, Y0 = 0.5900f, X1 = 0.7420f, Y1 = 0.7220f, RotDeg = 0.00f, HasBg = true, Tl = 0x232428u, Tr = 0x2B2D32u, Bl = 0x202125u, Br = 0x27292Eu, Feather = 4f, Noise = 2, PadX = 0.0160f, PadY = 0.0140f, Role = FontRole.HeavyDisplay, FgRgb = 0xFFFFFFu, Align = TextAlignmentOptions.MidlineLeft, MaxFs = 54f, LineSpacing = -2.0f, Wrap = false, Text = "反抗象征归来" },
                    new PatchDef { X0 = 0.0460f, Y0 = 0.7520f, X1 = 0.6800f, Y1 = 0.9600f, RotDeg = 0.00f, HasBg = true, Tl = 0xF4F4F4u, Tr = 0xF5F5F5u, Bl = 0xF4F4F4u, Br = 0xF4F4F4u, Feather = 4f, Noise = 2, PadX = 0.0080f, PadY = 0.0100f, Role = FontRole.TacticalSans, FgRgb = 0x1B1B1Bu, Align = TextAlignmentOptions.TopLeft, MaxFs = 27f, LineSpacing = 9.1f, Wrap = true, Text = "上周，当反抗军庆祝加布里亚港前哨战的胜利时，一张熟悉的面孔——或者说面具——正并肩立于他们身旁。身份从未获官方证实的“叛军防暴牧师”，以震撼之姿重返战场……" },
                    new PatchDef { X0 = 0.7060f, Y0 = 0.7850f, X1 = 0.9420f, Y1 = 0.8600f, RotDeg = 0.00f, HasBg = true, Tl = 0xF5F5F5u, Tr = 0xF5F5F5u, Bl = 0xF5F5F5u, Br = 0xF5F5F5u, Feather = 2f, Noise = 0, PadX = 0.0060f, PadY = 0.0060f, Role = FontRole.BoldUI, FgRgb = 0x1A1A1Au, Align = TextAlignmentOptions.Midline, MaxFs = 34f, LineSpacing = -2.0f, Wrap = false, Text = "万神殿" },
                }
            };
            d["credits_dall_leader"] = new ImageOverlaySpec
            {
                RefW = 1233f, RefH = 638f,
                Patches = new PatchDef[]
                {
                    new PatchDef { X0 = 0.8220f, Y0 = 0.0240f, X1 = 0.9550f, Y1 = 0.0490f, RotDeg = 0.00f, HasBg = true, Tl = 0xE8E8E8u, Tr = 0xE8E8E8u, Bl = 0xE8E8E8u, Br = 0xE8E8E8u, Feather = 2f, Noise = 0, PadX = 0.0030f, PadY = 0.0010f, Role = FontRole.TacticalSans, FgRgb = 0x3A3A3Au, Align = TextAlignmentOptions.MidlineRight, MaxFs = 15f, LineSpacing = -2.0f, Wrap = false, Text = "© 珍·凯伦摄影" },
                    new PatchDef { X0 = 0.0560f, Y0 = 0.5460f, X1 = 0.6920f, Y1 = 0.7240f, RotDeg = 0.00f, HasBg = true, Tl = 0x5C4356u, Tr = 0x654D5Fu, Bl = 0x5C4356u, Br = 0x644C5Eu, Feather = 4f, Noise = 2, PadX = 0.0160f, PadY = 0.0140f, Role = FontRole.BoldUI, FgRgb = 0xFFFFFFu, Align = TextAlignmentOptions.MidlineLeft, MaxFs = 48f, LineSpacing = 3.9f, Wrap = false, Text = "反抗军势头正盛\n圣堂意志开始动摇" },
                    new PatchDef { X0 = 0.0500f, Y0 = 0.7520f, X1 = 0.7640f, Y1 = 0.9600f, RotDeg = 0.00f, HasBg = true, Tl = 0xF4F4F4u, Tr = 0xF5F5F5u, Bl = 0xF4F4F4u, Br = 0xF4F4F4u, Feather = 4f, Noise = 2, PadX = 0.0080f, PadY = 0.0100f, Role = FontRole.TacticalSans, FgRgb = 0x1B1B1Bu, Align = TextAlignmentOptions.TopLeft, MaxFs = 27f, LineSpacing = 9.1f, Wrap = true, Text = "上周，第三牧师长费尔戈宣布，圣堂司令部将不再增派兵力夺回加布里亚港——在与反抗军的冲突中，这标志着其长期奉行的“寸土不让”政策出现明显松动。此举正值圣堂接连遭遇惨败之后" },
                    new PatchDef { X0 = 0.7780f, Y0 = 0.7820f, X1 = 0.9420f, Y1 = 0.9220f, RotDeg = 0.00f, HasBg = true, Tl = 0xF5F5F5u, Tr = 0xF5F5F5u, Bl = 0xF5F5F5u, Br = 0xF5F5F5u, Feather = 2f, Noise = 0, PadX = 0.0060f, PadY = 0.0060f, Role = FontRole.BoldUI, FgRgb = 0x1A1A1Au, Align = TextAlignmentOptions.Midline, MaxFs = 36f, LineSpacing = -2.0f, Wrap = false, Text = "万神殿" },
                }
            };
            d["credits_jen_agency"] = new ImageOverlaySpec
            {
                RefW = 748f, RefH = 800f,
                Patches = new PatchDef[]
                {
                    new PatchDef { X0 = 0.1400f, Y0 = 0.1060f, X1 = 0.8350f, Y1 = 0.2640f, RotDeg = 0.00f, HasBg = true, Tl = 0x101110u, Tr = 0x131413u, Bl = 0x0E0F0Eu, Br = 0x121312u, Feather = 12f, Noise = 14, PadX = 0.0140f, PadY = 0.0100f, Role = FontRole.HeavyDisplay, FgRgb = 0xD8DAD5u, Align = TextAlignmentOptions.Midline, MaxFs = 50f, LineSpacing = 2.6f, Wrap = false, Text = "珍妮弗·凯伦\n调查事务所" },
                    new PatchDef { X0 = 0.4820f, Y0 = 0.3600f, X1 = 0.5140f, Y1 = 0.4020f, RotDeg = 0.00f, HasBg = true, Tl = 0xD1CFCBu, Tr = 0xD1CFCBu, Bl = 0xD1CFCBu, Br = 0xD1CFCBu, Feather = 3f, Noise = 3, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.TacticalSans, FgRgb = 0xFFFFFFu, Align = TextAlignmentOptions.TopLeft, MaxFs = 24f, LineSpacing = -1.3f, Wrap = false, Text = "" },
                    new PatchDef { X0 = 0.1620f, Y0 = 0.3120f, X1 = 0.4920f, Y1 = 0.4950f, RotDeg = 0.00f, HasBg = true, Tl = 0xCDCAC6u, Tr = 0xD1CFCBu, Bl = 0xD2D1CDu, Br = 0xD4D3CFu, Feather = 5f, Noise = 4, PadX = 0.0060f, PadY = 0.0060f, Role = FontRole.TacticalSans, FgRgb = 0x181918u, Align = TextAlignmentOptions.TopLeft, MaxFs = 28f, LineSpacing = 3.9f, Wrap = false, Text = "我们寻找：\n  ◆ 失踪人口\n  ◆ 宠物\n  <s>◇ 名人</s>" },
                    new PatchDef { X0 = 0.1880f, Y0 = 0.5540f, X1 = 0.4550f, Y1 = 0.6920f, RotDeg = 0.00f, HasBg = true, Tl = 0xD4D4CFu, Tr = 0xD5D5D0u, Bl = 0xD5D6D2u, Br = 0xD5D6D2u, Feather = 5f, Noise = 4, PadX = 0.0060f, PadY = 0.0060f, Role = FontRole.TacticalSans, FgRgb = 0x1C1D1Cu, Align = TextAlignmentOptions.TopLeft, MaxFs = 23f, LineSpacing = 3.9f, Wrap = false, Text = "并将其送回：\n  ◆ 活着的\n  <s>◇ 死了的</s>\n  <s>◇ 强行押回</s>" },
                    new PatchDef { X0 = 0.1880f, Y0 = 0.7460f, X1 = 0.6250f, Y1 = 0.8880f, RotDeg = 0.00f, HasBg = true, Tl = 0xD5D7D4u, Tr = 0xD6D8D5u, Bl = 0xD6D8D5u, Br = 0xD7D8D6u, Feather = 5f, Noise = 4, PadX = 0.0060f, PadY = 0.0060f, Role = FontRole.TacticalSans, FgRgb = 0x1C1D1Cu, Align = TextAlignmentOptions.TopLeft, MaxFs = 23f, LineSpacing = 3.9f, Wrap = false, Text = "收费标准：\n  <s>◇ 低得可疑</s>\n  ◆ 合理且可持续\n  <s>◇ 漫天要价</s>" },
                }
            };
            d["credits_jenBanks_agency"] = new ImageOverlaySpec
            {
                RefW = 750f, RefH = 1051f,
                Patches = new PatchDef[]
                {
                    new PatchDef { X0 = 0.1400f, Y0 = 0.0840f, X1 = 0.8360f, Y1 = 0.2040f, RotDeg = 0.00f, HasBg = true, Tl = 0x101110u, Tr = 0x131413u, Bl = 0x0E0F0Eu, Br = 0x121312u, Feather = 12f, Noise = 14, PadX = 0.0140f, PadY = 0.0080f, Role = FontRole.HeavyDisplay, FgRgb = 0xD8DAD5u, Align = TextAlignmentOptions.Midline, MaxFs = 50f, LineSpacing = 2.6f, Wrap = false, Text = "班克斯与凯伦\n调查事务所" },
                    new PatchDef { X0 = 0.1540f, Y0 = 0.2420f, X1 = 0.5340f, Y1 = 0.3860f, RotDeg = 0.00f, HasBg = true, Tl = 0xCBCCC8u, Tr = 0xCFD0CCu, Bl = 0xCFD0CCu, Br = 0xD1D2CEu, Feather = 5f, Noise = 4, PadX = 0.0060f, PadY = 0.0050f, Role = FontRole.TacticalSans, FgRgb = 0x181918u, Align = TextAlignmentOptions.TopLeft, MaxFs = 27f, LineSpacing = 2.6f, Wrap = false, Text = "我们寻找：\n  ◆ 失踪人口\n  ◆ 宠物\n  <s>◇ 名人</s>" },
                    new PatchDef { X0 = 0.1580f, Y0 = 0.4280f, X1 = 0.4400f, Y1 = 0.5380f, RotDeg = 0.00f, HasBg = true, Tl = 0xCFD0CCu, Tr = 0xD0D1CDu, Bl = 0xD1D2CEu, Br = 0xD1D2CEu, Feather = 5f, Noise = 4, PadX = 0.0060f, PadY = 0.0050f, Role = FontRole.TacticalSans, FgRgb = 0x1C1D1Cu, Align = TextAlignmentOptions.TopLeft, MaxFs = 22f, LineSpacing = 2.6f, Wrap = false, Text = "并将其送回：\n  ◆ 活着的\n  <s>◇ 死了的</s>\n  <s>◇ 强行押回</s>" },
                    new PatchDef { X0 = 0.1580f, Y0 = 0.5780f, X1 = 0.6900f, Y1 = 0.6900f, RotDeg = 0.00f, HasBg = true, Tl = 0xD1D2CDu, Tr = 0xD2D3CEu, Bl = 0xD3D4CFu, Br = 0xD3D4CFu, Feather = 5f, Noise = 4, PadX = 0.0060f, PadY = 0.0050f, Role = FontRole.TacticalSans, FgRgb = 0x1C1D1Cu, Align = TextAlignmentOptions.TopLeft, MaxFs = 22f, LineSpacing = 2.6f, Wrap = false, Text = "哪怕他们：\n  ◆ 常规手段无法追踪\n  ◆ 刚刚去世不久\n  <s>◇ 根本不想被找到</s>" },
                    new PatchDef { X0 = 0.1580f, Y0 = 0.7220f, X1 = 0.6150f, Y1 = 0.8320f, RotDeg = 0.00f, HasBg = true, Tl = 0xD4D5D0u, Tr = 0xD5D6D1u, Bl = 0xD6D7D3u, Br = 0xD6D7D3u, Feather = 5f, Noise = 4, PadX = 0.0060f, PadY = 0.0050f, Role = FontRole.TacticalSans, FgRgb = 0x1C1D1Cu, Align = TextAlignmentOptions.TopLeft, MaxFs = 22f, LineSpacing = 2.6f, Wrap = false, Text = "收费标准：\n  <s>◇ 低得可疑</s>\n  ◆ 合理且可持续\n  <s>◇ 漫天要价*</s>" },
                    new PatchDef { X0 = 0.1480f, Y0 = 0.8640f, X1 = 0.8480f, Y1 = 0.9180f, RotDeg = 0.00f, HasBg = true, Tl = 0xD6D7D3u, Tr = 0xD6D7D3u, Bl = 0xD6D7D3u, Br = 0xD6D7D3u, Feather = 4f, Noise = 3, PadX = 0.0060f, PadY = 0.0040f, Role = FontRole.TacticalSans, FgRgb = 0x242524u, Align = TextAlignmentOptions.MidlineLeft, MaxFs = 20f, LineSpacing = 1.3f, Wrap = true, Text = "* 若我们确实将您的亲友起死回生，调整后的费用在部分定义下可能确实算“漫天要价”。" },
                }
            };
            d["credits_banks_deathcare"] = new ImageOverlaySpec
            {
                RefW = 800f, RefH = 982f,
                Patches = new PatchDef[]
                {
                    new PatchDef { X0 = 0.5850f, Y0 = 0.0680f, X1 = 0.9350f, Y1 = 0.1380f, RotDeg = -1.25f, HasBg = true, Tl = 0xDDDEDCu, Tr = 0xDFE0DEu, Bl = 0xDDDEDDu, Br = 0xE0E1DFu, Feather = 4f, Noise = 2, PadX = 0.0100f, PadY = 0.0060f, Role = FontRole.HeavyDisplay, FgRgb = 0x252728u, Align = TextAlignmentOptions.Midline, MaxFs = 50f, LineSpacing = -2.0f, Wrap = false, Text = "账  单" },
                    new PatchDef { X0 = 0.2100f, Y0 = 0.2000f, X1 = 0.3260f, Y1 = 0.2240f, RotDeg = -1.25f, HasBg = true, Tl = 0xDCDDDBu, Tr = 0xDCDDDBu, Bl = 0xDCDDDBu, Br = 0xDCDDDBu, Feather = 1f, Noise = 0, PadX = 0.0030f, PadY = 0.0010f, Role = FontRole.BoldUI, FgRgb = 0x222425u, Align = TextAlignmentOptions.MidlineLeft, MaxFs = 16f, LineSpacing = -2.0f, Wrap = false, Text = "付款人：" },
                    new PatchDef { X0 = 0.7800f, Y0 = 0.2060f, X1 = 0.9280f, Y1 = 0.2300f, RotDeg = -1.25f, HasBg = true, Tl = 0xDFE0DFu, Tr = 0xE0E1E0u, Bl = 0xDFE0DFu, Br = 0xE0E1E0u, Feather = 2f, Noise = 0, PadX = 0.0020f, PadY = 0.0020f, Role = FontRole.TacticalSans, FgRgb = 0x222425u, Align = TextAlignmentOptions.MidlineRight, MaxFs = 17f, LineSpacing = -2.0f, Wrap = false, Text = "编号：001" },
                    new PatchDef { X0 = 0.6060f, Y0 = 0.3460f, X1 = 0.6960f, Y1 = 0.3770f, RotDeg = -1.25f, HasBg = true, Tl = 0xDCDDDBu, Tr = 0xDCDDDBu, Bl = 0xEFEFEDu, Br = 0xEFEFEDu, Feather = 2f, Noise = 0, PadX = 0.0020f, PadY = 0.0020f, Role = FontRole.TacticalSans, FgRgb = 0x222425u, Align = TextAlignmentOptions.Midline, MaxFs = 18f, LineSpacing = -2.0f, Wrap = false, Text = "数量" },
                    new PatchDef { X0 = 0.7180f, Y0 = 0.3480f, X1 = 0.8120f, Y1 = 0.3790f, RotDeg = -1.25f, HasBg = true, Tl = 0xDCDDDBu, Tr = 0xDCDDDBu, Bl = 0xEFEFEDu, Br = 0xEFEFEDu, Feather = 2f, Noise = 0, PadX = 0.0020f, PadY = 0.0020f, Role = FontRole.TacticalSans, FgRgb = 0x222425u, Align = TextAlignmentOptions.Midline, MaxFs = 18f, LineSpacing = -2.0f, Wrap = false, Text = "单价" },
                    new PatchDef { X0 = 0.8280f, Y0 = 0.3500f, X1 = 0.9040f, Y1 = 0.3810f, RotDeg = -1.25f, HasBg = true, Tl = 0xDCDDDBu, Tr = 0xDCDDDBu, Bl = 0xEFEFEDu, Br = 0xEFEFEDu, Feather = 2f, Noise = 0, PadX = 0.0020f, PadY = 0.0020f, Role = FontRole.TacticalSans, FgRgb = 0x222425u, Align = TextAlignmentOptions.Midline, MaxFs = 18f, LineSpacing = -2.0f, Wrap = false, Text = "金额" },
                    new PatchDef { X0 = 0.7100f, Y0 = 0.5300f, X1 = 0.7850f, Y1 = 0.5530f, RotDeg = -1.25f, HasBg = true, Tl = 0xF0F1EFu, Tr = 0xF0F1EFu, Bl = 0xF0F1EFu, Br = 0xF0F1EFu, Feather = 2f, Noise = 0, PadX = 0.0020f, PadY = 0.0020f, Role = FontRole.TacticalSans, FgRgb = 0x222425u, Align = TextAlignmentOptions.Midline, MaxFs = 17f, LineSpacing = -2.0f, Wrap = false, Text = "小计" },
                    new PatchDef { X0 = 0.7080f, Y0 = 0.5760f, X1 = 0.7880f, Y1 = 0.5980f, RotDeg = -1.25f, HasBg = true, Tl = 0xF0F1EFu, Tr = 0xF0F1EFu, Bl = 0xF0F1EFu, Br = 0xF0F1EFu, Feather = 2f, Noise = 0, PadX = 0.0020f, PadY = 0.0020f, Role = FontRole.TacticalSans, FgRgb = 0x222425u, Align = TextAlignmentOptions.Midline, MaxFs = 17f, LineSpacing = -2.0f, Wrap = false, Text = "税费(0%)" },
                    new PatchDef { X0 = 0.6160f, Y0 = 0.6160f, X1 = 0.7120f, Y1 = 0.6540f, RotDeg = -1.25f, HasBg = true, Tl = 0xF0F1EFu, Tr = 0xF0F1EFu, Bl = 0xF0F1EFu, Br = 0xF0F1EFu, Feather = 2f, Noise = 0, PadX = 0.0020f, PadY = 0.0040f, Role = FontRole.BoldUI, FgRgb = 0x1C1E1Fu, Align = TextAlignmentOptions.Midline, MaxFs = 24f, LineSpacing = -2.0f, Wrap = false, Text = "总计" },
                    new PatchDef { X0 = 0.1980f, Y0 = 0.7100f, X1 = 0.4200f, Y1 = 0.7520f, RotDeg = -1.25f, HasBg = true, Tl = 0xDFE0DEu, Tr = 0xDFE0DEu, Bl = 0xDEDEDCu, Br = 0xDEDEDCu, Feather = 3f, Noise = 0, PadX = 0.0030f, PadY = 0.0040f, Role = FontRole.BoldUI, FgRgb = 0x1A1C1Du, Align = TextAlignmentOptions.MidlineLeft, MaxFs = 26f, LineSpacing = -2.0f, Wrap = false, Text = "谨致谢意，" },
                    new PatchDef { X0 = 0.1980f, Y0 = 0.7600f, X1 = 0.5450f, Y1 = 0.8520f, RotDeg = -1.25f, HasBg = true, Tl = 0xDEDEDCu, Tr = 0xDEDEDCu, Bl = 0xDDDEDCu, Br = 0xDDDEDCu, Feather = 3f, Noise = 0, PadX = 0.0030f, PadY = 0.0040f, Role = FontRole.TacticalSans, FgRgb = 0x222425u, Align = TextAlignmentOptions.TopLeft, MaxFs = 17f, LineSpacing = 6.5f, Wrap = false, Text = "付款信息\n共和国银行\n+098-765-4321\nDSR 急水市瀑布街 1 号，10851" },
                    new PatchDef { X0 = 0.4950f, Y0 = 0.8800f, X1 = 0.9180f, Y1 = 0.9380f, RotDeg = -1.25f, HasBg = true, Tl = 0xDEDEDDu, Tr = 0xDEDEDDu, Bl = 0xDDDEDCu, Br = 0xDDDEDCu, Feather = 3f, Noise = 0, PadX = 0.0030f, PadY = 0.0040f, Role = FontRole.TacticalSans, FgRgb = 0x1A1C1Du, Align = TextAlignmentOptions.TopRight, MaxFs = 19f, LineSpacing = 5.2f, Wrap = false, Text = "德萨·班克斯，医学博士·死灵师·骷髅（已故）\nDSR 急水市新月路 74 号，10851" },
                    new PatchDef { X0 = 0.0420f, Y0 = 0.3400f, X1 = 0.5760f, Y1 = 0.4220f, RotDeg = 5.47f, HasBg = true, Tl = 0x3D3E3Du, Tr = 0x414241u, Bl = 0x383938u, Br = 0x3B3C3Bu, Feather = 3f, Noise = 4, PadX = 0.0150f, PadY = 0.0080f, Role = FontRole.HeavyDisplay, FgRgb = 0xDFC078u, Align = TextAlignmentOptions.Midline, MaxFs = 52f, LineSpacing = -2.0f, Wrap = false, Text = "尊  享  金  卡" },
                    new PatchDef { X0 = 0.4000f, Y0 = 0.4330f, X1 = 0.5820f, Y1 = 0.4870f, RotDeg = 5.47f, HasBg = true, Tl = 0x3B3A39u, Tr = 0x3C3B3Au, Bl = 0x373635u, Br = 0x383736u, Feather = 2f, Noise = 3, PadX = 0.0040f, PadY = 0.0030f, Role = FontRole.BoldUI, FgRgb = 0xD8B972u, Align = TextAlignmentOptions.MidlineRight, MaxFs = 20f, LineSpacing = 5.2f, Wrap = false, Text = "死后医保\n保单编号" },
                }
            };
            d["credits_jen_search"] = new ImageOverlaySpec
            {
                RefW = 1305f, RefH = 955f,
                Annuli = new AnnulusDef[]
                {
                    new AnnulusDef { Cx = 0.17130f, Cy = 0.53510f, Rx = 0.10536f, Ry = 0.14398f, RIn = 0.585f, ROut = 0.955f, Feather = 3f, ColorRgb = 0x958370u, Clips = null },
                    new AnnulusDef { Cx = 0.44860f, Cy = 0.33980f, Rx = 0.10536f, Ry = 0.14398f, RIn = 0.585f, ROut = 0.955f, Feather = 2f, ColorRgb = 0x958370u, Clips = new ClipLine[] { new ClipLine(1.0000f, -0.1035f, 0.4030f, 0.0000f, 0.3240f), new ClipLine(1.0000f, -0.1035f, 0.3760f, 0.3240f, 1.0000f) } },
                    new AnnulusDef { Cx = 0.74980f, Cy = 0.38380f, Rx = 0.10651f, Ry = 0.14555f, RIn = 0.585f, ROut = 0.955f, Feather = 2f, ColorRgb = 0x958370u, Clips = new ClipLine[] { new ClipLine(1.0000f, 0.0000f, 0.6880f, 0.0000f, 1.0000f) } },
                },
                Patches = new PatchDef[]
                {
                    new PatchDef { X0 = 0.0280f, Y0 = 0.2600f, X1 = 0.2240f, Y1 = 0.4040f, RotDeg = 7.58f, HasBg = true, Tl = 0x968470u, Tr = 0x968470u, Bl = 0x968470u, Br = 0x968470u, Feather = 2f, Noise = 0, PadX = 0.0040f, PadY = 0.0020f, Role = FontRole.Typewriter, FgRgb = 0x1D1B18u, Align = TextAlignmentOptions.TopLeft, MaxFs = 25f, LineSpacing = 9.1f, Wrap = false, Text = "卡佳·莫洛\n一等兵\n第 14 轻步兵团" },
                    new PatchDef { X0 = 0.3580f, Y0 = 0.2420f, X1 = 0.4640f, Y1 = 0.2780f, RotDeg = -82.42f, HasBg = true, Tl = 0xA28E78u, Tr = 0xA28E78u, Bl = 0xA28E78u, Br = 0xA28E78u, Feather = 2f, Noise = 0, PadX = 0.0020f, PadY = 0.0020f, Role = FontRole.Typewriter, FgRgb = 0x1D1B18u, Align = TextAlignmentOptions.Midline, MaxFs = 18f, LineSpacing = -2.0f, Wrap = false, Text = "莫洛·K" },
                    new PatchDef { X0 = 0.1200f, Y0 = 0.4050f, X1 = 0.2220f, Y1 = 0.4480f, RotDeg = 7.58f, HasBg = false, Tl = 0x000000u, Tr = 0x000000u, Bl = 0x000000u, Br = 0x000000u, Feather = 0f, Noise = 0, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.BoldUI, FgRgb = 0x7DF000u, Align = TextAlignmentOptions.Midline, MaxFs = 24f, LineSpacing = -2.0f, Wrap = false, Text = "已寻获" },
                    new PatchDef { X0 = 0.1200f, Y0 = 0.6220f, X1 = 0.2220f, Y1 = 0.6650f, RotDeg = 7.58f, HasBg = false, Tl = 0x000000u, Tr = 0x000000u, Bl = 0x000000u, Br = 0x000000u, Feather = 0f, Noise = 0, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.BoldUI, FgRgb = 0x7DF000u, Align = TextAlignmentOptions.Midline, MaxFs = 24f, LineSpacing = -2.0f, Wrap = false, Text = "已寻获" },
                    new PatchDef { X0 = 0.2150f, Y0 = 0.5140f, X1 = 0.2950f, Y1 = 0.5560f, RotDeg = -82.42f, HasBg = false, Tl = 0x000000u, Tr = 0x000000u, Bl = 0x000000u, Br = 0x000000u, Feather = 0f, Noise = 0, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.BoldUI, FgRgb = 0x7DF000u, Align = TextAlignmentOptions.Midline, MaxFs = 24f, LineSpacing = -2.0f, Wrap = false, Text = "已寻获" },
                    new PatchDef { X0 = 0.0480f, Y0 = 0.5140f, X1 = 0.1280f, Y1 = 0.5560f, RotDeg = 97.58f, HasBg = false, Tl = 0x000000u, Tr = 0x000000u, Bl = 0x000000u, Br = 0x000000u, Feather = 0f, Noise = 0, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.BoldUI, FgRgb = 0x7DF000u, Align = TextAlignmentOptions.Midline, MaxFs = 24f, LineSpacing = -2.0f, Wrap = false, Text = "已寻获" },
                    new PatchDef { X0 = 0.3120f, Y0 = 0.1450f, X1 = 0.4850f, Y1 = 0.1880f, RotDeg = 0.00f, HasBg = true, Tl = 0x978571u, Tr = 0x978571u, Bl = 0x978571u, Br = 0x978571u, Feather = 3f, Noise = 0, PadX = 0.0040f, PadY = 0.0020f, Role = FontRole.Typewriter, FgRgb = 0x1D1B18u, Align = TextAlignmentOptions.MidlineLeft, MaxFs = 29f, LineSpacing = -2.0f, Wrap = false, Text = "达维·希尔" },
                    new PatchDef { X0 = 0.6580f, Y0 = 0.1650f, X1 = 0.7440f, Y1 = 0.1980f, RotDeg = -90.00f, HasBg = true, Tl = 0xA38F7Au, Tr = 0xA38F7Au, Bl = 0xA38F7Au, Br = 0xA38F7Au, Feather = 2f, Noise = 0, PadX = 0.0020f, PadY = 0.0020f, Role = FontRole.Typewriter, FgRgb = 0x1D1B18u, Align = TextAlignmentOptions.Midline, MaxFs = 18f, LineSpacing = -2.0f, Wrap = false, Text = "希尔·D" },
                    new PatchDef { X0 = 0.4300f, Y0 = 0.2080f, X1 = 0.5120f, Y1 = 0.2480f, RotDeg = 0.00f, HasBg = false, Tl = 0x000000u, Tr = 0x000000u, Bl = 0x000000u, Br = 0x000000u, Feather = 0f, Noise = 0, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.BoldUI, FgRgb = 0x7DF000u, Align = TextAlignmentOptions.Midline, MaxFs = 23f, LineSpacing = -2.0f, Wrap = false, Text = "已寻获" },
                    new PatchDef { X0 = 0.4920f, Y0 = 0.3180f, X1 = 0.5720f, Y1 = 0.3600f, RotDeg = -90.00f, HasBg = false, Tl = 0x000000u, Tr = 0x000000u, Bl = 0x000000u, Br = 0x000000u, Feather = 0f, Noise = 0, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.BoldUI, FgRgb = 0x7DF000u, Align = TextAlignmentOptions.Midline, MaxFs = 23f, LineSpacing = -2.0f, Wrap = false, Text = "已寻获" },
                    new PatchDef { X0 = 0.5880f, Y0 = 0.0480f, X1 = 0.7680f, Y1 = 0.1060f, RotDeg = -11.36f, HasBg = true, Tl = 0x978571u, Tr = 0x978571u, Bl = 0x978571u, Br = 0x978571u, Feather = 3f, Noise = 0, PadX = 0.0040f, PadY = 0.0020f, Role = FontRole.Typewriter, FgRgb = 0x1D1B18u, Align = TextAlignmentOptions.MidlineLeft, MaxFs = 28f, LineSpacing = -2.0f, Wrap = false, Text = "保罗·米桑" },
                    new PatchDef { X0 = 0.9220f, Y0 = 0.1550f, X1 = 1.0120f, Y1 = 0.1900f, RotDeg = -101.36f, HasBg = true, Tl = 0x988671u, Tr = 0x988671u, Bl = 0x988671u, Br = 0x988671u, Feather = 2f, Noise = 0, PadX = 0.0020f, PadY = 0.0020f, Role = FontRole.Typewriter, FgRgb = 0x1D1B18u, Align = TextAlignmentOptions.Midline, MaxFs = 18f, LineSpacing = -2.0f, Wrap = false, Text = "米桑·P" },
                    new PatchDef { X0 = 0.6960f, Y0 = 0.2520f, X1 = 0.7860f, Y1 = 0.2920f, RotDeg = -11.36f, HasBg = false, Tl = 0x000000u, Tr = 0x000000u, Bl = 0x000000u, Br = 0x000000u, Feather = 0f, Noise = 0, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.BoldUI, FgRgb = 0xF52A00u, Align = TextAlignmentOptions.Midline, MaxFs = 25f, LineSpacing = -2.0f, Wrap = false, Text = "已 故" },
                    new PatchDef { X0 = 0.7900f, Y0 = 0.3650f, X1 = 0.8700f, Y1 = 0.4080f, RotDeg = -101.36f, HasBg = false, Tl = 0x000000u, Tr = 0x000000u, Bl = 0x000000u, Br = 0x000000u, Feather = 0f, Noise = 0, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.BoldUI, FgRgb = 0xF52A00u, Align = TextAlignmentOptions.Midline, MaxFs = 25f, LineSpacing = -2.0f, Wrap = false, Text = "已 故" },
                    new PatchDef { X0 = 0.7150f, Y0 = 0.4700f, X1 = 0.8050f, Y1 = 0.5100f, RotDeg = -11.36f, HasBg = false, Tl = 0x000000u, Tr = 0x000000u, Bl = 0x000000u, Br = 0x000000u, Feather = 0f, Noise = 0, PadX = 0.0000f, PadY = 0.0000f, Role = FontRole.BoldUI, FgRgb = 0xF52A00u, Align = TextAlignmentOptions.Midline, MaxFs = 25f, LineSpacing = -2.0f, Wrap = false, Text = "已 故" },
                }
            };
            return d;
        }
    }
}
