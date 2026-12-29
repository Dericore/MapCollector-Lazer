using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Realms;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Models;
using osu.Game.Rulesets.Scoring;
using osu.Game.Scoring;

namespace MapCollector {
public static class LazerFiles {
  public static string GetRealmPath(string dir) {
    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
    var newer = Path.Combine(dir, "client_newer_version.realm");
    var def = Path.Combine(dir, "client.realm");
    bool hasNewer = File.Exists(newer), hasDef = File.Exists(def);
    if (hasNewer && hasDef)
      return File.GetLastWriteTimeUtc(newer) >= File.GetLastWriteTimeUtc(def) ? newer : def;
    if (hasNewer) return newer;
    if (hasDef) return def;
    return null;
  }

  public static bool IsLazerDir(string dir) { return GetRealmPath(dir) != null; }

  public static string DetectLazerDir() {
    var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osu");
    var ini = Path.Combine(appData, "storage.ini");
    if (File.Exists(ini)) {
      try {
        foreach (var line in File.ReadLines(ini)) {
          var idx = line.IndexOf('=');
          if (idx > 0 && line.Substring(0, idx).Trim().Equals("FullPath", StringComparison.OrdinalIgnoreCase)) {
            var custom = line.Substring(idx + 1).Trim();
            if (IsLazerDir(custom)) return custom;
          }
        }
      } catch (Exception) { }
    }
    return IsLazerDir(appData) ? appData : null;
  }

  public static string DetectLazerExe() {
    var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    var candidates = new[] {
      Path.Combine(local, "osulazer", "osu!.exe"),
      Path.Combine(local, "Programs", "osu!lazer", "osu!.exe")
    };
    foreach (var c in candidates)
      if (File.Exists(c)) return c;
    return null;
  }

  public static string HashedFilePath(string lazerDir, string sha256) {
    if (string.IsNullOrEmpty(lazerDir) || string.IsNullOrEmpty(sha256) || sha256.Length < 2) return null;
    var p1 = Path.Combine(lazerDir, "files", sha256.Substring(0, 1), sha256.Substring(0, 2), sha256);
    if (File.Exists(p1)) return p1;
    var p2 = Path.Combine(lazerDir, "files", sha256.Substring(0, 2), sha256);
    return File.Exists(p2) ? p2 : null;
  }

  static int MapOnlineStatus(BeatmapOnlineStatus status) {
    switch (status) {
      case BeatmapOnlineStatus.Ranked: return 4;
      case BeatmapOnlineStatus.Approved: return 5;
      case BeatmapOnlineStatus.Qualified: return 6;
      case BeatmapOnlineStatus.Loved: return 7;
      case BeatmapOnlineStatus.Pending:
      case BeatmapOnlineStatus.WIP:
      case BeatmapOnlineStatus.Graveyard: return 2;
      case BeatmapOnlineStatus.LocallyModified:
      case BeatmapOnlineStatus.None: return 1;
      default: return 0;
    }
  }

  static int MapScoreRank(ScoreRank rank) {
    switch (rank) {
      case ScoreRank.XH: return 0;
      case ScoreRank.X: return 1;
      case ScoreRank.SH: return 2;
      case ScoreRank.S: return 3;
      case ScoreRank.A: return 4;
      case ScoreRank.B: return 5;
      case ScoreRank.C: return 6;
      default: return 7;
    }
  }

