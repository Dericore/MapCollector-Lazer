using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MapCollector {
public class Map {
  public string Md5, Artist, Title, Diff, Mapper, Audio, OsuFile, Folder;
  public string OsuFileHash, AudioFileHash, BgFileHash;
  public Dictionary<string, string> SetFiles;
  public int Id, SetId, Status, Mode, Objects, Length, Drain, Preview;
  public double Ar, Cs, Hp, Od, Stars, Bpm;
  public long LastPlayed; public bool Unplayed;
}
public class Coll { public string Name; public List<string> Hashes = new List<string>(); }
public class Score {
  public string Player;
  public long Score_;
  public int Combo, Mods, Mode, N300, N100, N50, Geki, Katu, Miss;
  public long Date;
  public int PrecomputedGrade = -1;

  // 0 = silver SS, 1 = SS, 2 = silver S, 3 = S, 4 = A, 5 = B, 6 = C, 7 = D.
  public int Grade() {
    if (PrecomputedGrade >= 0) return PrecomputedGrade;
    bool silver = (Mods & (8 | 1024 | (1 << 20))) != 0;
    double total; int g;
    if (Mode == 2) {
      total = N300 + N100 + N50 + Katu + Miss; if (total == 0) return 7;
      double a = (N300 + N100 + N50) / total;
      g = a >= 1 ? 1 : a > 0.98 ? 3 : a > 0.94 ? 4 : a > 0.90 ? 5 : a > 0.85 ? 6 : 7;
    } else if (Mode == 3) {
      total = N300 + Geki + Katu + N100 + N50 + Miss; if (total == 0) return 7;
      double a = (50.0 * N50 + 100.0 * N100 + 200.0 * Katu + 300.0 * (N300 + Geki)) / (300 * total);
      g = a >= 1 ? 1 : a > 0.95 ? 3 : a > 0.90 ? 4 : a > 0.80 ? 5 : a > 0.70 ? 6 : 7;
    } else {
      total = N300 + N100 + N50 + Miss; if (total == 0) return 7;
      double r = N300 / total; bool clean = Miss == 0;
      g = N300 == total ? 1 : r > 0.9 && clean && N50 / total <= 0.01 ? 3 : (r > 0.8 && clean) || r > 0.9 ? 4
        : (r > 0.7 && clean) || r > 0.8 ? 5 : r > 0.6 ? 6 : 7;
    }
    return silver && (g == 1 || g == 3) ? g - 1 : g;
  }
}

public static class OsuFiles {
  static BinaryReader Open(string path) {
    return new BinaryReader(new BufferedStream(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), 1 << 16), Encoding.UTF8);
  }
  static string Str(BinaryReader r) {
    byte b = r.ReadByte();
    if (b == 0) return "";
    if (b != 0x0b) throw new InvalidDataException("Unexpected data at position " + (r.BaseStream.Position - 1));
    return r.ReadString();
  }

  public static List<Coll> Collections(string path) { int version; return Collections(path, out version); }
  public static List<Coll> Collections(string path, out int version) {
    using (var r = Open(path)) {
      version = r.ReadInt32();
      int n = r.ReadInt32();
      if (n < 0 || n > 100000) throw new InvalidDataException("This is not an osu! collection.db file.");
      var list = new List<Coll>();
      for (int i = 0; i < n; i++) {
        var c = new Coll { Name = Str(r) };
        int m = r.ReadInt32();
        for (int j = 0; j < m; j++) c.Hashes.Add(Str(r));
        list.Add(c);
      }
      return list;
    }
  }
}
}