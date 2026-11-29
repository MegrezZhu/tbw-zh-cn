param(
    [string]$ManagedDir = 'C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards\Tactical Breach Wizards_Data\Managed',
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$RawInkDir = '',
    [string]$TransInkDir = '',
    [string]$PatternsPath = ''
)

if (-not $RawInkDir) { $RawInkDir = Join-Path $RepoRoot 'extracted\ink_raw' }
if (-not $TransInkDir) { $TransInkDir = Join-Path $RepoRoot 'translations\ink' }
if (-not $PatternsPath) { $PatternsPath = Join-Path $RepoRoot 'translations\patterns.json' }

$ErrorActionPreference = 'Stop'

Add-Type -Language CSharp -ReferencedAssemblies @(
    (Join-Path $ManagedDir 'Ink-Libraries.dll'),
    (Join-Path $ManagedDir 'netstandard.dll'),
    'System.Web.Extensions'
) -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Ink.Runtime;

public class InkValidator {
    public class PatternEntry {
        public string pattern;
        public string replacement;
    }

    public static void Validate(string managedDir, string rawDir, string transDir, string patternsPath) {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) => {
            string p = System.IO.Path.Combine(managedDir, new System.Reflection.AssemblyName(e.Name).Name + ".dll");
            return System.IO.File.Exists(p) ? System.Reflection.Assembly.LoadFrom(p) : null;
        };
        bool hasRaw = !string.IsNullOrEmpty(rawDir) && Directory.Exists(rawDir);
        var filesToCheck = hasRaw
            ? Directory.GetFiles(rawDir, "*.json").OrderBy(x => x).ToArray()
            : Directory.GetFiles(transDir, "*.json").OrderBy(x => x).ToArray();
        int passed = 0;
        var errors = new List<string>();

        foreach (var srcFile in filesToCheck) {
            string name = System.IO.Path.GetFileName(srcFile);
            string tf = System.IO.Path.Combine(transDir, name);
            if (!File.Exists(tf)) {
                errors.Add("Missing translated Ink file: " + name);
                continue;
            }
            try {
                var zhStory = new Story(File.ReadAllText(tf));
                if (hasRaw) {
                    var origStory = new Story(File.ReadAllText(srcFile));
                    var origVars = origStory.variablesState.Cast<string>().OrderBy(x => x).ToArray();
                    var zhVars = zhStory.variablesState.Cast<string>().OrderBy(x => x).ToArray();
                    if (!origVars.SequenceEqual(zhVars)) {
                        errors.Add(name + ": variables mismatch");
                        continue;
                    }
                }

                // Step through initial root flow up to first choice/end to verify runtime stability & tags
                int steps = 0;
                while (zhStory.canContinue && steps < 200) {
                    zhStory.Continue();
                    steps++;
                }
                passed++;
            } catch (Exception ex) {
                errors.Add(name + ": " + ex.Message);
            }
        }

        Console.WriteLine("Ink runtime validation: " + passed + " / " + filesToCheck.Length + " passed" + (hasRaw ? " (with raw variable check)" : ""));
        if (errors.Count > 0) {
            foreach (var e in errors.Take(20)) Console.WriteLine("  ERR: " + e);
            throw new Exception("Ink validation failed with " + errors.Count + " error(s)");
        }

        var patternsJson = File.ReadAllText(patternsPath);
        var jss = new JavaScriptSerializer();
        jss.MaxJsonLength = int.MaxValue;
        var patterns = jss.Deserialize<List<PatternEntry>>(patternsJson);
        int compiled = 0;
        var seenPatterns = new HashSet<string>(StringComparer.Ordinal);
        var patternErrors = new List<string>();
        var groupRefRx = new Regex(@"(?<!\$)\$(\d+)", RegexOptions.Compiled);
        for (int i = 0; i < patterns.Count; i++) {
            var p = patterns[i];
            if (p == null || string.IsNullOrEmpty(p.pattern) || p.replacement == null) {
                patternErrors.Add("[" + i + "] null/empty pattern or replacement");
                continue;
            }
            if (!seenPatterns.Add(p.pattern)) {
                patternErrors.Add("[" + i + "] duplicate pattern: " + p.pattern);
            }
            Regex rx;
            try {
                rx = new Regex(p.pattern, RegexOptions.Compiled | RegexOptions.Singleline);
            } catch (Exception ex) {
                patternErrors.Add("[" + i + "] regex compile error (" + ex.Message + "): " + p.pattern);
                continue;
            }
            var validGroups = new HashSet<int>(rx.GetGroupNumbers());
            foreach (Match gm in groupRefRx.Matches(p.replacement)) {
                int gnum = int.Parse(gm.Groups[1].Value);
                if (!validGroups.Contains(gnum)) {
                    patternErrors.Add("[" + i + "] invalid $" + gnum + " reference in replacement for: " + p.pattern);
                }
            }
            compiled++;
        }
        Console.WriteLine("Regex validation: " + compiled + " / " + patterns.Count + " compiled in .NET (0 duplicates, 0 invalid $N refs required)");
        if (patternErrors.Count > 0) {
            foreach (var pe in patternErrors.Take(20)) Console.WriteLine("  ERR: " + pe);
            throw new Exception("Pattern validation failed with " + patternErrors.Count + " error(s)");
        }

        string stringsPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(patternsPath), "strings.json");
        if (File.Exists(stringsPath)) {
            var stringsDict = jss.Deserialize<Dictionary<string, string>>(File.ReadAllText(stringsPath));
            var ciMap = new Dictionary<string, KeyValuePair<string, string>>(StringComparer.OrdinalIgnoreCase);
            var ciErrs = new List<string>();
            foreach (var kv in stringsDict) {
                string normKey = kv.Key.Replace("\r\n", "\n").Replace("\r", "");
                string normVal = (kv.Value ?? "").Replace("\r\n", "\n").Replace("\r", "");
                KeyValuePair<string, string> existing;
                if (ciMap.TryGetValue(normKey, out existing)) {
                    if (existing.Value != normVal) {
                        ciErrs.Add("CI collision: '" + existing.Key + "' -> '" + existing.Value + "' vs '" + kv.Key + "' -> '" + normVal + "'");
                    }
                } else {
                    ciMap[normKey] = new KeyValuePair<string, string>(kv.Key, normVal);
                }
            }
            Console.WriteLine("Strings validation: " + stringsDict.Count + " entries (" + ciErrs.Count + " CI collisions)");
            if (ciErrs.Count > 0) {
                foreach (var ce in ciErrs.Take(20)) Console.WriteLine("  ERR: " + ce);
                throw new Exception("Strings CI collision validation failed with " + ciErrs.Count + " error(s)");
            }
        }
    }
}
'@

[System.Reflection.Assembly]::LoadFrom((Join-Path $ManagedDir 'netstandard.dll')) | Out-Null
[System.Reflection.Assembly]::LoadFrom((Join-Path $ManagedDir 'Ink-Libraries.dll')) | Out-Null
[InkValidator]::Validate($ManagedDir, $RawInkDir, $TransInkDir, $PatternsPath)