  static Realm OpenReadOnlyCopy(string realmPath, out string tempDir, out int schemaVersion) {
    tempDir = Path.Combine(Path.GetTempPath(), "mc-realm-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tempDir);
    var tempPath = Path.Combine(tempDir, Path.GetFileName(realmPath));
    using (var src = new FileStream(realmPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
    using (var dst = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
      src.CopyTo(dst);

    for (ulong sv = 35; sv <= 120; sv++) {
      var config = new RealmConfiguration(tempPath) { SchemaVersion = sv, IsReadOnly = true };
      try {
        var realm = Realm.GetInstance(config);
        schemaVersion = (int)sv;
        return realm;
      } catch (Exception) { }
    }
    throw new InvalidDataException("Could not open client.realm (unsupported schema version).");
  }

  public static void Load(string lazerDir, out int schemaVersion, out List<Map> maps, out List<Coll> colls, out Dictionary<string, List<Score>> scores, out string warning) {
    var realmPath = GetRealmPath(lazerDir);
    if (realmPath == null) throw new FileNotFoundException("client.realm not found in: " + lazerDir);

    maps = new List<Map>();
    colls = new List<Coll>();
    scores = new Dictionary<string, List<Score>>(StringComparer.OrdinalIgnoreCase);
    warning = null;

    string tempDir = null;
    try {
      using (var realm = OpenReadOnlyCopy(realmPath, out tempDir, out schemaVersion)) {
        foreach (var set in realm.All<BeatmapSetInfo>()) {
          if (set.DeletePending) continue;
          var fileMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
          if (set.Files != null) {
            foreach (var nf in set.Files) {
              if (!string.IsNullOrEmpty(nf.Filename) && nf.File != null && !string.IsNullOrEmpty(nf.File.Hash))
                fileMap[nf.Filename.Replace('\\', '/')] = nf.File.Hash;
            }
          }

          string setKey = set.ID.ToString();
          foreach (var bm in set.Beatmaps) {
            if (string.IsNullOrEmpty(bm.MD5Hash)) continue;
            var meta = bm.Metadata;
            var diff = bm.Difficulty;
            var m = new Map {
              Md5 = bm.MD5Hash.ToLowerInvariant(),
              Artist = meta?.Artist ?? "",
              Title = meta?.Title ?? "",
              Diff = bm.DifficultyName ?? "",
              Mapper = meta?.Author?.Username ?? "",
              Audio = meta?.AudioFile ?? "",
              OsuFile = bm.Path ?? "",
              Folder = setKey,
              Id = bm.OnlineID > 0 ? bm.OnlineID : 0,
              SetId = set.OnlineID > 0 ? set.OnlineID : 0,
              Status = MapOnlineStatus(bm.Status),
              Mode = bm.Ruleset != null ? bm.Ruleset.OnlineID : 0,
              Objects = bm.TotalObjectCount,
              Length = (int)Math.Round(bm.Length),
              Drain = (int)Math.Round(bm.Length),
              Ar = diff != null ? diff.ApproachRate : 0,
              Cs = diff != null ? diff.CircleSize : 0,
              Hp = diff != null ? diff.DrainRate : 0,
              Od = diff != null ? diff.OverallDifficulty : 0,
              Stars = bm.StarRating,
              Bpm = Math.Round(bm.BPM),
              Unplayed = !bm.LastPlayed.HasValue,
              LastPlayed = bm.LastPlayed.HasValue ? bm.LastPlayed.Value.UtcDateTime.Ticks : 0
            };

            if (!string.IsNullOrEmpty(m.OsuFile))
              fileMap.TryGetValue(m.OsuFile.Replace('\\', '/'), out m.OsuFileHash);
            if (string.IsNullOrEmpty(m.OsuFileHash) && !string.IsNullOrEmpty(bm.Hash))
              m.OsuFileHash = bm.Hash;
            if (!string.IsNullOrEmpty(m.Audio))
              fileMap.TryGetValue(m.Audio.Replace('\\', '/'), out m.AudioFileHash);
            var bgName = meta?.BackgroundFile;
            if (!string.IsNullOrEmpty(bgName))
              fileMap.TryGetValue(bgName.Replace('\\', '/'), out m.BgFileHash);

            m.SetFiles = fileMap;
            maps.Add(m);
          }
        }

        foreach (var c in realm.All<BeatmapCollection>()) {
          var coll = new Coll { Name = c.Name ?? "" };
          if (c.BeatmapMD5Hashes != null) {
            foreach (var h in c.BeatmapMD5Hashes)
              if (!string.IsNullOrEmpty(h)) coll.Hashes.Add(h.ToLowerInvariant());
          }
          colls.Add(coll);
        }

        try {
          foreach (var s in realm.All<ScoreInfo>()) {
            if (s.DeletePending) continue;
            var md5 = !string.IsNullOrEmpty(s.BeatmapHash) ? s.BeatmapHash : s.BeatmapInfo?.MD5Hash;
            if (string.IsNullOrEmpty(md5)) continue;
            md5 = md5.ToLowerInvariant();

            int misses = 0;
            try {
              if (s.Statistics != null) s.Statistics.TryGetValue(HitResult.Miss, out misses);
            } catch (Exception) { }

            var sc = new Score {
              Player = s.User?.Username ?? "Player",
              Score_ = s.TotalScore,
              Combo = s.MaxCombo,
              Miss = misses,
              Mods = 0,
              Mode = s.Ruleset != null ? s.Ruleset.OnlineID : 0,
              Date = s.Date.UtcDateTime.Ticks,
              PrecomputedGrade = MapScoreRank(s.Rank)
            };

            List<Score> list;
            if (!scores.TryGetValue(md5, out list)) scores[md5] = list = new List<Score>();
            list.Add(sc);
          }
        } catch (Exception ex) {
          warning = "Scores could not be read: " + ex.Message;
        }
      }
    } finally {
      if (tempDir != null) {
        try { Directory.Delete(tempDir, true); } catch (Exception) { }
      }
    }
  }

  public static List<Coll> ReadCollections(string lazerDir, out int schemaVersion) {
    var realmPath = GetRealmPath(lazerDir);
    if (realmPath == null) throw new FileNotFoundException("client.realm not found.");
    string tempDir = null;
    try {
      using (var realm = OpenReadOnlyCopy(realmPath, out tempDir, out schemaVersion)) {
        var list = new List<Coll>();
        foreach (var c in realm.All<BeatmapCollection>()) {
          var coll = new Coll { Name = c.Name ?? "" };
          if (c.BeatmapMD5Hashes != null)
            foreach (var h in c.BeatmapMD5Hashes)
              if (!string.IsNullOrEmpty(h)) coll.Hashes.Add(h.ToLowerInvariant());
          list.Add(coll);
        }
        return list;
      }
    } finally {
      if (tempDir != null) {
        try { Directory.Delete(tempDir, true); } catch (Exception) { }
      }
    }
  }

  public static string SaveCollections(string lazerDir, List<Coll> colls, string backupsDir) {
    var realmPath = GetRealmPath(lazerDir);
    if (realmPath == null) throw new FileNotFoundException("client.realm not found.");

    int exactSchema;
    ReadCollections(lazerDir, out exactSchema);

    Directory.CreateDirectory(backupsDir);
    var stem = Path.Combine(backupsDir, "client-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
    var backup = stem + Path.GetExtension(realmPath);
    for (int n = 2; File.Exists(backup); n++) backup = stem + "-" + n + Path.GetExtension(realmPath);
    File.Copy(realmPath, backup);

    var config = new RealmConfiguration(realmPath) {
      SchemaVersion = (ulong)exactSchema,
      IsReadOnly = false
    };

    using (var realm = Realm.GetInstance(config)) {
      realm.Write(() => {
        var existing = realm.All<BeatmapCollection>().ToList();
        var used = new HashSet<BeatmapCollection>();

        foreach (var target in colls) {
          var match = existing.FirstOrDefault(e => !used.Contains(e) && e.Name == target.Name);
          if (match == null) {
            match = new BeatmapCollection { Name = target.Name ?? "", LastModified = DateTimeOffset.UtcNow };
            realm.Add(match);
          } else {
            used.Add(match);
            match.Name = target.Name ?? "";
            match.LastModified = DateTimeOffset.UtcNow;
            match.BeatmapMD5Hashes.Clear();
          }
          if (target.Hashes != null) {
            foreach (var h in target.Hashes)
              if (!string.IsNullOrEmpty(h)) match.BeatmapMD5Hashes.Add(h.ToLowerInvariant());
          }
        }

        foreach (var old in existing) {
          if (!used.Contains(old)) realm.Remove(old);
        }
      });
    }
    return backup;
  }

  public static bool HasValidOsuEntry(byte[] cleanZip) {
    try {
      using (var ms = new MemoryStream(cleanZip))
      using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
        return zip.Entries.Any(e => e.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase) && e.Length > 64);
    } catch (Exception) { return false; }
  }

  public static byte[] UnwrapOszBuffer(byte[] b) {
    if (b == null || b.Length <= 4096) return null;
    int pk = -1;
    for (int i = 0; i <= b.Length - 4; i++) {
      if (b[i] == 0x50 && b[i + 1] == 0x4b && b[i + 2] == 0x03 && b[i + 3] == 0x04) { pk = i; break; }
    }
    if (pk < 0 || b.Length - pk <= 4096) return null;
    int end = b.Length;
    if (pk > 0) {
      int cr = Array.IndexOf(b, (byte)0x0d);
      if (cr > 0) {
        var bnd = new byte[cr];
        Buffer.BlockCopy(b, 0, bnd, 0, cr);
        for (int i = b.Length - bnd.Length; i > pk; i--) {
          bool eq = true;
          for (int j = 0; j < bnd.Length; j++) { if (b[i + j] != bnd[j]) { eq = false; break; } }
          if (eq) { end = Math.Max(pk, i - 2); break; }
        }
      }
    }
    var clean = new byte[end - pk];
    Buffer.BlockCopy(b, pk, clean, 0, clean.Length);
    return HasValidOsuEntry(clean) ? clean : null;
  }

  public static async Task<Tuple<int, int>> ImportOszFolderAsync(string exePath, string lazerDir, string downloadsDir) {
    if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
      throw new FileNotFoundException("osu!(lazer) executable not found. Choose osu!.exe in Settings.");
    if (!Directory.Exists(downloadsDir)) return Tuple.Create(0, 0);

    var rawFiles = Directory.GetFiles(downloadsDir, "*.osz");
    var validFiles = new List<string>();
    var failedDir = Path.Combine(downloadsDir, "Failed");
    int corrupted = 0;

    foreach (var full in rawFiles) {
      try {
        var raw = File.ReadAllBytes(full);
        var clean = UnwrapOszBuffer(raw);
        if (clean != null) {
          if (clean.Length != raw.Length) File.WriteAllBytes(full, clean);
          validFiles.Add(full);
        } else {
          Directory.CreateDirectory(failedDir);
          var dest = Path.Combine(failedDir, Path.GetFileName(full));
          if (File.Exists(dest)) File.Delete(dest);
          File.Move(full, dest);
          corrupted++;
        }
      } catch (Exception) { }
    }

    if (validFiles.Count == 0) return Tuple.Create(0, corrupted);

    if (Process.GetProcessesByName("osu!").Length == 0) {
      Process.Start(new ProcessStartInfo(exePath) {
        WorkingDirectory = Path.GetDirectoryName(exePath),
        UseShellExecute = false
      });
      for (int w = 0; w < 20; w++) {
        await Task.Delay(500);
        if (Process.GetProcessesByName("osu!").Length > 0) break;
      }
      await Task.Delay(2500);
    }

    var logsDir = Path.Combine(lazerDir, "logs");
    string latestLog = "";
    long startOffset = 0;
    if (Directory.Exists(logsDir)) {
      var newest = Directory.GetFiles(logsDir, "*.database.log")
        .Where(f => !Path.GetFileName(f).Contains("performance"))
        .OrderByDescending(File.GetLastWriteTimeUtc)
        .FirstOrDefault();
      if (newest != null) {
        latestLog = newest;
        startOffset = new FileInfo(newest).Length;
      }
    }

    for (int i = 0; i < validFiles.Count; i += 15) {
      var batch = validFiles.Skip(i).Take(15).ToList();
      var psi = new ProcessStartInfo(exePath) {
        WorkingDirectory = Path.GetDirectoryName(exePath),
        UseShellExecute = false
      };
      foreach (var f in batch) psi.ArgumentList.Add(f);
      Process.Start(psi);
      await Task.Delay(1000);
    }

    var rejected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    int movedRejected = 0;
    var re = new Regex(@"Could not import \(([^)]+\.osz)\)|first \.osu file of beatmap archive \(([^/\\)]+\.osz)", RegexOptions.IgnoreCase);

    for (int tick = 0; tick < 8; tick++) {
      await Task.Delay(2000);
      if (!Directory.Exists(logsDir)) continue;
      var activeLog = Directory.GetFiles(logsDir, "*.database.log")
        .Where(f => !Path.GetFileName(f).Contains("performance"))
        .OrderByDescending(File.GetLastWriteTimeUtc)
        .FirstOrDefault();
      if (activeLog == null) continue;
      long readFrom = string.Equals(activeLog, latestLog, StringComparison.OrdinalIgnoreCase) ? startOffset : 0;
      using (var fs = new FileStream(activeLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
        if (fs.Length <= readFrom) continue;
        fs.Seek(readFrom, SeekOrigin.Begin);
        var buf = new byte[fs.Length - readFrom];
        int read = fs.Read(buf, 0, buf.Length);
        var text = Encoding.UTF8.GetString(buf, 0, read);
        foreach (Match m in re.Matches(text)) {
          var fn = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
          if (!string.IsNullOrEmpty(fn)) rejected.Add(Path.GetFileName(fn));
        }
      }
      foreach (var fn in rejected) {
        var src = Path.Combine(downloadsDir, fn);
        if (File.Exists(src)) {
          Directory.CreateDirectory(failedDir);
          var dest = Path.Combine(failedDir, fn);
          try { if (File.Exists(dest)) File.Delete(dest); File.Move(src, dest); movedRejected++; } catch (Exception) { }
        }
      }
    }

    return Tuple.Create(validFiles.Count - movedRejected, corrupted + movedRejected);
  }
}
}