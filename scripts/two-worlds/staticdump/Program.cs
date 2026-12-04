using System.Reflection;
using System.Runtime.InteropServices;
// args: <assembly> <label>; prints CSV: assembly;namespace;declaringType;member;fieldType;readonly;isConst;isBacking;visibility
var path = args[0]; var label = args[1];
var dir = Path.GetDirectoryName(path)!;
var paths = Directory.GetFiles(dir, "*.dll").Concat(Directory.GetFiles(RuntimeEnvironment.GetRuntimeDirectory(), "*.dll"));
var resolver = new PathAssemblyResolver(paths.GroupBy(Path.GetFileName).Select(g => g.First()));
using var mlc = new MetadataLoadContext(resolver);
var asm = mlc.LoadFromAssemblyPath(path);
Type[] types;
try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray()!; }
foreach (var t in types.OrderBy(t => t.FullName))
{
    if (t.IsEnum || t.Name.Contains("<>") || t.Name.StartsWith("<")) continue;
    FieldInfo[] fields;
    try { fields = t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); } catch { continue; }
    foreach (var f in fields)
    {
        if (f.IsLiteral) continue;
        string name = f.Name; bool backing = false;
        if (name.StartsWith("<") && name.Contains(">k__BackingField")) { name = name[1..name.IndexOf('>')]; backing = true; }
        else if (name.Contains("<")) continue;
        string ft; try { ft = Fmt(f.FieldType); } catch { ft = "?"; }
        string vis = f.IsPublic ? "public" : f.IsAssembly ? "internal" : f.IsFamily ? "protected" : "private";
        string declName = t.FullName!.Replace('+', '.');
        Console.WriteLine($"{label};{t.Namespace};{declName};{name};{ft};{(f.IsInitOnly ? "readonly" : "")};{(backing ? "property" : "field")};{vis}");
    }
}
static string Fmt(Type t) => t.IsGenericType ? t.Name[..t.Name.IndexOf('`')] + "<" + string.Join(",", t.GetGenericArguments().Select(Fmt)) + ">" : t.Name;
