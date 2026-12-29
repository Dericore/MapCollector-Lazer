using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;

namespace MapCollector {
public class Mirror {
  public string Name, Full, NoVideo, Lookup, SetInfo;
  int failures; DateTime until = DateTime.MinValue;
  public bool Throttled;
  public bool Resting { get { lock (this) return DateTime.UtcNow < until; } }
  public TimeSpan Wait { get { lock (this) return until - DateTime.UtcNow; } }
  public void Worked() { lock (this) failures = 0; }
  public void Failed(int retryAfter) {
    lock (this) {
      if (retryAfter > 0) { until = DateTime.UtcNow.AddSeconds(Math.Min(retryAfter, 120)); Throttled = true; }
      else if (++failures >= 3) { until = DateTime.UtcNow.AddSeconds(60); failures = 0; Throttled = false; }
    }
  }
  public static List<Mirror> Defaults() {
    const string hinai = "https://mirror.hinamizawa.ai", nekoha = "https://mirror.nekoha.moe/api/beatmapsets";
    return new List<Mirror> {
      new Mirror { Name = "hinai", Full = hinai + "/api/v1/hinai/d/{id}", NoVideo = hinai + "/api/v1/hinai/d/{id}n", Lookup = hinai + "/v3/osu/beatmaps/md5/{md5}", SetInfo = hinai + "/api/v1/hinai/s/{id}" },
      new Mirror { Name = "osu.direct", Full = "https://osu.direct/api/d/{id}", NoVideo = "https://osu.direct/api/d/{id}?noVideo=1", Lookup = "https://osu.direct/api/v2/md5/{md5}" },
      new Mirror { Name = "Mino", Full = "https://catboy.best/d/{id}", NoVideo = "https://catboy.best/d/{id}n", Lookup = "https://catboy.best/api/v2/md5/{md5}" },
      new Mirror { Name = "Nekoha", Full = nekoha + "/{id}/download", NoVideo = nekoha + "/{id}/download", Lookup = nekoha + "/search?q=md5%3D{md5}&downloaded=any", SetInfo = nekoha + "/{id}" },
      new Mirror { Name = "NeriNyan", Full = "https://api.nerinyan.moe/d/{id}", NoVideo = "https://api.nerinyan.moe/d/{id}?nv=1" },
      new Mirror { Name = "Sayobot", Full = "https://dl.sayobot.cn/beatmaps/download/full/{id}", NoVideo = "https://dl.sayobot.cn/beatmaps/download/novideo/{id}" },
    };
  }
}

public class Found {
  public Dictionary<int, List<string>> Sets = new Dictionary<int, List<string>>();
  public List<string> NotFound = new List<string>(), Unchecked = new List<string>();
  public Dictionary<string, string[]> Names = new Dictionary<string, string[]>();
}

public class Result {
  public int Saved, Present, Outdated, Done, Total;
  public string Mirror = "", Stopped;
  public List<int> Failed = new List<int>();
  public Dictionary<string, string> States = new Dictionary<string, string>();
}

public class Downloader {
  public List<Mirror> Mirrors = Mirror.Defaults();
  public string Agent = "MapCollector";
  public readonly ManualResetEventSlim Running = new ManualResetEventSlim(true);
  long bytes;
  public long Bytes { get { return Interlocked.Read(ref bytes); } }
  public Result Live;
  readonly CancellationTokenSource cancel = new CancellationTokenSource();
  public void Cancel() { cancel.Cancel(); Running.Set(); }
  public bool Cancelled { get { return cancel.IsCancellationRequested; } }

  class Reply { public int Status; public int RetryAfter; }
  class DiskException : Exception { public DiskException(Exception inner) : base(inner.Message, inner) { } }

