using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MapCollector {
// Everything that writes collection files lives here.
public static class Store {
  public static long Stamp(string path) { return File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0; }

  public static int DatabaseVersion(string path) {
    using (var r = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))) return r.ReadInt32();
  }

  static void Text(BinaryWriter w, string s) { w.Write((byte)0x0b); w.Write(s ?? ""); }

  public static void Write(string path, int version, List<Coll> colls) {
    using (var w = new BinaryWriter(File.Create(path), new UTF8Encoding(false))) {
      w.Write(version);
      w.Write(colls.Count);
      foreach (var c in colls) {
        Text(w, c.Name);
        w.Write(c.Hashes.Count);
        foreach (var h in c.Hashes) Text(w, h);
      }
    }
  }

  public static bool Same(List<Coll> a, List<Coll> b) {
    if (a.Count != b.Count) return false;
    for (int i = 0; i < a.Count; i++)
      if (a[i].Name != b[i].Name || !a[i].Hashes.SequenceEqual(b[i].Hashes)) return false;
    return true;
  }

  // Backup first, write to a temporary file, read it back, and only then replace the original.
  public static string Save(string target, int version, List<Coll> colls, string backups) {
    string backup = null;
    if (File.Exists(target)) {
      Directory.CreateDirectory(backups);
      var stem = Path.Combine(backups, "collection-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
      backup = stem + ".db";
      for (int n = 2; File.Exists(backup); n++) backup = stem + "-" + n + ".db";
      File.Copy(target, backup);
    }
    var temp = target + ".mapcollector.tmp";
    try {
      Write(temp, version, colls);
      if (!Same(colls, OsuFiles.Collections(temp))) throw new IOException("The new file did not match after writing.");
      if (File.Exists(target)) File.Replace(temp, target, null);
      else File.Move(temp, target);
    } finally { if (File.Exists(temp)) File.Delete(temp); }
    return backup;
  }

  public static string SafeName(string name) {
    var bad = "<>:\"/\\|?*";
    var clean = new string((name ?? "").Where(c => c >= 32 && bad.IndexOf(c) < 0).ToArray()).Trim().TrimEnd('.');
    return clean.Length == 0 ? "collection" : clean.Length > 60 ? clean.Substring(0, 60) : clean;
  }

  // Keeps a private copy, so the list survives if the downloaded file is moved or deleted.
  public static string Import(string file, string folder) {
    Directory.CreateDirectory(folder);
    var stem = SafeName(Path.GetFileNameWithoutExtension(file));
    var name = stem + ".db";
    for (int n = 2; File.Exists(Path.Combine(folder, name)); n++) name = stem + " " + n + ".db";
    var dest = Path.Combine(folder, name);
    File.Copy(file, dest);
    File.SetCreationTimeUtc(dest, DateTime.UtcNow);
    return name;
  }
}
}
