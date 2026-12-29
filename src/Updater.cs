using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MapCollector {
public class Release { public Version Version; public string Url, Digest; }

public static class Updater {
  public const string Page = "https://github.com/fentary/MapCollector";
  const string Asset = "MapCollector.zip";
  static readonly string[] Allowed = { "MapCollector.exe", "MapCollector.dll", "THIRD-PARTY.txt", "LICENSE.txt" };

  static Version Plain(Version v) { return new Version(v.Major, v.Minor, Math.Max(v.Build, 0)); }

  static byte[] Download(string url) {
    using (var web = new WebClient()) {
      web.Headers[HttpRequestHeader.UserAgent] = "MapCollector";
      return web.DownloadData(url);
    }
  }

  public static Release Pick(string json, Version current) {
    Release best = null;
    using (var doc = JsonDocument.Parse(json)) {
      if (doc.RootElement.ValueKind != JsonValueKind.Array) return null;
      foreach (var item in doc.RootElement.EnumerateArray()) {
        if (item.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True) continue;
        if (!item.TryGetProperty("tag_name", out var t)) continue;
        Version version;
        if (!Version.TryParse((t.GetString() ?? "").TrimStart('v'), out version)) continue;
        version = Plain(version);
        if (version <= Plain(current) || (best != null && version <= best.Version)) continue;
        if (!item.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) continue;
        foreach (var asset in assets.EnumerateArray()) {
          var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
          var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
          var digest = asset.TryGetProperty("digest", out var dg) ? dg.GetString() : null;
          if (name == Asset && url != null && url.StartsWith(Page + "/releases/download/", StringComparison.OrdinalIgnoreCase))
            best = new Release { Version = version, Url = url, Digest = digest };
        }
      }
    }
    return best;
  }

  // Disabled on this osu!lazer fork so stable releases from upstream don't overwrite it.
  public static Release Check(Version current) { return null; }

  public static void Install(Release release, string folder) { Apply(Download(release.Url), release.Digest, folder); }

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