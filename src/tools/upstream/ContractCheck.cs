// Runs the plugins' own upstream checks outside the game, against the Timeline / KKPE DLLs of a
// new HSPlugins release: the same code that decides in Studio whether a helper switches on.
// Built and run by check_upstream.ps1; not part of any plugin.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

static class ContractCheck
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    static readonly List<string> searchDirs = new List<string>();
    static readonly Dictionary<string, string> preferred = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    // args: <game folder> <GIN Timeline DLL> <GIN Advanced DLL> <upstream Timeline.dll or -> <upstream KKPE.dll or ->
    static int Main(string[] args)
    {
        string game = args[0];
        searchDirs.Add(Path.Combine(game, @"CharaStudio_Data\Managed"));
        searchDirs.Add(Path.Combine(game, @"BepInEx\core"));
        searchDirs.AddRange(Directory.GetDirectories(Path.Combine(game, @"BepInEx\plugins"), "*", SearchOption.AllDirectories));
        searchDirs.Add(Path.Combine(game, @"BepInEx\plugins"));
        AppDomain.CurrentDomain.AssemblyResolve += Resolve;

        int failures = 0;
        if (args[3] != "-")
        {
            preferred["Timeline"] = Path.GetFullPath(args[3]);
            failures += Run("Timeline", args[3], args[1], "GinTimelineHack.Plugin", "CheckNativeContract");
        }

        if (args[4] != "-")
        {
            preferred["KKPE"] = Path.GetFullPath(args[4]);
            failures += Run("KKPE", args[4], args[2], "GinAdvanceHack.KkpeContract", "Check");
        }

        return failures;
    }

    static int Run(string label, string upstream, string gin, string typeName, string method)
    {
        Assembly native = Assembly.LoadFrom(upstream);
        Assembly plugin = Assembly.LoadFrom(gin);
        string head = label + " " + native.GetName().Version + " / " + Path.GetFileName(gin) + " " + plugin.GetName().Version + ": ";
        try
        {
            MethodInfo check = plugin.GetType(typeName, true).GetMethod(method, Any);
            List<string> problems;
            if (check.GetParameters().Length == 1)
            {
                problems = new List<string>();
                check.Invoke(null, new object[] { problems });
            }
            else
            {
                problems = (List<string>)check.Invoke(null, null);
            }

            if (problems.Count == 0)
            {
                Console.WriteLine("PASS " + head + "every member the helper uses is present");
                return 0;
            }

            Console.WriteLine("FAIL " + head + problems.Count + " difference(s)");
            foreach (string p in problems)
            {
                Console.WriteLine("     " + p);
            }

            return 1;
        }
        catch (Exception e)
        {
            while (e.InnerException != null)
            {
                e = e.InnerException;
            }

            Console.WriteLine("FAIL " + head + "the check could not run: " + e.GetType().Name + ": " + e.Message);
            return 1;
        }
    }

    static Assembly Resolve(object sender, ResolveEventArgs e)
    {
        string name = new AssemblyName(e.Name).Name;
        foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (loaded.GetName().Name == name)
            {
                return loaded;
            }
        }

        string path;
        if (preferred.TryGetValue(name, out path))
        {
            return Assembly.LoadFrom(path);
        }

        foreach (string dir in searchDirs)
        {
            string candidate = Path.Combine(dir, name + ".dll");
            if (File.Exists(candidate))
            {
                return Assembly.LoadFrom(candidate);
            }
        }

        return null;
    }
}
