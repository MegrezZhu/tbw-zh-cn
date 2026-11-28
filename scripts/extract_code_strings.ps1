param(
    [string]$ManagedDir = 'C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards\Tactical Breach Wizards_Data\Managed',
    [string]$OutDir = (Join-Path (Split-Path -Parent $PSScriptRoot) 'extracted')
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

Add-Type -Language CSharp -TypeDefinition @"
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

public class CodeStringExtractor {
    static OpCode[] singleByte = new OpCode[256];
    static OpCode[] multiByte = new OpCode[256];

    static CodeStringExtractor() {
        foreach (var f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)) {
            if (f.FieldType != typeof(OpCode)) continue;
            var op = (OpCode)f.GetValue(null);
            ushort val = (ushort)op.Value;
            if (val < 256) singleByte[val] = op;
            else if ((val & 0xff00) == 0xfe00) multiByte[val & 0xff] = op;
        }
    }

    public class StringRef {
        public string Text;
        public string Method;
        public string NextCall;
        public bool IsFormat;
        public bool IsConcat;
        public bool IsLogOnly;
    }

    static bool IsIgnoredType(string fullName) {
        if (string.IsNullOrEmpty(fullName)) return true;
        if (fullName.StartsWith("DG.TrelloAPI")) return true;
        if (fullName.StartsWith("StylizedWaterShader")) return true;
        if (fullName == "TrelloService" || fullName.StartsWith("TrelloService+")) return true;
        if (fullName == "FeedbackManager" || fullName.StartsWith("FeedbackManager+")) return true;
        if (fullName == "DebugManager" || fullName.StartsWith("DebugManager+")) return true;
        if (fullName == "Dev" || fullName.StartsWith("Dev+")) return true;
        if (fullName.StartsWith("Wizards.Analytics")) return true;
        if (fullName == "TestGameSpeech" || fullName == "UncaughtExceptionLogger") return true;
        return false;
    }

    static bool IsLikelyInternalOrNonDisplay(string s) {
        if (string.IsNullOrEmpty(s)) return true;
        string t = s.Trim();
        if (t.Length <= 1) return true;
        if (t.StartsWith("http://") || t.StartsWith("https://")) return true;
        if (t.StartsWith("Assets/") || t.StartsWith("StreamingAssets")) return true;
        if (t.EndsWith(".txt") || t.EndsWith(".lvl") || t.EndsWith(".json") || t.EndsWith(".perks") || t.EndsWith(".png") || t.EndsWith(".jpg")) return true;
        if (t.StartsWith("#") && Regex.IsMatch(t, @"^#[0-9A-Fa-f]{6,8}$")) return true;
        if (Regex.IsMatch(t, @"^[0-9\.\-:,/\\+_=\*\[\]\(\)<>]+$")) return true;
        // camelCase or snake_case identifiers with no spaces
        if (!t.Contains(" ") && (t.Contains("_") || Regex.IsMatch(t, @"^[a-z][a-zA-Z0-9]*$"))) return true;
        return false;
    }

    public static void Extract(string managedDir, string outDir) {
        var coreNames = new[] { "mscorlib", "System", "System.Core", "System.Xml", "System.Xml.Linq", "System.Runtime.Serialization", "System.Numerics", "System.Data", "netstandard" };
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += (s, e) => {
            var an = new AssemblyName(e.Name).Name;
            if (coreNames.Contains(an)) return Assembly.ReflectionOnlyLoad(e.Name);
            var path = Path.Combine(managedDir, an + ".dll");
            if (File.Exists(path)) return Assembly.ReflectionOnlyLoadFrom(path);
            return Assembly.ReflectionOnlyLoad(e.Name);
        };

        var asm = Assembly.ReflectionOnlyLoadFrom(Path.Combine(managedDir, "Assembly-CSharp.dll"));
        var mod = asm.ManifestModule;
        Type[] types;
        try { types = asm.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(x => x != null).ToArray(); }

        var allRefs = new List<StringRef>();

        foreach (var type in types) {
            if (IsIgnoredType(type.FullName)) continue;
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            IEnumerable<MethodBase> methods = type.GetMethods(flags).Cast<MethodBase>().Concat(type.GetConstructors(flags).Cast<MethodBase>());

            foreach (var m in methods) {
                MethodBody body = null;
                try { body = m.GetMethodBody(); } catch { continue; }
                if (body == null) continue;
                byte[] il = null;
                try { il = body.GetILAsByteArray(); } catch { continue; }
                if (il == null || il.Length == 0) continue;

                var instrs = new List<Tuple<OpCode, string>>();
                int i = 0;
                while (i < il.Length) {
                    byte b = il[i++];
                    OpCode op = (b == 0xfe) ? multiByte[il[i++]] : singleByte[b];
                    string arg = null;
                    switch (op.OperandType) {
                        case OperandType.InlineNone: break;
                        case OperandType.ShortInlineBrTarget:
                        case OperandType.ShortInlineI:
                        case OperandType.ShortInlineVar: i += 1; break;
                        case OperandType.InlineVar: i += 2; break;
                        case OperandType.InlineI:
                        case OperandType.InlineBrTarget:
                        case OperandType.ShortInlineR: i += 4; break;
                        case OperandType.InlineR:
                        case OperandType.InlineI8: i += 8; break;
                        case OperandType.InlineSwitch: int n = BitConverter.ToInt32(il, i); i += 4 + n * 4; break;
                        case OperandType.InlineString:
                            int tokS = BitConverter.ToInt32(il, i); i += 4;
                            try { arg = mod.ResolveString(tokS); } catch { arg = null; }
                            break;
                        case OperandType.InlineMethod:
                        case OperandType.InlineField:
                        case OperandType.InlineType:
                        case OperandType.InlineTok:
                            int tok = BitConverter.ToInt32(il, i); i += 4;
                            try {
                                var mem = mod.ResolveMember(tok, type.IsGenericType ? type.GetGenericArguments() : null, m.IsGenericMethod ? m.GetGenericArguments() : null);
                                arg = (mem.DeclaringType != null ? mem.DeclaringType.Name + "." : "") + mem.Name;
                            } catch { arg = ""; }
                            break;
                        case OperandType.InlineSig: i += 4; break;
                    }
                    instrs.Add(Tuple.Create(op, arg));
                }

                for (int idx = 0; idx < instrs.Count; idx++) {
                    if (instrs[idx].Item1 != OpCodes.Ldstr || instrs[idx].Item2 == null) continue;
                    string str = instrs[idx].Item2;
                    if (IsLikelyInternalOrNonDisplay(str)) continue;

                    // Look ahead up to 12 instructions for call / stfld / ret to classify usage
                    string nextCall = "";
                    bool isLog = false;
                    bool isFormat = false;
                    bool isConcat = false;
                    bool isSaveOrData = false;
                    bool isInputOrTag = false;

                    for (int k = idx + 1; k < Math.Min(instrs.Count, idx + 14); k++) {
                        var opk = instrs[k].Item1;
                        var ak = instrs[k].Item2 ?? "";
                        if (opk == OpCodes.Call || opk == OpCodes.Callvirt || opk == OpCodes.Newobj) {
                            if (string.IsNullOrEmpty(nextCall)) nextCall = ak;
                            if (ak.StartsWith("Dev.Log") || ak.StartsWith("Debug.Log") || ak.Contains("Exception") || ak.StartsWith("AnalyticsManager.")) {
                                isLog = true; break;
                            }
                            if (ak.StartsWith("String.Format") || ak.Contains("Format")) isFormat = true;
                            if (ak.StartsWith("String.Concat") || ak.Contains("StringBuilder.Append")) isConcat = true;
                            if (ak.Contains("Save") || ak.Contains("DataBlock") || ak.Contains("ReadData") || ak.Contains("WriteData") || ak.Contains("PlayerPrefs") || ak.Contains("UnlockAchievement") || ak.Contains("GetStat")) {
                                isSaveOrData = true;
                            }
                            if (ak.Contains("ControlDown") || ak.Contains("ControlHeld") || ak.Contains("ControlUp") || ak.Contains("GetComponent") || ak.Contains("Find") || ak.Contains("HasCondition") || ak.Contains("Animator") || ak.Contains("PlaySound") || ak.Contains("SetBool") || ak.Contains("SetTrigger") || ak.Contains("LoadScene")) {
                                isInputOrTag = true;
                            }
                            if (ak.Contains("TMP_Text.set_text") || ak.Contains("Text.set_text") || ak.Contains("SetLabel") || ak.Contains("SetText") || ak.Contains("AddLine") || ak.Contains("Say") || ak.Contains("ShowTooltip") || ak.Contains("SetTitle") || ak.Contains("SetDescription")) {
                                isLog = false; isSaveOrData = false; isInputOrTag = false;
                                nextCall = ak;
                                break;
                            }
                        }
                        if (opk == OpCodes.Stfld) {
                            if (string.IsNullOrEmpty(nextCall)) nextCall = "stfld:" + ak;
                        }
                    }

                    if (isLog || isSaveOrData || isInputOrTag) continue;
                    if (str.Contains("{0") || str.Contains("{1")) isFormat = true;

                    allRefs.Add(new StringRef {
                        Text = str,
                        Method = type.FullName + "." + m.Name,
                        NextCall = nextCall,
                        IsFormat = isFormat,
                        IsConcat = isConcat
                    });
                }
            }
        }

        // Write JSON files manually (C# 5.0 no external JSON lib needed)
        var staticMap = new Dictionary<string, List<string>>();
        var formatList = new List<StringRef>();

        foreach (var r in allRefs) {
            if (r.IsFormat || r.IsConcat) {
                formatList.Add(r);
            }
            if (!r.IsFormat) {
                if (!staticMap.ContainsKey(r.Text)) staticMap[r.Text] = new List<string>();
                if (staticMap[r.Text].Count < 3) staticMap[r.Text].Add(r.Method + " -> " + r.NextCall);
            }
        }

        WriteStaticJson(Path.Combine(outDir, "code_static_strings.json"), staticMap);
        WriteFormatJson(Path.Combine(outDir, "code_format_candidates.json"), formatList);
        Console.WriteLine("Extracted static code strings: " + staticMap.Count + ", format/concat refs: " + formatList.Count);
    }

    static string Esc(string s) {
        var sb = new StringBuilder("\"");
        foreach (char c in s) {
            if (c == '\\') sb.Append("\\\\");
            else if (c == '"') sb.Append("\\\"");
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\r') sb.Append("\\r");
            else if (c == '\t') sb.Append("\\t");
            else if (c < 32) sb.AppendFormat("\\u{0:X4}", (int)c);
            else sb.Append(c);
        }
        sb.Append("\"");
        return sb.ToString();
    }

    static void WriteStaticJson(string path, Dictionary<string, List<string>> map) {
        using (var sw = new StreamWriter(path, false, new UTF8Encoding(false))) {
            sw.WriteLine("{");
            var keys = map.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            for (int i = 0; i < keys.Count; i++) {
                var k = keys[i];
                var refs = string.Join(", ", map[k].Select(x => Esc(x)));
                sw.Write("  " + Esc(k) + ": [" + refs + "]");
                sw.WriteLine(i < keys.Count - 1 ? "," : "");
            }
            sw.WriteLine("}");
        }
    }

    static void WriteFormatJson(string path, List<StringRef> list) {
        using (var sw = new StreamWriter(path, false, new UTF8Encoding(false))) {
            sw.WriteLine("[");
            for (int i = 0; i < list.Count; i++) {
                var r = list[i];
                sw.Write("  {\"text\": " + Esc(r.Text) + ", \"method\": " + Esc(r.Method) + ", \"next\": " + Esc(r.NextCall) + ", \"is_format\": " + (r.IsFormat ? "true" : "false") + ", \"is_concat\": " + (r.IsConcat ? "true" : "false") + "}");
                sw.WriteLine(i < list.Count - 1 ? "," : "");
            }
            sw.WriteLine("]");
        }
    }
}
"@

[CodeStringExtractor]::Extract($ManagedDir, $OutDir)
