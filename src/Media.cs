using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;

namespace MapCollector {
public static class Media {
  public static string Background(string lazerDir, Map map) {
    var direct = LazerFiles.HashedFilePath(lazerDir, map.BgFileHash);
    if (direct != null) return direct;

    var osu = LazerFiles.HashedFilePath(lazerDir, map.OsuFileHash);
    if (osu == null || map.SetFiles == null) return null;

    bool events = false;
    foreach (var line in File.ReadLines(osu)) {
      if (line.StartsWith("[")) { if (events) break; events = line.StartsWith("[Events]"); continue; }
      if (!events) continue;
      var m = Regex.Match(line, "^0,[^,]*,\"?([^\",]+)\"?");
      if (m.Success) {
        string hash;
        if (map.SetFiles.TryGetValue(m.Groups[1].Value.Replace('\\', '/'), out hash))
          return LazerFiles.HashedFilePath(lazerDir, hash);
      }
    }
    return null;
  }

  public static string Audio(string lazerDir, Map map) {
    return LazerFiles.HashedFilePath(lazerDir, map.AudioFileHash);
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