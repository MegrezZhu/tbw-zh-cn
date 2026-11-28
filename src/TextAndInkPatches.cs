using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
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

        // Reflection fields for SpeechBubble and WordByWordText
        private static readonly FieldInfo SbWordsField = typeof(SpeechBubble).GetField("words", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SbWordIndexField = typeof(SpeechBubble).GetField("wordIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SbBuilderField = typeof(SpeechBubble).GetField("builder", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SbConstantSizeField = typeof(SpeechBubble).GetField("constantSize", BindingFlags.Static | BindingFlags.NonPublic);
        private static readonly FieldInfo SbTextField = typeof(SpeechBubble).GetField("text", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SbWordTimerField = typeof(SpeechBubble).GetField("wordTimer", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SbEventualTextField = typeof(SpeechBubble).GetField("eventualText", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo WbwWordsField = typeof(WordByWordText).GetField("words", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo WbwWordIndexField = typeof(WordByWordText).GetField("wordIndex", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo WbwTextField = typeof(WordByWordText).GetField("text", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo WbwEventualTextField = typeof(WordByWordText).GetField("eventualText", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo WbwLinebreakField = typeof(WordByWordText).GetField("linebreakPlaceholder", BindingFlags.Instance | BindingFlags.NonPublic);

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
            if (!TranslationManager.ContainsCjk(_text))
            {
                _text = TranslationManager.Translate(_text);
            }
        }

        [HarmonyPatch(typeof(SpeechBubble), "SetText", new Type[] { typeof(string), typeof(bool), typeof(SpeechBubble.TextSpeed), typeof(AudioClip) })]
        [HarmonyPostfix]
        private static void PostfixSpeechBubbleSetText(SpeechBubble __instance, string _text, bool _instant)
        {
            if (__instance == null || _instant || string.IsNullOrEmpty(_text)) return;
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
                    sb.Append(token);
                    if (i == wordIndex && constantSize)
                    {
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
                if (!string.IsNullOrEmpty(ev) && !TranslationManager.ContainsCjk(ev))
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
                if (!string.IsNullOrEmpty(lb))
                {
                    ev = ev.Replace(lb, "\n");
                    if (WbwEventualTextField != null) WbwEventualTextField.SetValue(__instance, ev);
                }
                if (WbwWordsField != null)
                {
                    string[] tokens = TokenizeCjkForTypewriter(ev, lb != null ? lb.Trim() : "<br>");
                    WbwWordsField.SetValue(__instance, tokens);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(WordByWordText), "Update")]
        [HarmonyPrefix]
        private static void PrefixWordByWordUpdate(WordByWordText __instance, ref string __state)
        {
            __state = null;
            if (!GetCjkFlag(__instance)) return;
            // WordByWordText.Update appends " " after each word; strip the single space afterwards if added for CJK
            TMP_Text tm = WbwTextField != null ? (WbwTextField.GetValue(__instance) as TMP_Text) : null;
            if (tm != null) __state = tm.text;
        }

        [HarmonyPatch(typeof(WordByWordText), "Update")]
        [HarmonyPostfix]
        private static void PostfixWordByWordUpdate(WordByWordText __instance, string __state)
        {
            if (__state == null || !GetCjkFlag(__instance)) return;
            try
            {
                TMP_Text tm = WbwTextField != null ? (WbwTextField.GetValue(__instance) as TMP_Text) : null;
                if (tm == null) return;
                string cur = tm.text;
                if (cur != __state && cur.EndsWith(" ") && cur.Length >= 2)
                {
                    char prev = cur[cur.Length - 2];
                    if (prev > 127 || prev == '\n')
                    {
                        TranslationManager.SuppressHook = true;
                        try { tm.text = cur.Substring(0, cur.Length - 1); }
                        finally { TranslationManager.SuppressHook = false; }
                    }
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

            TranslationManager.RememberOriginal(__instance, value);
            if (__instance.font != null)
            {
                FontPatch.AttachFallbackToFont(__instance.font);
            }
            if (Plugin.IsChinese)
            {
                value = TranslationManager.Translate(value);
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

            TranslationManager.RememberOriginal(__instance, sourceText);
            if (__instance.font != null)
            {
                FontPatch.AttachFallbackToFont(__instance.font);
            }
            if (Plugin.IsChinese)
            {
                sourceText = TranslationManager.Translate(sourceText);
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

            TranslationManager.RememberOriginal(__instance, sourceText);
            if (__instance.font != null)
            {
                FontPatch.AttachFallbackToFont(__instance.font);
            }
            if (Plugin.IsChinese)
            {
                sourceText = TranslationManager.Translate(sourceText);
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
                value = TranslationManager.Translate(value);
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
            bool strippedForeignSubMesh = SanitizeSubTextObjectsAny(tmp);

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
                target = TranslationManager.Translate(cur);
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
                target = TranslationManager.Translate(cur);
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

        private static bool IsCjkChar(char c)
        {
            return (c >= '\u4E00' && c <= '\u9FFF') ||
                   (c >= '\u3400' && c <= '\u4DBF') ||
                   (c >= '\u3000' && c <= '\u303F') ||
                   (c >= '\uFF00' && c <= '\uFFEF');
        }

        private static bool IsClosingPunct(char c)
        {
            return c == '，' || c == '。' || c == '！' || c == '？' || c == '：' || c == '；' ||
                   c == '、' || c == '”' || c == '’' || c == '）' || c == '》' || c == '」' ||
                   c == '…' || c == '.' || c == ',' || c == '!' || c == '?' || c == ':' || c == ';';
        }

        private static string[] TokenizeCjkForTypewriter(string text, string specialLinebreakToken)
        {
            List<string> tokens = new List<string>();
            int i = 0;
            int len = text.Length;
            while (i < len)
            {
                // Preserve rich-text tags as part of the next or standalone token
                if (text[i] == '<')
                {
                    int close = text.IndexOf('>', i);
                    if (close > i)
                    {
                        string tag = text.Substring(i, close - i + 1);
                        if (tag == "<br>" && !string.IsNullOrEmpty(specialLinebreakToken))
                        {
                            tokens.Add(specialLinebreakToken);
                        }
                        else if (tokens.Count > 0 && tag.StartsWith("</"))
                        {
                            tokens[tokens.Count - 1] = tokens[tokens.Count - 1] + tag;
                        }
                        else
                        {
                            // Attach opening tag to following character token if possible
                            tokens.Add(tag);
                        }
                        i = close + 1;
                        continue;
                    }
                }

                if (text[i] == '\n')
                {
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
                    tokens.Add(specialLinebreakToken);
                    i += specialLinebreakToken.Length;
                    continue;
                }

                if (IsCjkChar(text[i]))
                {
                    int start = i;
                    i++;
                    // Include 1 extra CJK char (2-char cadence) + any trailing closing punctuation
                    if (i < len && IsCjkChar(text[i]) && !IsClosingPunct(text[i]))
                    {
                        i++;
                    }
                    while (i < len && IsClosingPunct(text[i]))
                    {
                        i++;
                    }
                    string tok = text.Substring(start, i - start);
                    if (tokens.Count > 0 && tokens[tokens.Count - 1].StartsWith("<") && !tokens[tokens.Count - 1].StartsWith("</") && !tokens[tokens.Count - 1].EndsWith("<br>"))
                    {
                        tokens[tokens.Count - 1] = tokens[tokens.Count - 1] + tok;
                    }
                    else
                    {
                        tokens.Add(tok);
                    }
                    continue;
                }

                // ASCII word / number / whitespace chunk
                int wStart = i;
                while (i < len && !IsCjkChar(text[i]) && text[i] != '<' && text[i] != '\n' && text[i] != '\r')
                {
                    if (text[i] == ' ')
                    {
                        i++;
                        break;
                    }
                    i++;
                }
                string asciiTok = text.Substring(wStart, i - wStart);
                if (tokens.Count > 0 && tokens[tokens.Count - 1].StartsWith("<") && !tokens[tokens.Count - 1].StartsWith("</"))
                {
                    tokens[tokens.Count - 1] = tokens[tokens.Count - 1] + asciiTok;
                }
                else
                {
                    tokens.Add(asciiTok);
                }
            }
            return tokens.ToArray();
        }
    }
}
