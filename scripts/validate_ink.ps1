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
) -TypeDefinition @"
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
        var patterns = jss.Deserialize<List<PatternEntry>>(patternsJson);
        int compiled = 0;
        foreach (var p in patterns) {
            var rx = new Regex(p.pattern, RegexOptions.Compiled);
            compiled++;
        }
        Console.WriteLine("Regex validation: " + compiled + " / " + patterns.Count + " compiled in .NET");
    }
}
"@

[System.Reflection.Assembly]::LoadFrom((Join-Path $ManagedDir 'netstandard.dll')) | Out-Null
[System.Reflection.Assembly]::LoadFrom((Join-Path $ManagedDir 'Ink-Libraries.dll')) | Out-Null
[InkValidator]::Validate($ManagedDir, $RawInkDir, $TransInkDir, $PatternsPath)
