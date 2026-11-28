using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;
using Wizards.UI;

namespace TBWSimplifiedChinese
{
    public enum FontRole
    {
        TacticalSans,
        BoldUI,
        HeavyDisplay,
        Typewriter
    }

    [HarmonyPatch]
    public static class FontPatch
    {
        private static ManualLogSource _log;
        private static bool _initialized;

        private static Font _legacyUiChineseFont;
        private static readonly Dictionary<Font, string> _sentinelPaths = new Dictionary<Font, string>();
        private static readonly Dictionary<FontRole, Font> _roleSourceFonts = new Dictionary<FontRole, Font>();
        private static readonly Dictionary<FontRole, TMP_FontAsset> _roleBaseTmpFonts = new Dictionary<FontRole, TMP_FontAsset>();
        private static readonly Dictionary<FontRole, string> _roleLoadedPaths = new Dictionary<FontRole, string>();
        private static readonly Dictionary<string, TMP_FontAsset> _styledVariants = new Dictionary<string, TMP_FontAsset>(StringComparer.Ordinal);
        private static readonly HashSet<int> _patchedFontIds = new HashSet<int>();

        private const string TestCharset = "简体中文测试战术破门巫师队设置继续新游戏紧握之拳圣堂，。“”！？：；——";

        private static readonly FieldInfo AssignerTextMeshField =
            typeof(TextMeshFontAssigner).GetField("textMesh", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        public static TMP_FontAsset ChineseTmpFont
        {
            get
            {
                TMP_FontAsset sans;
                if (_roleBaseTmpFonts.TryGetValue(FontRole.TacticalSans, out sans)) return sans;
                foreach (TMP_FontAsset v in _roleBaseTmpFonts.Values) return v;
                return null;
            }
        }

        public static Font LegacyChineseFont
        {
            get { return _legacyUiChineseFont; }
        }

        public static void Initialize(Harmony harmony, ManualLogSource log)
        {
            _log = log;
            if (_initialized) return;
            _initialized = true;

            PatchFontEngineIfNeeded(harmony);
            CreateChineseFonts();
            EnsureChineseFallbackFonts();
        }

        public static FontRole GetRoleForHostFont(TMP_FontAsset hostFont)
        {
            if (hostFont == null || string.IsNullOrEmpty(hostFont.name)) return FontRole.TacticalSans;
            string n = hostFont.name.ToLowerInvariant();
            if (n.Contains("archivo-black") || n.Contains("archivoblack")) return FontRole.HeavyDisplay;
            if (n.Contains("theboldfont") || n.Contains("the bold font")) return FontRole.BoldUI;
            if (n.Contains("atwriter") || n.Contains("sitka")) return FontRole.Typewriter;
            return FontRole.TacticalSans;
        }

        private static float GetDefaultScaleForRole(FontRole role)
        {
            switch (role)
            {
                case FontRole.HeavyDisplay: return 1.00f;
                case FontRole.BoldUI: return 1.00f;
                case FontRole.Typewriter: return 1.04f;
                default: return 1.00f;
            }
        }

        private static string[] GetBundledCandidates(FontRole role)
        {
            switch (role)
            {
                case FontRole.BoldUI:
                    return new string[] { "tbw_ui_bold.otf", "tbw_ui_bold.ttf" };
                case FontRole.HeavyDisplay:
                    return new string[] { "tbw_display_heavy.otf", "tbw_display_heavy.ttf" };
                case FontRole.Typewriter:
                    return new string[] { "tbw_typewriter.ttf", "tbw_typewriter.otf" };
                default:
                    return new string[] { "tbw_tactical_sans.ttf", "tbw_tactical_sans.otf" };
            }
        }

        private static string[] GetOsFileCandidates(FontRole role)
        {
            switch (role)
            {
                case FontRole.BoldUI:
                case FontRole.HeavyDisplay:
                    return new string[] { "notosanssc-vf.ttf", "dengb.ttf", "msyhbd.ttc", "simhei.ttf", "deng.ttf" };
                case FontRole.Typewriter:
                    return new string[] { "notoserifsc-vf.ttf", "simsun.ttc", "deng.ttf", "msyh.ttc" };
                default:
                    return new string[] { "notosanssc-vf.ttf", "deng.ttf", "msyh.ttc", "simhei.ttf", "simsun.ttc" };
            }
        }

        private static string[] GetOsFontNames(FontRole role)
        {
            switch (role)
            {
                case FontRole.BoldUI:
                case FontRole.HeavyDisplay:
                    return new string[] { "Noto Sans SC", "DengXian", "Microsoft YaHei", "SimHei" };
                case FontRole.Typewriter:
                    return new string[] { "Noto Serif SC", "SimSun", "DengXian", "Microsoft YaHei" };
                default:
                    return new string[] { "DengXian", "Microsoft YaHei", "SimHei", "Noto Sans SC" };
            }
        }

        private static string FindFirstExistingFontFile(FontRole role)
        {
            string fontsDir = string.IsNullOrEmpty(Plugin.PluginDir) ? null : Path.Combine(Plugin.PluginDir, "fonts");
            if (!string.IsNullOrEmpty(fontsDir) && Directory.Exists(fontsDir))
            {
                string[] bundled = GetBundledCandidates(role);
                for (int i = 0; i < bundled.Length; i++)
                {
                    string p = Path.Combine(fontsDir, bundled[i]);
                    if (File.Exists(p)) return p;
                }
            }

            string[] osTargets = GetOsFileCandidates(role);
            try
            {
                string[] osPaths = Font.GetPathsToOSFonts();
                if (osPaths != null)
                {
                    for (int t = 0; t < osTargets.Length; t++)
                    {
                        string target = osTargets[t];
                        for (int i = 0; i < osPaths.Length; i++)
                        {
                            string p = osPaths[i];
                            if (string.IsNullOrEmpty(p)) continue;
                            if (Path.GetFileName(p).ToLowerInvariant() == target && File.Exists(p))
                            {
                                return p;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (_log != null) _log.LogWarning("Font.GetPathsToOSFonts failed: " + ex.Message);
            }

            string winFonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
            for (int t = 0; t < osTargets.Length; t++)
            {
                string cand = Path.Combine(winFonts, osTargets[t]);
                if (File.Exists(cand)) return cand;
            }
            return null;
        }

        private static void PatchFontEngineIfNeeded(Harmony harmony)
        {
            try
            {
                Type feType = typeof(FontEngine);
                MethodInfo m1 = feType.GetMethod("LoadFontFace", new Type[] { typeof(Font) });
                MethodInfo m2 = feType.GetMethod("LoadFontFace", new Type[] { typeof(Font), typeof(int) });
                MethodInfo m3 = feType.GetMethod("LoadFontFace", new Type[] { typeof(Font), typeof(int), typeof(int) });

                if (m1 != null)
                    harmony.Patch(m1, new HarmonyMethod(typeof(FontPatch).GetMethod("PrefixLoadFontFace1", BindingFlags.Static | BindingFlags.NonPublic)));
                if (m2 != null)
                    harmony.Patch(m2, new HarmonyMethod(typeof(FontPatch).GetMethod("PrefixLoadFontFace2", BindingFlags.Static | BindingFlags.NonPublic)));
                if (m3 != null)
                    harmony.Patch(m3, new HarmonyMethod(typeof(FontPatch).GetMethod("PrefixLoadFontFace3", BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception ex)
            {
                if (_log != null) _log.LogWarning("FontEngine patch warning: " + ex.Message);
            }
        }

        private static bool PrefixLoadFontFace1(Font font, ref FontEngineError __result)
        {
            string path;
            if (font != null && _sentinelPaths.TryGetValue(font, out path) && !string.IsNullOrEmpty(path))
            {
                __result = FontEngine.LoadFontFace(path);
                return false;
            }
            return true;
        }

        private static bool PrefixLoadFontFace2(Font font, int pointSize, ref FontEngineError __result)
        {
            string path;
            if (font != null && _sentinelPaths.TryGetValue(font, out path) && !string.IsNullOrEmpty(path))
            {
                __result = FontEngine.LoadFontFace(path, pointSize);
                return false;
            }
            return true;
        }

        private static bool PrefixLoadFontFace3(Font font, int pointSize, int faceIndex, ref FontEngineError __result)
        {
            string path;
            if (font != null && _sentinelPaths.TryGetValue(font, out path) && !string.IsNullOrEmpty(path))
            {
                __result = FontEngine.LoadFontFace(path, pointSize, faceIndex);
                return false;
            }
            return true;
        }

        private static void CreateChineseFonts()
        {
            // Legacy UnityEngine.UI.Text fallback font
            try
            {
                _legacyUiChineseFont = Font.CreateDynamicFontFromOSFont(
                    new string[] { "Microsoft YaHei", "DengXian", "SimHei", "SimSun" },
                    18
                );
                if (_legacyUiChineseFont != null)
                {
                    _legacyUiChineseFont.hideFlags = HideFlags.HideAndDontSave;
                }
            }
            catch (Exception ex)
            {
                if (_log != null) _log.LogWarning("Legacy OS font creation failed: " + ex.Message);
            }

            FontRole[] roles = new FontRole[]
            {
                FontRole.TacticalSans,
                FontRole.BoldUI,
                FontRole.HeavyDisplay,
                FontRole.Typewriter
            };

            for (int i = 0; i < roles.Length; i++)
            {
                LoadRoleFont(roles[i]);
            }

            if (_roleBaseTmpFonts.Count == 0 && _log != null)
            {
                _log.LogError("All dynamic Chinese TMP_FontAsset role creations failed!");
            }
        }

        private static void LoadRoleFont(FontRole role)
        {
            string primaryPath = FindFirstExistingFontFile(role);
            List<string> candidates = new List<string>();
            if (!string.IsNullOrEmpty(primaryPath)) candidates.Add(primaryPath);

            // Add OS TTF fallback candidates in case a bundled .otf fails FreeType in Unity 2019.4
            string winFonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
            string[] osTargets = GetOsFileCandidates(role);
            for (int i = 0; i < osTargets.Length; i++)
            {
                string cand = Path.Combine(winFonts, osTargets[i]);
                if (File.Exists(cand) && !candidates.Contains(cand))
                {
                    candidates.Add(cand);
                }
            }

            float scale = GetDefaultScaleForRole(role);

            for (int i = 0; i < candidates.Count; i++)
            {
                string path = candidates[i];
                if (TryCreateFromPath(role, path, scale))
                {
                    return;
                }
            }

            // Final OS dynamic font fallback
            try
            {
                Font fOs = Font.CreateDynamicFontFromOSFont(GetOsFontNames(role), 54);
                if (fOs != null)
                {
                    fOs.hideFlags = HideFlags.HideAndDontSave;
                    TMP_FontAsset candAsset = TryBuildDynamicTmpFont(fOs, "TBW_" + role + "_OS", scale);
                    if (TestChineseFontAsset(candAsset, role + " OS dynamic"))
                    {
                        _roleSourceFonts[role] = fOs;
                        _roleBaseTmpFonts[role] = candAsset;
                        _roleLoadedPaths[role] = "<OS:" + fOs.name + ">";
                    }
                    else if (candAsset != null)
                    {
                        UnityEngine.Object.Destroy(candAsset);
                    }
                }
            }
            catch (Exception ex)
            {
                if (_log != null) _log.LogWarning(role + " OS fallback failed: " + ex.Message);
            }
        }

        private static bool TryCreateFromPath(FontRole role, string path, float scale)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;

            // Tier 1: Direct UnityEngine.Font(path)
            try
            {
                Font f1 = new Font(path);
                if (f1 != null)
                {
                    f1.hideFlags = HideFlags.HideAndDontSave;
                    _sentinelPaths[f1] = path;
                    TMP_FontAsset cand1 = TryBuildDynamicTmpFont(f1, "TBW_" + role + "_T1", scale);
                    if (TestChineseFontAsset(cand1, role + " Tier1 (" + Path.GetFileName(path) + ")"))
                    {
                        _roleSourceFonts[role] = f1;
                        _roleBaseTmpFonts[role] = cand1;
                        _roleLoadedPaths[role] = path;
                        return true;
                    }
                    _sentinelPaths.Remove(f1);
                    if (cand1 != null) UnityEngine.Object.Destroy(cand1);
                    UnityEngine.Object.Destroy(f1);
                }
            }
            catch (Exception ex)
            {
                if (_log != null) _log.LogWarning(role + " Tier1 (" + Path.GetFileName(path) + ") threw: " + ex.Message);
            }

            // Tier 2: Sentinel OS Font redirected via Harmony FontEngine.LoadFontFace(path, pointSize)
            try
            {
                Font f2 = Font.CreateDynamicFontFromOSFont(GetOsFontNames(role), 54);
                if (f2 != null)
                {
                    f2.hideFlags = HideFlags.HideAndDontSave;
                    _sentinelPaths[f2] = path;
                    TMP_FontAsset cand2 = TryBuildDynamicTmpFont(f2, "TBW_" + role + "_T2", scale);
                    if (TestChineseFontAsset(cand2, role + " Tier2 (" + Path.GetFileName(path) + ")"))
                    {
                        _roleSourceFonts[role] = f2;
                        _roleBaseTmpFonts[role] = cand2;
                        _roleLoadedPaths[role] = path;
                        return true;
                    }
                    _sentinelPaths.Remove(f2);
                    if (cand2 != null) UnityEngine.Object.Destroy(cand2);
                    UnityEngine.Object.Destroy(f2);
                }
            }
            catch (Exception ex)
            {
                if (_log != null) _log.LogWarning(role + " Tier2 (" + Path.GetFileName(path) + ") threw: " + ex.Message);
            }

            return false;
        }

        private static TMP_FontAsset TryBuildDynamicTmpFont(Font sourceFont, string name, float scaleMultiplier)
        {
            if (sourceFont == null) return null;
            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
                sourceFont,
                54,
                6,
                GlyphRenderMode.SDFAA,
                1024,
                1024,
                AtlasPopulationMode.Dynamic,
                true
            );
            if (fontAsset == null) return null;

            fontAsset.name = name;
            ApplyHideFlags(fontAsset);
            if (Mathf.Abs(scaleMultiplier - 1.0f) > 0.001f)
            {
                ApplyFaceInfoScale(fontAsset, scaleMultiplier);
            }
            return fontAsset;
        }

        private static void ApplyFaceInfoScale(TMP_FontAsset fontAsset, float scaleMult)
        {
            if (fontAsset == null) return;
            FaceInfo fi = fontAsset.faceInfo;
            if (fi.scale <= 0f) fi.scale = 1.0f;
            fi.scale *= scaleMult;
            fontAsset.faceInfo = fi;
        }

        private static void ApplyHideFlags(TMP_FontAsset fontAsset)
        {
            if (fontAsset == null) return;
            fontAsset.hideFlags = HideFlags.HideAndDontSave;
            if (fontAsset.material != null)
            {
                fontAsset.material.hideFlags = HideFlags.HideAndDontSave;
            }
            if (fontAsset.atlasTextures != null)
            {
                for (int i = 0; i < fontAsset.atlasTextures.Length; i++)
                {
                    if (fontAsset.atlasTextures[i] != null)
                    {
                        fontAsset.atlasTextures[i].hideFlags = HideFlags.HideAndDontSave;
                    }
                }
            }
        }

        private static bool TestChineseFontAsset(TMP_FontAsset fontAsset, string label)
        {
            if (fontAsset == null)
            {
                if (_log != null) _log.LogWarning(label + ": TMP_FontAsset was null.");
                return false;
            }
            string missing;
            bool ok = fontAsset.TryAddCharacters(TestCharset, out missing, false);
            int missingLen = string.IsNullOrEmpty(missing) ? 0 : missing.Length;
            if (_log != null)
            {
                _log.LogInfo(string.Format("{0}: TryAddCharacters ok={1}, missing={2} ({3})",
                    label, ok, missingLen, missingLen > 0 ? missing : "none"));
            }
            return ok && missingLen == 0;
        }

        public static void EnsureChineseFallbackFonts()
        {
            TMP_FontAsset primarySans = ChineseTmpFont;
            if (primarySans == null) return;

            try
            {
                if (TMP_Settings.fallbackFontAssets != null)
                {
                    if (!TMP_Settings.fallbackFontAssets.Contains(primarySans))
                    {
                        TMP_Settings.fallbackFontAssets.Add(primarySans);
                    }
                }
                else if (TMP_Settings.instance != null)
                {
                    FieldInfo fi = typeof(TMP_Settings).GetField("m_fallbackFontAssets", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (fi != null)
                    {
                        List<TMP_FontAsset> list = new List<TMP_FontAsset>();
                        list.Add(primarySans);
                        fi.SetValue(TMP_Settings.instance, list);
                    }
                }

                if (TMP_Settings.defaultFontAsset != null)
                {
                    AttachFallbackToFont(TMP_Settings.defaultFontAsset);
                }

                TMP_FontAsset[] loadedFonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
                if (loadedFonts != null)
                {
                    for (int i = 0; i < loadedFonts.Length; i++)
                    {
                        AttachFallbackToFont(loadedFonts[i]);
                    }
                }
            }
            catch (Exception ex)
            {
                if (_log != null) _log.LogWarning("EnsureChineseFallbackFonts error: " + ex.Message);
            }
        }

        private static bool IsOurGeneratedFont(TMP_FontAsset fontAsset)
        {
            if (fontAsset == null) return true;
            foreach (TMP_FontAsset v in _roleBaseTmpFonts.Values)
            {
                if (v == fontAsset) return true;
            }
            foreach (TMP_FontAsset v in _styledVariants.Values)
            {
                if (v == fontAsset) return true;
            }
            return false;
        }

        private static string BuildMaterialStyleKey(Material mat)
        {
            if (mat == null) return "";
            bool underlay = mat.IsKeywordEnabled("UNDERLAY_ON");
            bool outline = mat.IsKeywordEnabled("OUTLINE_ON") ||
                           (mat.HasProperty("_OutlineWidth") && mat.GetFloat("_OutlineWidth") > 0.001f);
            bool glow = mat.IsKeywordEnabled("GLOW_ON");
            if (!underlay && !outline && !glow) return "";

            StringBuilder sb = new StringBuilder();
            if (underlay)
            {
                Color uc = mat.HasProperty("_UnderlayColor") ? mat.GetColor("_UnderlayColor") : Color.black;
                float ox = mat.HasProperty("_UnderlayOffsetX") ? mat.GetFloat("_UnderlayOffsetX") : 0f;
                float oy = mat.HasProperty("_UnderlayOffsetY") ? mat.GetFloat("_UnderlayOffsetY") : 0f;
                float dil = mat.HasProperty("_UnderlayDilate") ? mat.GetFloat("_UnderlayDilate") : 0f;
                float soft = mat.HasProperty("_UnderlaySoftness") ? mat.GetFloat("_UnderlaySoftness") : 0f;
                sb.AppendFormat("U:{0:F2},{1:F2},{2:F2},{3:F2},{4:F2},{5:F2},{6:F2},{7:F2}|",
                    uc.r, uc.g, uc.b, uc.a, ox, oy, dil, soft);
            }
            if (outline)
            {
                Color oc = mat.HasProperty("_OutlineColor") ? mat.GetColor("_OutlineColor") : Color.black;
                float ow = mat.HasProperty("_OutlineWidth") ? mat.GetFloat("_OutlineWidth") : 0f;
                sb.AppendFormat("O:{0:F2},{1:F2},{2:F2},{3:F2},{4:F2}|", oc.r, oc.g, oc.b, oc.a, ow);
            }
            if (glow)
            {
                Color gc = mat.HasProperty("_GlowColor") ? mat.GetColor("_GlowColor") : Color.white;
                float gp = mat.HasProperty("_GlowPower") ? mat.GetFloat("_GlowPower") : 0f;
                sb.AppendFormat("G:{0:F2},{1:F2},{2:F2},{3:F2},{4:F2}|", gc.r, gc.g, gc.b, gc.a, gp);
            }
            return sb.ToString();
        }

        private static void CopyEffectProperties(Material src, Material dst)
        {
            if (src == null || dst == null) return;

            if (src.IsKeywordEnabled("UNDERLAY_ON"))
            {
                dst.EnableKeyword("UNDERLAY_ON");
                CopyColor(src, dst, "_UnderlayColor");
                CopyFloat(src, dst, "_UnderlayOffsetX");
                CopyFloat(src, dst, "_UnderlayOffsetY");
                CopyFloat(src, dst, "_UnderlayDilate");
                CopyFloat(src, dst, "_UnderlaySoftness");
            }
            if (src.IsKeywordEnabled("OUTLINE_ON") ||
                (src.HasProperty("_OutlineWidth") && src.GetFloat("_OutlineWidth") > 0.001f))
            {
                dst.EnableKeyword("OUTLINE_ON");
                CopyColor(src, dst, "_OutlineColor");
                CopyFloat(src, dst, "_OutlineWidth");
            }
            if (src.IsKeywordEnabled("GLOW_ON"))
            {
                dst.EnableKeyword("GLOW_ON");
                CopyColor(src, dst, "_GlowColor");
                CopyFloat(src, dst, "_GlowOffset");
                CopyFloat(src, dst, "_GlowInner");
                CopyFloat(src, dst, "_GlowOuter");
                CopyFloat(src, dst, "_GlowPower");
            }
        }

        private static void CopyColor(Material src, Material dst, string prop)
        {
            if (src.HasProperty(prop) && dst.HasProperty(prop)) dst.SetColor(prop, src.GetColor(prop));
        }

        private static void CopyFloat(Material src, Material dst, string prop)
        {
            if (src.HasProperty(prop) && dst.HasProperty(prop)) dst.SetFloat(prop, src.GetFloat(prop));
        }

        private static TMP_FontAsset GetFallbackForRoleAndHost(FontRole role, Material hostMaterial)
        {
            TMP_FontAsset baseAsset;
            if (!_roleBaseTmpFonts.TryGetValue(role, out baseAsset) || baseAsset == null)
            {
                return null;
            }

            string styleKey = BuildMaterialStyleKey(hostMaterial);
            if (string.IsNullOrEmpty(styleKey))
            {
                return baseAsset;
            }

            string cacheKey = role.ToString() + "|" + styleKey;
            TMP_FontAsset variant;
            if (_styledVariants.TryGetValue(cacheKey, out variant) && variant != null)
            {
                return variant;
            }

            Font sourceFont;
            if (!_roleSourceFonts.TryGetValue(role, out sourceFont) || sourceFont == null)
            {
                return baseAsset;
            }

            variant = TryBuildDynamicTmpFont(
                sourceFont,
                "TBW_" + role + "_Styled_" + _styledVariants.Count,
                GetDefaultScaleForRole(role)
            );
            if (variant == null) return baseAsset;

            if (variant.material != null)
            {
                CopyEffectProperties(hostMaterial, variant.material);
                variant.material.hideFlags = HideFlags.HideAndDontSave;
            }
            ApplyHideFlags(variant);
            _styledVariants[cacheKey] = variant;

            if (_log != null)
            {
                _log.LogInfo("Created styled Chinese fallback variant: " + variant.name + " for " + styleKey);
            }
            return variant;
        }

        private static FontRole[] GetRoleChainForHost(FontRole primary)
        {
            switch (primary)
            {
                case FontRole.HeavyDisplay:
                    return new FontRole[] { FontRole.HeavyDisplay, FontRole.BoldUI, FontRole.TacticalSans };
                case FontRole.BoldUI:
                    return new FontRole[] { FontRole.BoldUI, FontRole.TacticalSans };
                case FontRole.Typewriter:
                    return new FontRole[] { FontRole.Typewriter, FontRole.TacticalSans };
                default:
                    return new FontRole[] { FontRole.TacticalSans };
            }
        }

        public static void AttachFallbackToFont(TMP_FontAsset fontAsset)
        {
            if (IsOurGeneratedFont(fontAsset)) return;
            int id = fontAsset.GetInstanceID();

            FontRole primaryRole = GetRoleForHostFont(fontAsset);
            FontRole[] chain = GetRoleChainForHost(primaryRole);

            List<TMP_FontAsset> desired = new List<TMP_FontAsset>();
            for (int i = 0; i < chain.Length; i++)
            {
                TMP_FontAsset fb = GetFallbackForRoleAndHost(chain[i], fontAsset.material);
                if (fb != null && !desired.Contains(fb))
                {
                    desired.Add(fb);
                }
            }
            if (desired.Count == 0) return;

            if (fontAsset.fallbackFontAssetTable == null)
            {
                fontAsset.fallbackFontAssetTable = new List<TMP_FontAsset>();
            }

            bool allPresent = _patchedFontIds.Contains(id);
            if (allPresent)
            {
                for (int i = 0; i < desired.Count; i++)
                {
                    if (!fontAsset.fallbackFontAssetTable.Contains(desired[i]))
                    {
                        allPresent = false;
                        break;
                    }
                }
            }
            if (allPresent) return;

            // Remove stale/lower-priority generated entries from this font's fallback table, then insert desired chain cleanly
            for (int i = fontAsset.fallbackFontAssetTable.Count - 1; i >= 0; i--)
            {
                if (IsOurGeneratedFont(fontAsset.fallbackFontAssetTable[i]))
                {
                    fontAsset.fallbackFontAssetTable.RemoveAt(i);
                }
            }
            for (int i = 0; i < desired.Count; i++)
            {
                fontAsset.fallbackFontAssetTable.Add(desired[i]);
            }

            if (!_patchedFontIds.Contains(id))
            {
                _patchedFontIds.Add(id);
                if (_log != null)
                {
                    _log.LogInfo(string.Format("Attached fallback [{0}] -> {1} (styled={2})",
                        fontAsset.name, primaryRole, !string.IsNullOrEmpty(BuildMaterialStyleKey(fontAsset.material))));
                }
            }
        }

        [HarmonyPatch(typeof(FontManager), "Awake")]
        [HarmonyPostfix]
        private static void PostfixFontManagerAwake()
        {
            EnsureChineseFallbackFonts();
        }

        [HarmonyPatch(typeof(TextMeshFontAssigner), "AssignFont")]
        [HarmonyPostfix]
        private static void PostfixAssignFont(TextMeshFontAssigner __instance)
        {
            if (__instance == null) return;
            try
            {
                if (AssignerTextMeshField != null)
                {
                    TMP_Text tm = AssignerTextMeshField.GetValue(__instance) as TMP_Text;
                    if (tm != null && tm.font != null)
                    {
                        AttachFallbackToFont(tm.font);
                        if (Plugin.IsChinese)
                        {
                            tm.ForceMeshUpdate(true, true);
                        }
                    }
                }
            }
            catch { }
        }
    }
}
