using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx.Logging;
using Newtonsoft.Json;
using UnityEngine;

namespace TBWSimplifiedChinese
{
    public class RegexRule
    {
        public string pattern;
        public string replacement;
        [NonSerialized]
        public Regex compiled;
    }

    public static class TranslationManager
    {
        private static ManualLogSource _log;
        private static string _translationsDir;
        private static string _untranslatedLogPath;

        private static readonly Dictionary<string, string> _exactMap = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> _ciMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<RegexRule> _patterns = new List<RegexRule>();
        private static readonly Dictionary<string, string> _inkFilePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> _inkCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static readonly ConditionalWeakTable<UnityEngine.Object, string> _originalTexts = new ConditionalWeakTable<UnityEngine.Object, string>();
        private static readonly HashSet<string> _loggedUntranslated = new HashSet<string>(StringComparer.Ordinal);
        private static readonly object _logLock = new object();
        private static bool _untranslatedDirty;

        private static readonly Regex _taggedLabelWithSpaceRegex = new Regex(@"^((?:<[^<>/]+>\s*)+)([^<>\r\n]+?)((?:\s*</[^<>]+>)+\s*<space=[^>]+>[^<>]*)$", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex _leadingInlineTagRegex = new Regex(@"^((?:<(?:sprite|space|voffset|pos|indent|cspace|mspace)(?:\s+[^<>]*|=[^<>]*)?>\s*)+)(.+)$", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex _moveOnSuffixRegex = new Regex(@"^(.+?)(\s+\[move on\])$", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex _addendumDoneRegex = new Regex(@"^([^\r\n]+?):\s*done$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _addendumLeftRegex = new Regex(@"^([^\r\n]+?):\s*(\d+)\s+left$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _mixedCostPrefixRegex = new Regex(@"^(消耗|(?i)Costs)\s+([^\r\n]+)$", RegexOptions.Compiled);
        private static readonly Regex _mixedGainPrefixRegex = new Regex(@"^(获得|(?i)Gain)\s+([^\r\n]+)$", RegexOptions.Compiled);
        private static readonly Regex _statusVerbosePairRegex = new Regex(@"^<b><color=#([0-9A-Fa-f]+)>(.+?)</color></b>(\s+)<color=#([0-9A-Fa-f]+)>(.*?)</color>$", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex _hexColorRegex = new Regex(@"^[0-9A-Fa-f]{6}(?:[0-9A-Fa-f]{2})?$", RegexOptions.Compiled);
        private static readonly Regex _versionBuildRegex = new Regex(@"^20\d\d-\d\d-\d\d", RegexOptions.Compiled);
        private static readonly HashSet<string> _skipCaptureTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "white", "black", "red", "green", "blue", "orange", "yellow", "gray", "grey", "cyan", "magenta"
        };

        private const int MaxLookupDepth = 6;

        [ThreadStatic]
        public static bool SuppressHook;

        public static int InkCount { get { return _inkFilePaths.Count; } }
        public static int StringCount { get { return _exactMap.Count; } }
        public static int PatternCount { get { return _patterns.Count; } }

        public static void Initialize(string pluginDir, ManualLogSource log)
        {
            _log = log;
            _translationsDir = Path.Combine(pluginDir, "translations");
            _untranslatedLogPath = Path.Combine(pluginDir, "untranslated.log");

            LoadStrings();
            LoadPatterns();
            IndexInkScripts();
        }

        private static void LoadStrings()
        {
            string path = Path.Combine(_translationsDir, "strings.json");
            if (!File.Exists(path))
            {
                _log.LogWarning("strings.json not found at: " + path);
                return;
            }
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                Dictionary<string, string> loaded = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
                if (loaded != null)
                {
                    foreach (KeyValuePair<string, string> kv in loaded)
                    {
                        if (string.IsNullOrEmpty(kv.Key) || string.IsNullOrEmpty(kv.Value)) continue;
                        _exactMap[kv.Key] = kv.Value;
                        if (!_ciMap.ContainsKey(kv.Key))
                        {
                            _ciMap[kv.Key] = kv.Value;
                        }
                        string norm = kv.Key.Replace("\r\n", "\n");
                        if (norm != kv.Key && !_exactMap.ContainsKey(norm))
                        {
                            _exactMap[norm] = kv.Value.Replace("\r\n", "\n");
                        }
                        string normNoCr = norm.Replace("\r", "");
                        if (normNoCr != kv.Key)
                        {
                            string valNoCr = kv.Value.Replace("\r\n", "\n").Replace("\r", "");
                            if (!_exactMap.ContainsKey(normNoCr))
                            {
                                _exactMap[normNoCr] = valNoCr;
                            }
                            if (!_ciMap.ContainsKey(normNoCr))
                            {
                                _ciMap[normNoCr] = valNoCr;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _log.LogError("Failed to load strings.json: " + ex.Message);
            }
        }

        private static void LoadPatterns()
        {
            string path = Path.Combine(_translationsDir, "patterns.json");
            if (!File.Exists(path))
            {
                _log.LogWarning("patterns.json not found at: " + path);
                return;
            }
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                List<RegexRule> list = JsonConvert.DeserializeObject<List<RegexRule>>(json);
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        RegexRule r = list[i];
                        if (r == null || string.IsNullOrEmpty(r.pattern) || r.replacement == null) continue;
                        r.compiled = new Regex(r.pattern, RegexOptions.Compiled | RegexOptions.Singleline);
                        _patterns.Add(r);
                    }
                }
            }
            catch (Exception ex)
            {
                _log.LogError("Failed to load patterns.json: " + ex.Message);
            }
        }

        private static void IndexInkScripts()
        {
            string inkDir = Path.Combine(_translationsDir, "ink");
            if (!Directory.Exists(inkDir))
            {
                _log.LogWarning("translations/ink directory not found at: " + inkDir);
                return;
            }
            string[] files = Directory.GetFiles(inkDir, "*.json");
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileNameWithoutExtension(files[i]);
                _inkFilePaths[name] = files[i];
            }
        }

        public static string GetTranslatedInkJson(string dialogName)
        {
            if (string.IsNullOrEmpty(dialogName)) return null;
            string cached;
            if (_inkCache.TryGetValue(dialogName, out cached)) return cached;

            string path;
            if (_inkFilePaths.TryGetValue(dialogName, out path) && File.Exists(path))
            {
                string content = File.ReadAllText(path, Encoding.UTF8);
                _inkCache[dialogName] = content;
                return content;
            }
            return null;
        }

        public static void RememberOriginal(UnityEngine.Object component, string text)
        {
            if (component == null || text == null) return;
            if (ContainsCjk(text)) return;
            if (text.Contains("<alpha=#00>")) return;

            string existing;
            if (!_originalTexts.TryGetValue(component, out existing))
            {
                _originalTexts.Add(component, text);
            }
            else if (existing != text)
            {
                _originalTexts.Remove(component);
                _originalTexts.Add(component, text);
            }
        }

        public static string GetOriginal(UnityEngine.Object component)
        {
            if (component == null) return null;
            string val;
            if (_originalTexts.TryGetValue(component, out val)) return val;
            return null;
        }

        public static bool ContainsCjk(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= '\u4E00' && c <= '\u9FFF') return true;
                if (c >= '\u3400' && c <= '\u4DBF') return true;
            }
            return false;
        }

        private static bool HasAsciiLettersOutsideTags(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '<')
                {
                    int close = text.IndexOf('>', i + 1);
                    if (close > i)
                    {
                        int nextOpen = text.IndexOf('<', i + 1);
                        if (nextOpen < 0 || nextOpen > close)
                        {
                            i = close;
                            continue;
                        }
                    }
                }
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool ShouldSkipTranslation(string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            if (ContainsCjk(text)) return true;
            if (text.Contains("<alpha=#00>")) return true;
            if (!HasAsciiLettersOutsideTags(text)) return true;
            return false;
        }

        public static string Translate(string input)
        {
            if (!Plugin.IsChinese || string.IsNullOrEmpty(input)) return input;
            if (input.Contains("<alpha=#00>")) return input;
            if (!HasAsciiLettersOutsideTags(input)) return input;

            if (ContainsCjk(input))
            {
                string mixedResult;
                if (TryTranslateMixedCjk(input, 0, out mixedResult)) return mixedResult;
                return input;
            }

            string result;
            if (TryLookupSingle(input, 0, out result)) return result;

            if (input.IndexOf('\n') >= 0)
            {
                string multiOut;
                if (TryTranslateMultiline(input.Replace("\r\n", "\n"), 0, out multiOut)) return multiOut;
            }

            RecordUntranslated(input);
            return input;
        }

        private static bool TranslateFragment(string text, int depth, out string output)
        {
            if (ContainsCjk(text))
            {
                return TryTranslateMixedCjk(text, depth, out output);
            }
            return TryLookupSingle(text, depth, out output);
        }

        private static bool IsNonTranslatableCaptureToken(string cap)
        {
            if (string.IsNullOrEmpty(cap)) return true;
            string trimmed = cap.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("#")) return true;
            if (_hexColorRegex.IsMatch(trimmed)) return true;
            if (_skipCaptureTokens.Contains(trimmed)) return true;
            if (_versionBuildRegex.IsMatch(trimmed)) return true;
            if (!HasAsciiLettersOutsideTags(cap)) return true;
            return false;
        }