  Reply Get(string url, Stream into, long limit) {
    var reply = new Reply();
    try {
      var request = (HttpWebRequest)WebRequest.Create(url);
      request.UserAgent = Agent; request.Timeout = 30000; request.ReadWriteTimeout = 60000;
      using (cancel.Token.Register(request.Abort))
      using (var response = (HttpWebResponse)request.GetResponse())
      using (var source = response.GetResponseStream()) {
        var buffer = new byte[1 << 16]; long total = 0; int n;
        while ((n = source.Read(buffer, 0, buffer.Length)) > 0) {
          if ((total += n) > limit) return reply;
          try { into.Write(buffer, 0, n); } catch (IOException ex) { throw new DiskException(ex); }
          Interlocked.Add(ref bytes, n);
          cancel.Token.ThrowIfCancellationRequested();
        }
        if (response.ContentLength >= 0 && total != response.ContentLength) return reply;
        reply.Status = (int)response.StatusCode;
      }
    } catch (WebException ex) {
      cancel.Token.ThrowIfCancellationRequested();
      var response = ex.Response as HttpWebResponse;
      if (response != null) {
        reply.Status = (int)response.StatusCode;
        int seconds;
        if (reply.Status == 429 || reply.Status == 503) reply.RetryAfter = int.TryParse(response.Headers["Retry-After"], out seconds) && seconds > 0 ? seconds : 30;
        response.Close();
      }
    } catch (IOException) { cancel.Token.ThrowIfCancellationRequested(); }
    return reply;
  }

  JsonNode Json(Mirror mirror, string url, out int status) {
    using (var memory = new MemoryStream()) {
      var reply = Get(url, memory, 8 << 20);
      status = reply.Status;
      if (reply.Status == 200) {
        try {
          var value = JsonNode.Parse(Encoding.UTF8.GetString(memory.ToArray()));
          mirror.Worked(); return value;
        } catch (Exception) { status = 0; }
      }
      if (reply.Status != 404) mirror.Failed(reply.RetryAfter); else mirror.Worked();
      return null;
    }
  }

  static string Text(JsonObject map, string key) {
    JsonNode value;
    if (map != null && map.TryGetPropertyValue(key, out value) && value != null) {
      try { return value.GetValue<string>(); } catch (Exception) { return value.ToString(); }
    }
    return null;
  }

  static int SetId(JsonNode node) {
    var map = node as JsonObject;
    if (map == null) return 0;
    foreach (var name in new[] { "beatmapset_id", "ParentSetID", "ParentSetId" }) {
      var s = Text(map, name);
      int id;
      if (s != null && int.TryParse(s, out id)) return id;
    }
    return 0;
  }

  void WaitForMirror(IEnumerable<Mirror> mirrors) {
    var list = mirrors.ToList();
    if (list.All(m => m.Resting)) cancel.Token.WaitHandle.WaitOne(list.Min(m => m.Wait) + TimeSpan.FromMilliseconds(100));
    cancel.Token.ThrowIfCancellationRequested();
  }

  static IEnumerable<JsonObject> Maps(JsonNode node) {
    var map = node as JsonObject;
    if (map != null) {
      yield return map;
      foreach (var kv in map)
        foreach (var m in Maps(kv.Value)) yield return m;
    }
    var list = node as JsonArray;
    if (list != null) {
      foreach (var item in list)
        foreach (var m in Maps(item)) yield return m;
    }
  }

  static int FromSearch(JsonNode node, string hash, out JsonNode set, out string version) {
    set = null; version = null;
    var root = node as JsonObject;
    JsonNode value;
    if (root == null || !root.TryGetPropertyValue("beatmapsets", out value) || !(value is JsonArray)) return 0;
    foreach (var item in (JsonArray)value) {
      foreach (var map in Maps(item)) {
        if (string.Equals(Text(map, "checksum"), hash, StringComparison.OrdinalIgnoreCase)) {
          var found = item as JsonObject;
          var idStr = Text(found, "id");
          int number;
          if (idStr != null && int.TryParse(idStr, out number)) {
            set = item; version = Text(map, "version"); return number;
          }
        }
      }
    }
    return 0;
  }

  static string SetName(JsonNode node) {
    foreach (var map in Maps(node)) {
      string artist = Text(map, "artist") ?? Text(map, "Artist"), title = Text(map, "title") ?? Text(map, "Title");
      if (!string.IsNullOrEmpty(title)) return string.IsNullOrEmpty(artist) ? title : artist + " - " + title;
    }
    return null;
  }

  void WaitIfThrottled(Mirror mirror) {
    while (mirror.Resting && mirror.Throttled) {
      cancel.Token.WaitHandle.WaitOne(mirror.Wait + TimeSpan.FromMilliseconds(100));
      cancel.Token.ThrowIfCancellationRequested();
    }
  }

  void Parallel2(int count, Action<int> work) {
    int next = -1; Exception problem = null;
    var threads = Enumerable.Range(0, 2).Select(_ => new Thread(() => {
      try {
        int i;
        while (problem == null && (i = Interlocked.Increment(ref next)) < count) { Running.Wait(cancel.Token); work(i); }
      } catch (OperationCanceledException) { } catch (Exception ex) { problem = ex; }
    }) { IsBackground = true }).ToList();
    threads.ForEach(t => t.Start()); threads.ForEach(t => t.Join());
    if (problem != null && !Cancelled) throw problem;
  }

