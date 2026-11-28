using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using Wizards.UI;

namespace TBWSimplifiedChinese
{
    [HarmonyPatch]
    public static class FontPatch
    {
        private static ManualLogSource _log;
        private static string _ttfPath;
        private static Font _sentinelOsFont;
        private static Font _legacyUiChineseFont;
        private static TMP_FontAsset _chineseTmpFont;
        private static bool _initialized;
        private static readonly HashSet<int> _patchedFontIds = new HashSet<int>();

        public static TMP_FontAsset ChineseTmpFont
        {
            get { return _chineseTmpFont; }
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

            _ttfPath = FindBestChineseFontFile();
            _log.LogInfo("Selected Chinese TTF path: " + (_ttfPath ?? "<none>"));

            PatchFontEngineIfNeeded(harmony);
            CreateChineseFonts();
            EnsureChineseFallbackFonts();
        }

        private static string FindBestChineseFontFile()
        {
            string[] preferredFiles = new string[]
            {
                "deng.ttf",
                "dengb.ttf",
                "simhei.ttf",
                "notosanssc-vf.ttf",
                "msyh.ttc",
                "simsun.ttc",
                "stxihei.ttf"
            };

            try
            {
                string[] osPaths = Font.GetPathsToOSFonts();
                if (osPaths != null)
                {
                    for (int p = 0; p < preferredFiles.Length; p++)
                    {
                        string target = preferredFiles[p];
                        for (int i = 0; i < osPaths.Length; i++)
                        {
                            string path = osPaths[i];
                            if (string.IsNullOrEmpty(path)) continue;
                            string fileName = Path.GetFileName(path).ToLowerInvariant();
                            if (fileName == target && File.Exists(path))
                            {
                                return path;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning("Font.GetPathsToOSFonts failed: " + ex.Message);
            }

            string winFonts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
            for (int p = 0; p < preferredFiles.Length; p++)
            {
                string cand = Path.Combine(winFonts, preferredFiles[p]);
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
                {
                    harmony.Patch(m1, new HarmonyMethod(typeof(FontPatch).GetMethod("PrefixLoadFontFace1", BindingFlags.Static | BindingFlags.NonPublic)));
                }
                if (m2 != null)
                {
                    harmony.Patch(m2, new HarmonyMethod(typeof(FontPatch).GetMethod("PrefixLoadFontFace2", BindingFlags.Static | BindingFlags.NonPublic)));
                }
                if (m3 != null)
                {
                    harmony.Patch(m3, new HarmonyMethod(typeof(FontPatch).GetMethod("PrefixLoadFontFace3", BindingFlags.Static | BindingFlags.NonPublic)));
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning("FontEngine patch warning: " + ex.Message);
            }
        }

        private static bool PrefixLoadFontFace1(Font font, ref FontEngineError __result)
        {
            if (_sentinelOsFont != null && font == _sentinelOsFont && !string.IsNullOrEmpty(_ttfPath))
            {
                __result = FontEngine.LoadFontFace(_ttfPath);
                return false;
            }
            return true;
        }

        private static bool PrefixLoadFontFace2(Font font, int pointSize, ref FontEngineError __result)
        {
            if (_sentinelOsFont != null && font == _sentinelOsFont && !string.IsNullOrEmpty(_ttfPath))
            {
                __result = FontEngine.LoadFontFace(_ttfPath, pointSize);
                return false;
            }
            return true;
        }

        private static bool PrefixLoadFontFace3(Font font, int pointSize, int faceIndex, ref FontEngineError __result)
        {
            if (_sentinelOsFont != null && font == _sentinelOsFont && !string.IsNullOrEmpty(_ttfPath))
            {
                __result = FontEngine.LoadFontFace(_ttfPath, pointSize, faceIndex);
                return false;
            }
            return true;
        }

        private static void CreateChineseFonts()
        {
            // Legacy UI.Text font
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
                _log.LogWarning("Legacy OS font creation failed: " + ex.Message);
            }

            // Tier 1: Direct static TTF path via new Font(ttfPath)
            if (!string.IsNullOrEmpty(_ttfPath))
            {
                try
                {
                    Font f1 = new Font(_ttfPath);
                    f1.hideFlags = HideFlags.HideAndDontSave;
                    _sentinelOsFont = f1;
                    TMP_FontAsset candidate = TryBuildDynamicTmpFont(f1, "TBW_Chinese_Tier1");
                    if (TestChineseFontAsset(candidate, "Tier 1 (new Font(ttfPath))"))
                    {
                        _chineseTmpFont = candidate;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _log.LogWarning("Tier 1 font creation threw: " + ex.Message);
                }
            }

            // Tier 2: Dynamic OS font via CreateDynamicFontFromOSFont (with FontEngine patch redirecting to _ttfPath if needed)
            try
            {
                Font f2 = Font.CreateDynamicFontFromOSFont(
                    new string[] { "DengXian", "Microsoft YaHei", "SimHei", "Noto Sans SC" },
                    48
                );
                if (f2 != null)
                {
                    f2.hideFlags = HideFlags.HideAndDontSave;
                    _sentinelOsFont = f2;
                    TMP_FontAsset candidate = TryBuildDynamicTmpFont(f2, "TBW_Chinese_Tier2");
                    if (TestChineseFontAsset(candidate, "Tier 2 (OS dynamic font + FontEngine bridge)"))
                    {
                        _chineseTmpFont = candidate;
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning("Tier 2 font creation threw: " + ex.Message);
            }

            _log.LogError("All dynamic Chinese TMP_FontAsset creation tiers failed!");
        }

        private static TMP_FontAsset TryBuildDynamicTmpFont(Font sourceFont, string name)
        {
            if (sourceFont == null) return null;
            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
                sourceFont,
                48,
                5,
                GlyphRenderMode.SDFAA,
                1024,
                1024,
                AtlasPopulationMode.Dynamic,
                true
            );
            if (fontAsset == null) return null;

            fontAsset.name = name;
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
            return fontAsset;
        }

        private static bool TestChineseFontAsset(TMP_FontAsset fontAsset, string tierLabel)
        {
            if (fontAsset == null)
            {
                _log.LogWarning(tierLabel + ": TMP_FontAsset was null.");
                return false;
            }
            string missing;
            bool ok = fontAsset.TryAddCharacters("简体中文测试战术破门巫师队设置继续新游戏", out missing, false);
            int missingLen = string.IsNullOrEmpty(missing) ? 0 : missing.Length;
            _log.LogInfo(string.Format("{0}: TryAddCharacters ok={1}, missing={2} ({3})",
                tierLabel, ok, missingLen, missingLen > 0 ? missing : "none"));
            return ok && missingLen == 0;
        }

        public static void EnsureChineseFallbackFonts()
        {
            if (_chineseTmpFont == null) return;

            try
            {
                if (TMP_Settings.fallbackFontAssets != null)
                {
                    if (!TMP_Settings.fallbackFontAssets.Contains(_chineseTmpFont))
                    {
                        TMP_Settings.fallbackFontAssets.Add(_chineseTmpFont);
                    }
                }
                else if (TMP_Settings.instance != null)
                {
                    FieldInfo fi = typeof(TMP_Settings).GetField("m_fallbackFontAssets", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (fi != null)
                    {
                        List<TMP_FontAsset> list = new List<TMP_FontAsset>();
                        list.Add(_chineseTmpFont);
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

        public static void AttachFallbackToFont(TMP_FontAsset fontAsset)
        {
            if (fontAsset == null || _chineseTmpFont == null || fontAsset == _chineseTmpFont) return;
            int id = fontAsset.GetInstanceID();
            if (_patchedFontIds.Contains(id))
            {
                if (fontAsset.fallbackFontAssetTable != null && fontAsset.fallbackFontAssetTable.Contains(_chineseTmpFont))
                {
                    return;
                }
            }

            if (fontAsset.fallbackFontAssetTable == null)
            {
                fontAsset.fallbackFontAssetTable = new List<TMP_FontAsset>();
            }
            if (!fontAsset.fallbackFontAssetTable.Contains(_chineseTmpFont))
            {
                fontAsset.fallbackFontAssetTable.Add(_chineseTmpFont);
            }
            _patchedFontIds.Add(id);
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
                FieldInfo fi = typeof(TextMeshFontAssigner).GetField("textMesh", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (fi != null)
                {
                    TMP_Text tm = fi.GetValue(__instance) as TMP_Text;
                    if (tm != null && tm.font != null)
                    {
                        AttachFallbackToFont(tm.font);
                    }
                }
            }
            catch { }
        }
    }
}
