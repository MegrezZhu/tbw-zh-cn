using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Wizards.UI;

namespace TBWSimplifiedChinese
{
    [HarmonyPatch]
    public static class OptionsUiPatch
    {
        private static readonly ConditionalWeakTable<GameplayOptionsPanel, MainMenuButton> _langButtons =
            new ConditionalWeakTable<GameplayOptionsPanel, MainMenuButton>();

        private static readonly FieldInfo ContextMsgField =
            typeof(MainMenuButton).GetField("contextMessage", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly MethodInfo UpdatePanelMethod =
            typeof(GameplayOptionsPanel).GetMethod(
                "UpdatePanel",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public,
                null,
                Type.EmptyTypes,
                null
            );

        [HarmonyPatch(typeof(GameplayOptionsPanel), "Awake")]
        [HarmonyPostfix]
        private static void PostfixGameplayOptionsAwake(GameplayOptionsPanel __instance)
        {
            if (__instance == null || __instance.readableFontButton == null) return;

            try
            {
                MainMenuButton existing;
                if (_langButtons.TryGetValue(__instance, out existing) && existing != null) return;

                Transform parent = __instance.readableFontButton.transform.parent;
                MainMenuButton langBtn = UnityEngine.Object.Instantiate(__instance.readableFontButton, parent);
                langBtn.gameObject.name = "LanguageToggleButton";

                LayoutGroup lg = parent.GetComponent<LayoutGroup>();
                if (lg != null)
                {
                    int idx = __instance.readableFontButton.transform.GetSiblingIndex();
                    langBtn.transform.SetSiblingIndex(idx + 1);
                }
                else
                {
                    // Position directly below readableFontButton; shift uiSizeButton/devCommentaryButton/backButton down cleanly if overlapping
                    RectTransform refRt = __instance.readableFontButton.GetComponent<RectTransform>();
                    RectTransform uiRt = __instance.uiSizeButton != null ? __instance.uiSizeButton.GetComponent<RectTransform>() : null;
                    RectTransform langRt = langBtn.GetComponent<RectTransform>();

                    float stepY = -60f;
                    if (refRt != null && uiRt != null)
                    {
                        float diff = uiRt.anchoredPosition.y - refRt.anchoredPosition.y;
                        if (Mathf.Abs(diff) > 5f)
                        {
                            stepY = diff;
                        }
                    }

                    if (refRt != null && langRt != null)
                    {
                        langRt.anchoredPosition = new Vector2(refRt.anchoredPosition.x, refRt.anchoredPosition.y + stepY);
                        ShiftButtonY(__instance.uiSizeButton, stepY);
                        ShiftButtonY(__instance.devCommentaryButton, stepY);
                        ShiftButtonY(__instance.backButton, stepY);
                    }
                }

                GameplayOptionsPanel capturedPanel = __instance;
                langBtn.AssignAction(new MainMenuButton.OnMenuButtonClicked(delegate()
                {
                    Plugin.ToggleLanguage();
                    if (UpdatePanelMethod != null) UpdatePanelMethod.Invoke(capturedPanel, null);
                }));

                _langButtons.Add(__instance, langBtn);
                UpdateLanguageButtonVisual(__instance, langBtn);
                if (Plugin.Log != null)
                {
                    Plugin.Log.LogInfo("Added LanguageToggleButton to GameplayOptionsPanel (layoutGroup=" + (lg != null) + ")");
                }
            }
            catch (Exception ex)
            {
                if (Plugin.Log != null) Plugin.Log.LogWarning("OptionsUiPatch.Awake error: " + ex.Message);
            }
        }

        private static void ShiftButtonY(MainMenuButton btn, float deltaY)
        {
            if (btn == null) return;
            RectTransform rt = btn.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, rt.anchoredPosition.y + deltaY);
            }
        }

        [HarmonyPatch(typeof(GameplayOptionsPanel), "UpdatePanel")]
        [HarmonyPostfix]
        private static void PostfixGameplayOptionsUpdatePanel(GameplayOptionsPanel __instance)
        {
            if (__instance == null) return;
            MainMenuButton langBtn;
            if (_langButtons.TryGetValue(__instance, out langBtn) && langBtn != null)
            {
                UpdateLanguageButtonVisual(__instance, langBtn);
            }
        }

        private static void UpdateLanguageButtonVisual(GameplayOptionsPanel panel, MainMenuButton langBtn)
        {
            string label = Plugin.IsChinese ? "语言：简体中文" : "Language: English";
            TranslationManager.SuppressHook = true;
            try { langBtn.SetLabel(label); }
            finally { TranslationManager.SuppressHook = false; }

            if (ContextMsgField != null)
            {
                string ctx = Plugin.IsChinese
                    ? "在简体中文与英文之间切换游戏语言（快捷键 F9）"
                    : "Switch game language between Simplified Chinese and English (Hotkey: F9)";
                ContextMsgField.SetValue(langBtn, ctx);
            }

            bool enabled = panel.commentaryPopup == null || !panel.commentaryPopup.activeInHierarchy;
            langBtn.SetButtonEnabled(enabled);
        }

        public static void RefreshAllPanels()
        {
            try
            {
                GameplayOptionsPanel[] panels = Resources.FindObjectsOfTypeAll<GameplayOptionsPanel>();
                if (panels != null)
                {
                    for (int i = 0; i < panels.Length; i++)
                    {
                        if (panels[i] != null && panels[i].gameObject.activeInHierarchy)
                        {
                            if (UpdatePanelMethod != null) UpdatePanelMethod.Invoke(panels[i], null);
                        }
                    }
                }
            }
            catch { }
        }
    }
}
