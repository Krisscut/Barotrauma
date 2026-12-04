// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;

namespace TestProject.Shipyard;

/// <summary>
/// Sample submarine files for the shipyard tests: the debug test subs shipped in the repository
/// (Barotrauma/BarotraumaShared/LocalMods/[DebugOnlyTest]*/*.sub, gzip-compressed XML).
/// </summary>
public static class ShipyardFixtures
{
    public const string PowerTestSub = "[DebugOnlyTest]PowerTestSub";
    public const string PipeTestSub = "[DebugOnlyTest]PipeTestSub";
    public const string GapTestSub = "[DebugOnlyTest]testGapSub";
    public const string PathFindingSub = "[DebugOnlyTest]TestPathFinding";

    public static string LocalModsPath =>
        Path.Combine(FindRepositoryRoot(), "Barotrauma", "BarotraumaShared", "LocalMods");

    /// <summary>Loads the first .sub file of a LocalMods folder and returns its root &lt;Submarine&gt; element.</summary>
    public static XElement LoadSub(string folderName)
    {
        string folder = Path.Combine(LocalModsPath, folderName);
        string file = Directory.GetFiles(folder, "*.sub").OrderBy(f => f, StringComparer.Ordinal).First();
        return LoadSubFile(file);
    }

    public static XElement LoadSubFile(string path)
    {
        using var stream = File.OpenRead(path);
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        return XDocument.Load(gzip).Root ?? throw new InvalidDataException($"{path} has no root element");
    }

    /// <summary>A deep copy, to modify a fixture without changing the original.</summary>
    public static XElement Clone(XElement element) => new XElement(element);

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Barotrauma", "BarotraumaShared", "LocalMods"))) { return dir.FullName; }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException($"Could not find the repository root above {AppContext.BaseDirectory}");
    }
}
