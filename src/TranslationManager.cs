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

        private const int MaxTranslateCacheEntries = 8192;
        private const byte LogStatusNone = 0;
        private const byte LogStatusMiss = 1;
        private const byte LogStatusPartial = 2;
        private static readonly Dictionary<string, string> _translateCache = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, byte> _translateCacheStatus = new Dictionary<string, byte>(StringComparer.Ordinal);
        private static readonly object _cacheLock = new object();

        private static readonly ConditionalWeakTable<UnityEngine.Object, string> _originalTexts = new ConditionalWeakTable<UnityEngine.Object, string>();
        private static readonly HashSet<string> _loggedUntranslated = new HashSet<string>(StringComparer.Ordinal);
        private static readonly object _logLock = new object();
        private static bool _untranslatedDirty;

        private static readonly Regex _nobrTagRegex = new Regex(@"</?nobr>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _literalNoneRegex = new Regex(@"<none>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _spriteTagStartRegex = new Regex(@"<sprite(?:\s|=)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _taggedLabelWithSpaceRegex = new Regex(@"^((?:<[^<>/]+>\s*)+)([^<>\r\n]+?)((?:\s*</[^<>]+>)+\s*<space=[^>]+>[^<>]*)$", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex _leadingInlineTagRegex = new Regex(@"^((?:<(?:sprite|space|voffset|pos|indent|cspace|mspace)(?:\s+[^<>]*|=[^<>]*)?>\s*)+)(.+)$", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);

        private static readonly Regex _coloredSpeakerPrefixRegex = new Regex(@"^((?:<b>\s*)?<color=[^<>]+>)\s*(Zan|Jen|Banks|Dall|Rion|Liv|赞恩|珍|班克斯|达尔|莱昂|丽芙)\s*([:：])\s*(</color>(?:\s*</b>)?)\s*(.+)$", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex _coloredSpeakerOutsideColonRegex = new Regex(@"^((?:<b>\s*)?<color=[^<>]+>)\s*(Zan|Jen|Banks|Dall|Rion|Liv|赞恩|珍|班克斯|达尔|莱昂|丽芙)\s*(</color>(?:\s*</b>)?)\s*([:：])\s*(.+)$", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex _plainSpeakerPrefixRegex = new Regex(@"^(?:(Zan|Jen|Banks|Dall|Rion|Liv)\s*(:)\s+|(赞恩|珍|班克斯|达尔|莱昂|丽芙)\s*([:：])\s*)(.+)$", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex _annotationEchoRegex = new Regex(@"^(?:\(([^()\r\n]+)\)\s+|（([^（）\r\n]+)）\s*)(.+)$", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex _confirmSuffixRegex = new Regex(@"^([^\r\n]+?)\s*-\s*Confirm\?$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _coloredPrefixTwoPartRegex = new Regex(@"^(<color=[^<>]+>)([^<>\r\n]+?)(</color>)(\s{2,})([^\r\n]+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _trailingParenAsciiRegex = new Regex(@"^([^\r\n]+?)\s+\(([^\r\n()]+)\)$", RegexOptions.Compiled);
        private static readonly Regex _trailingParenFullwidthRegex = new Regex(@"^([^\r\n]+?)\s*（([^\r\n（）]+)）$", RegexOptions.Compiled);

        private static readonly Regex _moveOnSuffixRegex = new Regex(@"^(.+?)(\s+\[move on\])$", RegexOptions.Compiled | RegexOptions.Singleline);
        private static readonly Regex _addendumDoneRegex = new Regex(@"^([^\r\n]+?):\s*done$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _addendumLeftRegex = new Regex(@"^([^\r\n]+?):\s*(\d+)\s+left$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _mixedCostPrefixRegex = new Regex(@"^(消耗|(?i)Costs)\s+([^\r\n]+)$", RegexOptions.Compiled);
        private static readonly Regex _mixedGainPrefixRegex = new Regex(@"^(获得|(?i)Gain)\s+([^\r\n]+)$", RegexOptions.Compiled);
        private static readonly Regex _statusVerbosePairRegex = new Regex(@"^<b><color=([^<>]+)>(.+?)</color></b>(\s+)<color=([^<>]+)>(.*?)</color>$", RegexOptions.Compiled | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        private static readonly Regex _hexColorRegex = new Regex(@"^[0-9A-Fa-f]{6}(?:[0-9A-Fa-f]{2})?$", RegexOptions.Compiled);
        private static readonly Regex _versionBuildRegex = new Regex(@"^20\d\d-\d\d-\d\d", RegexOptions.Compiled);

        private static readonly Regex _danglingLeadingCloseRegex = new Regex(@"^(?:</(?:color|b|i|size|u|s|alpha|mark|align)>)+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _danglingTrailingOpenRegex = new Regex(@"(?:<(?:color=[^<>]+|b|i|size=[^<>]+|u|s|alpha=[^<>]+|mark=[^<>]+|align=[^<>]+)>)+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _danglingLeadingOpenRegex = new Regex(@"^<(color|b|i|size|u|s|alpha|mark|align)(?:=[^<>]+)?>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _danglingTrailingCloseRegex = new Regex(@"</(color|b|i|size|u|s|alpha|mark|align)>$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex _trailingSpaceSepRegex = new Regex(@"((?:\s*<space=[^>]+>\s*|\s+)+)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly HashSet<string> _skipCaptureTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "white", "black", "red", "green", "blue", "orange", "yellow", "gray", "grey", "cyan", "magenta"
        };

        private static readonly Dictionary<string, string> _speakerFallbackMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Zan", "赞恩" },
            { "Jen", "珍" },
            { "Banks", "班克斯" },
            { "Dall", "达尔" },
            { "Rion", "莱昂" },
            { "Liv", "丽芙" }
        };

        private static readonly HashSet<string> _residualEnglishAllowlist = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "HUD", "Mac-10", "WIZ-TAC", "Defenestrate", "FPS", "OK", "XP", "MP", "HP",
            "BepInEx", "Steam", "Unity", "DPI", "USB", "AI", "UI", "LKennedy", "Philidor77"
        };

        private const int MaxLookupDepth = 10;
        private const int MaxUntranslatedLogLength = 4000;

        [ThreadStatic]
        public static bool SuppressHook;

        [ThreadStatic]
        public static bool SuppressUntranslatedLog;

        public static int InkCount { get { return _inkFilePaths.Count; } }
        public static int StringCount { get { return _exactMap.Count; } }
        public static int PatternCount { get { return _patterns.Count; } }

        public static void Initialize(string pluginDir, ManualLogSource log)
        {
            _log = log;
            _translationsDir = Path.Combine(pluginDir, "translations");
            _untranslatedLogPath = Path.Combine(pluginDir, "untranslated.log");

            _exactMap.Clear();
            _ciMap.Clear();
            _patterns.Clear();
            _inkFilePaths.Clear();
            _inkCache.Clear();

            lock (_cacheLock)
            {
                _translateCache.Clear();
                _translateCacheStatus.Clear();
            }

            lock (_logLock)
            {
                _loggedUntranslated.Clear();
                _untranslatedDirty = false;
            }

            LoadExistingUntranslatedLog();
            LoadStrings();
            LoadPatterns();
            IndexInkScripts();
        }

        private static void LoadStrings()
        {
            string path = Path.Combine(_translationsDir, "strings.json");
            if (!File.Exists(path))
            {
                if (_log != null) _log.LogWarning("strings.json not found at: " + path);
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
                if (_log != null) _log.LogError("Failed to load strings.json: " + ex.Message);
            }
        }

        private static void LoadPatterns()
        {
            string path = Path.Combine(_translationsDir, "patterns.json");
            if (!File.Exists(path))
            {
                if (_log != null) _log.LogWarning("patterns.json not found at: " + path);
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
                if (_log != null) _log.LogError("Failed to load patterns.json: " + ex.Message);
            }
        }

        private static void IndexInkScripts()
        {
            string inkDir = Path.Combine(_translationsDir, "ink");
            if (!Directory.Exists(inkDir))
            {
                if (_log != null) _log.LogWarning("translations/ink directory not found at: " + inkDir);
                return;
            }
            string[] files = Directory.GetFiles(inkDir, "*.json");
            for (int i = 0; i < files.Length; i++)
            {
                string name = Path.GetFileNameWithoutExtension(files[i]);
                _inkFilePaths[name] = files[i];
            }
        }

        private static void LoadExistingUntranslatedLog()
        {
            if (string.IsNullOrEmpty(_untranslatedLogPath) || !File.Exists(_untranslatedLogPath)) return;
            try
            {
                string[] lines = File.ReadAllLines(_untranslatedLogPath, Encoding.UTF8);
                lock (_logLock)
                {
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i];
                        if (string.IsNullOrEmpty(line)) continue;
                        string trimmed = line.Trim();
                        if (trimmed.Length > 0)
                        {
                            _loggedUntranslated.Add(trimmed);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (_log != null) _log.LogWarning("Failed to load existing untranslated.log: " + ex.Message);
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

        private static int CountCjkChars(string s)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            int count = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if ((c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF'))
                {
                    count++;
                }
            }
            return count;
        }

        private static bool IsAsciiLetter(char c)
        {
            return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        }

        private static bool IsAsciiAlnum(char c)
        {
            return IsAsciiLetter(c) || (c >= '0' && c <= '9');
        }

        private static bool IsLiteralNoneTagAt(string text, int start, int close)
        {
            return close - start == 5 &&
                   string.Compare(text, start, "<none>", 0, 6, StringComparison.OrdinalIgnoreCase) == 0;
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
                            if (IsLiteralNoneTagAt(text, i, close))
                            {
                                return true;
                            }
                            i = close;
                            continue;
                        }
                    }
                }
                if (IsAsciiLetter(c))
                {
                    return true;
                }
            }
            return false;
        }

        private static int CountAsciiLettersOutsideTags(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            int count = 0;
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
                            if (IsLiteralNoneTagAt(text, i, close))
                            {
                                count += 4;
                            }
                            i = close;
                            continue;
                        }
                    }
                }
                if (IsAsciiLetter(c))
                {
                    count++;
                }
            }
            return count;
        }

        private static bool HasAsciiQuoteOutsideTags(string text)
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
                if (c == '"') return true;
            }
            return false;
        }

        private static bool HasResidualEnglishWord(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            int i = 0;
            int len = text.Length;
            while (i < len)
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
                            if (IsLiteralNoneTagAt(text, i, close))
                            {
                                return true;
                            }
                            i = close + 1;
                            continue;
                        }
                    }
                }

                if (IsAsciiAlnum(c))
                {
                    int start = i;
                    int letters = IsAsciiLetter(c) ? 1 : 0;
                    i++;
                    while (i < len)
                    {
                        char cur = text[i];
                        if (IsAsciiAlnum(cur))
                        {
                            if (IsAsciiLetter(cur)) letters++;
                            i++;
                        }
                        else if ((cur == '-' || cur == '\'') && i + 1 < len && IsAsciiAlnum(text[i + 1]))
                        {
                            i++;
                        }
                        else
                        {
                            break;
                        }
                    }

                    if (letters >= 3)
                    {
                        string token = text.Substring(start, i - start);
                        if (!_residualEnglishAllowlist.Contains(token))
                        {
                            return true;
                        }
                    }
                    continue;
                }
                i++;
            }
            return false;
        }

        private static bool IsAllowlistedOnly(string text)
        {
            if (string.IsNullOrEmpty(text)) return true;
            int i = 0;
            int len = text.Length;
            bool sawWord = false;
            while (i < len)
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
                            if (IsLiteralNoneTagAt(text, i, close))
                            {
                                return false;
                            }
                            i = close + 1;
                            continue;
                        }
                    }
                }

                if (IsAsciiAlnum(c))
                {
                    int start = i;
                    int letters = IsAsciiLetter(c) ? 1 : 0;
                    i++;
                    while (i < len)
                    {
                        char cur = text[i];
                        if (IsAsciiAlnum(cur))
                        {
                            if (IsAsciiLetter(cur)) letters++;
                            i++;
                        }
                        else if ((cur == '-' || cur == '\'') && i + 1 < len && IsAsciiAlnum(text[i + 1]))
                        {
                            i++;
                        }
                        else
                        {
                            break;
                        }
                    }

                    if (letters > 0)
                    {
                        sawWord = true;
                        string token = text.Substring(start, i - start);
                        if (!_residualEnglishAllowlist.Contains(token))
                        {
                            return false;
                        }
                    }
                    continue;
                }
                i++;
            }
            return sawWord;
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

            string cachedOut;
            byte cachedStatus = LogStatusNone;
            bool foundInCache = false;
            lock (_cacheLock)
            {
                if (_translateCache.TryGetValue(input, out cachedOut))
                {
                    foundInCache = true;
                    _translateCacheStatus.TryGetValue(input, out cachedStatus);
                }
            }
            if (foundInCache)
            {
                if (cachedStatus != LogStatusNone && !SuppressUntranslatedLog &&
                    Plugin.LogUntranslatedConfig != null && Plugin.LogUntranslatedConfig.Value)
                {
                    RecordUntranslatedInternal(input, cachedOut, cachedStatus == LogStatusPartial);
                }
                return cachedOut;
            }

            bool hadCjk = ContainsCjk(input);
            string output;
            bool matched;
            if (hadCjk)
            {
                matched = TryTranslateMixedCjk(input, 0, out output);
            }
            else
            {
                matched = TryLookupSingle(input, 0, out output);
                if (!matched && input.IndexOf('\n') >= 0)
                {
                    matched = TryTranslateMultiline(input.Replace("\r\n", "\n"), 0, out output);
                }
            }

            if (!matched || string.IsNullOrEmpty(output))
            {
                output = input;
            }

            byte logStatus = LogStatusNone;
            if (!hadCjk && !matched)
            {
                if (!IsAllowlistedOnly(input))
                {
                    logStatus = LogStatusMiss;
                }
            }
            else if (HasResidualEnglishWord(output))
            {
                logStatus = LogStatusPartial;
            }

            lock (_cacheLock)
            {
                if (_translateCache.Count >= MaxTranslateCacheEntries)
                {
                    _translateCache.Clear();
                    _translateCacheStatus.Clear();
                }
                _translateCache[input] = output;
                _translateCacheStatus[input] = logStatus;
            }

            if (logStatus != LogStatusNone && !SuppressUntranslatedLog &&
                Plugin.LogUntranslatedConfig != null && Plugin.LogUntranslatedConfig.Value)
            {
                RecordUntranslatedInternal(input, output, logStatus == LogStatusPartial);
            }

            return output;
        }

        private static bool TranslateFragment(string text, int depth, out string output)
        {
            if (string.IsNullOrEmpty(text) || depth > MaxLookupDepth)
            {
                output = text;
                return false;
            }
            if (ContainsCjk(text))
            {
                return TryTranslateMixedCjk(text, depth, out output);
            }
            if (TryLookupSingle(text, depth, out output)) return true;
            if (text.IndexOf('\n') >= 0)
            {
                if (TryTranslateMultiline(text.Replace("\r\n", "\n"), depth, out output)) return true;
            }
            output = text;
            return false;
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
                if (IsAsciiLetter(c))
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
                             lt + 1 + tagNameLen <= gt &&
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

            // (a) Transparent inline <nobr> / </nobr> stripping during lookup
            if (norm.IndexOf("<nobr>", StringComparison.OrdinalIgnoreCase) >= 0 ||
                norm.IndexOf("</nobr>", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string withoutNobr = _nobrTagRegex.Replace(norm, string.Empty);
                if (withoutNobr != norm && !string.IsNullOrEmpty(withoutNobr))
                {
                    string nobrZh;
                    if (TranslateFragment(withoutNobr, depth + 1, out nobrZh) && nobrZh != withoutNobr)
                    {
                        output = nobrZh;
                        return true;
                    }
                }
            }

            // Balanced outer rich-text tag peeling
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

            // (b) Outer literal double-quote wrapper "<inner>" -> “<translated>”
            if (norm.Length >= 3 && norm[0] == '"' && norm[norm.Length - 1] == '"')
            {
                string quotedInner = norm.Substring(1, norm.Length - 2);
                if (!string.IsNullOrEmpty(quotedInner) && !HasAsciiQuoteOutsideTags(quotedInner))
                {
                    string quotedZh;
                    if (TranslateFragment(quotedInner, depth + 1, out quotedZh) && quotedZh != quotedInner)
                    {
                        if (quotedZh.StartsWith("\u201C", StringComparison.Ordinal) &&
                            quotedZh.EndsWith("\u201D", StringComparison.Ordinal))
                        {
                            output = quotedZh;
                        }
                        else
                        {
                            output = "\u201C" + quotedZh + "\u201D";
                        }
                        return true;
                    }
                }
            }

            // Multi-sprite row splitting (skip cost clause lists so Cost/Gain rules stay intact)
            if (!LooksLikeCostClauseList(norm) && !norm.StartsWith("Costs ", StringComparison.OrdinalIgnoreCase))
            {
                if (TryTranslateMultiSpriteRow(norm, depth, out output)) return true;
            }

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

        private static string ResolveSpeakerName(string rawName, out bool changed)
        {
            changed = false;
            if (string.IsNullOrEmpty(rawName)) return rawName;
            if (ContainsCjk(rawName)) return rawName;

            string mapped;
            if (_ciMap.TryGetValue(rawName, out mapped) && !string.IsNullOrEmpty(mapped))
            {
                changed = mapped != rawName;
                return mapped;
            }
            if (_speakerFallbackMap.TryGetValue(rawName, out mapped))
            {
                changed = mapped != rawName;
                return mapped;
            }
            return rawName;
        }

        private static bool TryTranslateSpeakerPrefix(string norm, int depth, out string output)
        {
            output = norm;
            if (depth >= MaxLookupDepth) return false;

            Match cm = _coloredSpeakerPrefixRegex.Match(norm);
            if (cm.Success)
            {
                string openTag = cm.Groups[1].Value;
                string speakerRaw = cm.Groups[2].Value;
                string colonRaw = cm.Groups[3].Value;
                string closeTag = cm.Groups[4].Value;
                string rest = cm.Groups[5].Value;

                bool speakerChanged;
                string speakerZh = ResolveSpeakerName(speakerRaw, out speakerChanged);
                bool colonChanged = colonRaw != "：";
                string restZh = rest;
                bool restChanged = false;

                if (HasAsciiLettersOutsideTags(rest))
                {
                    string tmp;
                    if (TranslateFragment(rest, depth + 1, out tmp) && tmp != rest)
                    {
                        restZh = tmp;
                        restChanged = true;
                    }
                }

                if (speakerChanged || colonChanged || restChanged)
                {
                    output = openTag + speakerZh + "：" + closeTag + restZh;
                    return output != norm;
                }
                return false;
            }

            Match co = _coloredSpeakerOutsideColonRegex.Match(norm);
            if (co.Success)
            {
                string openTag = co.Groups[1].Value;
                string speakerRaw = co.Groups[2].Value;
                string closeTag = co.Groups[3].Value;
                string colonRaw = co.Groups[4].Value;
                string rest = co.Groups[5].Value;

                bool speakerChanged;
                string speakerZh = ResolveSpeakerName(speakerRaw, out speakerChanged);
                bool colonChanged = colonRaw != "：";
                string restZh = rest;
                bool restChanged = false;

                if (HasAsciiLettersOutsideTags(rest))
                {
                    string tmp;
                    if (TranslateFragment(rest, depth + 1, out tmp) && tmp != rest)
                    {
                        restZh = tmp;
                        restChanged = true;
                    }
                }

                if (speakerChanged || colonChanged || restChanged)
                {
                    output = openTag + speakerZh + closeTag + "：" + restZh;
                    return output != norm;
                }
                return false;
            }

            Match pm = _plainSpeakerPrefixRegex.Match(norm);
            if (pm.Success)
            {
                bool isEnglishSpeaker = pm.Groups[1].Success;
                string speakerRaw = isEnglishSpeaker ? pm.Groups[1].Value : pm.Groups[3].Value;
                string colonRaw = isEnglishSpeaker ? pm.Groups[2].Value : pm.Groups[4].Value;
                string rest = pm.Groups[5].Value;

                bool speakerChanged;
                string speakerZh = ResolveSpeakerName(speakerRaw, out speakerChanged);
                bool colonChanged = colonRaw != "：";
                string restZh = rest;
                bool restChanged = false;

                if (HasAsciiLettersOutsideTags(rest))
                {
                    string tmp;
                    if (TranslateFragment(rest, depth + 1, out tmp) && tmp != rest)
                    {
                        restZh = tmp;
                        restChanged = true;
                    }
                }

                if (speakerChanged || colonChanged || restChanged)
                {
                    output = speakerZh + "：" + restZh;
                    return output != norm;
                }
                return false;
            }

            return false;
        }

        private static bool TryTranslateStructural(string norm, int depth, out string output)
        {
            output = norm;
            if (depth >= MaxLookupDepth) return false;

            // (c) Character/speaker prefix wrapper: <color=...>Char:</color> <rest> and Char: <rest>
            if (TryTranslateSpeakerPrefix(norm, depth, out output)) return true;

            // (d) Event-log annotation echo wrapper: (<Unit>) <AnnotationMessage>
            Match aem = _annotationEchoRegex.Match(norm);
            if (aem.Success)
            {
                string unitRaw = aem.Groups[1].Success ? aem.Groups[1].Value : aem.Groups[2].Value;
                string msgRaw = aem.Groups[3].Value;
                string unitZh = unitRaw;
                string msgZh = msgRaw;
                bool unitChanged = false;
                bool msgChanged = false;

                if (HasAsciiLettersOutsideTags(unitRaw))
                {
                    string tmp;
                    if (TranslateFragment(unitRaw, depth + 1, out tmp) && tmp != unitRaw)
                    {
                        unitZh = tmp;
                        unitChanged = true;
                    }
                }
                if (HasAsciiLettersOutsideTags(msgRaw))
                {
                    string tmp;
                    if (TranslateFragment(msgRaw, depth + 1, out tmp) && tmp != msgRaw)
                    {
                        msgZh = tmp;
                        msgChanged = true;
                    }
                }
                if (unitChanged || msgChanged)
                {
                    output = "（" + unitZh + "）" + msgZh;
                    return output != norm;
                }
            }

            // (e) Confirmation button suffix: <prefix> - Confirm?
            Match cfm = _confirmSuffixRegex.Match(norm);
            if (cfm.Success)
            {
                string prefix = cfm.Groups[1].Value;
                string prefixZh = prefix;
                if (HasAsciiLettersOutsideTags(prefix))
                {
                    string tmp;
                    if (TranslateFragment(prefix, depth + 1, out tmp) && !string.IsNullOrEmpty(tmp))
                    {
                        prefixZh = tmp;
                    }
                }
                output = prefixZh + " - 确认？";
                return output != norm;
            }

            // (f) Two-part character header: <color=...>PersonalName</color>  ClassName
            Match ctp = _coloredPrefixTwoPartRegex.Match(norm);
            if (ctp.Success)
            {
                string leftRaw = ctp.Groups[2].Value;
                string rightRaw = ctp.Groups[5].Value;
                string leftZh = leftRaw;
                string rightZh = rightRaw;
                bool leftChanged = false;
                bool rightChanged = false;

                if (HasAsciiLettersOutsideTags(leftRaw))
                {
                    string tmp;
                    if (TranslateFragment(leftRaw, depth + 1, out tmp) && tmp != leftRaw)
                    {
                        leftZh = tmp;
                        leftChanged = true;
                    }
                }
                if (HasAsciiLettersOutsideTags(rightRaw))
                {
                    string tmp;
                    if (TranslateFragment(rightRaw, depth + 1, out tmp) && tmp != rightRaw)
                    {
                        rightZh = tmp;
                        rightChanged = true;
                    }
                }
                if (leftChanged || rightChanged)
                {
                    output = ctp.Groups[1].Value + leftZh + ctp.Groups[3].Value + ctp.Groups[4].Value + rightZh;
                    return output != norm;
                }
            }

            // Status verbose pair: <b><color=...>Header</color></b> <color=...>Desc</color>
            if (TryTranslateStatusVerbosePair(norm, depth, out output)) return true;

            // [move on] / : done / : N left addenda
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

            return false;
        }

        private static bool TryTranslateStructuralFallbacks(string norm, int depth, out string output)
        {
            output = norm;
            if (depth >= MaxLookupDepth) return false;

            // Comma-separated cost clause list fallback
            if (TryLookupCostClauseList(norm, depth, out output)) return true;

            // (i) Trailing parentheses: ONLY convert (...) to （...） when at least one side translated
            if (TryTranslateTrailingParentheses(norm, depth, out output)) return true;

            // (h) Comma "Name, Title" fallback when both sides resolve cleanly
            if (TryTranslateCommaNameTitle(norm, depth, out output)) return true;

            // (g) Inline <none> fallback
            if (norm.IndexOf("<none>", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                string noneZh;
                if (!_ciMap.TryGetValue("<none>", out noneZh) || string.IsNullOrEmpty(noneZh))
                {
                    noneZh = "<未绑定>";
                }
                string replaced = _literalNoneRegex.Replace(norm, noneZh);
                if (replaced != norm)
                {
                    output = replaced;
                    return true;
                }
            }

            return false;
        }

        private static bool TryTranslateTrailingParentheses(string norm, int depth, out string output)
        {
            output = norm;
            if (depth >= MaxLookupDepth) return false;

            Match m = _trailingParenAsciiRegex.Match(norm);
            if (!m.Success)
            {
                m = _trailingParenFullwidthRegex.Match(norm);
            }
            if (!m.Success) return false;

            string leftRaw = m.Groups[1].Value;
            string rightRaw = m.Groups[2].Value;
            string leftZh = leftRaw;
            string rightZh = rightRaw;
            bool leftChanged = false;
            bool rightChanged = false;

            if (HasAsciiLettersOutsideTags(leftRaw))
            {
                string tmp;
                if (TranslateFragment(leftRaw, depth + 1, out tmp) && tmp != leftRaw)
                {
                    leftZh = tmp;
                    leftChanged = true;
                }
            }
            if (HasAsciiLettersOutsideTags(rightRaw))
            {
                string tmp;
                if (TranslateFragment(rightRaw, depth + 1, out tmp) && tmp != rightRaw)
                {
                    rightZh = tmp;
                    rightChanged = true;
                }
            }

            if (!leftChanged && !rightChanged) return false;

            output = leftZh + "（" + rightZh + "）";
            return output != norm;
        }

        private static bool HasSentencePunctuation(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '.' || c == '!' || c == '?' || c == ';' || c == ':' ||
                    c == '。' || c == '！' || c == '？' || c == '；' || c == '：')
                {
                    return true;
                }
            }
            return false;
        }

        private static bool TryTranslateCommaNameTitle(string norm, int depth, out string output)
        {
            output = norm;
            if (depth >= MaxLookupDepth || norm.IndexOf('\n') >= 0) return false;

            int commaIdx = norm.IndexOf(", ", StringComparison.Ordinal);
            if (commaIdx <= 0) return false;
            if (norm.IndexOf(", ", commaIdx + 2, StringComparison.Ordinal) >= 0) return false;

            string leftRaw = norm.Substring(0, commaIdx).Trim();
            string rightRaw = norm.Substring(commaIdx + 2).Trim();
            if (leftRaw.Length == 0 || rightRaw.Length == 0) return false;
            if (HasSentencePunctuation(leftRaw) || HasSentencePunctuation(rightRaw)) return false;

            string leftZh = leftRaw;
            string rightZh = rightRaw;
            bool leftChanged = false;
            bool rightChanged = false;

            if (HasAsciiLettersOutsideTags(leftRaw))
            {
                string tmp;
                if (!TranslateFragment(leftRaw, depth + 1, out tmp) || tmp == leftRaw || HasResidualEnglishWord(tmp))
                {
                    return false;
                }
                leftZh = tmp;
                leftChanged = true;
            }
            if (HasAsciiLettersOutsideTags(rightRaw))
            {
                string tmp;
                if (!TranslateFragment(rightRaw, depth + 1, out tmp) || tmp == rightRaw || HasResidualEnglishWord(tmp))
                {
                    return false;
                }
                rightZh = tmp;
                rightChanged = true;
            }

            if (!leftChanged && !rightChanged) return false;

            output = leftZh + "，" + rightZh;
            return output != norm;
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

        private static bool TryTranslateMultiSpriteRow(string norm, int depth, out string output)
        {
            output = norm;
            if (string.IsNullOrEmpty(norm) || depth >= MaxLookupDepth) return false;

            MatchCollection mc = _spriteTagStartRegex.Matches(norm);
            if (mc.Count < 2) return false;

            List<int> starts = new List<int>(mc.Count);
            for (int i = 0; i < mc.Count; i++)
            {
                starts.Add(mc[i].Index);
            }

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

        private static bool IsLeadingOpenUnclosed(string afterOpen, string tagName)
        {
            int depth = 1;
            int pos = 0;
            int tagNameLen = tagName.Length;
            while (pos < afterOpen.Length)
            {
                int lt = afterOpen.IndexOf('<', pos);
                if (lt < 0) break;
                int gt = afterOpen.IndexOf('>', lt + 1);
                if (gt < 0) break;

                if (lt + 1 + tagNameLen <= gt)
                {
                    if (afterOpen[lt + 1] == '/' &&
                        lt + 2 + tagNameLen == gt &&
                        string.Compare(afterOpen, lt + 2, tagName, 0, tagNameLen, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        depth--;
                        if (depth <= 0) return false;
                    }
                    else if (afterOpen[lt + 1] != '/' &&
                             lt + 1 + tagNameLen <= gt &&
                             string.Compare(afterOpen, lt + 1, tagName, 0, tagNameLen, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        char after = afterOpen[lt + 1 + tagNameLen];
                        if (after == '>' || after == '=' || after == ' ')
                        {
                            depth++;
                        }
                    }
                }
                pos = gt + 1;
            }
            return depth > 0;
        }

        private static bool IsTrailingCloseUnopened(string beforeClose, string tagName)
        {
            int depth = 0;
            int pos = 0;
            int tagNameLen = tagName.Length;
            while (pos < beforeClose.Length)
            {
                int lt = beforeClose.IndexOf('<', pos);
                if (lt < 0) break;
                int gt = beforeClose.IndexOf('>', lt + 1);
                if (gt < 0) break;

                if (lt + 1 + tagNameLen <= gt)
                {
                    if (beforeClose[lt + 1] == '/' &&
                        lt + 2 + tagNameLen == gt &&
                        string.Compare(beforeClose, lt + 2, tagName, 0, tagNameLen, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        if (depth > 0) depth--;
                    }
                    else if (beforeClose[lt + 1] != '/' &&
                             lt + 1 + tagNameLen <= gt &&
                             string.Compare(beforeClose, lt + 1, tagName, 0, tagNameLen, StringComparison.OrdinalIgnoreCase) == 0)
                    {
                        char after = beforeClose[lt + 1 + tagNameLen];
                        if (after == '>' || after == '=' || after == ' ')
                        {
                            depth++;
                        }
                    }
                }
                pos = gt + 1;
            }
            return depth <= 0;
        }

        private static bool TryTranslateLineWithDanglingTags(string line, int depth, out string output)
        {
            output = line;
            if (string.IsNullOrEmpty(line) || depth >= MaxLookupDepth) return false;

            string leading = "";
            string trailing = "";
            string mid = line;

            bool peeled = true;
            while (peeled && mid.Length > 0)
            {
                peeled = false;

                Match lc = _danglingLeadingCloseRegex.Match(mid);
                if (lc.Success)
                {
                    leading = leading + lc.Value;
                    mid = mid.Substring(lc.Length);
                    peeled = true;
                    continue;
                }

                Match to = _danglingTrailingOpenRegex.Match(mid);
                if (to.Success)
                {
                    trailing = to.Value + trailing;
                    mid = mid.Substring(0, mid.Length - to.Length);
                    peeled = true;
                    continue;
                }

                Match lo = _danglingLeadingOpenRegex.Match(mid);
                if (lo.Success)
                {
                    string tagName = lo.Groups[1].Value;
                    string afterOpen = mid.Substring(lo.Length);
                    if (IsLeadingOpenUnclosed(afterOpen, tagName))
                    {
                        leading = leading + lo.Value;
                        mid = afterOpen;
                        peeled = true;
                        continue;
                    }
                }

                Match tc = _danglingTrailingCloseRegex.Match(mid);
                if (tc.Success)
                {
                    string tagName = tc.Groups[1].Value;
                    string beforeClose = mid.Substring(0, mid.Length - tc.Length);
                    if (IsTrailingCloseUnopened(beforeClose, tagName))
                    {
                        trailing = tc.Value + trailing;
                        mid = beforeClose;
                        peeled = true;
                        continue;
                    }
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
            if (depth < MaxLookupDepth && HasAsciiLettersOutsideTags(head))
            {
                string translated;
                if (TranslateFragment(head, depth + 1, out translated) && !string.IsNullOrEmpty(translated))
                {
                    return translated;
                }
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

            output = "<b><color=" + svm.Groups[1].Value + ">" + headerOut + "</color></b>" +
                     svm.Groups[3].Value + "<color=" + svm.Groups[4].Value + ">" + descOut + "</color>";
            return true;
        }

        private static bool TryTranslateMixedCjk(string input, int depth, out string output)
        {
            output = input;
            if (string.IsNullOrEmpty(input) || depth > MaxLookupDepth) return false;

            // Stage 1: Exact / whitespace-trimmed / CI lookup
            if (_exactMap.TryGetValue(input, out output)) return true;

            string norm = input.Replace("\r\n", "\n");
            if (norm != input && _exactMap.TryGetValue(norm, out output)) return true;
            if (_ciMap.TryGetValue(norm, out output)) return true;

            int start = 0;
            while (start < norm.Length && char.IsWhiteSpace(norm[start])) start++;
            int end = norm.Length - 1;
            while (end >= start && char.IsWhiteSpace(norm[end])) end--;
            if (start > 0 || end < norm.Length - 1)
            {
                string core = norm.Substring(start, end - start + 1);
                string coreZh;
                if (core.Length > 0 && depth < MaxLookupDepth && TranslateFragment(core, depth + 1, out coreZh) && coreZh != core)
                {
                    output = norm.Substring(0, start) + coreZh + norm.Substring(end + 1);
                    return true;
                }
                output = input;
                return false;
            }

            // Stage 2: Outer decorations BEFORE patterns
            if (TryTranslateWithDecorations(norm, depth, out output)) return true;

            // Stage 3: Compositional structural handlers BEFORE patterns
            if (TryTranslateStructural(norm, depth, out output)) return true;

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

            // Stage 4: Patterns with strict progress guard (prevents looping & punctuation-only mutations)
            int asciiBefore = CountAsciiLettersOutsideTags(norm);
            int cjkBefore = CountCjkChars(norm);
            for (int i = 0; i < _patterns.Count; i++)
            {
                RegexRule r = _patterns[i];
                Match m = r.compiled.Match(norm);
                if (m.Success)
                {
                    string candidate = ApplyPatternWithCaptureTranslation(r, norm, m, depth);
                    if (candidate != norm &&
                        (CountAsciiLettersOutsideTags(candidate) < asciiBefore || CountCjkChars(candidate) > cjkBefore))
                    {
                        output = candidate;
                        return true;
                    }
                }
            }

            // Stage 5: Compositional fallbacks & multiline
            if (TryTranslateStructuralFallbacks(norm, depth, out output)) return true;
            if (TryTranslateMultiline(norm, depth, out output)) return true;

            output = input;
            return false;
        }

        private static bool TryLookupSingle(string input, int depth, out string output)
        {
            output = input;
            if (string.IsNullOrEmpty(input) || depth > MaxLookupDepth) return false;

            // Stage 1: Exact / whitespace-trimmed / CI lookup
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
                if (core.Length > 0 &&
                    (_exactMap.TryGetValue(core, out coreZh) ||
                     _ciMap.TryGetValue(core, out coreZh) ||
                     (depth < MaxLookupDepth && TranslateFragment(core, depth + 1, out coreZh))))
                {
                    output = norm.Substring(0, start) + coreZh + norm.Substring(end + 1);
                    return true;
                }
                output = input;
                return false;
            }

            if (_ciMap.TryGetValue(norm, out output)) return true;

            // (g) Special bare <none> lookup
            if (string.Equals(norm, "<none>", StringComparison.OrdinalIgnoreCase))
            {
                output = "<未绑定>";
                return true;
            }

            // Stage 2: Outer decorations strictly BEFORE _patterns (prevents tag relocation by reordering regexes)
            if (TryTranslateWithDecorations(norm, depth, out output)) return true;

            // Stage 3: Compositional structural handlers BEFORE _patterns
            if (TryTranslateStructural(norm, depth, out output)) return true;

            // Stage 4: Regex patterns
            for (int i = 0; i < _patterns.Count; i++)
            {
                RegexRule r = _patterns[i];
                Match m = r.compiled.Match(norm);
                if (m.Success)
                {
                    string candidate = ApplyPatternWithCaptureTranslation(r, norm, m, depth);
                    if (candidate != norm)
                    {
                        output = candidate;
                        return true;
                    }
                }
            }

            // Stage 5: Compositional fallback handlers (cost clause list, trailing parens, Name+Title comma, inline <none>)
            if (TryTranslateStructuralFallbacks(norm, depth, out output)) return true;

            output = input;
            return false;
        }

        public static void RecordUntranslated(string text)
        {
            RecordUntranslatedInternal(text, text, false);
        }

        private static void RecordUntranslatedInternal(string raw, string translated, bool isPartial)
        {
            if (SuppressUntranslatedLog) return;
            if (Plugin.LogUntranslatedConfig == null || !Plugin.LogUntranslatedConfig.Value) return;
            if (string.IsNullOrEmpty(raw)) return;

            string cleanRaw = raw.Replace("\r\n", "\\n").Replace("\r", "\\r").Replace("\n", "\\n").Trim();
            if (cleanRaw.Length <= 1 || cleanRaw.Length > MaxUntranslatedLogLength) return;

            string entry;
            if (isPartial)
            {
                string cleanOut = string.IsNullOrEmpty(translated)
                    ? cleanRaw
                    : translated.Replace("\r\n", "\\n").Replace("\r", "\\r").Replace("\n", "\\n").Trim();
                if (cleanOut.Length > MaxUntranslatedLogLength)
                {
                    cleanOut = cleanOut.Substring(0, MaxUntranslatedLogLength);
                }
                entry = (cleanOut == cleanRaw)
                    ? ("[PARTIAL] " + cleanRaw)
                    : ("[PARTIAL] " + cleanRaw + " => " + cleanOut);
            }
            else
            {
                entry = "[MISS] " + cleanRaw;
            }

            lock (_logLock)
            {
                if (_loggedUntranslated.Contains(entry)) return;
                _loggedUntranslated.Add(entry);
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