        private static string ApplyPatternWithCaptureTranslation(RegexRule rule, string norm, Match match, int depth)
        {
            if (depth >= MaxLookupDepth || match.Groups.Count <= 1)
            {
                return rule.compiled.Replace(norm, rule.replacement);
            }

            string[] groupVals = new string[match.Groups.Count];
            groupVals[0] = match.Value;
            for (int g = 1; g < match.Groups.Count; g++)
            {
                string raw = match.Groups[g].Value;
                string translated = raw;
                if (raw != norm && !IsNonTranslatableCaptureToken(raw))
                {
                    string subOut;
                    if (TranslateFragment(raw, depth + 1, out subOut) && !string.IsNullOrEmpty(subOut))
                    {
                        translated = subOut;
                    }
                }
                groupVals[g] = translated;
            }

            string template = rule.replacement;
            StringBuilder sb = new StringBuilder(template.Length + 32);
            int i = 0;
            while (i < template.Length)
            {
                if (template[i] == '$' && i + 1 < template.Length)
                {
                    char next = template[i + 1];
                    if (next == '$')
                    {
                        sb.Append('$');
                        i += 2;
                        continue;
                    }
                    if (next >= '0' && next <= '9')
                    {
                        int j = i + 1;
                        int idx = 0;
                        while (j < template.Length && template[j] >= '0' && template[j] <= '9')
                        {
                            int candidate = idx * 10 + (template[j] - '0');
                            if (candidate >= groupVals.Length && j > i + 1) break;
                            idx = candidate;
                            j++;
                        }
                        if (idx >= 0 && idx < groupVals.Length)
                        {
                            sb.Append(groupVals[idx]);
                            i = j;
                            continue;
                        }
                    }
                }
                sb.Append(template[i]);
                i++;
            }

            string replaced = sb.ToString();
            if (match.Index == 0 && match.Length == norm.Length)
            {
                return replaced;
            }
            return norm.Substring(0, match.Index) + replaced + norm.Substring(match.Index + match.Length);
        }

