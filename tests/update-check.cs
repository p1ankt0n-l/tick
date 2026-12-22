// Build this console fixture as Tick.exe in a new, isolated test directory.
// It replaces its own executable, never the user's running copy.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
[assembly:AssemblyVersion("2.4.9.0")]
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

static class UpdateCheck
{
    static void Assert(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
    }
    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Expected update to be rejected");
    }
    static void Main(string[] args)
    {
        var assembly = Assembly.GetExecutingAssembly();
        string file = assembly.Location;
        var initial = File.ReadAllBytes(file);
        var current = assembly.GetName().Version;
        var expected = AssemblyName.GetAssemblyName(args[0]).Version;
        byte[] bytes = File.ReadAllBytes(args[0]);
        string digest;
        using (var sha = SHA256.Create())
            digest = "sha256:" + BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        string tag = "v" + expected.ToString(3);
        string json = new JavaScriptSerializer().Serialize(new {
            tag_name = tag, draft = false, prerelease = false, assets = new[] { new {
                name = "Tick.exe", state = "uploaded", digest = digest, size = bytes.Length,
                browser_download_url = "https://github.com/p1ankt0n-l/tick/releases/download/" + tag + "/Tick.exe"
            }}
        });
        var release = TickRelease.Parse(json, current);
        Assert(release.Version == expected && TickRelease.Parse(json, expected) == null &&
            TickRelease.Parse(json, new Version(99,0,0,0)) == null, "version comparison");
        Assert(TickRelease.Parse(json.Replace("false","true"), current) == null, "ignore drafts");
        Assert(TickRelease.Parse(json.Replace("\"prerelease\":false","\"prerelease\":true"), current) == null,
            "ignore prereleases");
        Reject(() => TickRelease.Parse(json.Replace(tag, tag + "-rc1"), current));
        Reject(() => TickRelease.Parse(json.Replace("github.com","example.org"), current));
        Reject(() => TickRelease.Parse(json.Replace(digest, ""), current));
        Reject(() => TickRelease.Parse(json.Replace(tag, "v99.0.0"), current).Install(file, bytes));
        byte[] corrupt = (byte[])bytes.Clone();
        corrupt[corrupt.Length-1] ^= 1;
        Reject(() => release.Install(file, corrupt));
        Reject(() => release.Install(file, new byte[0]));
        Assert(initial.SequenceEqual(File.ReadAllBytes(file)), "invalid releases leave original untouched");
        Console.WriteLine("Version, source, digest, corruption and mismatched assembly checks passed.");
        if (args.Length > 1 && args[1] == "--live")
        {
            release = TickRelease.LatestAfter(current);
            Assert(release.Version == expected, "public release version");
            bytes = release.Download();
            Assert(bytes.SequenceEqual(File.ReadAllBytes(args[0])), "GitHub download must match local build");
            Console.WriteLine("Public GitHub download matches the build.");
        }
        release.Install(file, bytes);
        Assert(initial.SequenceEqual(File.ReadAllBytes(file + ".previous.bak")), "previous image");
        Assert(bytes.SequenceEqual(File.ReadAllBytes(file)), "replacement image");
        Assert(!Directory.EnumerateFiles(Path.GetDirectoryName(file), "*.tmp").Any(), "temporary files cleaned up");
        Console.WriteLine("Running image replaced and backed up. Installed " + expected);
    }
}
