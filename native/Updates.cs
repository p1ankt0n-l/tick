using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Public releases only. The client sends no account credentials or task data.
internal sealed class TickRelease
{
    const string Latest = "https://api.github.com/repos/p1ankt0n-l/tick/releases/latest";
    const string Downloads = "https://github.com/p1ankt0n-l/tick/releases/download/";
    const int SizeLimit = 32 * 1024 * 1024;
    internal readonly Version Version;
    readonly string digest, url;
    readonly int size;

    TickRelease(Version version, string url, string digest, int size)
    {
        Version = version;
        this.url = url;
        this.digest = digest;
        this.size = size;
    }

    internal static TickRelease Parse(string json, Version current)
    {
        var parser = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024, RecursionLimit = 16 };
        var release = (Dictionary<string, object>)parser.DeserializeObject(json);
        if ((bool)release["draft"] || (bool)release["prerelease"]) return null;
        string tag = (string)release["tag_name"];
        if (!Regex.IsMatch(tag, @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z"))
            throw new InvalidDataException("版本号无效");
        var version = new Version(tag.Substring(1) + ".0");
        if (version <= current) return null;
        string expected = Downloads + tag + "/Tick.exe";
        foreach (Dictionary<string, object> asset in (object[])release["assets"])
        {
            if ((string)asset["name"] != "Tick.exe") continue;
            string hash = asset.ContainsKey("digest") ? asset["digest"] as string : null;
            int length = (int)asset["size"];
            if ((string)asset["state"] != "uploaded" || (string)asset["browser_download_url"] != expected ||
                length < 1 || length > SizeLimit || !Regex.IsMatch(hash ?? "", @"\Asha256:[a-f0-9]{64}\z"))
                break;
            return new TickRelease(version, expected, hash, length);
        }
        throw new InvalidDataException("发行包信息不完整");
    }

    static byte[] Fetch(string address, int limit, bool asset)
    {
        var uri = new Uri(address);
        for (int i = 0; i < 3; i++)
        {
            var req = (HttpWebRequest)WebRequest.Create(uri);
            req.UserAgent = "Tick-Windows";
            req.AllowAutoRedirect = false;
            req.Timeout = req.ReadWriteTimeout = 20000;
            using (var response = (HttpWebResponse)req.GetResponse())
            {
                if (asset && (int)response.StatusCode == 302)
                {
                    uri = new Uri(response.Headers["Location"]);
                    if (uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                        uri.Host != "release-assets.githubusercontent.com")
                        throw new InvalidDataException("下载地址无效");
                    continue;
                }
                if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > limit)
                    throw new InvalidDataException("下载响应无效");
                using (var input = response.GetResponseStream())
                using (var output = new MemoryStream())
                {
                    var buffer = new byte[32768];
                    int n;
                    while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (output.Length + n > limit) throw new InvalidDataException("下载内容过大");
                        output.Write(buffer, 0, n);
                    }
                    return output.ToArray();
                }
            }
        }
        throw new InvalidDataException("下载重定向过多");
    }

    internal static TickRelease LatestAfter(Version current)
    {
        return Parse(Encoding.UTF8.GetString(Fetch(Latest, 1024 * 1024, false)), current);
    }

    internal byte[] Download()
    {
        return Fetch(url, size, true);
    }

    void Verify(byte[] bytes)
    {
        using (var sha = SHA256.Create())
        {
            string actual = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            if (bytes.Length != size || digest != "sha256:" + actual)
                throw new InvalidDataException("文件校验失败");
        }
    }

    // Swap in place on the same volume. Windows keeps the old image mapped
    // until exit. Never close an editor, run a shell or change the startup path.
    internal void Install(string target, byte[] bytes)
    {
        Verify(bytes);
        var current = AssemblyName.GetAssemblyName(target);
        if (current.Name != "Tick" || current.Version >= Version)
            throw new InvalidDataException("当前程序已更改");
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string backup = target + ".previous.bak";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
            var next = AssemblyName.GetAssemblyName(temp);
            if (next.Name != "Tick" || next.Version != Version)
                throw new InvalidDataException("程序版本与发行标签不符");
            File.Replace(temp, target, backup, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
