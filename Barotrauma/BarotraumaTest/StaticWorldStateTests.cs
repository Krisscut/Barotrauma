// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
extern alias Client;
extern alias Server;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FluentAssertions;
using Xunit;

namespace TestProject;

/// <summary>
/// Guards the "two worlds" refactoring: every static field of the game must be classified in
/// docs/two-worlds/static-inventory.csv, so that new world state added by a game update is noticed,
/// and static fields already moved into WorldContext must not come back.
/// </summary>
public class StaticWorldStateTests
{
    private const string InventoryRelativePath = "docs/two-worlds/static-inventory.csv";

    private sealed record InventoryLine(string DeclaringType, string Member, string Category, string Status);

    private sealed record StaticField(string DeclaringType, string Member, string Assembly)
    {
        public string Key => $"{DeclaringType}.{Member}";
    }

    [Fact]
    public void EveryStaticFieldIsClassified()
    {
        var inventory = LoadInventory();
        var classified = inventory.Select(l => $"{l.DeclaringType}.{l.Member}").ToHashSet();

        var unclassified = GetGameStaticFields()
            .Where(f => !classified.Contains(f.Key))
            .Select(f => $"{f.Key} ({f.Assembly})")
            .Distinct()
            .OrderBy(s => s)
            .ToList();

        unclassified.Should().BeEmpty(
            $"every static field must be classified in {InventoryRelativePath} (see docs/two-worlds/inventory/GUIDE.md). " +
            "New statics usually come from a game update: decide whether they are world state.");
    }

    [Fact]
    public void MovedStaticFieldsDoNotComeBack()
    {
        var moved = LoadInventory()
            .Where(l => l.Status == "moved")
            .Select(l => $"{l.DeclaringType}.{l.Member}")
            .ToHashSet();

        var reappeared = GetGameStaticFields()
            .Where(f => moved.Contains(f.Key))
            .Select(f => $"{f.Key} ({f.Assembly})")
            .Distinct()
            .OrderBy(s => s)
            .ToList();

        reappeared.Should().BeEmpty("these statics were moved into WorldContext and must stay there");
    }

    private static IEnumerable<StaticField> GetGameStaticFields()
    {
        var assemblies = new[]
        {
            (typeof(Client::Barotrauma.Entity).Assembly, "client"),
            (typeof(Server::Barotrauma.Entity).Assembly, "server")
        };
        foreach (var (assembly, label) in assemblies)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                types = e.Types.Where(t => t != null).ToArray()!;
            }
            foreach (Type type in types)
            {
                if (type.IsEnum || type.Name.StartsWith("<") || type.Name.Contains("<>")) { continue; }
                FieldInfo[] fields;
                try
                {
                    fields = type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                }
                catch
                {
                    continue;
                }
                foreach (FieldInfo field in fields)
                {
                    if (field.IsLiteral) { continue; }
                    string name = field.Name;
                    if (name.StartsWith("<") && name.Contains(">k__BackingField"))
                    {
                        name = name[1..name.IndexOf('>')];
                    }
                    else if (name.Contains('<'))
                    {
                        // compiler-generated (lambdas, iterators...)
                        continue;
                    }
                    yield return new StaticField(type.FullName!.Replace('+', '.'), name, label);
                }
            }
        }
    }

    private static List<InventoryLine> LoadInventory()
    {
        string path = FindInventory();
        var lines = File.ReadAllLines(path);
        var header = lines[0].Split(';');
        int typeIndex = Array.IndexOf(header, "declaringType");
        int memberIndex = Array.IndexOf(header, "member");
        int categoryIndex = Array.IndexOf(header, "category");
        int statusIndex = Array.IndexOf(header, "status");
        typeIndex.Should().BeGreaterOrEqualTo(0);
        memberIndex.Should().BeGreaterOrEqualTo(0);

        return lines.Skip(1)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Split(';'))
            .Select(c => new InventoryLine(
                c[typeIndex],
                c[memberIndex],
                categoryIndex >= 0 && categoryIndex < c.Length ? c[categoryIndex] : "",
                statusIndex >= 0 && statusIndex < c.Length ? c[statusIndex] : ""))
            .ToList();
    }

    private static string FindInventory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(dir.FullName, InventoryRelativePath);
            if (File.Exists(candidate)) { return candidate; }
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Could not find {InventoryRelativePath} above {AppContext.BaseDirectory}");
    }
}
