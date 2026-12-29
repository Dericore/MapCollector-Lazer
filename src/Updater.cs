using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace MapCollector {
public class Release { public Version Version; public string Url, Digest; }

// Looks for newer versions among the project's GitHub releases and installs them when asked.
public static class Updater {
  public const string Page = "https://github.com/fentary/MapCollector";
  const string Api = "https://api.github.com/repos/fentary/MapCollector/releases?per_page=10";
  const string Asset = "MapCollector.zip";
  // Only these files may be written by an update.
  static readonly string[] Allowed = { "MapCollector.exe", "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll",
    "WebView2Loader.dll", "THIRD-PARTY.txt", "WebView2-LICENSE.txt", "LICENSE.txt" };

  static Version Plain(Version v) { return new Version(v.Major, v.Minor, Math.Max(v.Build, 0)); }

  static byte[] Download(string url) {
    using (var web = new WebClient()) {
      web.Headers[HttpRequestHeader.UserAgent] = "MapCollector";
      return web.DownloadData(url);
    }
  }

  // The newest release above the current version, or null.
  public static Release Pick(string json, Version current) {
    Release best = null;
    var list = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json) as object[];
    if (list == null) return null;
    foreach (var item in list.OfType<Dictionary<string, object>>()) {
      object value; Version version;
      if (item.TryGetValue("draft", out value) && value is bool && (bool)value) continue;
      if (!item.TryGetValue("tag_name", out value) || !Version.TryParse(("" + value).TrimStart(new[] { 'v' }), out version)) continue;
      version = Plain(version);
      if (version <= Plain(current) || (best != null && version <= best.Version)) continue;
      if (!item.TryGetValue("assets", out value) || !(value is object[])) continue;
      foreach (var asset in ((object[])value).OfType<Dictionary<string, object>>()) {
        object name, url, digest;
        if (!asset.TryGetValue("name", out name) || "" + name != Asset) continue;
        if (!asset.TryGetValue("browser_download_url", out url) || !("" + url).StartsWith(Page + "/releases/download/", StringComparison.OrdinalIgnoreCase)) continue;
        asset.TryGetValue("digest", out digest);
        best = new Release { Version = version, Url = "" + url, Digest = digest as string };
      }
    }
    return best;
  }

  public static Release Check(Version current) { return Pick(Encoding.UTF8.GetString(Download(Api)), current); }

  public static void Install(Release release, string folder) { Apply(Download(release.Url), release.Digest, folder); }

  // A running program cannot be overwritten on Windows, but it can be renamed. Undone if anything fails.
  public static void Apply(byte[] package, string digest, string folder) {
    using (var sha = SHA256.Create()) {
      var actual = "sha256:" + BitConverter.ToString(sha.ComputeHash(package)).Replace("-", "").ToLowerInvariant();
      if (digest == null || !string.Equals(actual, digest, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("The downloaded file does not match the one published on GitHub.");
    }
    var written = new List<string>();
    using (var zip = new ZipArchive(new MemoryStream(package))) {
      var entries = zip.Entries.Where(e => Allowed.Contains(e.FullName)).ToList();
      if (!entries.Any(e => e.FullName == "MapCollector.exe")) throw new InvalidDataException("The update package is incomplete.");
      try {
        foreach (var entry in entries) {
          var target = Path.Combine(folder, entry.FullName);
          if (File.Exists(target)) {
            if (File.Exists(target + ".old")) File.Delete(target + ".old");
            File.Move(target, target + ".old");
          }
          written.Add(target);
          entry.ExtractToFile(target);
        }
      } catch (Exception) {
        foreach (var target in written) {
          if (!File.Exists(target + ".old")) continue;
          if (File.Exists(target)) File.Delete(target);
          File.Move(target + ".old", target);
        }
        throw;
      }
    }
  }

  public static void CleanUp(string folder) {
    foreach (var name in Allowed)
      try { File.Delete(Path.Combine(folder, name + ".old")); } catch (Exception) { }
  }
}
}
