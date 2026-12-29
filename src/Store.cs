using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MapCollector {
public static class Store {
  public static long Stamp(string path) { return !string.IsNullOrEmpty(path) && File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0; }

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

  public static string SafeName(string name) {
    var bad = "<>:\"/\\|?*";
    var clean = new string((name ?? "").Where(c => c >= 32 && bad.IndexOf(c) < 0).ToArray()).Trim().TrimEnd('.');
    return clean.Length == 0 ? "collection" : clean.Length > 60 ? clean.Substring(0, 60) : clean;
  }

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