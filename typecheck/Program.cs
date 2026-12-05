// Compiles with the Roslyn in <roslyn dir> (dnSpy's), printing errors in csc's format.
//   TypecheckHost <roslyn dir> <response file: one "-r:<dll>" or source path per line>
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Threading;

static class Program {
    static int Main(string[] args) {
        var dir = args[0];
        AssemblyLoadContext.Default.Resolving += (ctx, name) => {
            var p = Path.Combine(dir, name.Name + ".dll");
            return File.Exists(p) ? ctx.LoadFromAssemblyPath(p) : null;
        };
        var core = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(dir, "Microsoft.CodeAnalysis.dll"));
        var cs = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(dir, "Microsoft.CodeAnalysis.CSharp.dll"));
        Type T(Assembly a, string n) => a.GetType(n, true);

        var lines = File.ReadAllLines(args[1]).Where(l => l.Length > 0).ToList();
        var refPaths = lines.Where(l => l.StartsWith("-r:")).Select(l => l.Substring(3)).ToList();
        var srcPaths = lines.Where(l => !l.StartsWith("-r:")).ToList();

        var preview = Enum.Parse(T(cs, "Microsoft.CodeAnalysis.CSharp.LanguageVersion"), "Preview");
        var parseOptions = T(cs, "Microsoft.CodeAnalysis.CSharp.CSharpParseOptions").GetProperty("Default").GetValue(null);
        parseOptions = parseOptions.GetType().GetMethod("WithLanguageVersion").Invoke(parseOptions, new[] { preview });

        var trees = Array.CreateInstance(T(core, "Microsoft.CodeAnalysis.SyntaxTree"), srcPaths.Count);
        var syntaxTree = T(cs, "Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree");
        for (int i = 0; i < srcPaths.Count; i++) {
            trees.SetValue(Call(syntaxTree, "ParseText", typeof(string), new() {
                ["text"] = File.ReadAllText(srcPaths[i]), ["options"] = parseOptions, ["path"] = srcPaths[i],
            }), i);
        }

        var refType = T(core, "Microsoft.CodeAnalysis.MetadataReference");
        var refs = Array.CreateInstance(refType, refPaths.Count);
        for (int i = 0; i < refPaths.Count; i++) {
            refs.SetValue(Call(refType, "CreateFromFile", typeof(string), new() { ["path"] = refPaths[i] }), i);
        }

        var library = Enum.Parse(T(core, "Microsoft.CodeAnalysis.OutputKind"), "DynamicallyLinkedLibrary");
        var ctor = T(cs, "Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions").GetConstructors()
            .Where(c => c.GetParameters().Skip(1).All(p => p.HasDefaultValue))
            .OrderBy(c => c.GetParameters().Length).First();
        var options = ctor.Invoke(ctor.GetParameters().Select(p => p.Name == "outputKind" ? library : Default(p)).ToArray());

        var compilation = Call(T(cs, "Microsoft.CodeAnalysis.CSharp.CSharpCompilation"), "Create", typeof(string), new() {
            ["assemblyName"] = "randomizer-typecheck", ["syntaxTrees"] = trees, ["references"] = refs, ["options"] = options,
        });
        var diagnostics = (IEnumerable)compilation.GetType().GetMethod("GetDiagnostics", new[] { typeof(CancellationToken) })
            .Invoke(compilation, new object[] { CancellationToken.None });

        int errors = 0;
        foreach (var d in diagnostics) {
            if (d.GetType().GetProperty("Severity").GetValue(d).ToString() != "Error") continue;
            Console.WriteLine(d.ToString());
            errors++;
        }
        return errors == 0 ? 0 : 1;
    }

    static object Default(ParameterInfo p) =>
        p.HasDefaultValue && p.DefaultValue != null ? p.DefaultValue
        : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null;

    // Fewest-parameter overload whose first parameter is `first` and whose others are named here or optional.
    static object Call(Type t, string name, Type first, Dictionary<string, object> named) {
        var m = t.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(x => x.Name == name && x.GetCustomAttribute<ObsoleteAttribute>() == null)
            .Where(x => x.GetParameters() is var ps && ps.Length > 0 && ps[0].ParameterType == first
                && ps.All(p => named.ContainsKey(p.Name) || p.HasDefaultValue)
                && named.Keys.All(k => ps.Any(p => p.Name == k)))
            .OrderBy(x => x.GetParameters().Length).First();
        return m.Invoke(null, m.GetParameters().Select(p => named.TryGetValue(p.Name, out var v) ? v : Default(p)).ToArray());
    }
}
