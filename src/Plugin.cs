using System;
using System.IO;
using System.Collections;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TBWSimplifiedChinese
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.tbw.simplifiedchinese";
        public const string PluginName = "Tactical Breach Wizards Simplified Chinese";
        public const string PluginVersion = "1.0.0";

        public static Plugin Instance { get; private set; }
        public static ManualLogSource Log { get; private set; }
        public static string PluginDir { get; private set; }

        public static ConfigEntry<string> LanguageConfig { get; private set; }
        public static ConfigEntry<bool> LogUntranslatedConfig { get; private set; }
        public static ConfigEntry<KeyCode> ToggleHotkeyConfig { get; private set; }

        public static bool IsChinese
        {
            get
            {
                if (LanguageConfig == null) return true;
                return string.Equals(LanguageConfig.Value, "zh-CN", StringComparison.OrdinalIgnoreCase);
            }
        }

        private Harmony _harmony;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            PluginDir = Path.GetDirectoryName(Info.Location);

            LanguageConfig = Config.Bind(
                "General",
                "Language",
                "zh-CN",
                "Active game language: zh-CN (Simplified Chinese) or en (English)."
            );
            LogUntranslatedConfig = Config.Bind(
                "Diagnostics",
                "LogUntranslated",
                false,
                "Write untranslated English UI strings to untranslated.log for coverage verification."
            );
            ToggleHotkeyConfig = Config.Bind(
                "General",
                "ToggleHotkey",
                KeyCode.F9,
                "Hotkey to toggle between Simplified Chinese and English live."
            );

            TranslationManager.Initialize(PluginDir, Log);

            _harmony = new Harmony(PluginGuid);
            FontPatch.Initialize(_harmony, Log);
            _harmony.PatchAll(typeof(FontPatch).Assembly);

            SceneManager.sceneLoaded += OnSceneLoaded;

            Log.LogInfo(string.Format(
                "Loaded {0} v{1} (Language={2}, InkScripts={3}, Strings={4}, Patterns={5})",
                PluginName,
                PluginVersion,
                LanguageConfig.Value,
                TranslationManager.InkCount,
                TranslationManager.StringCount,
                TranslationManager.PatternCount
            ));
        }

        private float _lastFlushTime;

        private void Start()
        {
            FontPatch.EnsureChineseFallbackFonts();
            RefreshAllActiveText();
            if (Log != null)
            {
                TMP_Text[] allTmp = Resources.FindObjectsOfTypeAll<TMP_Text>();
                Log.LogInfo("Plugin Start complete. Active/loaded TMP_Text count: " + (allTmp != null ? allTmp.Length : 0));
            }
            TranslationManager.FlushUntranslatedIfDirty();
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (Log != null) Log.LogInfo("Scene loaded: " + scene.name);
            FontPatch.EnsureChineseFallbackFonts();
            RefreshAllActiveText();
            StartCoroutine(DeferredSceneRefresh());
        }

        private IEnumerator DeferredSceneRefresh()
        {
            yield return null;
            FontPatch.EnsureChineseFallbackFonts();
            RefreshAllActiveText();
            yield return new WaitForSeconds(0.25f);
            RefreshAllActiveText();
        }

        private void Update()
        {
            if (ToggleHotkeyConfig != null && ToggleHotkeyConfig.Value != KeyCode.None)
            {
                if (Input.GetKeyDown(ToggleHotkeyConfig.Value))
                {
                    ToggleLanguage();
                }
            }
            if (Time.unscaledTime - _lastFlushTime > 3.0f)
            {
                _lastFlushTime = Time.unscaledTime;
                TranslationManager.FlushUntranslatedIfDirty();
            }
        }

        private void OnApplicationQuit()
        {
            TranslationManager.FlushUntranslated();
        }

        public static void ToggleLanguage()
        {
            if (LanguageConfig == null) return;
            LanguageConfig.Value = IsChinese ? "en" : "zh-CN";
            if (Instance != null)
            {
                Instance.Config.Save();
            }
            Log.LogInfo("Language switched to: " + LanguageConfig.Value);
            FontPatch.EnsureChineseFallbackFonts();
            RefreshAllActiveText();
            OptionsUiPatch.RefreshAllPanels();
        }

        public static void RefreshAllActiveText()
        {
            try
            {
                TMP_Text[] allTmp = Resources.FindObjectsOfTypeAll<TMP_Text>();
                if (allTmp != null)
                {
                    for (int i = 0; i < allTmp.Length; i++)
                    {
                        TMP_Text tmp = allTmp[i];
                        if (tmp == null) continue;
                        if (tmp.font != null)
                        {
                            FontPatch.AttachFallbackToFont(tmp.font);
                        }
                        TextAndInkPatches.RefreshTmpText(tmp);
                    }
                }

                Text[] allUiText = Resources.FindObjectsOfTypeAll<Text>();
                if (allUiText != null)
                {
                    for (int i = 0; i < allUiText.Length; i++)
                    {
                        Text t = allUiText[i];
                        if (t == null) continue;
                        TextAndInkPatches.RefreshLegacyUiText(t);
                    }
                }
            }
            catch (Exception ex)
            {
                if (Log != null) Log.LogWarning("RefreshAllActiveText error: " + ex.Message);
            }
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            TranslationManager.FlushUntranslated();
        }
    }
}
