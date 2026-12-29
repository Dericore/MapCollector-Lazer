using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace MapCollector {
public static class Media {
  // Returns the full path of a file inside one beatmap folder, or null.
  public static string Inside(string songs, string folder, string file) {
    if (string.IsNullOrEmpty(songs) || string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(file)) return null;
    try {
      var root = Path.GetFullPath(songs).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
      var path = Path.GetFullPath(Path.Combine(root, folder, file));
      return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? path : null;
    } catch (ArgumentException) { return null; } catch (NotSupportedException) { return null; } catch (PathTooLongException) { return null; }
  }

  // "BeatmapDirectory" from osu!.<user>.cfg; "Songs" by default.
  public static string SongsDir(string osu, string user) {
    var cfg = Path.Combine(osu, "osu!." + user + ".cfg");
    if (!File.Exists(cfg))
      cfg = Directory.GetFiles(osu, "osu!.*.cfg").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
    if (cfg != null)
      foreach (var line in File.ReadLines(cfg))
        if (line.StartsWith("BeatmapDirectory")) {
          var v = line.Substring(line.IndexOf('=') + 1).Trim();
          if (v.Length > 0) return Path.IsPathRooted(v) ? v : Path.Combine(osu, v);
        }
    return Path.Combine(osu, "Songs");
  }

  // The background image name is in the [Events] section of the .osu file.
  public static string Background(string songs, string folder, string osuFile) {
    var osu = Inside(songs, folder, osuFile);
    if (osu == null) return null;
    bool events = false;
    foreach (var line in File.ReadLines(osu)) {
      if (line.StartsWith("[")) { if (events) break; events = line.StartsWith("[Events]"); continue; }
      if (!events) continue;
      var m = Regex.Match(line, "^0,[^,]*,\"?([^\",]+)\"?");
      if (m.Success) return Inside(songs, folder, m.Groups[1].Value);
    }
    return null;
  }

  // Cropped and resized JPEG as a data: URL.
  public static string Picture(string path, int width, int height) {
    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
    using (var src = Image.FromStream(stream))
    using (var dst = new Bitmap(width, height))
    using (var g = Graphics.FromImage(dst))
    using (var mem = new MemoryStream()) {
      double scale = Math.Max((double)width / src.Width, (double)height / src.Height);
      int w = (int)Math.Ceiling(src.Width * scale), h = (int)Math.Ceiling(src.Height * scale);
      g.InterpolationMode = InterpolationMode.HighQualityBicubic;
      g.DrawImage(src, (width - w) / 2, (height - h) / 2, w, h);
      dst.Save(mem, ImageFormat.Jpeg);
      return "data:image/jpeg;base64," + Convert.ToBase64String(mem.ToArray());
    }
  }
}
}