  public Found Find(List<string> hashes, Action<int, int, int> progress) {
    var found = new Found();
    var wanted = hashes.Where(h => h != null && Regex.IsMatch(h, "^[0-9a-fA-F]{32}$")).Select(h => h.ToLowerInvariant()).Distinct().ToList();
    var pending = new HashSet<string>(wanted);
    var looked = new HashSet<int>();
    int done = 0;
    Action<string, int> place = (hash, set) => {
      lock (found) {
        if (!pending.Remove(hash)) return;
        List<string> list;
        if (!found.Sets.TryGetValue(set, out list)) found.Sets[set] = list = new List<string>();
        list.Add(hash); done++;
      }
    };
    Parallel2(wanted.Count, i => {
      var hash = wanted[i];
      lock (found) if (!pending.Contains(hash)) return;
      bool answered = false; int set = 0; Mirror source = null; JsonNode hit = null; string version = null;
      var main = Mirrors.First(m => m.Lookup != null);
      for (int attempt = 0; attempt < 4 && set == 0 && !answered; attempt++) {
        WaitIfThrottled(main);
        foreach (var mirror in Mirrors.Where(m => m.Lookup != null)) {
          if (mirror.Resting) continue;
          int status;
          var json = Json(mirror, mirror.Lookup.Replace("{md5}", hash), out status);
          if (status == 404 && mirror == main) answered = true;
          if ((set = SetId(json)) > 0) { source = mirror; hit = json; version = Text(json as JsonObject, "version"); break; }
          if ((set = FromSearch(json, hash, out hit, out version)) > 0) { source = mirror; break; }
        }
        if (!main.Resting || !main.Throttled) break;
      }
      if (set > 0) {
        place(hash, set);
        var name = SetName(hit);
        lock (found) found.Names[hash] = new[] { name, version };
        bool first; lock (found) first = looked.Add(set);
        if (first && source.SetInfo != null && pending.Count > 0) {
          int status;
          var info = Json(source, source.SetInfo.Replace("{id}", set.ToString()), out status);
          name = name ?? SetName(info);
          foreach (var map in Maps(info)) {
            var other = Text(map, "checksum") ?? Text(map, "FileMD5") ?? Text(map, "file_md5");
            if (other == null) continue;
            other = other.ToLowerInvariant();
            lock (found) if (pending.Contains(other)) found.Names[other] = new[] { name, Text(map, "version") ?? Text(map, "Version") };
            place(other, set);
          }
        }
      } else lock (found) {
        if (pending.Remove(hash)) { (answered ? found.NotFound : found.Unchecked).Add(hash); done++; }
      }
      lock (found) progress(done, wanted.Count, found.Sets.Count);
    });
    return found;
  }

  class Package { public HashSet<string> Hashes = new HashSet<string>(); public string Title; }

