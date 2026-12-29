using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("Map Collector")]
[assembly: AssemblyProduct("Map Collector")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]
[assembly: AssemblyDescription("Beatmap collection manager for osu!(lazer). Unofficial fan project.")]
[assembly: AssemblyCompany("fentary")]
[assembly: AssemblyCopyright("Copyright (C) 2026 fentary. GPL-3.0.")]

namespace MapCollector {
public class Request {
  public string cmd, name, file, log;
  public int i = -1;
  public double cur, dur;
  public bool paused;
  public bool value;
  public List<string> hashes;
  public List<Coll> collections;
}

public class Missing { public int set; public string name, diff, state; }

public class Window : Form {
  readonly WebView2 web = new WebView2 { Dock = DockStyle.Fill };
  readonly DiscordPresence rpc = new DiscordPresence();
  static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true };
  readonly string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MapCollector");
  string osuDir, songs, exePath;
  int version;
  long stamp;
  List<Coll> loaded = new List<Coll>();
  bool dirty;
  List<Map> maps = new List<Map>();

  public Window() {
    Text = "Map Collector (osu!lazer)";
    var area = Screen.PrimaryScreen.WorkingArea;
    MinimumSize = new System.Drawing.Size(Math.Min(1100, area.Width), Math.Min(700, area.Height));
    Width = Math.Min(1400, area.Width); Height = Math.Min(880, area.Height);
    StartPosition = FormStartPosition.CenterScreen;
    BackColor = System.Drawing.Color.FromArgb(8, 10, 18);
    try { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
    Controls.Add(web);
    web.DefaultBackgroundColor = BackColor;
    Load += async (s, e) => await Start();
    FormClosing += (s, e) => {
      if (working && MessageBox.Show(this, "A download is running. Stop it and close?", Text,
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) { e.Cancel = true; return; }
      if (dirty && MessageBox.Show(this, "You have unsaved collection changes. Close without saving?", Text,
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) e.Cancel = true;
      else { if (job != null) job.Cancel(); rpc.Dispose(); }
    };
  }

  [DllImport("user32.dll")] static extern bool ReleaseCapture();
  [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

  protected override void OnHandleCreated(EventArgs e) {
    base.OnHandleCreated(e);
    int dark = 1, border = 0x00120A08;
    DwmSetWindowAttribute(Handle, 20, ref dark, 4);
    DwmSetWindowAttribute(Handle, 34, ref border, 4);
    SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0027);
  }

  protected override void WndProc(ref Message m) {
    if (m.Msg == 0x0083 && m.WParam != IntPtr.Zero) {
      int top = Marshal.ReadInt32(m.LParam, 4);
      base.WndProc(ref m);
      if (WindowState == FormWindowState.Maximized) top += SystemInformation.FrameBorderSize.Height + GetSystemMetrics(92);
      Marshal.WriteInt32(m.LParam, 4, top);
      return;
    }
    base.WndProc(ref m);
  }

  void Drag(int hit) { ReleaseCapture(); SendMessage(Handle, 0x00A1, (IntPtr)hit, IntPtr.Zero); }

  static void OpenUrl(string url) { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }

  async Task Start() {
    try {
      var ui = Path.Combine(data, "ui");
      Directory.CreateDirectory(ui);
      var asm = Assembly.GetExecutingAssembly();
      foreach (var name in asm.GetManifestResourceNames())
        using (var src = asm.GetManifestResourceStream(name))
        using (var dst = File.Create(Path.Combine(ui, name))) src.CopyTo(dst);
      var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(data, "webview"),
        new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required"));
      await web.EnsureCoreWebView2Async(env);
      var core = web.CoreWebView2;
      core.SetVirtualHostNameToFolderMapping("app.local", ui, CoreWebView2HostResourceAccessKind.Allow);
      core.Settings.AreDevToolsEnabled = false;
      core.Settings.IsStatusBarEnabled = false;
      core.NavigationStarting += (s, e) => { if (!e.Uri.StartsWith("https://app.local/")) e.Cancel = true; };
      core.Settings.AreDefaultContextMenusEnabled = false;
      SizeChanged += (s, e) => { if (web.CoreWebView2 != null) Send(new { type = "window", max = WindowState == FormWindowState.Maximized }); };
      core.NewWindowRequested += (s, e) => e.Handled = true;
      core.WebMessageReceived += OnMessage;
      core.Navigate("https://app.local/index.html");
    } catch (WebView2RuntimeNotFoundException) {
      MessageBox.Show("Map Collector needs the Microsoft Edge WebView2 Runtime.\nDownload it from Microsoft and start the app again.", "Map Collector");
      Close();
    } catch (Exception ex) { MessageBox.Show(ex.Message, "Map Collector"); Close(); }
  }

  void Send(object o) { web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(o, JsonOpts)); }

  string Setting(string name) {
    var f = Path.Combine(data, name + ".txt");
    return File.Exists(f) ? File.ReadAllText(f).Trim() : null;
  }
  void Save(string name, string value) {
    Directory.CreateDirectory(data);
    File.WriteAllText(Path.Combine(data, name + ".txt"), value ?? "");
  }

  string DefaultDownloadsDir() { return Path.Combine(data, "downloads"); }

  int PendingOszCount() {
    if (string.IsNullOrEmpty(songs) || !Directory.Exists(songs)) return 0;
    return Directory.GetFiles(songs, "*.osz").Length;
  }

  async Task LoadAll() {
    if (osuDir == null) { Send(new { type = "nofolder" }); return; }
    Send(new { type = "loading" });
    try {
      string dir = osuDir;
      var result = await Task.Run(() => {
        int sv;
        List<Map> db; List<Coll> colls; Dictionary<string, List<Score>> scores; string warn;
        LazerFiles.Load(dir, out sv, out db, out colls, out scores, out warn);
        long time = Store.Stamp(LazerFiles.GetRealmPath(dir));
        return Tuple.Create(db, colls, scores, warn, sv, time);
      });
      version = result.Item5; stamp = result.Item6; dirty = false;
      loaded = result.Item2;
      maps = result.Item1;
      var chosen = Setting("songs-folder");
      songs = !string.IsNullOrEmpty(chosen) ? chosen : DefaultDownloadsDir();
      Directory.CreateDirectory(songs);
      var savedExe = Setting("lazer-exe");
      exePath = (!string.IsNullOrEmpty(savedExe) && File.Exists(savedExe)) ? savedExe : LazerFiles.DetectLazerExe();
      Send(new {
        type = "data", imports = Imports(), folder = dir, warning = result.Item4, songs, songsFound = Directory.Exists(songs),
        exe = exePath ?? "", pendingOsz = PendingOszCount(),
        video = Setting("video") == "on", rpc = Setting("rpc") != "off", known = Known(), ignored = Ignored(),
        maps = maps.Select(m => new object[] { m.Md5, m.Artist, m.Title, m.Diff, m.Mapper, m.Folder, m.Id, m.SetId, m.Status, m.Mode,
          m.Objects, m.Length, R(m.Ar), R(m.Cs), R(m.Hp), R(m.Od), R(m.Stars), m.Bpm, m.Unplayed ? 0 : m.LastPlayed }),
        collections = result.Item2.Select(c => new { name = c.Name, hashes = c.Hashes }),
        scores = result.Item3.ToDictionary(k => k.Key, k => k.Value.Select(s => new object[] { s.Player, s.Score_, s.Combo, s.Miss, s.Mods, s.Date, s.Mode, s.Grade() }))
      });
    } catch (Exception ex) { Send(new { type = "error", text = ex.Message }); }
  }

  string ImportDir { get { return Path.Combine(data, "imported"); } }
  string BackupDir { get { return Path.Combine(data, "backups"); } }
  object Imports() {
    var list = new List<object>();
    if (Directory.Exists(ImportDir))
      foreach (var f in Directory.GetFiles(ImportDir, "*.db").OrderBy(x => File.GetCreationTimeUtc(x)))
        try { list.Add(new { file = Path.GetFileName(f), collections = OsuFiles.Collections(f).Select(c => new { name = c.Name, hashes = c.Hashes }) }); }
        catch (Exception) { }
    return list;
  }

  void SaveCollections(List<Coll> colls) {
    if (osuDir == null) { Send(new { type = "savefail", text = "Choose your osu!(lazer) folder in Settings first." }); return; }
    if (Process.GetProcessesByName("osu!").Length > 0) { Send(new { type = "savefail", text = "Close osu!(lazer) first so client.realm is not locked." }); return; }
    try {
      var realmPath = LazerFiles.GetRealmPath(osuDir);
      if (Store.Stamp(realmPath) != stamp) {
        int sv;
        var disk = LazerFiles.ReadCollections(osuDir, out sv);
        if (!Store.Same(disk, loaded) && MessageBox.Show(this, "Your collections changed outside Map Collector since they were loaded (for example in osu!lazer).\n\n" +
          "Save your version over them? Changes made outside will be replaced. A backup of client.realm is kept first.", Text,
          MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) {
          Send(new { type = "savefail", text = "Nothing was saved. Your edits are still here: use Export to keep a copy before you reload." }); return;
        }
      }
      var backup = LazerFiles.SaveCollections(osuDir, colls, BackupDir);
      stamp = Store.Stamp(realmPath); dirty = false; loaded = colls;
      Send(new { type = "saved", backup });
    } catch (Exception ex) { Send(new { type = "savefail", text = "Nothing was changed. " + ex.Message }); }
  }

  void Export(string name, List<Coll> colls) {
    using (var d = new SaveFileDialog { Filter = "osu! collection (*.db)|*.db", FileName = Store.SafeName(name) + ".db" }) {
      if (d.ShowDialog(this) != DialogResult.OK) return;
      Store.Write(d.FileName, 20230000, colls);
    }
  }

  bool GameOpen() {
    if (Process.GetProcessesByName("osu!").Length == 0) return false;
    MessageBox.Show(this, "Close osu!(lazer) first, so client.realm is not locked.", Text); return true;
  }

  async Task BackUp() {
    if (osuDir == null) return;
    using (var d = new SaveFileDialog { Filter = "Map Collector backup (*.zip)|*.zip", FileName = "osu-lazer collections " + DateTime.Now.ToString("yyyy-MM-dd") + ".zip" }) {
      if (d.ShowDialog(this) != DialogResult.OK) return;
      string dir = osuDir, target = d.FileName;
      var done = await Task.Run(() => Backup.Create(dir, target));
      MessageBox.Show(this, "Backup saved with " + done + ":\n" + target, Text);
    }
  }

  async Task RestoreBackup() {
    if (osuDir == null) { MessageBox.Show(this, "Choose your osu!(lazer) folder in Settings first.", Text); return; }
    if (dirty) { MessageBox.Show(this, "Save or discard your collection changes first.", Text); return; }
    if (GameOpen()) return;
    using (var d = new OpenFileDialog { Filter = "Map Collector backup (*.zip)|*.zip" }) {
      if (d.ShowDialog(this) != DialogResult.OK) return;
      var names = Backup.Contents(d.FileName);
      if (names.Count == 0) { MessageBox.Show(this, "This is not a Map Collector backup.", Text); return; }
      if (MessageBox.Show(this, "This REPLACES your collections in client.realm in:\n" + osuDir +
        "\n\nA backup of client.realm is kept first. Continue?", "Restore", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
      string dir = osuDir, source = d.FileName;
      var count = await Task.Run(() => Backup.Restore(source, dir, BackupDir));
      await LoadAll();
      MessageBox.Show(this, "Restored " + count + " collection(s).\n\nMissing maps? Open a collection and press Download missing.", Text);
    }
  }

  Release release;
  bool updating;
  public static bool Restart;

  static string Short(Version v) { return v.ToString(v.Build > 0 ? 3 : 2); }
  static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }

  async Task CheckUpdate() {
    try {
      release = await Task.Run(() => Updater.Check(Current));
      if (release != null) Send(new { type = "update", version = Short(release.Version) });
    } catch (Exception) { }
  }

  async Task InstallUpdate() {
    if (release == null || updating) return;
    if (working) { MessageBox.Show(this, "Wait for the download to finish first.", Text); return; }
    if (dirty) { MessageBox.Show(this, "Save or discard your collection changes first.", Text); return; }
    if (MessageBox.Show(this, "Update to version " + Short(release.Version) + "? Map Collector restarts when it is done.", "Update", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
    updating = true;
    try {
      var folder = Path.GetDirectoryName(Application.ExecutablePath); var target = release;
      await Task.Run(() => Updater.Install(target, folder));
      Restart = true; Close();
    } catch (Exception ex) {
      updating = false;
      if (MessageBox.Show(this, "The update was not installed:\n" + ex.Message + "\n\nOpen the download page?", "Update", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
        OpenUrl(Updater.Page + "/releases");
    }
  }

  void OpenCollections() {
    using (var d = new OpenFileDialog { Filter = "osu! collection (*.db)|*.db", Multiselect = true }) {
      if (d.ShowDialog(this) != DialogResult.OK) return;
      string last = null;
      foreach (var file in d.FileNames) {
        var name = Path.GetFileName(file).ToLowerInvariant();
        if (name == "osu!.db" || name == "scores.db" || name == "presence.db") { MessageBox.Show(this, name + " does not contain collections.", Text); continue; }
        try { OsuFiles.Collections(file); }
        catch (Exception) { MessageBox.Show(this, "This file is not an osu! collection:\n" + file, Text); continue; }
        last = Store.Import(file, ImportDir);
      }
      if (last != null) Send(new { type = "imported", imports = Imports(), opened = last });
    }
  }

  static double R(double v) { return Math.Round(v, 2); }

  readonly SemaphoreSlim pictures = new SemaphoreSlim(3);

  async Task SendPicture(int i, bool large) {
    if (i < 0 || i >= maps.Count) return;
    var map = maps[i]; var dir = osuDir; string url = null, error = null;
    await pictures.WaitAsync();
    try {
      await Task.Run(() => {
        try {
          var path = Media.Background(dir, map);
          if (path == null) error = "No background image for: " + map.OsuFile;
          else url = large ? Media.Picture(path, 640, 360) : Media.Picture(path, 320, 180);
        } catch (Exception ex) { error = "Picture error: " + ex.GetType().Name + ": " + ex.Message; }
      });
    } finally { pictures.Release(); }
    Send(new { type = "bg", i, md5 = map.Md5, large, url, error });
  }

  void Report(int selected, string screen) {
    var t = new System.Text.StringBuilder();
    t.AppendLine("Map Collector (osu!lazer) " + Application.ProductVersion + " report");
    t.AppendLine("Windows: " + Environment.OSVersion.VersionString + " | WebView2: " + web.CoreWebView2.Environment.BrowserVersionString);
    t.AppendLine("osu!lazer folder: " + osuDir + " | schema: " + version);
    t.AppendLine("osu!.exe: " + (exePath ?? "not found"));
    t.AppendLine("Downloads folder: " + songs + " | exists: " + Directory.Exists(songs));
    t.AppendLine("Maps loaded: " + maps.Count);
    var sample = new List<int>();
    if (selected >= 0 && selected < maps.Count) sample.Add(selected);
    for (int k = 0; k < 8 && maps.Count > 0; k++) sample.Add(k * (maps.Count / 8));
    foreach (var i in sample) {
      var m = maps[i];
      t.AppendLine().AppendLine("[" + i + "] setId=" + m.SetId + " md5=" + m.Md5);
      try {
        var bg = Media.Background(osuDir, m);
        t.AppendLine("  background: " + (bg ?? "not found"));
        if (bg != null) t.AppendLine("  picture: ok, " + Media.Picture(bg, 320, 180).Length + " chars");
        var au = Media.Audio(osuDir, m);
        t.AppendLine("  audio: " + (au ?? "not found"));
      } catch (Exception ex) { t.AppendLine("  ERROR " + ex.GetType().Name + ": " + ex.Message); }
    }
    t.AppendLine().AppendLine("Screen messages:").AppendLine(screen);
    var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "MapCollector report.txt");
    File.WriteAllText(file, t.ToString());
    Process.Start(new ProcessStartInfo("notepad.exe", "\"" + file + "\"") { UseShellExecute = true });
  }

  Downloader job;
  Dictionary<string, Missing> known;

  string KnownFile { get { return Path.Combine(data, "missing.json"); } }
  string IgnoredFile { get { return Path.Combine(data, "ignored.txt"); } }
  Dictionary<string, Missing> Known() {
    if (known != null) return known;
    try { known = JsonSerializer.Deserialize<Dictionary<string, Missing>>(File.ReadAllText(KnownFile), JsonOpts); }
    catch (Exception) { }
    return known ?? (known = new Dictionary<string, Missing>());
  }
  void SaveKnown() {
    Directory.CreateDirectory(data);
    File.WriteAllText(KnownFile, JsonSerializer.Serialize(Known(), JsonOpts));
    Post(new { type = "known", known = Known() });
  }
  Missing Entry(string hash) {
    Missing m;
    if (!Known().TryGetValue(hash, out m)) Known()[hash] = m = new Missing();
    return m;
  }
  HashSet<string> Ignored() { return new HashSet<string>(File.Exists(IgnoredFile) ? File.ReadAllLines(IgnoredFile) : new string[0]); }
  void Ignore(List<string> hashes, bool on) {
    var list = Ignored();
    if (on) list.UnionWith(hashes); else list.ExceptWith(hashes);
    Directory.CreateDirectory(data);
    File.WriteAllLines(IgnoredFile, list.ToArray());
  }
  Found found;
  bool working;

  void Post(object o) { try { BeginInvoke((Action)(() => { if (!IsDisposed) Send(o); })); } catch (InvalidOperationException) { } }

  async Task FindMissing(List<string> hashes) {
    if (working) return;
    if (string.IsNullOrEmpty(songs)) { Send(new { type = "dlerror", text = "Downloads folder not configured." }); return; }
    Directory.CreateDirectory(songs);
    working = true; found = null;
    var current = job = new Downloader { Agent = "MapCollector/" + Application.ProductVersion };
    var last = DateTime.MinValue;
    try {
      var result = await Task.Run(() => current.Find(hashes, (done, total, sets) => {
        if (done < total && (DateTime.UtcNow - last).TotalMilliseconds < 200) return;
        last = DateTime.UtcNow; Post(new { type = "dlsearch", done, total, sets });
      }));
      working = false;
      if (current.Cancelled) { Post(new { type = "dlcancel" }); return; }
      found = result;
      foreach (var pair in result.Sets)
        foreach (var hash in pair.Value) {
          var m = Entry(hash); string[] names;
          m.set = pair.Key;
          if (result.Names.TryGetValue(hash, out names)) { m.name = names[0] ?? m.name; m.diff = names[1] ?? m.diff; }
          if (m.state != "downloaded") m.state = "found";
        }
      foreach (var hash in result.NotFound) Entry(hash).state = "notfound";
      SaveKnown();
      Post(new { type = "dlfound", sets = result.Sets.Count, maps = result.Sets.Values.Sum(v => v.Count), notFound = result.NotFound.Count, unchecked_ = result.Unchecked.Count });
    } catch (Exception ex) { working = false; Post(new { type = "dlerror", text = ex.Message }); }
  }

  async Task DownloadFound() {
    if (working || found == null || found.Sets.Count == 0) return;
    working = true;
    var current = job; var sets = found.Sets; var folder = songs; var video = Setting("video") == "on";
    var ownedHashes = new HashSet<string>(maps.Select(m => m.Md5), StringComparer.OrdinalIgnoreCase);
    var ownedSetIds = new HashSet<int>(maps.Where(m => m.SetId > 0).Select(m => m.SetId));
    var timer = new System.Windows.Forms.Timer { Interval = 500 };
    timer.Tick += (s, e) => {
      var live = current.Live;
      if (live != null) lock (live) Send(new { type = "dlprogress", done = live.Done, total = live.Total, saved = live.Saved, skipped = live.Present, failed = live.Failed.Count, mirror = live.Mirror, bytes = current.Bytes });
    };
    try {
      timer.Start();
      var r = await Task.Run(() => current.Download(sets, folder, Path.Combine(data, "temp"), video, ownedHashes, ownedSetIds, (done, total, failed, mirror) => { }));
      timer.Dispose();
      foreach (var pair in r.States) Entry(pair.Key).state = pair.Value;
      SaveKnown();
      working = false;
      Post(new { type = "dldone", saved = r.Saved, present = r.Present, outdated = r.Outdated, failed = r.Failed, stopped = r.Stopped, cancelled = current.Cancelled && r.Stopped == null, canImport = !string.IsNullOrEmpty(exePath) && PendingOszCount() > 0 });
    } catch (Exception ex) { working = false; Post(new { type = "dlerror", text = ex.Message }); }
    finally { timer.Dispose(); }
  }

  async Task ImportDownloadedToLazer() {
    try {
      var res = await LazerFiles.ImportOszFolderAsync(exePath, osuDir, songs);
      await LoadAll();
      MessageBox.Show(this, "Sent " + res.Item1 + " beatmap(s) to osu!(lazer)." + (res.Item2 > 0 ? "\n" + res.Item2 + " rejected or corrupted file(s) moved to Failed folder." : ""), Text);
    } catch (Exception ex) {
      MessageBox.Show(this, ex.Message, Text);
    }
  }

  async Task SendAudio(int i) {
    if (i < 0 || i >= maps.Count) return;
    var map = maps[i];
    var path = Media.Audio(osuDir, map);
    string content = null;
    if (path != null) content = await Task.Run(() => Convert.ToBase64String(File.ReadAllBytes(path)));
    var ext = Path.GetExtension(map.Audio ?? "").ToLowerInvariant();
    Send(new { type = "audio", i, md5 = map.Md5, content, mime = ext == ".ogg" ? "audio/ogg" : ext == ".wav" ? "audio/wav" : "audio/mpeg" });
  }

  async void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e) {
    if (!e.Source.StartsWith("https://app.local/")) return;
    try {
      var msg = JsonSerializer.Deserialize<Request>(e.WebMessageAsJson, JsonOpts);
      var cmd = msg.cmd;
      int i = msg.i;
      if (cmd == "ready") {
        Send(new { type = "version", text = Short(Current) });
        var saved = Setting("osu-folder");
        osuDir = LazerFiles.IsLazerDir(saved) ? saved : LazerFiles.DetectLazerDir(); rpc.SetEnabled(Setting("rpc") != "off");
        await LoadAll();
        await CheckUpdate();
      }
      else if (cmd == "update") await InstallUpdate();
      else if (cmd == "source") OpenUrl(Updater.Page);
      else if (cmd == "reload") await LoadAll();
      else if (cmd == "drag") Drag(2);
      else if (cmd == "sizetop") Drag(12);
      else if (cmd == "min") WindowState = FormWindowState.Minimized;
      else if (cmd == "max") WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
      else if (cmd == "close") Close();
      else if (cmd == "folder") {
        using (var d = new OpenFileDialog { Title = "Select client.realm inside your osu!(lazer) folder", Filter = "client.realm|client*.realm",
          InitialDirectory = osuDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "osu") }) {
          if (d.ShowDialog(this) != DialogResult.OK) return;
          osuDir = Path.GetDirectoryName(d.FileName);
          Save("osu-folder", osuDir);
          await LoadAll();
        }
      }
      else if (cmd == "exe") {
        using (var d = new OpenFileDialog { Title = "Select osu!.exe (osu!lazer)", Filter = "osu!.exe|osu!.exe|Executable (*.exe)|*.exe",
          InitialDirectory = !string.IsNullOrEmpty(exePath) ? Path.GetDirectoryName(exePath) : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) }) {
          if (d.ShowDialog(this) != DialogResult.OK) return;
          exePath = d.FileName;
          Save("lazer-exe", exePath);
          await LoadAll();
        }
      }
      else if (cmd == "songs") {
        using (var d = new FolderBrowserDialog { Description = "Choose folder for downloaded .osz beatmaps", SelectedPath = songs ?? "" }) {
          if (d.ShowDialog(this) == DialogResult.OK) { Save("songs-folder", d.SelectedPath); await LoadAll(); }
        }
      }
      else if (cmd == "importlazer") await ImportDownloadedToLazer();
      else if (cmd == "openfile") OpenCollections();
      else if (cmd == "mybackup") await BackUp();
      else if (cmd == "restore") await RestoreBackup();
      else if (cmd == "unimport" && msg.file != null) {
        var path = Path.Combine(ImportDir, Path.GetFileName(msg.file));
        if (File.Exists(path)) File.Delete(path);
      }
      else if (cmd == "save" && msg.collections != null) SaveCollections(msg.collections);
      else if (cmd == "export" && msg.collections != null) Export(msg.name, msg.collections);
      else if (cmd == "dirty") dirty = msg.value;
      else if (cmd == "backups") { Directory.CreateDirectory(BackupDir); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + BackupDir + "\"") { UseShellExecute = true }); }
      else if (cmd == "find" && msg.hashes != null) await FindMissing(msg.hashes);
      else if (cmd == "ignore" && msg.hashes != null) Ignore(msg.hashes, msg.value);
      else if (cmd == "webset" && i > 0) OpenUrl("https://osu.ppy.sh/beatmapsets/" + i);
      else if (cmd == "download") await DownloadFound();
      else if (cmd == "pause" && job != null) { if (msg.value) job.Running.Reset(); else job.Running.Set(); }
      else if (cmd == "stop" && job != null) job.Cancel();
      else if (cmd == "video") Save("video", msg.value ? "on" : "off");
      else if (cmd == "rpcset") { Save("rpc", msg.value ? "on" : "off"); rpc.SetEnabled(msg.value); if (msg.value) rpc.UpdateIdle(msg.name, maps.Count); }
      else if (cmd == "rpc") { if (!msg.paused && i >= 0 && i < maps.Count) rpc.UpdateSong(maps[i], msg.name, msg.cur, msg.dur, false); else if (i >= 0 && i < maps.Count && msg.dur > 0) rpc.UpdateSong(maps[i], msg.name, msg.cur, msg.dur, true); else rpc.UpdateIdle(msg.name, maps.Count); }
      else if (cmd == "report") Report(i, msg.log ?? "");
      else if (cmd == "bg") await SendPicture(i, false);
      else if (cmd == "bglarge") await SendPicture(i, true);
      else if (cmd == "audio") await SendAudio(i);
      else if (cmd == "showfolder") {
        var osuFile = (i >= 0 && i < maps.Count) ? LazerFiles.HashedFilePath(osuDir, maps[i].OsuFileHash) : null;
        if (osuFile != null) Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + osuFile + "\"") { UseShellExecute = true });
        else MessageBox.Show(this, "That beatmap file was not found in:\n" + Path.Combine(osuDir ?? "", "files"), Text);
      }
      else if (cmd == "web" && i >= 0 && i < maps.Count && maps[i].Id > 0) OpenUrl("https://osu.ppy.sh/b/" + maps[i].Id);
    } catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
  }

  [STAThread]
  static void Main() {
    System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
    System.Net.ServicePointManager.DefaultConnectionLimit = 8;
    Application.EnableVisualStyles();
    Updater.CleanUp(Path.GetDirectoryName(Application.ExecutablePath));
    Application.Run(new Window());
    if (Window.Restart) Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true });
  }
}
}