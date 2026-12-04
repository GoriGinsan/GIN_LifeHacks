// Compares an upstream plugin DLL (Timeline, KKPE, NodesConstraints ...) of two releases without
// running either: members that were removed or changed, and methods whose IL changed. Compiler-
// generated names (lambdas, iterators) are left out; their numbering changes with any edit.
// Built and run by check_upstream.ps1 against the game's own Mono.Cecil; not part of any plugin.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class UpstreamDiff
{
    // args: <old DLL> <new DLL>
    static int Main(string[] args)
    {
        ModuleDefinition oldModule = ModuleDefinition.ReadModule(args[0]);
        ModuleDefinition newModule = ModuleDefinition.ReadModule(args[1]);
        Dictionary<string, string> before = Members(oldModule), after = Members(newModule);
        List<string> removed = before.Keys.Where(k => !after.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal).ToList();
        List<string> changed = before.Keys.Where(k => after.ContainsKey(k) && after[k] != before[k] && k.StartsWith("M ")).OrderBy(k => k, StringComparer.Ordinal).ToList();
        int added = after.Keys.Count(k => !before.ContainsKey(k));
        Console.WriteLine(oldModule.Assembly.Name.Name + " " + oldModule.Assembly.Name.Version + " -> " + newModule.Assembly.Name.Version + ": " +
            removed.Count + " removed or re-signed, " + changed.Count + " method bodies changed, " + added + " added");
        foreach (string k in removed)
        {
            Console.WriteLine("  REMOVED  " + k);
        }

        foreach (string k in changed)
        {
            Console.WriteLine("  CHANGED  " + k);
        }

        return removed.Count == 0 ? 0 : 1;
    }

    static bool Generated(string name)
    {
        return name.Contains("<") || name.Contains("$");
    }

    // Signature -> IL hash (methods) or "" (fields, properties, types).
    static Dictionary<string, string> Members(ModuleDefinition module)
    {
        Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (TypeDefinition t in module.GetTypes())
        {
            if (Generated(t.FullName))
            {
                continue;
            }

            result["T " + t.FullName + " : " + (t.BaseType == null ? "" : t.BaseType.FullName)] = "";
            foreach (FieldDefinition f in t.Fields)
            {
                if (!Generated(f.Name))
                {
                    result["F " + t.FullName + " :: " + (f.IsStatic ? "static " : "") + f.FieldType.FullName + " " + f.Name] = "";
                }
            }

            foreach (PropertyDefinition p in t.Properties)
            {
                result["P " + t.FullName + " :: " + p.PropertyType.FullName + " " + p.Name + (p.GetMethod != null ? " get" : "") + (p.SetMethod != null ? " set" : "")] = "";
            }

            foreach (MethodDefinition m in t.Methods)
            {
                if (Generated(m.Name))
                {
                    continue;
                }

                string signature = "M " + t.FullName + " :: " + (m.IsStatic ? "static " : "") + m.ReturnType.FullName + " " + m.Name +
                    "(" + String.Join(",", m.Parameters.Select(x => x.ParameterType.FullName).ToArray()) + ")";
                result[signature] = m.HasBody ? Hash(m) : "";
            }
        }

        return result;
    }

    static string Hash(MethodDefinition m)
    {
        StringBuilder text = new StringBuilder();
        foreach (Instruction i in m.Body.Instructions)
        {
            text.Append(i.OpCode.Name).Append(' ');
            if (i.Operand is Instruction)
            {
                text.Append('@').Append(m.Body.Instructions.IndexOf((Instruction)i.Operand));
            }
            else if (i.Operand is Instruction[])
            {
                text.Append(String.Join(",", ((Instruction[])i.Operand).Select(x => "@" + m.Body.Instructions.IndexOf(x)).ToArray()));
            }
            else if (i.Operand != null)
            {
                text.Append(Regex.Replace(i.Operand.ToString(), @"(<>9__|DisplayClass|<>c__AnonStorey|<[A-Za-z_]+>[a-z]__)\d+(_\d+)?", "$1#"));
            }

            text.Append('\n');
        }

        return BitConverter.ToString(SHA1.Create().ComputeHash(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
