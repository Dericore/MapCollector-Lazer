using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace MapCollector {
// The user's own backup (collections, local scores and optionally replays), to move to another computer.
public static class Backup {
  static readonly string[] Files = { "collection.db", "scores.db" };

  static void Add(ZipArchive zip, string path, string name) {
    using (var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
    using (var to = zip.CreateEntry(name, CompressionLevel.Optimal).Open()) from.CopyTo(to);
  }

  // Written to a temporary file first, so a failed backup never leaves a half file behind.
  public static string Create(string osu, string target, bool replays) {
    var temp = target + ".tmp";
    int files = 0, count = 0;
    try {
      if (File.Exists(temp)) File.Delete(temp);
      using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create)) {
        foreach (var name in Files)
          if (File.Exists(Path.Combine(osu, name))) { Add(zip, Path.Combine(osu, name), name); files++; }
        var folder = Path.Combine(osu, "Data", "r");
        if (replays && Directory.Exists(folder))
          foreach (var file in Directory.GetFiles(folder, "*.osr")) { Add(zip, file, "Data/r/" + Path.GetFileName(file)); count++; }
      }
      if (files == 0) throw new IOException("There is no collection.db or scores.db in your osu! folder yet.");
      if (File.Exists(target)) File.Delete(target);
      File.Move(temp, target);
    } finally { if (File.Exists(temp)) File.Delete(temp); }
    return files + " file(s)" + (replays ? " and " + count + " replay(s)" : "");
  }

  public static List<string> Contents(string source) {
    using (var zip = ZipFile.OpenRead(source))
      return Files.Where(n => zip.GetEntry(n) != null).ToList();
  }

  // Checks the files, keeps a copy of the current ones, then replaces them. Replays are only added.
  public static int Restore(string source, string osu, string safety) {
    var temp = Path.Combine(Path.GetTempPath(), "mapcollector-restore-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(temp);
    try {
      using (var zip = ZipFile.OpenRead(source)) {
        var names = Files.Where(n => zip.GetEntry(n) != null).ToList();
        if (names.Count == 0) throw new InvalidDataException("This is not a Map Collector backup.");
        foreach (var name in names) {
          var entry = zip.GetEntry(name);
          if (entry.Length > 500 << 20) throw new InvalidDataException(name + " is too large.");
          entry.ExtractToFile(Path.Combine(temp, name));
        }
        // Read everything before touching the game folder.
        if (names.Contains("collection.db")) OsuFiles.Collections(Path.Combine(temp, "collection.db"));
        if (names.Contains("scores.db")) OsuFiles.Scores(Path.Combine(temp, "scores.db"));

        Directory.CreateDirectory(safety);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        foreach (var name in names) {
          var current = Path.Combine(osu, name);
          if (File.Exists(current)) File.Copy(current, Path.Combine(safety, "before-restore-" + stamp + "-" + name));
        }
        foreach (var name in names) File.Copy(Path.Combine(temp, name), Path.Combine(osu, name), true);

        int replays = 0;
        var folder = Path.Combine(osu, "Data", "r");
        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith("Data/r/") && e.FullName.EndsWith(".osr"))) {
          // Only the file name is used, so a changed zip cannot write anywhere else.
          var file = Path.Combine(folder, Path.GetFileName(entry.FullName));
          if (File.Exists(file) || entry.Length > 20 << 20) continue;
          Directory.CreateDirectory(folder);
          entry.ExtractToFile(file); replays++;
        }
        return replays;
      }
    } finally { Directory.Delete(temp, true); }
  }
}
}