        private static bool TryStripBalancedOuterTag(string norm, out string openTag, out string inner, out string closeTag)
        {
            openTag = null;
            inner = null;
            closeTag = null;

            if (string.IsNullOrEmpty(norm) || norm.Length < 7 || norm[0] != '<' || norm[norm.Length - 1] != '>')
            {
                return false;
            }

            int openEnd = norm.IndexOf('>');
            if (openEnd <= 1 || norm[1] == '/') return false;

            int nameEnd = 1;
            while (nameEnd < openEnd)
            {
                char c = norm[nameEnd];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                {
                    nameEnd++;
                }
                else
                {
                    break;
                }
            }
            int tagNameLen = nameEnd - 1;
            if (tagNameLen <= 0) return false;
            if (nameEnd < openEnd && norm[nameEnd] != '=' && norm[nameEnd] != ' ') return false;

            string tagName = norm.Substring(1, tagNameLen);
            int closeLen = tagNameLen + 3;
            int closeStart = norm.Length - closeLen;
            if (closeStart <= openEnd) return false;

            string expectedClose = "</" + tagName + ">";
            if (string.Compare(norm, closeStart, expectedClose, 0, closeLen, StringComparison.OrdinalIgnoreCase) != 0)
            {
                return false;
            }

            int depth = 1;
            int pos = openEnd + 1;
            while (pos < closeStart)
            {
                int lt = norm.IndexOf('<', pos);
                if (lt < 0 || lt >= closeStart) break;
                int gt = norm.IndexOf('>', lt + 1);
                if (gt < 0 || gt > closeStart + closeLen) break;

                if (lt + 1 + tagNameLen <= gt)
                {
                    if (norm[lt + 1] == '/' &&
                        lt + 2 + tagNameLen == gt &&
                        string.Compare(norm, lt + 2, tagName, 0, tagNameLen, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        depth--;
                        if (depth <= 0) return false;
                    }
                    else if (norm[lt + 1] != '/' &&
                             lt + 1 + tagNameLen < gt &&
                             string.Compare(norm, lt + 1, tagName, 0, tagNameLen, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        char after = norm[lt + 1 + tagNameLen];
                        if (after == '>' || after == '=' || after == ' ')
                        {
                            depth++;
                        }
                    }
                }
                pos = gt + 1;
            }

            if (depth != 1) return false;
            openTag = norm.Substring(0, openEnd + 1);
            closeTag = norm.Substring(closeStart);
            inner = norm.Substring(openEnd + 1, closeStart - (openEnd + 1));
            return true;
        }

        private static bool TryTranslateWithDecorations(string norm, int depth, out string output)
        {
            output = norm;
            if (depth >= MaxLookupDepth) return false;

            string openTag;
            string inner;
            string closeTag;
            if (TryStripBalancedOuterTag(norm, out openTag, out inner, out closeTag) && !string.IsNullOrEmpty(inner))
            {
                string innerZh;
                if (TranslateFragment(inner, depth + 1, out innerZh) && innerZh != inner)
                {
                    output = openTag + innerZh + closeTag;
                    return true;
                }
            }

            if (TryTranslateMultiSpriteRow(norm, depth, out output)) return true;

            Match sm = _taggedLabelWithSpaceRegex.Match(norm);
            if (sm.Success)
            {
                string innerSpace = sm.Groups[2].Value;
                string innerSpaceZh;
                if (!string.IsNullOrEmpty(innerSpace) && TranslateFragment(innerSpace, depth + 1, out innerSpaceZh) && innerSpaceZh != innerSpace)
                {
                    output = sm.Groups[1].Value + innerSpaceZh + sm.Groups[3].Value;
                    return true;
                }
            }

            if (TryLookupCostClauseList(norm, depth, out output)) return true;

            Match lm = _leadingInlineTagRegex.Match(norm);
            if (lm.Success)
            {
                string rest = lm.Groups[2].Value;
                string restZh;
                if (!string.IsNullOrEmpty(rest) && TranslateFragment(rest, depth + 1, out restZh) && restZh != rest)
                {
                    output = lm.Groups[1].Value + restZh;
                    return true;
                }
            }

            return false;
        }

        private static bool LooksLikeCostClauseList(string text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf(", ", StringComparison.Ordinal) < 0) return false;
            return text.IndexOf("Action", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Mana", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Per Turn", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Per Encounter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("行动点", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("法力", StringComparison.Ordinal) >= 0;
        }

        private static bool TryLookupCostClauseList(string norm, int depth, out string output)
        {
            output = norm;
            if (depth >= MaxLookupDepth || !LooksLikeCostClauseList(norm)) return false;

            string[] parts = norm.Split(new string[] { ", " }, StringSplitOptions.None);
            if (parts.Length < 2 || parts.Length > 5) return false;

            bool anyChanged = false;
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (string.IsNullOrEmpty(part)) return false;
                if (!HasAsciiLettersOutsideTags(part)) continue;

                string partZh;
                if (!TranslateFragment(part, depth + 1, out partZh) || partZh == part) return false;
                parts[i] = partZh;
                anyChanged = true;
            }

            if (!anyChanged) return false;
            output = string.Join("、", parts);
            return true;
        }

        private static readonly Regex _danglingLeadingCloseRegex = new Regex(@"^(?:</(?:color|b|i|size|u|s)>)+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _danglingTrailingOpenRegex = new Regex(@"(?:<(?:color=[^<>]+|b|i|size=[^<>]+|u|s)>)+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _danglingLeadingOpenRegex = new Regex(@"^<(color|b|i|size|u|s)(?:=[^<>]+)?>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _danglingTrailingCloseRegex = new Regex(@"</(color|b|i|size|u|s)>$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _trailingSpaceSepRegex = new Regex(@"((?:\s*<space=[^>]+>\s*|\s+)+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static bool TryTranslateMultiSpriteRow(string norm, int depth, out string output)
        {
            output = norm;
            if (string.IsNullOrEmpty(norm) || depth >= MaxLookupDepth) return false;

            List<int> starts = new List<int>();
            int pos = 0;
            while (pos < norm.Length)
            {
                int idx = norm.IndexOf("<sprite ", pos, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) break;
                starts.Add(idx);
                pos = idx + 8;
            }
            if (starts.Count < 2) return false;

            StringBuilder sb = new StringBuilder(norm.Length + 32);
            bool anyChanged = false;
            if (starts[0] > 0)
            {
                string prefix = norm.Substring(0, starts[0]);
                string prefixSep = "";
                Match psep = _trailingSpaceSepRegex.Match(prefix);
                string prefixCore = prefix;
                if (psep.Success && psep.Index > 0)
                {
                    prefixCore = prefix.Substring(0, psep.Index);
                    prefixSep = psep.Value;
                }
                string prefixZh = prefixCore;
                if (HasAsciiLettersOutsideTags(prefixCore))
                {
                    string tmp;
                    if (TranslateFragment(prefixCore, depth + 1, out tmp) && tmp != prefixCore)
                    {
                        prefixZh = tmp;
                        anyChanged = true;
                    }
                }
                sb.Append(prefixZh);
                sb.Append(prefixSep);
            }

            for (int i = 0; i < starts.Count; i++)
            {
                int segStart = starts[i];
                int segEnd = (i + 1 < starts.Count) ? starts[i + 1] : norm.Length;
                string seg = norm.Substring(segStart, segEnd - segStart);
                string sep = "";
                string segCore = seg;
                if (i + 1 < starts.Count)
                {
                    Match sm = _trailingSpaceSepRegex.Match(seg);
                    if (sm.Success && sm.Index > 0)
                    {
                        segCore = seg.Substring(0, sm.Index);
                        sep = sm.Value;
                    }
                }
                string segZh = segCore;
                if (HasAsciiLettersOutsideTags(segCore))
                {
                    string tmp;
                    if (TranslateFragment(segCore, depth + 1, out tmp) && tmp != segCore)
                    {
                        segZh = tmp;
                        anyChanged = true;
                    }
                }
                sb.Append(segZh);
                sb.Append(sep);
            }

            if (!anyChanged) return false;
            output = sb.ToString();
            return output != norm;
        }

        private static bool TryTranslateLineWithDanglingTags(string line, int depth, out string output)
        {
            output = line;
            if (string.IsNullOrEmpty(line) || depth >= MaxLookupDepth) return false;

            string leading = "";
            string trailing = "";
            string mid = line;

            Match lc = _danglingLeadingCloseRegex.Match(mid);
            if (lc.Success)
            {
                leading = leading + lc.Value;
                mid = mid.Substring(lc.Length);
            }

            Match to = _danglingTrailingOpenRegex.Match(mid);
            if (to.Success)
            {
                trailing = to.Value + trailing;
                mid = mid.Substring(0, mid.Length - to.Length);
            }

            Match lo = _danglingLeadingOpenRegex.Match(mid);
            if (lo.Success)
            {
                string tagName = lo.Groups[1].Value;
                string closeTag = "</" + tagName + ">";
                string afterOpen = mid.Substring(lo.Length);
                if (afterOpen.IndexOf(closeTag, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    leading = leading + lo.Value;
                    mid = afterOpen;
                }
            }

            Match tc = _danglingTrailingCloseRegex.Match(mid);
            if (tc.Success)
            {
                string tagName = tc.Groups[1].Value;
                string beforeClose = mid.Substring(0, mid.Length - tc.Length);
                if (beforeClose.IndexOf("<" + tagName, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    trailing = tc.Value + trailing;
                    mid = beforeClose;
                }
            }

            if (mid == line || string.IsNullOrEmpty(mid) || !HasAsciiLettersOutsideTags(mid))
            {
                return false;
            }

            string midOut;
            if (TranslateFragment(mid, depth + 1, out midOut) && midOut != mid)
            {
                output = leading + midOut + trailing;
                return true;
            }
            return false;
        }

        private static bool TryTranslateMultiline(string norm, int depth, out string output)
        {
            output = norm;
            if (norm.IndexOf('\n') < 0 || depth >= MaxLookupDepth) return false;

            string[] lines = norm.Split('\n');
            bool anyChanged = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line) || !HasAsciiLettersOutsideTags(line)) continue;
                string lineOut;
                if ((TranslateFragment(line, depth + 1, out lineOut) || TryTranslateLineWithDanglingTags(line, depth + 1, out lineOut)) && lineOut != line)
                {
                    lines[i] = lineOut;
                    anyChanged = true;
                }
            }
            if (!anyChanged) return false;
            output = string.Join("\n", lines);
            return true;
        }

        private static string TranslateHeadPrefix(string head, int depth)
        {
            if (depth < MaxLookupDepth && !ContainsCjk(head) && HasAsciiLettersOutsideTags(head))
            {
                string translated;
                if (TryLookupSingle(head, depth + 1, out translated)) return translated;
            }
            return head;
        }

        private static bool TryTranslateStatusVerbosePair(string norm, int depth, out string output)
        {
            output = norm;
            if (depth >= MaxLookupDepth) return false;

            Match svm = _statusVerbosePairRegex.Match(norm);
            if (!svm.Success) return false;

            string headerRaw = svm.Groups[2].Value;
            string descRaw = svm.Groups[5].Value;
            string headerOut = headerRaw;
            string descOut = descRaw;

            if (HasAsciiLettersOutsideTags(headerRaw))
            {
                string hZh;
                if (TranslateFragment(headerRaw, depth + 1, out hZh) && !string.IsNullOrEmpty(hZh)) headerOut = hZh;
            }
            if (HasAsciiLettersOutsideTags(descRaw))
            {
                string dZh;
                if (TranslateFragment(descRaw, depth + 1, out dZh) && !string.IsNullOrEmpty(dZh)) descOut = dZh;
            }

            if (headerOut == headerRaw && descOut == descRaw) return false;

            output = "<b><color=#" + svm.Groups[1].Value + ">" + headerOut + "</color></b>" +
                     svm.Groups[3].Value + "<color=#" + svm.Groups[4].Value + ">" + descOut + "</color>";
            return true;
        }

        private static bool TryTranslateMixedCjk(string input, int depth, out string output)
        {
            output = input;
            if (string.IsNullOrEmpty(input) || depth > MaxLookupDepth) return false;

            string norm = input.Replace("\r\n", "\n");
            if (_exactMap.TryGetValue(norm, out output) || _ciMap.TryGetValue(norm, out output)) return true;

            int start = 0;
            while (start < norm.Length && char.IsWhiteSpace(norm[start])) start++;
            int end = norm.Length - 1;
            while (end >= start && char.IsWhiteSpace(norm[end])) end--;
            if (start > 0 || end < norm.Length - 1)
            {
                string core = norm.Substring(start, end - start + 1);
                string coreZh;
                if (core.Length > 0 && depth < MaxLookupDepth && TryTranslateMixedCjk(core, depth + 1, out coreZh) && coreZh != core)
                {
                    output = norm.Substring(0, start) + coreZh + norm.Substring(end + 1);
                    return true;
                }
                output = input;
                return false;
            }

            if (TryTranslateWithDecorations(norm, depth, out output)) return true;

            Match mm = _moveOnSuffixRegex.Match(norm);
            if (mm.Success)
            {
                output = TranslateHeadPrefix(mm.Groups[1].Value, depth) + " [继续]";
                return output != norm;
            }

            Match dm = _addendumDoneRegex.Match(norm);
            if (dm.Success)
            {
                output = TranslateHeadPrefix(dm.Groups[1].Value, depth) + "：完成";
                return output != norm;
            }

            Match alm = _addendumLeftRegex.Match(norm);
            if (alm.Success)
            {
                output = TranslateHeadPrefix(alm.Groups[1].Value, depth) + "：剩余 " + alm.Groups[2].Value;
                return output != norm;
            }

            if (TryTranslateStatusVerbosePair(norm, depth, out output)) return true;

            Match cm = _mixedCostPrefixRegex.Match(norm);
            if (cm.Success && depth < MaxLookupDepth)
            {
                string body = cm.Groups[2].Value;
                string bodyZh;
                if (TranslateFragment(body, depth + 1, out bodyZh) && bodyZh != body)
                {
                    output = "消耗 " + bodyZh;
                    return true;
                }
            }

            Match gm = _mixedGainPrefixRegex.Match(norm);
            if (gm.Success && depth < MaxLookupDepth)
            {
                string body = gm.Groups[2].Value;
                string bodyZh;
                if (TranslateFragment(body, depth + 1, out bodyZh) && bodyZh != body)
                {
                    output = "获得 " + bodyZh;
                    return true;
                }
            }

            if (TryTranslateMultiline(norm, depth, out output)) return true;

            output = input;
            return false;
        }

        private static bool TryLookupSingle(string input, int depth, out string output)
        {
            if (_exactMap.TryGetValue(input, out output)) return true;

            string norm = input.Replace("\r\n", "\n");
            if (norm != input && _exactMap.TryGetValue(norm, out output)) return true;

            int start = 0;
            while (start < norm.Length && char.IsWhiteSpace(norm[start])) start++;
            int end = norm.Length - 1;
            while (end >= start && char.IsWhiteSpace(norm[end])) end--;
            if (start > 0 || end < norm.Length - 1)
            {
                string core = norm.Substring(start, end - start + 1);
                string coreZh;
                if (_exactMap.TryGetValue(core, out coreZh) ||
                    _ciMap.TryGetValue(core, out coreZh) ||
                    (core.Length > 0 && depth < MaxLookupDepth && TryLookupSingle(core, depth + 1, out coreZh)))
                {
                    output = norm.Substring(0, start) + coreZh + norm.Substring(end + 1);
                    return true;
                }
                output = input;
                return false;
            }

            if (_ciMap.TryGetValue(norm, out output)) return true;

            for (int i = 0; i < _patterns.Count; i++)
            {
                RegexRule r = _patterns[i];
                Match m = r.compiled.Match(norm);
                if (m.Success)
                {
                    output = ApplyPatternWithCaptureTranslation(r, norm, m, depth);
                    if (output != norm) return true;
                }
            }

            if (TryTranslateStatusVerbosePair(norm, depth, out output)) return true;
            if (TryTranslateWithDecorations(norm, depth, out output)) return true;

            output = input;
            return false;
        }

        public static void RecordUntranslated(string text)
        {
            if (Plugin.LogUntranslatedConfig == null || !Plugin.LogUntranslatedConfig.Value) return;
            if (string.IsNullOrEmpty(text)) return;
            string clean = text.Replace("\r\n", "\\n").Replace("\n", "\\n").Trim();
            if (clean.Length <= 1 || clean.Length > 400) return;

            lock (_logLock)
            {
                if (_loggedUntranslated.Contains(clean)) return;
                _loggedUntranslated.Add(clean);
                _untranslatedDirty = true;
            }
        }

        public static void FlushUntranslatedIfDirty()
        {
            if (!_untranslatedDirty) return;
            FlushUntranslated();
        }

        public static void FlushUntranslated()
        {
            if (string.IsNullOrEmpty(_untranslatedLogPath)) return;
            lock (_logLock)
            {
                _untranslatedDirty = false;
                if (_loggedUntranslated.Count == 0) return;
                try
                {
                    List<string> sorted = new List<string>(_loggedUntranslated);
                    sorted.Sort(StringComparer.Ordinal);
                    File.WriteAllLines(_untranslatedLogPath, sorted.ToArray(), Encoding.UTF8);
                }
                catch { }
            }
        }
    }
}
