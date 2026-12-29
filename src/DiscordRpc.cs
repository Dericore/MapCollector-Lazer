using System;
using System.Text;
using DiscordRPC;

namespace MapCollector {
public class DiscordPresence : IDisposable {
  const string AppId = "1587449631527276766";
  DiscordRpcClient client;
  bool enabled;

  public void SetEnabled(bool on) {
    if (enabled == on) return;
    enabled = on;
    if (on) {
      try {
        client = new DiscordRpcClient(AppId);
        client.Initialize();
      } catch (Exception) {
        DisposeClient();
      }
    } else {
      DisposeClient();
    }
  }

  void DisposeClient() {
    if (client == null) return;
    try { client.ClearPresence(); } catch (Exception) { }
    try { client.Dispose(); } catch (Exception) { }
    client = null;
  }

  static string Trunc(string s, int maxBytes = 120) {
    if (string.IsNullOrEmpty(s)) return "";
    if (Encoding.UTF8.GetByteCount(s) <= maxBytes) return s;
    int len = s.Length;
    while (len > 0 && Encoding.UTF8.GetByteCount(s, 0, len) > maxBytes - 3) len--;
    return s.Substring(0, len) + "...";
  }

  public void UpdateSong(Map map, string collectionName, double curSec, double durSec, bool paused) {
    if (!enabled || client == null || map == null) return;
    try {
      var assets = new Assets {
        LargeImageText = Trunc(string.IsNullOrEmpty(map.Diff) ? "Map Collector (osu!lazer)" : $"[{map.Diff}]")
      };
      if (map.SetId > 0)
        assets.LargeImageKey = $"https://assets.ppy.sh/beatmaps/{map.SetId}/covers/list.jpg";

      var rp = new RichPresence {
        Type = ActivityType.Listening,
        Details = Trunc(string.IsNullOrEmpty(map.Title) ? "Unknown Title" : map.Title),
        State = Trunc((paused ? "Paused · " : "") + (string.IsNullOrEmpty(map.Artist) ? "Unknown Artist" : map.Artist)),
        Assets = assets
      };

      if (!paused && durSec > 0) {
        var now = DateTime.UtcNow;
        rp.Timestamps = new Timestamps {
          Start = now - TimeSpan.FromSeconds(Math.Max(0, curSec)),
          End = now + TimeSpan.FromSeconds(Math.Max(0, durSec - curSec))
        };
      }

      if (map.Id > 0) {
        rp.Buttons = new[] {
          new DiscordRPC.Button { Label = "View Beatmap", Url = "https://osu.ppy.sh/b/" + map.Id }
        };
      }

      client.SetPresence(rp);
    } catch (Exception) { }
  }

  public void UpdateIdle(string collectionName, int mapCount) {
    if (!enabled || client == null) return;
    try {
      client.SetPresence(new RichPresence {
        Type = ActivityType.Playing,
        Details = Trunc(string.IsNullOrEmpty(collectionName) ? "Browsing All maps" : "Collection: " + collectionName),
        State = $"{mapCount:N0} maps in osu!lazer",
        Assets = new Assets { LargeImageText = "Map Collector (osu!lazer)" }
      });
    } catch (Exception) { }
  }

  public void Dispose() { DisposeClient(); }
}
}