using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MapCollector {
public class Map {
  public string Md5, Artist, Title, Diff, Mapper, Audio, OsuFile, Folder;
  public int Id, SetId, Status, Mode, Objects, Length, Drain, Preview;
  public double Ar, Cs, Hp, Od, Stars, Bpm;
  public long LastPlayed; public bool Unplayed;
}
public class Coll { public string Name; public List<string> Hashes = new List<string>(); }
public class Score { public string Player; public int Score_, Combo, Mods, Mode, N300, N100, N50, Geki, Katu, Miss; public long Date;
  // 0 = silver SS, 1 = SS, 2 = silver S, 3 = S, 4 = A, 5 = B, 6 = C, 7 = D.
  public int Grade() {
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
  // Every file is opened read-only and shared, so osu! files are never modified.
  static BinaryReader Open(string path) {
    return new BinaryReader(new BufferedStream(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), 1 << 16), Encoding.UTF8);
  }
  static string Str(BinaryReader r) {
    byte b = r.ReadByte();
    if (b == 0) return "";
    if (b != 0x0b) throw new InvalidDataException("Unexpected data at position " + (r.BaseStream.Position - 1));
    return r.ReadString();
  }
  static void Skip(BinaryReader r, int n) { if (r.ReadBytes(n).Length != n) throw new EndOfStreamException(); }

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

  public static List<Map> Database(string path) {
    using (var r = Open(path)) {
      int ver = r.ReadInt32();
      if (ver < 20140609) throw new InvalidDataException("This osu!.db is too old. Open osu! once to update it.");
      r.ReadInt32(); r.ReadBoolean(); r.ReadInt64(); Str(r);
      int n = r.ReadInt32();
      var list = new List<Map>(n);
      for (int i = 0; i < n; i++) {
        if (ver < 20191106) r.ReadInt32();
        var m = new Map();
        m.Artist = Str(r); Str(r); m.Title = Str(r); Str(r);
        m.Mapper = Str(r); m.Diff = Str(r); m.Audio = Str(r); m.Md5 = Str(r); m.OsuFile = Str(r);
        m.Status = r.ReadByte();
        m.Objects = r.ReadUInt16() + r.ReadUInt16() + r.ReadUInt16();
        r.ReadInt64();
        m.Ar = r.ReadSingle(); m.Cs = r.ReadSingle(); m.Hp = r.ReadSingle(); m.Od = r.ReadSingle();
        r.ReadDouble();
        var stars = new double[4];
        for (int mode = 0; mode < 4; mode++) {
          int pairs = r.ReadInt32();
          for (int p = 0; p < pairs; p++) {
            r.ReadByte(); int mods = r.ReadInt32();
            byte type = r.ReadByte();
            double v = type == 0x0c ? r.ReadSingle() : r.ReadDouble();
            if (mods == 0) stars[mode] = v;
          }
        }
        m.Drain = r.ReadInt32(); m.Length = r.ReadInt32(); m.Preview = r.ReadInt32();
        ReadTiming(r, m);
        m.Id = r.ReadInt32(); m.SetId = r.ReadInt32(); r.ReadInt32();
        Skip(r, 4); r.ReadInt16(); r.ReadSingle();
        m.Mode = r.ReadByte();
        m.Stars = m.Mode < 4 ? stars[m.Mode] : 0;
        Str(r); Str(r); r.ReadInt16(); Str(r);
        m.Unplayed = r.ReadBoolean(); m.LastPlayed = r.ReadInt64(); r.ReadBoolean();
        m.Folder = Str(r); r.ReadInt64();
        Skip(r, 5); r.ReadInt32(); r.ReadByte();
        list.Add(m);
      }
      return list;
    }
  }

  // Main BPM = the tempo that lasts longest in the map.
  static void ReadTiming(BinaryReader r, Map m) {
    int n = r.ReadInt32();
    var reds = new List<KeyValuePair<double, double>>();
    double last = 0;
    for (int i = 0; i < n; i++) {
      double beat = r.ReadDouble(), offset = r.ReadDouble();
      bool uninherited = r.ReadBoolean();
      if (uninherited && beat > 0) reds.Add(new KeyValuePair<double, double>(offset, beat));
      if (offset > last) last = offset;
    }
    if (reds.Count == 0) return;
    last = Math.Max(last, m.Length);
    var time = new Dictionary<double, double>();
    for (int i = 0; i < reds.Count; i++) {
      double start = i == 0 ? 0 : reds[i].Key, end = i + 1 < reds.Count ? reds[i + 1].Key : last;
      double bpm = Math.Round(60000 / reds[i].Value);
      double old; time.TryGetValue(bpm, out old);
      time[bpm] = old + Math.Max(0, end - start);
    }
    m.Bpm = time.OrderByDescending(x => x.Value).First().Key;
  }

  public static Dictionary<string, List<Score>> Scores(string path) {
    var all = new Dictionary<string, List<Score>>();
    using (var r = Open(path)) {
      r.ReadInt32();
      int n = r.ReadInt32();
      for (int i = 0; i < n; i++) {
        string md5 = Str(r);
        int k = r.ReadInt32();
        var list = new List<Score>(k);
        for (int j = 0; j < k; j++) {
          var s = new Score();
          s.Mode = r.ReadByte(); r.ReadInt32(); Str(r); s.Player = Str(r); Str(r);
          s.N300 = r.ReadUInt16(); s.N100 = r.ReadUInt16(); s.N50 = r.ReadUInt16(); s.Geki = r.ReadUInt16(); s.Katu = r.ReadUInt16(); s.Miss = r.ReadUInt16();
          s.Score_ = r.ReadInt32(); s.Combo = r.ReadUInt16(); r.ReadBoolean(); s.Mods = r.ReadInt32();
          Str(r); s.Date = r.ReadInt64(); r.ReadInt32(); r.ReadInt64();
          if ((s.Mods & (1 << 23)) != 0) r.ReadDouble();
          list.Add(s);
        }
        all[md5] = list;
      }
      if (r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException("scores.db has an unexpected layout.");
    }
    return all;
  }
}
}
