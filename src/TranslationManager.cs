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

        private static readonly Regex _outerTagRegex = new Regex(@"^((?:<[^<>]+>\s*)+)(.*?)((?:\s*</[^<>]+>)+)$", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex _taggedLabelWithSpaceRegex = new Regex(@"^((?:<[^<>/]+>\s*)+)([^<>\r\n]+?)((?:\s*</[^<>]+>)+\s*<space=[^>]+>.*)$", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex _versionBuildRegex = new Regex(@"^20\d\d-\d\d-\d\d", RegexOptions.Compiled);
        private static readonly HashSet<string> _skipCaptureTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "white", "black", "red", "green", "blue", "orange", "yellow", "gray", "grey", "cyan", "magenta"
        };

        private const int MaxLookupDepth = 2;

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

        private static bool ShouldSkipTranslation(string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            if (ContainsCjk(text)) return true;
            if (text.Contains("<alpha=#00>")) return true;

            bool hasLetter = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                {
                    hasLetter = true;
                    break;
                }
            }
            if (!hasLetter) return true;

            string stripped = Regex.Replace(text, @"<[^<>]+>", "").Trim();
            if (string.IsNullOrEmpty(stripped)) return true;
            bool strippedHasLetter = false;
            for (int i = 0; i < stripped.Length; i++)
            {
                char c = stripped[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))
                {
                    strippedHasLetter = true;
                    break;
                }
            }
            if (!strippedHasLetter) return true;

            return false;
        }

        public static string Translate(string input)
        {
            if (!Plugin.IsChinese) return input;
            if (ShouldSkipTranslation(input)) return input;

            string result;
            if (TryLookupSingle(input, 0, out result)) return result;

            if (input.IndexOf('\n') >= 0)
            {
                string[] lines = input.Replace("\r\n", "\n").Split('\n');
                bool anyChanged = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string lineOut;
                    if (!string.IsNullOrEmpty(lines[i]) && TryLookupSingle(lines[i], 0, out lineOut))
                    {
                        lines[i] = lineOut;
                        anyChanged = true;
                    }
                }
                if (anyChanged) return string.Join("\n", lines);
            }

            RecordUntranslated(input);
            return input;
        }

        private static bool ShouldSkipCaptureTranslation(string cap)
        {
            if (string.IsNullOrEmpty(cap)) return true;
            string trimmed = cap.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("#")) return true;
            if (_skipCaptureTokens.Contains(trimmed)) return true;
            if (_versionBuildRegex.IsMatch(trimmed)) return true;
            if (ShouldSkipTranslation(cap)) return true;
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
                if (!ShouldSkipCaptureTranslation(raw))
                {
                    string subOut;
                    if (TryLookupSingle(raw, depth + 1, out subOut) && !string.IsNullOrEmpty(subOut))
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
                if (_exactMap.TryGetValue(core, out coreZh) || _ciMap.TryGetValue(core, out coreZh))
                {
                    output = norm.Substring(0, start) + coreZh + norm.Substring(end + 1);
                    return true;
                }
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

            Match tm = _outerTagRegex.Match(norm);
            if (tm.Success)
            {
                string inner = tm.Groups[2].Value;
                string innerZh;
                if (!string.IsNullOrEmpty(inner) && depth < MaxLookupDepth && TryLookupSingle(inner, depth + 1, out innerZh))
                {
                    output = tm.Groups[1].Value + innerZh + tm.Groups[3].Value;
                    return true;
                }
            }

            Match sm = _taggedLabelWithSpaceRegex.Match(norm);
            if (sm.Success)
            {
                string inner = sm.Groups[2].Value;
                string innerZh;
                if (!string.IsNullOrEmpty(inner) && depth < MaxLookupDepth && TryLookupSingle(inner, depth + 1, out innerZh))
                {
                    output = sm.Groups[1].Value + innerZh + sm.Groups[3].Value;
                    return true;
                }
            }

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
