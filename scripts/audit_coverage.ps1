param(
    [string]$ManagedDir = 'C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards\Tactical Breach Wizards_Data\Managed',
    [string]$BepInExCoreDir = 'C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards\BepInEx\core',
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$PluginDllPath = '',
    [string]$TranslationsDir = '',
    [string]$LevelsDir = 'C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards\Tactical Breach Wizards_Data\StreamingAssets\Levels'
)

$ErrorActionPreference = 'Stop'

if (-not $PluginDllPath) { $PluginDllPath = Join-Path $RepoRoot 'build\TBWSimplifiedChinese.dll' }
if (-not $TranslationsDir) { $TranslationsDir = Join-Path $RepoRoot 'translations' }

if (-not (Test-Path $PluginDllPath)) {
    Write-Error "Plugin DLL not found: $PluginDllPath"
    exit 1
}
if (-not (Test-Path $TranslationsDir)) {
    Write-Error "Translations directory not found: $TranslationsDir"
    exit 1
}

Add-Type -Language CSharp -ReferencedAssemblies @(
    'System.Web.Extensions'
) -TypeDefinition @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

public class CoverageAuditor
{
    public class PatternEntry
    {
        public string pattern;
        public string replacement;
    }

    private static readonly HashSet<string> _resolving = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> _pairedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "b", "i", "s", "u", "color", "size", "nobr"
    };
    private static readonly HashSet<string> _allowedEnglishWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "HUD", "DEV", "RPD", "DSR", "WIZ", "TAC", "Bug", "Defenestrate", "Steam", "Esc"
    };

    private static readonly Regex _tagTokenRx = new Regex(@"<(/?)([A-Za-z][A-Za-z0-9]*)(?:=[^<>]*|\s+[^<>]*)?>", RegexOptions.Compiled);
    private static readonly Regex _stripTagsRx = new Regex(@"<[^<>]+>", RegexOptions.Compiled);
    private static readonly Regex _asciiWordRx = new Regex(@"[A-Za-z]{3,}", RegexOptions.Compiled);
    private static readonly Regex _groupRefRx = new Regex(@"(?<!\$)\$(\d+)", RegexOptions.Compiled);

    private static int _totalChecks = 0;
    private static int _passedChecks = 0;
    private static int _idempotencyChecked = 0;
    private static int _idempotencyFailed = 0;
    private static readonly List<string> _failures = new List<string>();
    private static MethodInfo _translateMethod;

    private static string CallTranslate(string input)
    {
        return (string)_translateMethod.Invoke(null, new object[] { input });
    }

    private static bool ContainsCjk(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if ((c >= '\u4E00' && c <= '\u9FFF') || (c >= '\u3400' && c <= '\u4DBF'))
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasBalancedRichTextTags(string s, out string reason)
    {
        reason = "";
        if (string.IsNullOrEmpty(s)) return true;
        var stack = new Stack<string>();
        foreach (Match m in _tagTokenRx.Matches(s))
        {
            bool isClose = m.Groups[1].Value == "/";
            string name = m.Groups[2].Value.ToLowerInvariant();
            if (!_pairedTags.Contains(name)) continue;
            if (!isClose)
            {
                stack.Push(name);
            }
            else
            {
                if (stack.Count == 0)
                {
                    reason = "unexpected closing </" + name + ">";
                    return false;
                }
                string top = stack.Pop();
                if (top != name)
                {
                    reason = "mismatched </" + name + "> for <" + top + ">";
                    return false;
                }
            }
        }
        if (stack.Count > 0)
        {
            reason = "unclosed <" + stack.Peek() + ">";
            return false;
        }
        return true;
    }

    private static List<string> FindResidualEnglishWords(string s)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(s)) return result;
        string plain = _stripTagsRx.Replace(s, " ");
        foreach (Match m in _asciiWordRx.Matches(plain))
        {
            string w = m.Value;
            if (!_allowedEnglishWords.Contains(w))
            {
                result.Add(w);
            }
        }
        return result;
    }

    private static void CheckIdempotency(string suite, string label, string output)
    {
        _idempotencyChecked++;
        string second = CallTranslate(output);
        if (second != output)
        {
            _idempotencyFailed++;
            _failures.Add("[" + suite + "] IDEMPOTENCY FAIL (" + label + "): first=" + Esc(output) + " => second=" + Esc(second));
        }
    }

    private static void AssertTranslated(string suite, string label, string input, string exactExpected)
    {
        _totalChecks++;
        string output = CallTranslate(input);
        CheckIdempotency(suite, label, output);

        string err = null;
        if (exactExpected != null)
        {
            if (output != exactExpected)
            {
                err = "expected " + Esc(exactExpected) + ", got " + Esc(output);
            }
        }
        else
        {
            if (output == input)
            {
                err = "UNTRANSLATED (unchanged): " + Esc(input);
            }
            else if (!ContainsCjk(output))
            {
                err = "NO CJK in output: " + Esc(input) + " => " + Esc(output);
            }
            else
            {
                var leaked = FindResidualEnglishWords(output);
                if (leaked.Count > 0)
                {
                    err = "PARTIAL LEAK [" + string.Join(",", leaked.ToArray()) + "]: " + Esc(input) + " => " + Esc(output);
                }
            }
        }

        string inputTagReason;
        string outTagReason;
        if (err == null && HasBalancedRichTextTags(input, out inputTagReason) && !HasBalancedRichTextTags(output, out outTagReason))
        {
            err = "TAG IMBALANCE (" + outTagReason + "): " + Esc(input) + " => " + Esc(output);
        }

        if (err != null)
        {
            _failures.Add("[" + suite + "] " + label + ": " + err);
        }
        else
        {
            _passedChecks++;
        }
    }

    private static void AssertUnchanged(string suite, string label, string input)
    {
        _totalChecks++;
        string output = CallTranslate(input);
        CheckIdempotency(suite, label, output);
        if (output != input)
        {
            _failures.Add("[" + suite + "] " + label + ": expected unchanged " + Esc(input) + ", got " + Esc(output));
        }
        else
        {
            _passedChecks++;
        }
    }

    private static void AssertCondition(string suite, string label, bool ok, string failDetail)
    {
        _totalChecks++;
        if (ok)
        {
            _passedChecks++;
        }
        else
        {
            _failures.Add("[" + suite + "] " + label + ": " + failDetail);
        }
    }

    private static string Esc(string s)
    {
        if (s == null) return "<null>";
        return "'" + s.Replace("\r", "\\r").Replace("\n", "\\n") + "'";
    }

    private static string CharacterToDisplayName(string enumName)
    {
        if (enumName == "NavySeer") return "Zan";
        if (enumName == "WitchCop") return "Jen";
        if (enumName == "NecroMedic") return "Banks";
        if (enumName == "RiotPriest") return "Dall";
        if (enumName == "Druid") return "Rion";
        return "Zan";
    }

    private static string CharacterToColor(string charName)
    {
        if (charName == "Zan") return "#38B6FF";
        if (charName == "Jen") return "#FA9900";
        if (charName == "Banks") return "#B565FF";
        if (charName == "Dall") return "#FF5050";
        if (charName == "Rion") return "#44DD66";
        return "#38B6FF";
    }

    private static void InitializePositiveFields(object inst, Type t)
    {
        for (Type cur = t; cur != null && cur != typeof(object); cur = cur.BaseType)
        {
            FieldInfo[] fields = cur.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo f = fields[i];
                if (f.FieldType != typeof(int)) continue;
                int val = (int)f.GetValue(inst);
                if (val > 0) continue;
                string fn = f.Name.ToLowerInvariant();
                if (fn.Contains("percent"))
                {
                    f.SetValue(inst, 50);
                }
                else if (fn.Contains("turn"))
                {
                    f.SetValue(inst, 3);
                }
                else if (fn.Contains("need") || fn.Contains("req") || fn.Contains("count") || fn.Contains("target") ||
                         fn.Contains("damage") || fn.Contains("num") || fn.Contains("amount") || fn.Contains("dist") ||
                         fn.Contains("time") || fn.Contains("knock") || fn.Contains("enem") || fn.Contains("hit") ||
                         fn.Contains("abilit") || fn.Contains("action") || fn.Contains("tile") || fn.Contains("cache") ||
                         fn.Contains("allies"))
                {
                    f.SetValue(inst, 2);
                }
            }
        }
    }

    private static void SetFieldIfPresent(object inst, Type t, string fieldName, object val)
    {
        for (Type cur = t; cur != null && cur != typeof(object); cur = cur.BaseType)
        {
            FieldInfo f = cur.GetField(fieldName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (f != null)
            {
                f.SetValue(inst, val);
                return;
            }
        }
    }

    public static int Run(string managedDir, string bepInExCoreDir, string pluginDllPath, string translationsDir, string levelsDir)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            string an = new AssemblyName(e.Name).Name;
            // Deliberately avoid loading Unity's delay-signed Newtonsoft.Json (0x8013141A on .NET 4.x)
            if (string.Equals(an, "Newtonsoft.Json", StringComparison.OrdinalIgnoreCase)) return null;
            if (!_resolving.Add(an)) return null;
            try
            {
                string[] dirs = new[] { managedDir, bepInExCoreDir, Path.GetDirectoryName(pluginDllPath) };
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (string.IsNullOrEmpty(dirs[i])) continue;
                    string candidate = Path.Combine(dirs[i], an + ".dll");
                    if (File.Exists(candidate))
                    {
                        return Assembly.LoadFrom(candidate);
                    }
                }
                return null;
            }
            finally
            {
                _resolving.Remove(an);
            }
        };

        var jss = new JavaScriptSerializer();
        jss.MaxJsonLength = int.MaxValue;

        string stringsPath = Path.Combine(translationsDir, "strings.json");
        string patternsPath = Path.Combine(translationsDir, "patterns.json");
        var stringsDict = jss.Deserialize<Dictionary<string, string>>(File.ReadAllText(stringsPath));
        var patternEntries = jss.Deserialize<List<PatternEntry>>(File.ReadAllText(patternsPath));

        // ------------------------------------------------------------------
        // Suite 1: Data Integrity (strings.json & patterns.json)
        // ------------------------------------------------------------------
        var ciCheck = new Dictionary<string, KeyValuePair<string, string>>(StringComparer.OrdinalIgnoreCase);
        int ciCollisions = 0;
        foreach (KeyValuePair<string, string> kv in stringsDict)
        {
            string nk = kv.Key.Replace("\r\n", "\n").Replace("\r", "");
            string nv = (kv.Value ?? "").Replace("\r\n", "\n").Replace("\r", "");
            KeyValuePair<string, string> prev;
            if (ciCheck.TryGetValue(nk, out prev))
            {
                if (prev.Value != nv)
                {
                    ciCollisions++;
                    _failures.Add("[Data] CI collision: " + Esc(prev.Key) + " -> " + Esc(prev.Value) + " vs " + Esc(kv.Key) + " -> " + Esc(nv));
                }
            }
            else
            {
                ciCheck[nk] = new KeyValuePair<string, string>(kv.Key, nv);
            }
        }
        AssertCondition("Data", "strings.json 0 CI collisions", ciCollisions == 0, ciCollisions + " collision(s)");

        var seenPats = new HashSet<string>(StringComparer.Ordinal);
        int dupPats = 0;
        int badRegex = 0;
        for (int i = 0; i < patternEntries.Count; i++)
        {
            PatternEntry pe = patternEntries[i];
            if (pe == null || string.IsNullOrEmpty(pe.pattern) || pe.replacement == null)
            {
                badRegex++;
                _failures.Add("[Data] pattern[" + i + "] null/empty");
                continue;
            }
            if (!seenPats.Add(pe.pattern))
            {
                dupPats++;
                _failures.Add("[Data] duplicate pattern[" + i + "]: " + Esc(pe.pattern));
            }
            try
            {
                var rx = new Regex(pe.pattern, RegexOptions.Compiled | RegexOptions.Singleline);
                var validGroups = new HashSet<int>(rx.GetGroupNumbers());
                foreach (Match gm in _groupRefRx.Matches(pe.replacement))
                {
                    int gnum = int.Parse(gm.Groups[1].Value);
                    if (!validGroups.Contains(gnum))
                    {
                        badRegex++;
                        _failures.Add("[Data] invalid $" + gnum + " in pattern[" + i + "]: " + Esc(pe.pattern));
                    }
                }
            }
            catch (Exception ex)
            {
                badRegex++;
                _failures.Add("[Data] regex compile error at [" + i + "]: " + ex.Message);
            }
        }
        AssertCondition("Data", "patterns.json 0 duplicate rules", dupPats == 0, dupPats + " duplicate(s)");
        AssertCondition("Data", "patterns.json 100% valid .NET regexes & $N refs", badRegex == 0, badRegex + " invalid rule(s)");

        // ------------------------------------------------------------------
        // Load Plugin DLL & Populate TranslationManager without Newtonsoft.Json
        // ------------------------------------------------------------------
        Assembly gameAsm = Assembly.LoadFrom(Path.Combine(managedDir, "Assembly-CSharp.dll"));
        Assembly pluginAsm = Assembly.LoadFrom(pluginDllPath);

        Type tmType = pluginAsm.GetType("TBWSimplifiedChinese.TranslationManager");
        Type ruleType = pluginAsm.GetType("TBWSimplifiedChinese.RegexRule");
        if (tmType == null || ruleType == null)
        {
            Console.WriteLine("FATAL: Could not resolve TranslationManager / RegexRule in " + pluginDllPath);
            return 2;
        }

        _translateMethod = tmType.GetMethod("Translate", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
        if (_translateMethod == null)
        {
            Console.WriteLine("FATAL: Could not resolve TranslationManager.Translate(string)");
            return 2;
        }

        // Suppress disk logging if field/property exists
        FieldInfo suppressField = tmType.GetField("SuppressUntranslatedLog", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        if (suppressField != null && suppressField.FieldType == typeof(bool))
        {
            suppressField.SetValue(null, true);
        }

        // Populate _exactMap and _ciMap identically to LoadStrings()
        var exactMap = (Dictionary<string, string>)tmType.GetField("_exactMap", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var ciMap = (Dictionary<string, string>)tmType.GetField("_ciMap", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        exactMap.Clear();
        ciMap.Clear();
        foreach (KeyValuePair<string, string> kv in stringsDict)
        {
            if (string.IsNullOrEmpty(kv.Key) || string.IsNullOrEmpty(kv.Value)) continue;
            exactMap[kv.Key] = kv.Value;
            if (!ciMap.ContainsKey(kv.Key)) ciMap[kv.Key] = kv.Value;
            string norm = kv.Key.Replace("\r\n", "\n");
            if (norm != kv.Key && !exactMap.ContainsKey(norm))
            {
                exactMap[norm] = kv.Value.Replace("\r\n", "\n");
            }
            string normNoCr = norm.Replace("\r", "");
            if (normNoCr != kv.Key)
            {
                string valNoCr = kv.Value.Replace("\r\n", "\n").Replace("\r", "");
                if (!exactMap.ContainsKey(normNoCr)) exactMap[normNoCr] = valNoCr;
                if (!ciMap.ContainsKey(normNoCr)) ciMap[normNoCr] = valNoCr;
            }
        }

        // Populate _patterns
        var patternsList = (IList)tmType.GetField("_patterns", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        patternsList.Clear();
        FieldInfo patField = ruleType.GetField("pattern", BindingFlags.Public | BindingFlags.Instance);
        FieldInfo repField = ruleType.GetField("replacement", BindingFlags.Public | BindingFlags.Instance);
        FieldInfo compField = ruleType.GetField("compiled", BindingFlags.Public | BindingFlags.Instance);
        for (int i = 0; i < patternEntries.Count; i++)
        {
            PatternEntry pe = patternEntries[i];
            if (pe == null || string.IsNullOrEmpty(pe.pattern) || pe.replacement == null) continue;
            object ruleObj = Activator.CreateInstance(ruleType);
            patField.SetValue(ruleObj, pe.pattern);
            repField.SetValue(ruleObj, pe.replacement);
            compField.SetValue(ruleObj, new Regex(pe.pattern, RegexOptions.Compiled | RegexOptions.Singleline));
            patternsList.Add(ruleObj);
        }

        // Clear any memoization cache dictionary if present
        FieldInfo[] tmStaticFields = tmType.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        for (int i = 0; i < tmStaticFields.Length; i++)
        {
            FieldInfo sf = tmStaticFields[i];
            if (sf.Name.ToLowerInvariant().Contains("cache") && typeof(IDictionary).IsAssignableFrom(sf.FieldType))
            {
                var dictObj = sf.GetValue(null) as IDictionary;
                if (dictObj != null) dictObj.Clear();
            }
        }

        Console.WriteLine(string.Format("Loaded DLL: {0} (exact={1}, ci={2}, patterns={3})",
            Path.GetFileName(pluginDllPath), exactMap.Count, ciMap.Count, patternsList.Count));

        // ------------------------------------------------------------------
        // Suite 2: All 59 Concrete ConfidenceGoal Classes + MiniConfPanelRow
        // ------------------------------------------------------------------
        Type cgBase = gameAsm.GetType("Wizards.LevelBuilding.ConfidenceGoal");
        Type loBase = gameAsm.GetType("Wizards.LevelBuilding.LevelObjective");
        Type[] allTypes = gameAsm.GetTypes();
        Type[] cgTypes = allTypes.Where(t => !t.IsAbstract && t.IsSubclassOf(cgBase)).OrderBy(t => t.Name).ToArray();
        Type[] loTypes = allTypes.Where(t => !t.IsAbstract && t.IsSubclassOf(loBase)).OrderBy(t => t.Name).ToArray();

        AssertCondition("ConfidenceGoals", "Discovered all 59 concrete ConfidenceGoal classes", cgTypes.Length == 59, "found " + cgTypes.Length);
        AssertCondition("LevelObjectives", "Discovered all 39 concrete LevelObjective classes", loTypes.Length == 39, "found " + loTypes.Length);

        PropertyInfo cgCharProp = cgBase.GetProperty("character");
        PropertyInfo cgGoalNameProp = cgBase.GetProperty("goalName");
        PropertyInfo cgProgressProp = cgBase.GetProperty("progressString");

        int cgCheckedCount = 0;
        for (int i = 0; i < cgTypes.Length; i++)
        {
            Type t = cgTypes[i];
            cgCheckedCount++;
            var variants = new List<Tuple<string, string, string>>(); // (charName, goalName, progress)

            if (t.Name == "DestroyCachesByTurnGoal")
            {
                variants.Add(Tuple.Create("Dall", "Destroy 2 weapon caches by the end of turn 3", "You've destroyed 1 weapon cache"));
                variants.Add(Tuple.Create("Dall", "Destroy at least 2 more weapon caches by the end of this turn", "You've destroyed 2 weapon caches"));
                variants.Add(Tuple.Create("Dall", "Destroy at least 2 more weapon caches in the next 3 turns", ""));
            }
            else if (t.Name == "ProvingGroundsCondidenceGoal")
            {
                string[] chars = new[] { "Zan", "Jen", "Banks", "Dall", "Rion" };
                for (int c = 0; c < chars.Length; c++)
                {
                    variants.Add(Tuple.Create(chars[c], "Complete level with " + chars[c], ""));
                }
            }
            else if (t.Name == "SurviveTurnsConfidenceGoal")
            {
                variants.Add(Tuple.Create("Zan", "Survive 3 more turns", "You've survived 2 turns"));
                variants.Add(Tuple.Create("Zan", "Survive 1 more turn", "You've survived 1 turn"));
            }
            else
            {
                object inst;
                try { inst = Activator.CreateInstance(t); }
                catch { inst = FormatterServices.GetUninitializedObject(t); }
                InitializePositiveFields(inst, t);

                string chEnum = "NavySeer";
                try { chEnum = cgCharProp.GetValue(inst, null).ToString(); } catch { }
                string chName = CharacterToDisplayName(chEnum);

                string gn = null;
                try { gn = (string)cgGoalNameProp.GetValue(inst, null); } catch { }
                string ps = "";
                try { ps = (string)cgProgressProp.GetValue(inst, null) ?? ""; } catch { }

                AssertCondition("ConfidenceGoals", t.Name + " produced non-empty goalName", !string.IsNullOrEmpty(gn), "goalName was null/empty");
                if (!string.IsNullOrEmpty(gn))
                {
                    variants.Add(Tuple.Create(chName, gn, ps));
                }

                // Also test custom allyName="militia member" on SaveAlliesGoal / SaveAlliesBanksGoal
                if (t.Name == "SaveAlliesGoal" || t.Name == "SaveAlliesBanksGoal")
                {
                    SetFieldIfPresent(inst, t, "allyName", "militia member");
                    SetFieldIfPresent(inst, t, "alliesRequired", 1);
                    string gn1 = (string)cgGoalNameProp.GetValue(inst, null);
                    variants.Add(Tuple.Create(chName, gn1, "1 alive"));
                    SetFieldIfPresent(inst, t, "alliesRequired", 2);
                    string gn2 = (string)cgGoalNameProp.GetValue(inst, null);
                    variants.Add(Tuple.Create(chName, gn2, "2 alive"));
                }
            }

            for (int v = 0; v < variants.Count; v++)
            {
                string chName = variants[v].Item1;
                string gn = variants[v].Item2;
                string ps = variants[v].Item3;
                string hex = CharacterToColor(chName);

                AssertTranslated("ConfidenceGoals", t.Name + " [bare]", gn, null);
                AssertTranslated("ConfidenceGoals", t.Name + " [colored prefix]", "<color=" + hex + ">" + chName + ":</color> " + gn, null);
                AssertTranslated("ConfidenceGoals", t.Name + " [plain prefix]", chName + ": " + gn, null);
                if (!string.IsNullOrEmpty(ps))
                {
                    AssertTranslated("ConfidenceGoals", t.Name + " [progress]", ps, null);
                }
            }
        }

        // Extra dynamic ConfidenceGoal progress & combined suffix checks
        string[] extraProgress = new[]
        {
            "it's turn 2",
            "2 done",
            "(2 done)",
            "currently 50%",
            "(currently 100%)",
            "Highest so far: 3",
            "Most dealt: 4",
            "2 currently alive",
            "You've destroyed 2 weapon caches",
            "You've survived 3 turns",
            "<color=#38B6FF>Zan:</color> Finish with all team members at full health (currently 100%)",
            "<color=#FA9900>Jen:</color> Defenestrate Steve Clark, Traffic Warlock",
            "<color=#38B6FF>Zan:</color> Cause Predictive Bolt to fire <i>before</i> the Foresee phase",
            "<color=#44DD66>Rion:</color> Defenestrate 2 hostiles with Pull",
            "<color=#B565FF>Banks:</color> Deal 5 total damage with sedative",
            "<color=#B565FF>Banks:</color> Cause 4 total extra knockback by making enemies Unsteady"
        };
        for (int i = 0; i < extraProgress.Length; i++)
        {
            AssertTranslated("ConfidenceGoals", "ExtraGoalProgress[" + i + "]", extraProgress[i], null);
        }

        // MiniConfPanelRow tutorial tooltip (exact runtime concatenation)
        string miniConfTooltip = "Tricky optional objectives. \n\nYou can't always get them all at once, but you can always come back later with new perks to try again.\n\nConfidence unlocks outfits but never gameplay advantages.\n\n<color=yellow>Press Space so we know you've read this.</color>";
        AssertTranslated("ConfidenceGoals", "MiniConfPanelRow tutorial tooltip", miniConfTooltip, null);
        AssertTranslated("ConfidenceGoals", "MiniConfPanelRow Press Space line", "Press Space so we know you've read this.", "按空格键确认你已阅读此提示。");

        // ------------------------------------------------------------------
        // Suite 3: All 39 Concrete LevelObjective Classes (Name & Description)
        // ------------------------------------------------------------------
        PropertyInfo loNameProp = loBase.GetProperty("Name");
        PropertyInfo loDescProp = loBase.GetProperty("Description");

        for (int i = 0; i < loTypes.Length; i++)
        {
            Type t = loTypes[i];
            var loPairs = new List<Tuple<string, string>>(); // (Name, Description)

            if (t.Name == "CrossLevelDivideObjective")
            {
                loPairs.Add(Tuple.Create("Get <color=red>2 team members</color> off the enemy train by the end of <color=red>this turn</color>", "It's turn 2. The enemy train is the upper one."));
                loPairs.Add(Tuple.Create("Get <color=red>2 team members</color> off the enemy train by the end of turn 3", ""));
                loPairs.Add(Tuple.Create("Get everyone off the enemy train by the end of <color=red>this turn</color>", ""));
                loPairs.Add(Tuple.Create("Get everyone off the enemy train by the end of turn 3", ""));
            }
            else if (t.Name == "DestroyCachesObjective")
            {
                loPairs.Add(Tuple.Create("Destroy 2 weapon caches by the end of turn 3", "You've destroyed 1 weapon cache"));
                loPairs.Add(Tuple.Create("Destroy at least 2 more weapon caches by the end of this turn", "You've destroyed 2 weapon caches"));
                loPairs.Add(Tuple.Create("Destroy at least 2 more weapon caches in the next 3 turns", ""));
            }
            else if (t.Name == "SurviveAndBlinkOutObjective")
            {
                loPairs.Add(Tuple.Create("Keep your team alive til the end of turn 4: it's turn 2", ""));
                loPairs.Add(Tuple.Create("All team members must Blink Out before they die. You've survived 2 turns", ""));
            }
            else if (t.Name == "SurviveTurnsObjective")
            {
                loPairs.Add(Tuple.Create("Survive til the end of turn 4: it's turn 2", ""));
            }
            else
            {
                object inst;
                try { inst = Activator.CreateInstance(t); }
                catch { inst = FormatterServices.GetUninitializedObject(t); }
                InitializePositiveFields(inst, t);

                string nm = null;
                string ds = "";
                try { nm = (string)loNameProp.GetValue(inst, null); } catch { }
                try { ds = (string)loDescProp.GetValue(inst, null) ?? ""; } catch { }

                if (t.Name == "AllReachGreenZoneObjective" && string.IsNullOrEmpty(ds))
                    ds = "Consider rewinding, unless you have a plan to bring back the dead.";
                else if (t.Name == "DisableShieldGeneratorsObjective" && string.IsNullOrEmpty(ds))
                    ds = "You can turn off a shield generator from any adjacent tile";
                else if (t.Name == "SealAllDoorsObjective" && string.IsNullOrEmpty(ds))
                    ds = "Sealing a door is a free action. You don't need to seal doors that have no enemies left.";

                AssertCondition("LevelObjectives", t.Name + " produced non-empty Name", !string.IsNullOrEmpty(nm), "Name was null/empty");
                if (!string.IsNullOrEmpty(nm))
                {
                    loPairs.Add(Tuple.Create(nm, ds));
                }

                if (t.Name == "FinaleDefeatLiv")
                {
                    loPairs.Add(Tuple.Create("Defeat Liv Kennedy: 1 clone remaining", ""));
                    loPairs.Add(Tuple.Create("Defeat Liv Kennedy: 3 clones remaining", ""));
                }
                else if (t.Name == "FinaleDrainLivMana")
                {
                    loPairs.Add(Tuple.Create("Deplete Liv's Death Clones: 1 clone left", ""));
                    loPairs.Add(Tuple.Create("Deplete Liv's Death Clones: 3 clones left", ""));
                }
                else if (t.Name == "SaveAlliesObjective")
                {
                    SetFieldIfPresent(inst, t, "allyName", "militia member");
                    SetFieldIfPresent(inst, t, "alliesRequired", 1);
                    loPairs.Add(Tuple.Create((string)loNameProp.GetValue(inst, null), ""));
                    SetFieldIfPresent(inst, t, "alliesRequired", 2);
                    loPairs.Add(Tuple.Create((string)loNameProp.GetValue(inst, null), ""));
                }
            }

            for (int p = 0; p < loPairs.Count; p++)
            {
                if (!string.IsNullOrEmpty(loPairs[p].Item1))
                    AssertTranslated("LevelObjectives", t.Name + " [Name #" + p + "]", loPairs[p].Item1, null);
                if (!string.IsNullOrEmpty(loPairs[p].Item2))
                    AssertTranslated("LevelObjectives", t.Name + " [Desc #" + p + "]", loPairs[p].Item2, null);
            }
        }

        // ------------------------------------------------------------------
        // Suite 4: Category A (44+ Commentary), Category B (11 <nobr>), Category C (7 Quoted Chats)
        // ------------------------------------------------------------------
        var commentaryTitles = new SortedSet<string>(StringComparer.Ordinal)
        {
            "Act 4 pacing",
            "Banks' look",
            "Banks' theme",
            "Chapel enemies",
            "Connecting the counterheist missions",
            "Dall's ability design",
            "Dall's look",
            "Designing around avoidance",
            "Designing perk puzzles for Dall",
            "Dream missions",
            "Escaping Liv",
            "Finding a composer",
            "Finding a level designer",
            "Finding a programmer",
            "Finding an artist",
            "Finding the art style",
            "Fixing the trickiest exploit",
            "Inside a Death's Door",
            "Introducing mechanics",
            "Jen's origins",
            "Kalan's look",
            "Leaving Steve",
            "Level design challenges",
            "Level design differences",
            "Medil's look",
            "Origin of the game",
            "Predictive Shot's hidden solution",
            "Rion's dream",
            "Stumbling into Anxiety Dreams",
            "The Banks reveal",
            "The Siege Cleric solution",
            "The art finisher",
            "The boss",
            "The conversation",
            "The counterheist",
            "The joy of talking in doorways",
            "The unwinnable fight",
            "Two Corridors",
            "Why it's not a stealth game",
            "Working with the enemy",
            "Writing Anxiety Dreams",
            "Zan and Jen's looks",
            "Zan's choice",
            "Zan's dream"
        };
        if (!string.IsNullOrEmpty(levelsDir) && Directory.Exists(levelsDir))
        {
            var lvlRx = new Regex(@"^\s*commentaryName\s*=\s*(.+?)\s*$", RegexOptions.Compiled);
            string[] lvlFiles = Directory.GetFiles(levelsDir, "*.lvl", SearchOption.AllDirectories);
            for (int i = 0; i < lvlFiles.Length; i++)
            {
                string[] lines = File.ReadAllLines(lvlFiles[i]);
                for (int j = 0; j < lines.Length; j++)
                {
                    Match m = lvlRx.Match(lines[j]);
                    if (m.Success)
                    {
                        string title = m.Groups[1].Value.Trim();
                        if (!string.IsNullOrEmpty(title)) commentaryTitles.Add(title);
                    }
                }
            }
        }
        foreach (string title in commentaryTitles)
        {
            AssertTranslated("CategoryA_Commentary", title, "Commentary: " + title, null);
        }

        string[] polaroids = new[]
        {
            "Counterheist: <nobr>The Mines</nobr>",
            "Counterheist: <nobr>The Roof</nobr>",
            "Counterheist: <nobr>The Vault</nobr>",
            "<nobr>The B</nobr> Team",
            "<nobr>The Siege</nobr> Cleric",
            "<nobr>The Traffic</nobr> Warlock",
            "Map after <nobr>The Meet</nobr>",
            "Mission End Screen - <nobr>The Broadcast</nobr>",
            "Mission End Screen - <nobr>The Meet</nobr>",
            "Mission End Screen - <nobr>The Pyromancer</nobr>",
            "Mission End Screen - <nobr>The Recording</nobr>"
        };
        for (int i = 0; i < polaroids.Length; i++)
        {
            AssertTranslated("CategoryB_Polaroid", polaroids[i], polaroids[i], null);
        }

        string[] quotedChats = new[]
        {
            "\"So you're still a believer, after all this?\"",
            "\"So... wanna talk about it?\"",
            "\"What's your cat's name?\"",
            "\"You've been quiet since we got to Kalan.\"",
            "\"Your accent - North Shore, right?\"",
            "\"Test Chat\"",
            "\"This is a test chat\""
        };
        for (int i = 0; i < quotedChats.Length; i++)
        {
            AssertTranslated("CategoryC_OptionalChat", quotedChats[i], quotedChats[i], null);
        }

        // ------------------------------------------------------------------
        // Suite 5: Category D, E, F Runtime Cases
        // ------------------------------------------------------------------
        // Category D: Confirm buttons (English + mixed CJK)
        AssertTranslated("CategoryD", "Confirm English", "Quit - Confirm?", "退出 - 确认？");
        AssertTranslated("CategoryD", "Confirm UPPER", "QUIT - CONFIRM?", "退出 - 确认？");
        AssertTranslated("CategoryD", "Confirm Reset Controls", "Reset Controls - Confirm?", "重置控制 - 确认？");
        AssertTranslated("CategoryD", "Confirm Mixed Quit", "退出 - Confirm?", "退出 - 确认？");
        AssertTranslated("CategoryD", "Confirm Mixed Restart", "重开本关 - Confirm?", "重开本关 - 确认？");
        AssertTranslated("CategoryD", "Confirm Mixed Skip", "跳过本关 - Confirm?", "跳过本关 - 确认？");
        AssertTranslated("CategoryD", "Confirm Mixed NewGame", "新游戏 - Confirm?", "新游戏 - 确认？");
        AssertTranslated("CategoryD", "Confirm Mixed Delete", "删除 - Confirm?", "删除 - 确认？");
        AssertTranslated("CategoryD", "Confirm Mixed Overwrite", "覆盖 - Confirm?", "覆盖 - 确认？");
        AssertTranslated("CategoryD", "Confirm Mixed Reset", "重置控制 - Confirm?", "重置控制 - 确认？");

        // Category D: MainMenuPanel, VideoPanel, Difficulty
        AssertTranslated("CategoryD", "MainMenuPanel scene CR", "You'll be able to resume from the start of this scene.\r", null);
        AssertTranslated("CategoryD", "MainMenuPanel scene", "You'll be able to resume from the start of this scene.", null);
        AssertTranslated("CategoryD", "VideoPanel unlimited", "Frame Limit: unlimited", "帧率上限：无限制");
        AssertTranslated("CategoryD", "VideoPanel VSync", "Frame Limit: VSync", "帧率上限：垂直同步");
        AssertTranslated("CategoryD", "VideoPanel none", "Frame Limit: none", "帧率上限：无限制");
        AssertTranslated("CategoryD", "Difficulty easy", "Difficulty: easy", "难度：简单");
        AssertTranslated("CategoryD", "Easy standalone", "Easy", "简单");

        // Category D: MissionSelectPanel, MapManager, AbstractPerksPanel, PerkPurchaseButton, LogButton
        AssertTranslated("CategoryD", "MissionSelect both", "Cannot launch missions\nAssign Perk Points and Map Connections first", null);
        AssertTranslated("CategoryD", "MissionSelect perks", "Cannot launch missions\nAssign and save Perk Points first", null);
        AssertTranslated("CategoryD", "MissionSelect map", "Cannot launch missions\nAssign Map Connections first", null);
        AssertTranslated("CategoryD", "MapManager 1", "<color=green>1 </color>Connection left to make", "<color=green>1</color> 条连线待建立");
        AssertTranslated("CategoryD", "MapManager 3", "<color=green>3 </color>Connections left to make", "<color=green>3</color> 条连线待建立");
        AssertTranslated("CategoryD", "AbstractPerks Zan", "<color=#00E37DFF>Zan Vesker</color>  Navy Seer", null);
        AssertTranslated("CategoryD", "AbstractPerks Jen", "<color=#00E37DFF>Jen Kellen</color>  Freelance Witch", null);
        AssertTranslated("CategoryD", "PerkPurchaseButton Refund", "<color=white>Refund Perk</color>", "<color=white>退还专长</color>");
        AssertTranslated("CategoryD", "LogButton count", "Log <color=#FF0000FF>3</color>", "日志 <color=#FF0000FF>3</color>");

        // Category D: RebindButton, InputManager, SaveSlotsPanel, Play Time, Credits, FeedbackManager
        string noneOut = CallTranslate("<color=#999999><none></color>");
        CheckIdempotency("CategoryD", "RebindButton <none>", noneOut);
        string noneTagReason;
        AssertCondition("CategoryD", "RebindButton <none>",
            ContainsCjk(noneOut) && noneOut.IndexOf("none", StringComparison.OrdinalIgnoreCase) < 0 && HasBalancedRichTextTags(noneOut, out noneTagReason),
            "got " + Esc(noneOut));
        AssertTranslated("CategoryD", "InputManager Escape", "Escape", null);
        AssertTranslated("CategoryD", "SaveSlots Delete", "Delete save slot?", "删除存档槽？");
        AssertTranslated("CategoryD", "SaveSlots Overwrite", "Overwrite save slot?", "覆盖存档槽？");
        AssertTranslated("CategoryD", "Duration dhm", "1d 02h 15m", "1天 02小时 15分");
        AssertTranslated("CategoryD", "Duration hm", "2h 15m", "2小时 15分");
        AssertTranslated("CategoryD", "Duration ms", "15m 30s", "15分 30秒");
        AssertTranslated("CategoryD", "Duration s", "45s", "45秒");
        AssertTranslated("CategoryD", "Duration full", "1d 02:15:30", "1天 02:15:30");
        AssertTranslated("CategoryD", "PlayTime dhm", "Play Time: 1d 02h 15m", "游戏时长：1天 02小时 15分");
        AssertTranslated("CategoryD", "PlayTime ms", "Play Time: 15m 30s", "游戏时长：15分 30秒");
        AssertTranslated("CategoryD", "PlayTime s", "Play Time: 45s", "游戏时长：45秒");
        AssertTranslated("CategoryD", "Credits composer", "composer", "作曲");
        AssertTranslated("CategoryD", "Credits resolve", "resolve", "结案");
        AssertTranslated("CategoryD", "Scene extraction", "extraction", "撤离");
        AssertTranslated("CategoryD", "Feedback liked", "Something I liked", null);
        AssertTranslated("CategoryD", "Feedback disliked", "Something I didn't like", null);
        AssertTranslated("CategoryD", "Feedback confused", "Something I didn't understand", null);
        AssertTranslated("CategoryD", "Feedback none", "None of the above", null);
        AssertTranslated("CategoryD", "Feedback unknown", "Unknown feedback type", null);
        AssertTranslated("CategoryD", "Feedback fail", "Unable to send feedback.", null);
        AssertTranslated("CategoryD", "BugReport fail", "Unable to send bug report.", null);

        // Category E: Gameplay tooltips, status items, Liv clones, annotations
        AssertTranslated("CategoryE", "ThrowCrowdGrenade full",
            "<b><color=#FF2800FF><sprite name=\"StatusIconsPacked_2\" color=\"#FF2800FF\"><space=0.50em><color=white>X+2<space=0.50em>Damage</color></color></b>", null);
        AssertTranslated("CategoryE", "ThrowCrowdGrenade bare Damage", "X+2<space=0.50em>Damage", "X+2<space=0.50em>伤害");
        AssertTranslated("CategoryE", "ThrowCrowdGrenade bare Knockback", "X+2<space=0.50em>Knockback", "X+2<space=0.50em>击退");
        AssertTranslated("CategoryE", "Reposition Deploy here", "Deploy Zan here", "将 赞恩 部署在此处");
        AssertTranslated("CategoryE", "EnemyDoor nothing", "<b><color=#FFCF7BFF>Next Turn:</color></b> <color=#FFFFFF>nothing</color>", null);
        AssertTranslated("CategoryE", "nothing standalone", "nothing", "无");
        AssertTranslated("CategoryE", "Liv clone", "Liv Kennedy 2", "丽芙·肯尼迪 2");
        AssertTranslated("CategoryE", "Dead Liv clone", "Dead Liv Kennedy 1", "阵亡的丽芙·肯尼迪 1");
        AssertTranslated("CategoryE", "Condition prevented", "Gasmask: prevented Sedated", "防毒面具：免疫了镇静");
        AssertTranslated("CategoryE", "Mana gained", "+1 mana gained", "+1 法力");
        AssertTranslated("CategoryE", "Mana gained for", "+1 mana gained for destroying a Turret", "+1 法力（因摧毁炮塔）");
        AssertTranslated("CategoryE", "destroying a Turret", "destroying a Turret", "摧毁炮塔");

        // Category F: Combat Event Log
        AssertTranslated("CategoryF", "Start enemy turn", "Player ended their turn, starting enemy turn 2", "玩家结束了回合，开始敌方第 2 回合");
        AssertTranslated("CategoryF", "End enemy turn", "End of enemy turn 2", "敌方第 2 回合结束");
        AssertTranslated("CategoryF", "Threw grenade on target", "Jen threw a Gale Grenade on Enforcer", "珍 朝 执法者 投掷了狂风手雷");
        AssertTranslated("CategoryF", "Gained mana destroying", "Zan gained 1 mana for destroying a Turret", null);
        AssertTranslated("CategoryF", "Annotation echo Healed", "(Zan) Healed: +2 health", null);
        AssertTranslated("CategoryF", "Annotation echo Armour", "(Enforcer) Armour: blocked 1 damage", null);

        // ------------------------------------------------------------------
        // Suite 6: Pipeline Regressions (#19) & Reflection Sanity
        // ------------------------------------------------------------------
        string rtInput = "<sprite=0> <b><i><color=#FFFFFF>Mafia Sprig Castle cast Witch Bolt on Zan</color></i></b>";
        AssertTranslated("Regressions", "Outer tags preserved on reordering regex", rtInput, null);
        string rtOut = CallTranslate(rtInput);
        AssertCondition("Regressions", "Outer wrapper stays at start/end of reordered sentence",
            rtOut.StartsWith("<sprite=0> <b><i><color=#FFFFFF>") && rtOut.EndsWith("</color></i></b>"),
            "got " + Esc(rtOut));

        AssertTranslated("Regressions", "Nested attribute-less <i>...<i>before</i>...</i>",
            "<i>Cause Predictive Bolt to fire <i>before</i> the Foresee phase</i>", null);
        AssertTranslated("Regressions", "Stacked multiline dangling tags",
            "<b><color=white>Options\nControls</color></b>", null);
        AssertTranslated("Regressions", "Case-insensitive 1 Damage", "1 Damage", "1 点伤害");
        AssertTranslated("Regressions", "Case-insensitive START OF PLAYER TURN 1", "START OF PLAYER TURN 1", "第 1 玩家回合开始");
        AssertTranslated("Regressions", "Case-insensitive FINISH BY THE END OF TURN 2", "FINISH BY THE END OF TURN 2", "在第 2 回合结束前完成关卡");
        AssertTranslated("Regressions", "Already used this turn colored", "<color=red>Already used this turn.</color>", "<color=red>本回合已使用。</color>");
        AssertTranslated("Regressions", "Ability cost + Already used this turn multiline", "Costs 1 Action\n<color=red>Already used this turn.</color>", "消耗 1 行动点\n<color=red>本回合已使用。</color>");
        AssertTranslated("Regressions", "Foresee 5 predicted actions", "Foresee\n<color=#505050>5 actions</color>", "预见\n<color=#505050>5 次行动</color>");
        AssertTranslated("Regressions", "Foresee 1 predicted action", "Foresee\n<color=#505050>1 action</color>", "预见\n<color=#505050>1 次行动</color>");
        AssertTranslated("Regressions", "Foresee 0 predicted actions", "Foresee\n<color=#505050>0 actions</color>", "预见\n<color=#505050>0 次行动</color>");
        AssertTranslated("Regressions", "Foresee unclosed tag static key", "foresee\n<color=#505050>4 actions", "预见\n<color=#505050>4 次行动");
        AssertTranslated("Regressions", "Foresee hover description", "See how predicted actions play out before committing.", "在确认前，先查看预计行动的结果。");
        AssertTranslated("Regressions", "Team unused actions remains Action Points", "Your team has\n<color=#00E37D>3 actions</color> unused", "你的小队还有\n<color=#00E37D>3 个行动点</color>未使用");
        AssertTranslated("Regressions", "Single player Action Point label unchanged", "1 Action", "1 行动点");
        AssertTranslated("Regressions", "Mana gain annotation plain 1", "1 mana gained", "+1 法力");
        AssertTranslated("Regressions", "Mana gain annotation plain 2", "2 mana gained", "+2 法力");
        AssertTranslated("Regressions", "Mana gain annotation Weapons Cache", "1 mana for destroying a Weapons Cache", "+1 法力（因摧毁武器库）");
        AssertTranslated("Regressions", "Mana gain annotation uppercase Weapons Cache", "1 MANA FOR DESTROYING A WEAPONS CACHE", "+1 法力（因摧毁武器库）");
        AssertTranslated("Regressions", "Mana gain annotation Stun Coffin", "1 mana for destroying a Stun Coffin", "+1 法力（因摧毁眩晕棺）");
        AssertTranslated("Regressions", "Mana gain annotation Neutraliser Field", "1 mana for destroying a Neutraliser Field", "+1 法力（因摧毁中和力场）");
        AssertTranslated("Regressions", "Mana gain event echo plain", "(Zan) 1 mana gained", "（赞恩）+1 法力");
        AssertTranslated("Regressions", "Mana gain event echo Weapons Cache", "(Zan) 1 mana for destroying a Weapons Cache", "（赞恩）+1 法力（因摧毁武器库）");
        AssertTranslated("Regressions", "Heavy Turret Rocket Shot 3 damage", "Deals 3 damage and 2 knockback to the tile it hits, destroying any cover. Damages and pushes targets in the blast zone.", "对命中格造成 3 点伤害和 2 格击退，并摧毁任何掩体。同时伤害并推开爆炸范围内的目标。");
        AssertTranslated("Regressions", "Heavy Turret Rocket Shot 2 damage", "Deals 2 damage and 2 knockback to the tile it hits, destroying any cover. Damages and pushes targets in the blast zone.", "对命中格造成 2 点伤害和 2 格击退，并摧毁任何掩体。同时伤害并推开爆炸范围内的目标。");
        AssertTranslated("Regressions", "Resume from start of level prompt", "You'll be able to resume from the start of this level.", "你将可以从本关卡的开头继续。");
        AssertTranslated("Regressions", "Resume from start of mission prompt", "You'll be able to resume from the start of this mission.", "你将可以从本任务的开头继续。");

        // Negative guards: MUST NOT mangle untranslated English!
        AssertUnchanged("Regressions", "Tracker aimed must NOT become 追踪者·aimed", "Tracker aimed");
        AssertUnchanged("Regressions", "Untranslated English Goal (1/3) must NOT become fullwidth parens", "Untranslated English Goal (1/3)");

        // 0 null static FieldInfo fields on TextAndInkPatches
        Type patchType = pluginAsm.GetType("TBWSimplifiedChinese.TextAndInkPatches");
        AssertCondition("Regressions", "Resolved TextAndInkPatches type", patchType != null, "type not found");
        if (patchType != null)
        {
            FieldInfo[] patchFields = patchType.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            int fieldInfoCount = 0;
            var nullFields = new List<string>();
            for (int i = 0; i < patchFields.Length; i++)
            {
                if (patchFields[i].FieldType == typeof(FieldInfo))
                {
                    fieldInfoCount++;
                    object val = patchFields[i].GetValue(null);
                    if (val == null) nullFields.Add(patchFields[i].Name);
                }
            }
            AssertCondition("Regressions",
                "TextAndInkPatches static FieldInfo reflection targets (" + fieldInfoCount + " checked)",
                fieldInfoCount > 0 && nullFields.Count == 0,
                "null FieldInfo(s): " + string.Join(", ", nullFields.ToArray()));
        }

        // FontPatch.GetChineseFontForRole & CreditsImageOverlay reflection/encoding sanity
        Type fontPatchType = pluginAsm.GetType("TBWSimplifiedChinese.FontPatch");
        AssertCondition("Regressions", "FontPatch.GetChineseFontForRole method exists",
            fontPatchType != null && fontPatchType.GetMethod("GetChineseFontForRole", BindingFlags.Public | BindingFlags.Static) != null,
            "method not found");

        Type overlayType = pluginAsm.GetType("TBWSimplifiedChinese.CreditsImageOverlay");
        AssertCondition("Regressions", "Resolved CreditsImageOverlay type", overlayType != null, "type not found");
        if (overlayType != null)
        {
            PropertyInfo countProp = overlayType.GetProperty("SupportedSpriteCount", BindingFlags.Public | BindingFlags.Static);
            int spriteCount = countProp != null ? (int)countProp.GetValue(null, null) : -1;
            AssertCondition("Regressions", "CreditsImageOverlay covers all 8 ending sprites",
                spriteCount == 8, "got " + spriteCount);

            string[] expectedSprites = new string[]
            {
                "credits_rion_reactor",
                "credits_rion_chapel",
                "credits_dall_front",
                "credits_dall_leader",
                "credits_jen_agency",
                "credits_jenBanks_agency",
                "credits_banks_deathcare",
                "credits_jen_search"
            };

            FieldInfo specsField = overlayType.GetField("_specs", BindingFlags.NonPublic | BindingFlags.Static);
            IDictionary specs = specsField != null ? (IDictionary)specsField.GetValue(null) : null;
            AssertCondition("Regressions", "CreditsImageOverlay._specs initialized", specs != null, "_specs was null");
            if (specs != null)
            {
                var missingSprites = new List<string>();
                var badPatches = new List<string>();
                int totalPatches = 0;
                int totalAnnuli = 0;
                bool reactorHeadlineOk = false;

                for (int si = 0; si < expectedSprites.Length; si++)
                {
                    string key = expectedSprites[si];
                    if (!specs.Contains(key) || specs[key] == null)
                    {
                        missingSprites.Add(key);
                        continue;
                    }
                    object specObj = specs[key];
                    Type specT = specObj.GetType();
                    Array annuli = (Array)specT.GetField("Annuli").GetValue(specObj);
                    if (annuli != null) totalAnnuli += annuli.Length;
                    Array patches = (Array)specT.GetField("Patches").GetValue(specObj);
                    if (patches == null || patches.Length == 0)
                    {
                        badPatches.Add(key + ": empty patches");
                        continue;
                    }
                    for (int pi = 0; pi < patches.Length; pi++)
                    {
                        object pObj = patches.GetValue(pi);
                        if (pObj == null) { badPatches.Add(key + "[" + pi + "]: null"); continue; }
                        totalPatches++;
                        Type pt = pObj.GetType();
                        float x0 = (float)pt.GetField("X0").GetValue(pObj);
                        float y0 = (float)pt.GetField("Y0").GetValue(pObj);
                        float x1 = (float)pt.GetField("X1").GetValue(pObj);
                        float y1 = (float)pt.GetField("Y1").GetValue(pObj);
                        float cx = (x0 + x1) * 0.5f;
                        float cy = (y0 + y1) * 0.5f;
                        if (!(x0 < x1 && y0 < y1 && cx >= 0f && cx <= 1f && cy >= 0f && cy <= 1f))
                        {
                            badPatches.Add(key + "[" + pi + "]: invalid rect");
                        }
                        string txt = (string)pt.GetField("Text").GetValue(pObj);
                        if (!string.IsNullOrEmpty(txt))
                        {
                            bool hasCjk = Regex.IsMatch(txt, @"[\u4E00-\u9FFF]");
                            if (!hasCjk || txt.IndexOf('\uFFFD') >= 0)
                            {
                                badPatches.Add(key + "[" + pi + "]: bad CJK/encoding " + Esc(txt));
                            }
                            if (key == "credits_rion_reactor" && txt.Contains("反应堆 CEO 里克·加登"))
                            {
                                reactorHeadlineOk = true;
                            }
                            var tagStack = new Stack<string>();
                            bool tagsOk = true;
                            foreach (Match tm in _tagTokenRx.Matches(txt))
                            {
                                string tn = tm.Groups[2].Value.ToLowerInvariant();
                                if (!_pairedTags.Contains(tn)) continue;
                                if (tm.Groups[1].Value == "/")
                                {
                                    if (tagStack.Count == 0 || tagStack.Pop() != tn) { tagsOk = false; break; }
                                }
                                else
                                {
                                    tagStack.Push(tn);
                                }
                            }
                            if (!tagsOk || tagStack.Count != 0)
                            {
                                badPatches.Add(key + "[" + pi + "]: unbalanced tags " + Esc(txt));
                            }
                        }
                    }
                }

                AssertCondition("Regressions", "CreditsImageOverlay contains all 8 expected sprite keys",
                    missingSprites.Count == 0, "missing: " + string.Join(", ", missingSprites.ToArray()));
                AssertCondition("Regressions",
                    "CreditsImageOverlay geometry, UTF-8 CJK, and rich-text tags (" + totalPatches + " patches, " + totalAnnuli + " annuli)",
                    totalPatches == 55 && totalAnnuli == 3 && badPatches.Count == 0,
                    "patches=" + totalPatches + " annuli=" + totalAnnuli + " issues=" + string.Join("; ", badPatches.ToArray()));
                AssertCondition("Regressions", "CreditsImageOverlay headline decoded cleanly as UTF-8",
                    reactorHeadlineOk, "expected '反应堆 CEO 里克·加登' in credits_rion_reactor");
            }
        }

        // ------------------------------------------------------------------
        // Summary
        // ------------------------------------------------------------------
        Console.WriteLine("");
        Console.WriteLine("============================================================");
        Console.WriteLine(string.Format("TBW Coverage Audit Summary: {0} / {1} checks passed", _passedChecks, _totalChecks));
        Console.WriteLine(string.Format("  ConfidenceGoals covered : {0} concrete classes", cgCheckedCount));
        Console.WriteLine(string.Format("  LevelObjectives covered : {0} concrete classes", loTypes.Length));
        Console.WriteLine(string.Format("  Commentary titles       : {0}", commentaryTitles.Count));
        Console.WriteLine(string.Format("  Idempotency checks      : {0} / {1} passed", _idempotencyChecked - _idempotencyFailed, _idempotencyChecked));
        Console.WriteLine(string.Format("  Failures                : {0}", _failures.Count));
        Console.WriteLine("============================================================");

        if (_failures.Count > 0)
        {
            int limit = Math.Min(_failures.Count, 40);
            for (int i = 0; i < limit; i++)
            {
                Console.WriteLine("  FAIL: " + _failures[i]);
            }
            if (_failures.Count > limit)
            {
                Console.WriteLine("  ... and " + (_failures.Count - limit) + " more failure(s).");
            }
            return 1;
        }
        return 0;
    }
}
'@

$exitCode = [CoverageAuditor]::Run($ManagedDir, $BepInExCoreDir, $PluginDllPath, $TranslationsDir, $LevelsDir)
exit $exitCode
