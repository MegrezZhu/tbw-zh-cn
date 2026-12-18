using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using Ink.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Wizards.Dialog;
using Wizards.UI;

namespace TBWSimplifiedChinese
{
    [HarmonyPatch]
    public static class TextAndInkPatches
    {
        private class BubbleFlag { public bool IsCjk; }
        private static readonly ConditionalWeakTable<object, BubbleFlag> _cjkBubbles = new ConditionalWeakTable<object, BubbleFlag>();

        private class OriginalStickerRect
        {
            public Vector2 AnchoredPosition;
            public Vector2 SizeDelta;
        }
        private static readonly ConditionalWeakTable<RectTransform, OriginalStickerRect> _origStickerRects = new ConditionalWeakTable<RectTransform, OriginalStickerRect>();

        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const float CjkCharTimeScale = 0.56f;
        private const float CjkCommaPauseScale = 0.85f;
        private static readonly Regex HiddenColorAlphaTagRegex = new Regex(@"</?(?:color|alpha)(?:=[^<>]*)?>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        [ThreadStatic]
        private static bool _suppressNextTypeSound;

        private struct TypewriterUpdateState
        {
            public bool IsCjk;
            public int PrevWordIndex;
            public string PrevText;
            public bool PrevSuppressUntranslatedLog;
        }

        // Reflection fields for SpeechBubble and WordByWordText (mix of public and private fields in Assembly-CSharp)
        private static readonly FieldInfo SbWordsField = typeof(SpeechBubble).GetField("words", AnyInstance);
        private static readonly FieldInfo SbWordIndexField = typeof(SpeechBubble).GetField("wordIndex", AnyInstance);
        private static readonly FieldInfo SbBuilderField = typeof(SpeechBubble).GetField("builder", AnyInstance);
        private static readonly FieldInfo SbConstantSizeField = typeof(SpeechBubble).GetField("constantSize", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo SbTextField = typeof(SpeechBubble).GetField("text", AnyInstance);
        private static readonly FieldInfo SbWordTimerField = typeof(SpeechBubble).GetField("wordTimer", AnyInstance);
        private static readonly FieldInfo SbEventualTextField = typeof(SpeechBubble).GetField("eventualText", AnyInstance);
        private static readonly FieldInfo SbTimeBetweenWordsField = typeof(SpeechBubble).GetField("timeBetweenWords", AnyInstance);
        private static readonly FieldInfo SbPauseOnPeriodField = typeof(SpeechBubble).GetField("pauseOnPeriod", AnyInstance);
        private static readonly FieldInfo SbPauseOnCommaField = typeof(SpeechBubble).GetField("pauseOnComma", AnyInstance);
        private static readonly FieldInfo SbPauseOnFourDotsField = typeof(SpeechBubble).GetField("pauseOnFourDots", AnyInstance);
        private static readonly FieldInfo SbFastMultiplierField = typeof(SpeechBubble).GetField("fastMultiplier", AnyInstance);
        private static readonly FieldInfo SbSlowMultiplierField = typeof(SpeechBubble).GetField("slowMultiplier", AnyInstance);
        private static readonly FieldInfo SbTextSpeedField = typeof(SpeechBubble).GetField("textSpeed", AnyInstance);

        private static readonly FieldInfo WbwWordsField = typeof(WordByWordText).GetField("words", AnyInstance);
        private static readonly FieldInfo WbwWordIndexField = typeof(WordByWordText).GetField("wordIndex", AnyInstance);
        private static readonly FieldInfo WbwTextField = typeof(WordByWordText).GetField("text", AnyInstance);
        private static readonly FieldInfo WbwEventualTextField = typeof(WordByWordText).GetField("eventualText", AnyInstance);
        private static readonly FieldInfo WbwLinebreakField = typeof(WordByWordText).GetField("linebreakPlaceholder", AnyInstance);
        private static readonly FieldInfo WbwWordTimerField = typeof(WordByWordText).GetField("wordTimer", AnyInstance);
        private static readonly FieldInfo WbwTimeBetweenWordsField = typeof(WordByWordText).GetField("timeBetweenWords", AnyInstance);

        private static readonly FieldInfo UguiSubTextObjectsField = typeof(TextMeshProUGUI).GetField("m_subTextObjects", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo Tmp3dSubTextObjectsField = typeof(TextMeshPro).GetField("m_subTextObjects", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SubMeshUiTextComponentField = typeof(TMP_SubMeshUI).GetField("m_TextComponent", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SubMesh3dTextComponentField = typeof(TMP_SubMesh).GetField("m_TextComponent", BindingFlags.Instance | BindingFlags.NonPublic);

        // Reflection fields for ConversationManager
        private static readonly FieldInfo CmDialogJsonField = typeof(ConversationManager).GetField("dialogJSON", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo CmDialogFileNameField = typeof(ConversationManager).GetField("dialogFileName", BindingFlags.Instance | BindingFlags.NonPublic);

        private static string _pendingDialogName;
        private static TextAsset _swappedOriginalAsset;
        private static TextAsset _swappedReplacementAsset;

        // ------------------------------------------------------------------
        // 1. INK DIALOGUE TRANSLATION HOOKS
        // ------------------------------------------------------------------
        [HarmonyPatch(typeof(ConversationManager), "StartDialog")]
        [HarmonyPrefix]
        private static void PrefixStartDialog(ConversationManager __instance)
        {
            _pendingDialogName = null;
            _swappedOriginalAsset = null;
            _swappedReplacementAsset = null;

            if (!Plugin.IsChinese || __instance == null) return;

            try
            {
                TextAsset origAsset = CmDialogJsonField != null ? (CmDialogJsonField.GetValue(__instance) as TextAsset) : null;
                if (origAsset != null)
                {
                    _pendingDialogName = origAsset.name;
                    string zhJson = TranslationManager.GetTranslatedInkJson(_pendingDialogName);
                    if (!string.IsNullOrEmpty(zhJson))
                    {
                        TextAsset fake = new TextAsset(zhJson);
                        fake.name = origAsset.name;
                        _swappedOriginalAsset = origAsset;
                        _swappedReplacementAsset = fake;
                        CmDialogJsonField.SetValue(__instance, fake);
                    }
                    return;
                }

                string filePath = CmDialogFileNameField != null ? (CmDialogFileNameField.GetValue(__instance) as string) : null;
                if (!string.IsNullOrEmpty(filePath))
                {
                    _pendingDialogName = System.IO.Path.GetFileNameWithoutExtension(filePath);
                }
            }
            catch (Exception ex)
            {
                if (Plugin.Log != null) Plugin.Log.LogWarning("PrefixStartDialog error: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(ConversationManager), "StartDialog")]
        [HarmonyPostfix]
        private static void PostfixStartDialog(ConversationManager __instance)
        {
            try
            {
                if (_swappedOriginalAsset != null && __instance != null && CmDialogJsonField != null)
                {
                    CmDialogJsonField.SetValue(__instance, _swappedOriginalAsset);
                }
                if (_swappedReplacementAsset != null)
                {
                    UnityEngine.Object.Destroy(_swappedReplacementAsset);
                }
            }
            catch { }
            finally
            {
                _pendingDialogName = null;
                _swappedOriginalAsset = null;
                _swappedReplacementAsset = null;
            }
        }

        // Secondary safeguard if Story(jsonString) is constructed directly from dialogFileName
        [HarmonyPatch(typeof(Story), MethodType.Constructor, new Type[] { typeof(string) })]
        [HarmonyPrefix]
        private static void PrefixStoryCtor(ref string jsonString)
        {
            if (!Plugin.IsChinese || string.IsNullOrEmpty(_pendingDialogName)) return;
            if (_swappedReplacementAsset != null) return; // Already swapped via TextAsset

            string zhJson = TranslationManager.GetTranslatedInkJson(_pendingDialogName);
            if (!string.IsNullOrEmpty(zhJson))
            {
                jsonString = zhJson;
            }
        }

        // ------------------------------------------------------------------
        // 2. SPEECH BUBBLE CJK TYPEWRITER PATCHES
        // ------------------------------------------------------------------
        [HarmonyPatch(typeof(SpeechBubble), "SetText", new Type[] { typeof(string), typeof(bool), typeof(SpeechBubble.TextSpeed), typeof(AudioClip) })]
        [HarmonyPrefix]
        private static void PrefixSpeechBubbleSetText(ref string _text, bool _instant)
        {
            if (!Plugin.IsChinese || string.IsNullOrEmpty(_text)) return;
            _text = TranslationManager.Translate(_text);
        }

        [HarmonyPatch(typeof(SpeechBubble), "SetText", new Type[] { typeof(string), typeof(bool), typeof(SpeechBubble.TextSpeed), typeof(AudioClip) })]
        [HarmonyPostfix]
        private static void PostfixSpeechBubbleSetText(SpeechBubble __instance, string _text, bool _instant)
        {
            if (__instance == null) return;
            if (_instant || string.IsNullOrEmpty(_text))
            {
                SetCjkFlag(__instance, false);
                return;
            }
            bool isCjk = Plugin.IsChinese && TranslationManager.ContainsCjk(_text);
            SetCjkFlag(__instance, isCjk);
            if (!isCjk) return;

            if (SbWordsField != null)
            {
                string[] tokens = TokenizeCjkForTypewriter(_text, "NewLine");
                SbWordsField.SetValue(__instance, tokens);
            }
        }

        [HarmonyPatch(typeof(SpeechBubble), "GenerateText")]
        [HarmonyPrefix]
        private static bool PrefixSpeechBubbleGenerateText(SpeechBubble __instance, ref string __result)
        {
            if (!GetCjkFlag(__instance)) return true;

            try
            {
                StringBuilder sb = (StringBuilder)SbBuilderField.GetValue(__instance);
                string[] words = (string[])SbWordsField.GetValue(__instance);
                int wordIndex = (int)SbWordIndexField.GetValue(__instance);
                bool constantSize = SbConstantSizeField != null && (bool)SbConstantSizeField.GetValue(null);

                sb.Clear();
                for (int i = 0; i < words.Length; i++)
                {
                    string token = words[i].Replace("NewLine", "\n");
                    if (i > wordIndex && constantSize)
                    {
                        // Strip <color>/<alpha> tags from the hidden tail so they cannot override <alpha=#00> early
                        token = HiddenColorAlphaTagRegex.Replace(token, string.Empty);
                    }
                    sb.Append(token);
                    if (i == wordIndex)
                    {
                        if (!constantSize) break;
                        sb.Append("<alpha=#00>");
                    }
                }
                __result = sb.ToString();
                return false;
            }
            catch
            {
                return true;
            }
        }

        [HarmonyPatch(typeof(SoundManager), "PlaySound", new Type[] { typeof(AudioClip), typeof(SoundType) })]
        [HarmonyPrefix]
        private static bool PrefixSoundManagerPlaySound(ref AudioSource __result)
        {
            if (_suppressNextTypeSound)
            {
                _suppressNextTypeSound = false;
                __result = null;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(SpeechBubble), "Update")]
        [HarmonyPrefix]
        private static void PrefixSpeechBubbleUpdate(SpeechBubble __instance, ref TypewriterUpdateState __state)
        {
            __state = default(TypewriterUpdateState);
            __state.PrevSuppressUntranslatedLog = TranslationManager.SuppressUntranslatedLog;
            TranslationManager.SuppressUntranslatedLog = true;
            _suppressNextTypeSound = false;
            if (__instance == null || !GetCjkFlag(__instance)) return;
            try
            {
                string[] words = SbWordsField != null ? (SbWordsField.GetValue(__instance) as string[]) : null;
                int wordIndex = SbWordIndexField != null ? (int)SbWordIndexField.GetValue(__instance) : -1;
                ManualTimer wordTimer = SbWordTimerField != null ? (SbWordTimerField.GetValue(__instance) as ManualTimer) : null;
                if (words == null || wordTimer == null) return;

                __state.IsCjk = true;
                __state.PrevWordIndex = wordIndex;

                if (wordTimer.Complete && wordIndex >= 0 && wordIndex < words.Length)
                {
                    string tok = words[wordIndex];
                    if (tok == "NewLine" || tok == "\n" || ((wordIndex % 2 == 1) && wordIndex < words.Length - 1))
                    {
                        _suppressNextTypeSound = true;
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(SpeechBubble), "Update")]
        [HarmonyPostfix]
        private static void PostfixSpeechBubbleUpdate(SpeechBubble __instance, TypewriterUpdateState __state)
        {
            TranslationManager.SuppressUntranslatedLog = __state.PrevSuppressUntranslatedLog;
            _suppressNextTypeSound = false;
            if (!__state.IsCjk || __instance == null) return;
            try
            {
                string[] words = SbWordsField != null ? (SbWordsField.GetValue(__instance) as string[]) : null;
                int wordIndex = SbWordIndexField != null ? (int)SbWordIndexField.GetValue(__instance) : -1;
                ManualTimer wordTimer = SbWordTimerField != null ? (SbWordTimerField.GetValue(__instance) as ManualTimer) : null;
                if (words == null || wordTimer == null) return;

                if (wordIndex == __state.PrevWordIndex + 1 && __state.PrevWordIndex >= 0 && __state.PrevWordIndex < words.Length)
                {
                    float timeBetweenWords = (float)SbTimeBetweenWordsField.GetValue(__instance);
                    float baseDelay = timeBetweenWords * CjkCharTimeScale;
                    float pause = 0f;
                    bool applySpeed = true;
                    string tok = words[__state.PrevWordIndex];

                    if (__state.PrevWordIndex < words.Length - 1)
                    {
                        if (tok.Contains("....") || tok.Contains("…………"))
                        {
                            pause = (float)SbPauseOnFourDotsField.GetValue(__instance);
                            applySpeed = false;
                        }
                        else if (tok.Contains("……") || ContainsAnyChar(tok, '。', '？', '！', '：', '.', '?', '!', ':'))
                        {
                            pause = (float)SbPauseOnPeriodField.GetValue(__instance);
                        }
                        else if (ContainsAnyChar(tok, '，', '；', ','))
                        {
                            pause = (float)SbPauseOnCommaField.GetValue(__instance) * CjkCommaPauseScale;
                        }
                    }

                    float delay = baseDelay + pause;
                    if (applySpeed)
                    {
                        SpeechBubble.TextSpeed ts = (SpeechBubble.TextSpeed)SbTextSpeedField.GetValue(__instance);
                        if (ts == SpeechBubble.TextSpeed.Fast)
                        {
                            delay *= (float)SbFastMultiplierField.GetValue(__instance);
                        }
                        else if (ts == SpeechBubble.TextSpeed.Slow)
                        {
                            delay *= (float)SbSlowMultiplierField.GetValue(__instance);
                        }
                    }

                    float wordMult = Managers.DialogSpeed != null ? Managers.DialogSpeed.WordMultiplier : 1f;
                    wordTimer.SetAndStart(delay * wordMult);
                }
            }
            catch { }
        }

        // ------------------------------------------------------------------
        // 3. WORDBYWORDTEXT CJK PATCHES
        // ------------------------------------------------------------------
        [HarmonyPatch(typeof(WordByWordText), "Initialise")]
        [HarmonyPrefix]
        private static void PrefixWordByWordInitialise(WordByWordText __instance)
        {
            if (!Plugin.IsChinese || __instance == null) return;
            try
            {
                string ev = WbwEventualTextField != null ? (WbwEventualTextField.GetValue(__instance) as string) : null;
                TMP_Text t = WbwTextField != null ? (WbwTextField.GetValue(__instance) as TMP_Text) : null;
                if (t == null) t = __instance.GetComponent<TMP_Text>();
                if (string.IsNullOrEmpty(ev) && t != null)
                {
                    ev = t.text;
                }
                if (t != null && t.font != null)
                {
                    FontPatch.AttachFallbackToFont(t.font);
                }
                if (!string.IsNullOrEmpty(ev))
                {
                    if (t != null) TranslationManager.RememberOriginal(t, ev);
                    string zh = TranslationManager.Translate(ev);
                    if (zh != ev && WbwEventualTextField != null)
                    {
                        WbwEventualTextField.SetValue(__instance, zh);
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(WordByWordText), "Initialise")]
        [HarmonyPostfix]
        private static void PostfixWordByWordInitialise(WordByWordText __instance)
        {
            if (!Plugin.IsChinese || __instance == null) return;
            try
            {
                string ev = WbwEventualTextField != null ? (WbwEventualTextField.GetValue(__instance) as string) : null;
                if (string.IsNullOrEmpty(ev) || !TranslationManager.ContainsCjk(ev))
                {
                    SetCjkFlag(__instance, false);
                    return;
                }
                SetCjkFlag(__instance, true);
                string lb = WbwLinebreakField != null ? (WbwLinebreakField.GetValue(__instance) as string) : " <br> ";
                string lbTrimmed = !string.IsNullOrEmpty(lb) ? lb.Trim() : "<br>";
                string cleanEv = !string.IsNullOrEmpty(lb) ? ev.Replace(lb, "\n") : ev;
                if (WbwEventualTextField != null && cleanEv != ev)
                {
                    WbwEventualTextField.SetValue(__instance, cleanEv);
                }
                string tokenizedInput = !string.IsNullOrEmpty(lbTrimmed) ? cleanEv.Replace("\n", lbTrimmed) : cleanEv;
                if (WbwWordsField != null)
                {
                    string[] tokens = TokenizeCjkForTypewriter(tokenizedInput, lbTrimmed);
                    WbwWordsField.SetValue(__instance, tokens);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(WordByWordText), "InstantComplete", new Type[] { typeof(bool) })]
        [HarmonyPrefix]
        private static void PrefixWordByWordInstantComplete()
        {
            _suppressNextTypeSound = false;
        }

        [HarmonyPatch(typeof(WordByWordText), "Update")]
        [HarmonyPrefix]
        private static void PrefixWordByWordUpdate(WordByWordText __instance, ref TypewriterUpdateState __state)
        {
            __state = default(TypewriterUpdateState);
            __state.PrevSuppressUntranslatedLog = TranslationManager.SuppressUntranslatedLog;
            TranslationManager.SuppressUntranslatedLog = true;
            _suppressNextTypeSound = false;
            if (__instance == null || !GetCjkFlag(__instance)) return;
            try
            {
                TMP_Text tm = WbwTextField != null ? (WbwTextField.GetValue(__instance) as TMP_Text) : null;
                string[] words = WbwWordsField != null ? (WbwWordsField.GetValue(__instance) as string[]) : null;
                int wordIndex = WbwWordIndexField != null ? (int)WbwWordIndexField.GetValue(__instance) : -1;
                ManualTimer wordTimer = WbwWordTimerField != null ? (WbwWordTimerField.GetValue(__instance) as ManualTimer) : null;

                __state.IsCjk = true;
                __state.PrevWordIndex = wordIndex;
                __state.PrevText = tm != null ? tm.text : null;

                string lb = WbwLinebreakField != null ? (WbwLinebreakField.GetValue(__instance) as string) : " <br> ";
                string lbTrimmed = !string.IsNullOrEmpty(lb) ? lb.Trim() : "<br>";

                if (wordTimer != null && wordTimer.Complete && words != null &&
                    wordIndex >= 0 && wordIndex < words.Length - 1 &&
                    words[wordIndex] != lbTrimmed && (wordIndex % 2 == 1))
                {
                    _suppressNextTypeSound = true;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(WordByWordText), "Update")]
        [HarmonyPostfix]
        private static void PostfixWordByWordUpdate(WordByWordText __instance, TypewriterUpdateState __state)
        {
            TranslationManager.SuppressUntranslatedLog = __state.PrevSuppressUntranslatedLog;
            _suppressNextTypeSound = false;
            if (!__state.IsCjk || __instance == null) return;
            try
            {
                string[] words = WbwWordsField != null ? (WbwWordsField.GetValue(__instance) as string[]) : null;
                int wordIndex = WbwWordIndexField != null ? (int)WbwWordIndexField.GetValue(__instance) : -1;
                ManualTimer wordTimer = WbwWordTimerField != null ? (WbwWordTimerField.GetValue(__instance) as ManualTimer) : null;
                TMP_Text tm = WbwTextField != null ? (WbwTextField.GetValue(__instance) as TMP_Text) : null;
                string lb = WbwLinebreakField != null ? (WbwLinebreakField.GetValue(__instance) as string) : " <br> ";
                string lbTrimmed = !string.IsNullOrEmpty(lb) ? lb.Trim() : "<br>";

                if (words != null && wordIndex == __state.PrevWordIndex + 1 &&
                    __state.PrevWordIndex >= 0 && __state.PrevWordIndex < words.Length)
                {
                    string tok = words[__state.PrevWordIndex];
                    if (tm != null && __state.PrevText != null &&
                        __state.PrevWordIndex < words.Length - 1 && tok != lbTrimmed)
                    {
                        string cur = tm.text;
                        if (cur != __state.PrevText && cur.EndsWith(" "))
                        {
                            TranslationManager.SuppressHook = true;
                            try { tm.text = cur.Substring(0, cur.Length - 1); }
                            finally { TranslationManager.SuppressHook = false; }
                        }
                    }

                    if (wordTimer != null && WbwTimeBetweenWordsField != null)
                    {
                        float timeBetweenWords = (float)WbwTimeBetweenWordsField.GetValue(__instance);
                        float baseDelay = timeBetweenWords * CjkCharTimeScale;
                        float pause = 0f;
                        if (__state.PrevWordIndex < words.Length - 1)
                        {
                            if (tok.Contains("……") || tok.Contains("....") || ContainsAnyChar(tok, '。', '？', '！', '：', '.', '?', '!', ':'))
                            {
                                pause = timeBetweenWords * 3.75f;
                            }
                            else if (ContainsAnyChar(tok, '，', '；', ','))
                            {
                                pause = timeBetweenWords * 1.5f * CjkCommaPauseScale;
                            }
                        }
                        wordTimer.SetAndStart(baseDelay + pause);
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(WordByWordText), "GetApproximateDuration")]
        [HarmonyPostfix]
        private static void PostfixWordByWordApproxDuration(WordByWordText __instance, ref float __result)
        {
            if (!GetCjkFlag(__instance) || __instance == null) return;
            try
            {
                string[] words = WbwWordsField != null ? (WbwWordsField.GetValue(__instance) as string[]) : null;
                if (words != null && WbwTimeBetweenWordsField != null)
                {
                    float timeBetweenWords = (float)WbwTimeBetweenWordsField.GetValue(__instance);
                    __result -= words.Length * timeBetweenWords * (1f - CjkCharTimeScale);
                    if (__result < 0f) __result = 0f;
                }
            }
            catch { }
        }

        // ------------------------------------------------------------------
        // 4. UNIVERSAL TMP_TEXT & UI.TEXT & MAINMENUBUTTON HOOKS
        // ------------------------------------------------------------------
        [HarmonyPatch(typeof(TMP_Text), "text", MethodType.Setter)]
        [HarmonyPrefix]
        private static void PrefixTmpTextSetter(TMP_Text __instance, ref string value)
        {
            if (TranslationManager.SuppressHook || __instance == null || value == null) return;
            if (value.Contains("<alpha=#00>")) return;

            if (__instance.font != null)
            {
                FontPatch.AttachFallbackToFont(__instance.font);
            }
            if (IsInputFieldTextComponent(__instance)) return;

            TranslationManager.RememberOriginal(__instance, value);
            if (Plugin.IsChinese)
            {
                value = TranslateWithActiveCheck(__instance, value);
            }
            else
            {
                string orig = TranslationManager.GetOriginal(__instance);
                if (orig != null) value = orig;
            }
        }

        [HarmonyPatch(typeof(TMP_Text), "SetText", new Type[] { typeof(string), typeof(bool) })]
        [HarmonyPrefix]
        private static void PrefixTmpSetTextBool(TMP_Text __instance, ref string sourceText)
        {
            if (TranslationManager.SuppressHook || __instance == null || sourceText == null) return;
            if (sourceText.Contains("<alpha=#00>")) return;

            if (__instance.font != null)
            {
                FontPatch.AttachFallbackToFont(__instance.font);
            }
            if (IsInputFieldTextComponent(__instance)) return;

            TranslationManager.RememberOriginal(__instance, sourceText);
            if (Plugin.IsChinese)
            {
                sourceText = TranslateWithActiveCheck(__instance, sourceText);
            }
            else
            {
                string orig = TranslationManager.GetOriginal(__instance);
                if (orig != null) sourceText = orig;
            }
        }

        [HarmonyPatch(typeof(TMP_Text), "SetText", new Type[] { typeof(string), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float) })]
        [HarmonyPrefix]
        private static void PrefixTmpSetTextFormat(TMP_Text __instance, ref string sourceText)
        {
            if (TranslationManager.SuppressHook || __instance == null || sourceText == null) return;
            if (sourceText.Contains("<alpha=#00>")) return;

            if (__instance.font != null)
            {
                FontPatch.AttachFallbackToFont(__instance.font);
            }
            if (IsInputFieldTextComponent(__instance)) return;

            TranslationManager.RememberOriginal(__instance, sourceText);
            if (Plugin.IsChinese)
            {
                sourceText = TranslateWithActiveCheck(__instance, sourceText);
            }
            else
            {
                string orig = TranslationManager.GetOriginal(__instance);
                if (orig != null) sourceText = orig;
            }
        }

        [HarmonyPatch(typeof(TextMeshProUGUI), "Awake")]
        [HarmonyPostfix]
        private static void PostfixTmpUguiAwake(TextMeshProUGUI __instance)
        {
            SanitizeSubMeshArray<TMP_SubMeshUI>(__instance, UguiSubTextObjectsField, SubMeshUiTextComponentField);
        }

        [HarmonyPatch(typeof(TextMeshProUGUI), "OnEnable")]
        [HarmonyPrefix]
        private static void PrefixTmpUguiOnEnable(TextMeshProUGUI __instance)
        {
            SanitizeSubMeshArray<TMP_SubMeshUI>(__instance, UguiSubTextObjectsField, SubMeshUiTextComponentField);
        }

        [HarmonyPatch(typeof(TextMeshProUGUI), "OnEnable")]
        [HarmonyPostfix]
        private static void PostfixTmpUguiOnEnable(TextMeshProUGUI __instance)
        {
            if (__instance == null) return;
            if (__instance.font != null) FontPatch.AttachFallbackToFont(__instance.font);
            RefreshTmpText(__instance);
        }

        [HarmonyPatch(typeof(TextMeshPro), "Awake")]
        [HarmonyPostfix]
        private static void PostfixTmpWorldAwake(TextMeshPro __instance)
        {
            SanitizeSubMeshArray<TMP_SubMesh>(__instance, Tmp3dSubTextObjectsField, SubMesh3dTextComponentField);
        }

        [HarmonyPatch(typeof(TextMeshPro), "OnEnable")]
        [HarmonyPrefix]
        private static void PrefixTmpWorldOnEnable(TextMeshPro __instance)
        {
            SanitizeSubMeshArray<TMP_SubMesh>(__instance, Tmp3dSubTextObjectsField, SubMesh3dTextComponentField);
        }

        [HarmonyPatch(typeof(TextMeshPro), "OnEnable")]
        [HarmonyPostfix]
        private static void PostfixTmpWorldOnEnable(TextMeshPro __instance)
        {
            if (__instance == null) return;
            if (__instance.font != null) FontPatch.AttachFallbackToFont(__instance.font);
            RefreshTmpText(__instance);
        }

        [HarmonyPatch(typeof(Text), "text", MethodType.Setter)]
        [HarmonyPrefix]
        private static void PrefixUiTextSetter(Text __instance, ref string value)
        {
            if (TranslationManager.SuppressHook || __instance == null || value == null) return;
            TranslationManager.RememberOriginal(__instance, value);
            if (Plugin.IsChinese)
            {
                value = TranslateWithActiveCheck(__instance, value);
                if (TranslationManager.ContainsCjk(value) && FontPatch.LegacyChineseFont != null)
                {
                    __instance.font = FontPatch.LegacyChineseFont;
                }
            }
        }

        [HarmonyPatch(typeof(Text), "OnEnable")]
        [HarmonyPostfix]
        private static void PostfixUiTextOnEnable(Text __instance)
        {
            RefreshLegacyUiText(__instance);
        }

        [HarmonyPatch(typeof(MainMenuButton), "ContextMessage", MethodType.Getter)]
        [HarmonyPostfix]
        private static void PostfixMainMenuContextMessage(ref string __result)
        {
            if (!Plugin.IsChinese || string.IsNullOrEmpty(__result)) return;
            __result = TranslationManager.Translate(__result);
        }

        [HarmonyPatch(typeof(MetaMenuButton), "ContextMessage", MethodType.Getter)]
        [HarmonyPostfix]
        private static void PostfixMetaMenuContextMessage(ref string __result)
        {
            if (!Plugin.IsChinese || string.IsNullOrEmpty(__result)) return;
            __result = TranslationManager.Translate(__result);
        }

        public static void RefreshTmpText(TMP_Text tmp)
        {
            if (tmp == null) return;
            if (tmp.gameObject != null && tmp.gameObject.name == CreditsImageOverlay.OverlayTextObjectName) return;
            bool strippedForeignSubMesh = SanitizeSubTextObjectsAny(tmp);

            if (IsInputFieldTextComponent(tmp))
            {
                if (strippedForeignSubMesh) tmp.ForceMeshUpdate(true, true);
                return;
            }

            string cur = tmp.text;
            if (string.IsNullOrEmpty(cur) || cur.Contains("<alpha=#00>"))
            {
                if (strippedForeignSubMesh) tmp.ForceMeshUpdate(true, true);
                return;
            }

            TranslationManager.RememberOriginal(tmp, cur);

            string target = cur;
            if (Plugin.IsChinese)
            {
                target = TranslateWithActiveCheck(tmp, cur);
            }
            else
            {
                string orig = TranslationManager.GetOriginal(tmp);
                if (!string.IsNullOrEmpty(orig)) target = orig;
            }

            if (target != cur)
            {
                TranslationManager.SuppressHook = true;
                try { tmp.text = target; }
                finally { TranslationManager.SuppressHook = false; }
            }
            else if (strippedForeignSubMesh)
            {
                tmp.ForceMeshUpdate(true, true);
            }

            AlignMapBioStickers(tmp);
        }

        public static void RefreshLegacyUiText(Text uiText)
        {
            if (uiText == null) return;
            string cur = uiText.text;
            if (string.IsNullOrEmpty(cur)) return;

            TranslationManager.RememberOriginal(uiText, cur);

            string target = cur;
            if (Plugin.IsChinese)
            {
                target = TranslateWithActiveCheck(uiText, cur);
                if (TranslationManager.ContainsCjk(target) && FontPatch.LegacyChineseFont != null)
                {
                    uiText.font = FontPatch.LegacyChineseFont;
                }
            }
            else
            {
                string orig = TranslationManager.GetOriginal(uiText);
                if (!string.IsNullOrEmpty(orig)) target = orig;
            }

            if (target != cur)
            {
                TranslationManager.SuppressHook = true;
                try { uiText.text = target; }
                finally { TranslationManager.SuppressHook = false; }
            }
        }

        // ------------------------------------------------------------------
        // HELPERS
        // ------------------------------------------------------------------
        private static bool IsInputFieldTextComponent(TMP_Text tmp)
        {
            if (tmp == null) return false;
            try
            {
                Transform t = tmp.transform;
                int depth = 0;
                while (t != null && depth < 5)
                {
                    TMP_InputField inputField = t.GetComponent<TMP_InputField>();
                    if (inputField != null)
                    {
                        return object.ReferenceEquals(inputField.textComponent, tmp);
                    }
                    t = t.parent;
                    depth++;
                }
            }
            catch { }
            return false;
        }

        private static bool IsComponentActive(Component component)
        {
            if (component == null) return false;
            try
            {
                return component.gameObject != null && component.gameObject.activeInHierarchy;
            }
            catch
            {
                return false;
            }
        }

        private static string TranslateWithActiveCheck(Component component, string text)
        {
            bool prevSuppress = TranslationManager.SuppressUntranslatedLog;
            if (!prevSuppress && !IsComponentActive(component))
            {
                TranslationManager.SuppressUntranslatedLog = true;
            }
            try
            {
                return TranslationManager.Translate(text);
            }
            finally
            {
                TranslationManager.SuppressUntranslatedLog = prevSuppress;
            }
        }
        private static bool SanitizeSubTextObjectsAny(TMP_Text tmp)
        {
            TextMeshProUGUI ugui = tmp as TextMeshProUGUI;
            if (ugui != null) return SanitizeSubMeshArray<TMP_SubMeshUI>(ugui, UguiSubTextObjectsField, SubMeshUiTextComponentField);
            TextMeshPro world = tmp as TextMeshPro;
            if (world != null) return SanitizeSubMeshArray<TMP_SubMesh>(world, Tmp3dSubTextObjectsField, SubMesh3dTextComponentField);
            return false;
        }

        private static bool SanitizeSubMeshArray<TSub>(TMP_Text owner, FieldInfo subArrayField, FieldInfo subOwnerField) where TSub : Component
        {
            if (owner == null || subArrayField == null) return false;
            TSub[] subs = subArrayField.GetValue(owner) as TSub[];
            if (subs == null || subs.Length <= 1) return false;

            Transform ownerTransform = owner.transform;
            bool hasForeign = false;
            for (int i = 1; i < subs.Length; i++)
            {
                if (subs[i] != null && !IsOwnedSubMesh(subs[i], owner, ownerTransform, subOwnerField))
                {
                    hasForeign = true;
                    break;
                }
            }
            if (!hasForeign) return false;

            int writeIdx = 1;
            for (int i = 1; i < subs.Length; i++)
            {
                TSub sub = subs[i];
                if (IsOwnedSubMesh(sub, owner, ownerTransform, subOwnerField))
                {
                    subs[writeIdx++] = sub;
                }
            }
            while (writeIdx < subs.Length)
            {
                subs[writeIdx++] = null;
            }
            owner.havePropertiesChanged = true;
            return true;
        }

        private static bool IsOwnedSubMesh<TSub>(TSub sub, TMP_Text owner, Transform ownerTransform, FieldInfo subOwnerField) where TSub : Component
        {
            if (sub == null || sub.transform.parent != ownerTransform) return false;
            if (subOwnerField != null)
            {
                object recorded = subOwnerField.GetValue(sub);
                if (recorded != null && !object.ReferenceEquals(recorded, owner)) return false;
            }
            return true;
        }

        private static void SetCjkFlag(object key, bool val)
        {
            if (key == null) return;
            BubbleFlag flag;
            if (!_cjkBubbles.TryGetValue(key, out flag))
            {
                flag = new BubbleFlag();
                _cjkBubbles.Add(key, flag);
            }
            flag.IsCjk = val;
        }

        private static bool GetCjkFlag(object key)
        {
            if (key == null) return false;
            BubbleFlag flag;
            return _cjkBubbles.TryGetValue(key, out flag) && flag.IsCjk;
        }

        private static bool IsCjkOrFullwidthChar(char c)
        {
            return (c >= '\u4E00' && c <= '\u9FFF') ||
                   (c >= '\u3400' && c <= '\u4DBF') ||
                   (c >= '\u3000' && c <= '\u303F') ||
                   (c >= '\uFF00' && c <= '\uFFEF') ||
                   c == '\u2014' || // —
                   c == '\u2026' || // …
                   c == '\u201C' || // “
                   c == '\u201D' || // ”
                   c == '\u2018' || // ‘
                   c == '\u2019' || // ’
                   c == '\u00B7';   // ·
        }

        private static bool IsOpeningPunct(char c)
        {
            return c == '\u201C' || c == '\u2018' || c == '（' || c == '《' || c == '「' || c == '【' || c == '(';
        }

        private static bool IsClosingPunct(char c)
        {
            return c == '，' || c == '。' || c == '！' || c == '？' || c == '：' || c == '；' ||
                   c == '、' || c == '\u201D' || c == '\u2019' || c == '）' || c == '》' || c == '」' || c == '】' ||
                   c == '\u2026' || c == '\u00B7' || c == '.' || c == ',' || c == '!' || c == '?' || c == ':' || c == ';' || c == ')';
        }

        private static bool ContainsAnyChar(string s, params char[] chars)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < chars.Length; i++)
            {
                if (s.IndexOf(chars[i]) >= 0) return true;
            }
            return false;
        }

        private static void FlushPending(List<string> tokens, StringBuilder pending)
        {
            if (pending.Length == 0) return;
            if (tokens.Count > 0)
            {
                tokens[tokens.Count - 1] = tokens[tokens.Count - 1] + pending.ToString();
            }
            else
            {
                tokens.Add(pending.ToString());
            }
            pending.Length = 0;
        }

        internal static string[] TokenizeCjkForTypewriter(string text, string specialLinebreakToken)
        {
            List<string> tokens = new List<string>();
            if (string.IsNullOrEmpty(text)) return tokens.ToArray();

            StringBuilder pending = new StringBuilder();
            int i = 0;
            int len = text.Length;
            while (i < len)
            {
                if (text[i] == '<')
                {
                    int close = text.IndexOf('>', i);
                    if (close > i)
                    {
                        string tag = text.Substring(i, close - i + 1);
                        i = close + 1;

                        if (!string.IsNullOrEmpty(specialLinebreakToken) &&
                            string.Equals(tag, "<br>", StringComparison.OrdinalIgnoreCase))
                        {
                            FlushPending(tokens, pending);
                            tokens.Add(specialLinebreakToken);
                        }
                        else if (tag.StartsWith("</", StringComparison.Ordinal))
                        {
                            if (tokens.Count > 0 && pending.Length == 0)
                            {
                                string merged = tokens[tokens.Count - 1] + tag;
                                if (i < len && IsClosingPunct(text[i]))
                                {
                                    int pStart = i;
                                    while (i < len && IsClosingPunct(text[i])) i++;
                                    merged += text.Substring(pStart, i - pStart);
                                }
                                tokens[tokens.Count - 1] = merged;
                            }
                            else
                            {
                                pending.Append(tag);
                            }
                        }
                        else
                        {
                            pending.Append(tag);
                        }
                        continue;
                    }
                }

                if (text[i] == '\n')
                {
                    FlushPending(tokens, pending);
                    tokens.Add("\n");
                    i++;
                    continue;
                }
                if (text[i] == '\r')
                {
                    i++;
                    continue;
                }

                if (!string.IsNullOrEmpty(specialLinebreakToken) &&
                    i + specialLinebreakToken.Length <= len &&
                    string.CompareOrdinal(text, i, specialLinebreakToken, 0, specialLinebreakToken.Length) == 0)
                {
                    FlushPending(tokens, pending);
                    tokens.Add(specialLinebreakToken);
                    i += specialLinebreakToken.Length;
                    continue;
                }

                if (IsOpeningPunct(text[i]))
                {
                    pending.Append(text[i]);
                    i++;
                    continue;
                }

                if (IsCjkOrFullwidthChar(text[i]))
                {
                    int start = i;
                    i++;
                    // Keep double em-dash —— or double ellipsis …… together as one beat
                    if ((text[start] == '\u2014' || text[start] == '\u2026') && i < len && text[i] == text[start])
                    {
                        i++;
                    }
                    while (i < len && IsClosingPunct(text[i]))
                    {
                        i++;
                    }
                    string tok = text.Substring(start, i - start);
                    if (pending.Length > 0)
                    {
                        tokens.Add(pending.ToString() + tok);
                        pending.Length = 0;
                    }
                    else
                    {
                        tokens.Add(tok);
                    }
                    continue;
                }

                // ASCII word / number / whitespace chunk
                int wStart = i;
                while (i < len && !IsCjkOrFullwidthChar(text[i]) && !IsOpeningPunct(text[i]) &&
                       text[i] != '<' && text[i] != '\n' && text[i] != '\r')
                {
                    if (text[i] == ' ')
                    {
                        i++;
                        break;
                    }
                    i++;
                }
                if (i > wStart && text[i - 1] != ' ')
                {
                    while (i < len && IsClosingPunct(text[i]))
                    {
                        i++;
                    }
                }
                string asciiTok = text.Substring(wStart, i - wStart);
                if (asciiTok == " " && tokens.Count > 0 && pending.Length == 0)
                {
                    tokens[tokens.Count - 1] = tokens[tokens.Count - 1] + " ";
                }
                else if (pending.Length > 0)
                {
                    tokens.Add(pending.ToString() + asciiTok);
                    pending.Length = 0;
                }
                else
                {
                    tokens.Add(asciiTok);
                }
            }

            FlushPending(tokens, pending);
            return tokens.ToArray();
        }

        // ------------------------------------------------------------------
        // 5. CONSPIRACY BOARD BIO STICKER ALIGNMENT
        // ------------------------------------------------------------------
        public static void AlignMapBioStickers(TMP_Text bioText)
        {
            AlignMapBioStickersImmediate(bioText);
            if (Plugin.IsChinese && bioText != null && bioText.transform != null &&
                bioText.transform.parent != null && bioText.transform.parent.parent != null &&
                bioText.transform.parent.name == "Background" &&
                bioText.transform.parent.parent.name == "Details" &&
                IsComponentActive(bioText))
            {
                Plugin.ScheduleBioStickerAlign(bioText);
            }
        }

        public static void AlignMapBioStickersImmediate(TMP_Text bioText)
        {
            if (bioText == null) return;
            try
            {
                Transform t = bioText.transform;
                if (t == null || t.parent == null || t.parent.parent == null) return;
                if (t.parent.name != "Background" || t.parent.parent.name != "Details") return;

                RectTransform detailsRt = t.parent.parent as RectTransform;
                if (detailsRt == null) return;

                List<RectTransform> stickers = null;
                int childCount = detailsRt.childCount;
                for (int i = 0; i < childCount; i++)
                {
                    Transform ch = detailsRt.GetChild(i);
                    if (ch != null && ch.name.StartsWith("Stick-on", StringComparison.OrdinalIgnoreCase))
                    {
                        RectTransform srt = ch as RectTransform;
                        if (srt != null)
                        {
                            if (stickers == null) stickers = new List<RectTransform>();
                            stickers.Add(srt);
                        }
                    }
                }
                if (stickers == null || stickers.Count == 0) return;

                for (int i = 0; i < stickers.Count; i++)
                {
                    RectTransform srt = stickers[i];
                    OriginalStickerRect orig;
                    if (!_origStickerRects.TryGetValue(srt, out orig))
                    {
                        orig = new OriginalStickerRect
                        {
                            AnchoredPosition = srt.anchoredPosition,
                            SizeDelta = srt.sizeDelta
                        };
                        _origStickerRects.Add(srt, orig);
                    }
                    if (!Plugin.IsChinese)
                    {
                        srt.anchoredPosition = orig.AnchoredPosition;
                        srt.sizeDelta = orig.SizeDelta;
                    }
                }

                if (!Plugin.IsChinese || !IsComponentActive(bioText)) return;

                LayoutRebuilder.ForceRebuildLayoutImmediate(detailsRt);
                bioText.ForceMeshUpdate(true, true);

                string parsed = bioText.GetParsedText();
                TMP_TextInfo ti = bioText.textInfo;
                if (string.IsNullOrEmpty(parsed) || ti == null || ti.characterCount == 0) return;

                for (int i = 0; i < stickers.Count; i++)
                {
                    RectTransform srt = stickers[i];
                    OriginalStickerRect orig;
                    if (!_origStickerRects.TryGetValue(srt, out orig)) continue;

                    TMP_Text stickerTmp = srt.GetComponentInChildren<TMP_Text>(true);
                    string stxt = stickerTmp != null ? stickerTmp.text : null;
                    if (string.IsNullOrEmpty(stxt)) continue;

                    float minX, maxX, lineTop, lineBottom, lineMidY;
                    if (stxt.Contains("搞什么鬼") || stxt.Contains("What the hell, Jen"))
                    {
                        if (TryGetPhraseBoundsInText(parsed, ti, "极其、极其年迈", out minX, out maxX, out lineTop, out lineBottom, out lineMidY))
                        {
                            srt.sizeDelta = new Vector2(Mathf.Min(orig.SizeDelta.x, 265f), orig.SizeDelta.y);
                            Vector3 anchorLocal = new Vector3(0.5f * (minX + maxX) + 24f, lineTop + 15f, 0f);
                            PlaceStickerAtBioLocalPoint(bioText, detailsRt, srt, anchorLocal, true, true);
                        }
                    }
                    else if (stxt.Contains("什么照片") || stxt.Contains("What photo"))
                    {
                        if (TryGetPhraseBoundsInText(parsed, ti, "那张照片", out minX, out maxX, out lineTop, out lineBottom, out lineMidY))
                        {
                            Vector3 anchorLocal = new Vector3(0f, lineMidY, 0f);
                            srt.anchoredPosition = new Vector2(orig.AnchoredPosition.x, srt.anchoredPosition.y);
                            PlaceStickerAtBioLocalPoint(bioText, detailsRt, srt, anchorLocal, false, true);
                        }
                    }
                    else if (stxt.Contains("还在修车") || stxt.Contains("still fix cars"))
                    {
                        if (TryGetPhraseBoundsInText(parsed, ti, "修车工", out minX, out maxX, out lineTop, out lineBottom, out lineMidY))
                        {
                            Vector3 anchorLocal = new Vector3(0.5f * (minX + maxX), lineBottom - (orig.SizeDelta.y * 0.55f + 4f), 0f);
                            PlaceStickerAtBioLocalPoint(bioText, detailsRt, srt, anchorLocal, true, true);
                        }
                    }
                }
            }
            catch { }
        }

        private static bool TryGetPhraseBoundsInText(
            string parsed,
            TMP_TextInfo ti,
            string phrase,
            out float minX,
            out float maxX,
            out float lineTop,
            out float lineBottom,
            out float lineMidY)
        {
            minX = 0f;
            maxX = 0f;
            lineTop = 0f;
            lineBottom = 0f;
            lineMidY = 0f;

            int idx = parsed.IndexOf(phrase, StringComparison.Ordinal);
            if (idx < 0 || idx + phrase.Length > ti.characterCount || ti.characterInfo == null || ti.lineInfo == null)
            {
                return false;
            }

            int targetLine = ti.characterInfo[idx].lineNumber;
            if (targetLine < 0 || targetLine >= ti.lineCount) return false;

            bool hasChar = false;
            for (int k = idx; k < idx + phrase.Length; k++)
            {
                TMP_CharacterInfo ch = ti.characterInfo[k];
                if (ch.lineNumber != targetLine) break;
                float cMin = Mathf.Min(ch.bottomLeft.x, ch.origin);
                float cMax = Mathf.Max(ch.topRight.x, ch.xAdvance);
                if (!hasChar)
                {
                    minX = cMin;
                    maxX = cMax;
                    hasChar = true;
                }
                else
                {
                    if (cMin < minX) minX = cMin;
                    if (cMax > maxX) maxX = cMax;
                }
            }
            if (!hasChar) return false;

            TMP_LineInfo li = ti.lineInfo[targetLine];
            lineTop = li.ascender;
            lineBottom = li.descender;
            lineMidY = 0.5f * (li.ascender + li.descender);
            return true;
        }

        private static void PlaceStickerAtBioLocalPoint(
            TMP_Text bioText,
            RectTransform detailsRt,
            RectTransform stickerRt,
            Vector3 bioLocalPt,
            bool setX,
            bool setY)
        {
            Vector3 worldPt = bioText.transform.TransformPoint(bioLocalPt);
            Vector3 detailsLocal = detailsRt.InverseTransformPoint(worldPt);
            Vector2 anchorMid = 0.5f * (stickerRt.anchorMin + stickerRt.anchorMax);
            Rect dRect = detailsRt.rect;
            Vector2 anchorInDetails = new Vector2(
                Mathf.Lerp(dRect.xMin, dRect.xMax, anchorMid.x),
                Mathf.Lerp(dRect.yMin, dRect.yMax, anchorMid.y)
            );
            Vector2 targetAnchored = new Vector2(detailsLocal.x - anchorInDetails.x, detailsLocal.y - anchorInDetails.y);
            Vector2 cur = stickerRt.anchoredPosition;
            stickerRt.anchoredPosition = new Vector2(
                setX ? targetAnchored.x : cur.x,
                setY ? targetAnchored.y : cur.y
            );
        }
    }
}
