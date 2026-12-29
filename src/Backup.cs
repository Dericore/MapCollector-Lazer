using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace MapCollector {
public static class Backup {
  const string CollFile = "collection.db";

  public static string Create(string lazerDir, string target) {
    int sv;
    var colls = LazerFiles.ReadCollections(lazerDir, out sv);
    var tempDb = Path.Combine(Path.GetTempPath(), "mc-backup-" + Guid.NewGuid().ToString("N") + ".db");
    var tempZip = target + ".tmp";
    try {
      Store.Write(tempDb, 20230000, colls);
      if (File.Exists(tempZip)) File.Delete(tempZip);
      using (var zip = ZipFile.Open(tempZip, ZipArchiveMode.Create))
        zip.CreateEntryFromFile(tempDb, CollFile, CompressionLevel.Optimal);
      if (File.Exists(target)) File.Delete(target);
      File.Move(tempZip, target);
      return colls.Count + " collection(s)";
    } finally {
      if (File.Exists(tempDb)) File.Delete(tempDb);
      if (File.Exists(tempZip)) File.Delete(tempZip);
    }
  }

  public static List<string> Contents(string source) {
    using (var zip = ZipFile.OpenRead(source))
      return zip.GetEntry(CollFile) != null ? new List<string> { CollFile } : new List<string>();
  }

  public static int Restore(string source, string lazerDir, string safety) {
    var temp = Path.Combine(Path.GetTempPath(), "mapcollector-restore-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(temp);
    try {
      using (var zip = ZipFile.OpenRead(source)) {
        var entry = zip.GetEntry(CollFile);
        if (entry == null) throw new InvalidDataException("This is not a Map Collector backup.");
        if (entry.Length > 500 << 20) throw new InvalidDataException("Backup is too large.");
        var dbPath = Path.Combine(temp, CollFile);
        entry.ExtractToFile(dbPath);
        var colls = OsuFiles.Collections(dbPath);
        LazerFiles.SaveCollections(lazerDir, colls, safety);
        return colls.Count;
      }
    } finally {
      Directory.Delete(temp, true);
    }
  }
}
}