  static Package Inspect(string path) {
    try {
      using (var zip = ZipFile.OpenRead(path))
      using (var md5 = MD5.Create()) {
        var package = new Package();
        foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".osu", StringComparison.OrdinalIgnoreCase)).Take(300)) {
          if (entry.Length > 20 << 20) continue;
          var bytes = new MemoryStream();
          using (var s = entry.Open()) s.CopyTo(bytes);
          package.Hashes.Add(BitConverter.ToString(md5.ComputeHash(bytes.ToArray())).Replace("-", "").ToLowerInvariant());
          if (package.Title == null) {
            var text = Encoding.UTF8.GetString(bytes.ToArray());
            var artist = Regex.Match(text, @"^Artist:(.*)$", RegexOptions.Multiline).Groups[1].Value.Trim();
            var title = Regex.Match(text, @"^Title:(.*)$", RegexOptions.Multiline).Groups[1].Value.Trim();
            if (title.Length > 0) package.Title = artist + " - " + title;
          }
        }
        return package.Hashes.Count > 0 ? package : null;
      }
    } catch (InvalidDataException) { return null; }
  }

  static bool Present(string dlDir, HashSet<string> ownedHashes, HashSet<int> ownedSetIds, int set, List<string> wanted, out HashSet<string> inside) {
    inside = null;
    if (ownedHashes != null && wanted.All(ownedHashes.Contains)) return true;
    if (ownedSetIds != null && ownedSetIds.Contains(set) && wanted.Count == 0) return true;
    if (Directory.Exists(dlDir)) {
      var prefix = set + " ";
      foreach (var osz in Directory.GetFiles(dlDir, prefix + "*.osz").Concat(new[] { Path.Combine(dlDir, set + ".osz") }.Where(File.Exists))) {
        var package = Inspect(osz);
        if (package != null) { inside = package.Hashes; return true; }
      }
    }
    return false;
  }

  public Result Download(Dictionary<int, List<string>> sets, string dlDir, string temp, bool video, HashSet<string> ownedHashes, HashSet<int> ownedSetIds, Action<int, int, int, string> progress) {
    var queue = sets.ToList(); int done = 0, inRow = 0;
    var result = Live = new Result { Total = queue.Count };
    Action<List<string>, string> mark = (hashes, state) => { lock (result) foreach (var h in hashes) result.States[h] = state; };
    Directory.CreateDirectory(temp);
    Directory.CreateDirectory(dlDir);
    Parallel2(queue.Count, i => {
      int set = queue[i].Key; var wanted = queue[i].Value; var used = "";
      try {
        HashSet<string> inside;
        if (Present(dlDir, ownedHashes, ownedSetIds, set, wanted, out inside)) {
          lock (result) result.Present++;
          mark(wanted.Where(h => inside == null || inside.Contains(h)).ToList(), "downloaded");
          mark(wanted.Where(h => inside != null && !inside.Contains(h)).ToList(), "different");
        }
        else {
          var part = Path.Combine(temp, set + ".part"); var spare = Path.Combine(temp, set + ".spare");
          Package best = null; bool complete = false, reached = false;
          WaitIfThrottled(Mirrors[0]);
          WaitForMirror(Mirrors);
          try {
            foreach (var mirror in Mirrors) {
              if (mirror.Resting) continue;
              cancel.Token.ThrowIfCancellationRequested();
              lock (result) { result.Mirror = mirror.Name; progress(done, queue.Count, result.Failed.Count, mirror.Name); }
              Reply reply;
              using (var file = File.Create(part)) reply = Get((video ? mirror.Full : mirror.NoVideo).Replace("{id}", set.ToString()), file, 600L << 20);
              if (reply.Status != 0) reached = true;
              if (reply.Status == 200 && File.Exists(part)) {
                var raw = File.ReadAllBytes(part);
                var unwrapped = LazerFiles.UnwrapOszBuffer(raw);
                if (unwrapped != null && unwrapped.Length != raw.Length) File.WriteAllBytes(part, unwrapped);
              }
              var package = reply.Status == 200 ? Inspect(part) : null;
              if (package == null) { if (reply.Status != 404) mirror.Failed(reply.RetryAfter); continue; }
              mirror.Worked();
              complete = wanted.All(package.Hashes.Contains);
              if (complete || best == null) { File.Delete(spare); File.Move(part, spare); best = package; used = mirror.Name; }
              if (complete) break;
            }
            if (best != null) {
              var name = Store.SafeName(set + " " + (best.Title ?? "")) + ".osz";
              var target = Path.Combine(dlDir, name);
              var unfinished = target + ".part";
              try {
                File.Copy(spare, unfinished, true);
                if (File.Exists(target)) File.Delete(target);
                File.Move(unfinished, target);
              } finally { File.Delete(unfinished); }
              lock (result) { result.Saved++; if (!complete) result.Outdated++; inRow = 0; }
              mark(wanted.Where(best.Hashes.Contains).ToList(), "downloaded");
              mark(wanted.Where(h => !best.Hashes.Contains(h)).ToList(), "different");
            } else lock (result) {
              result.Failed.Add(set); mark(wanted, "failed");
              if (reached) inRow = 0;
              else if (++inRow >= 8) { result.Stopped = "Several downloads failed in a row. Check your internet connection and try again."; Cancel(); }
            }
          } finally { File.Delete(part); File.Delete(spare); }
        }
      } catch (IOException ex) { lock (result) result.Stopped = ex.Message; Cancel(); }
        catch (DiskException ex) { lock (result) result.Stopped = ex.Message; Cancel(); }
        catch (UnauthorizedAccessException ex) { lock (result) result.Stopped = ex.Message; Cancel(); }
      lock (result) { result.Done = ++done; progress(done, queue.Count, result.Failed.Count, used); }
    });
    return result;
  }
}
}