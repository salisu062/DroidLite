// DroidLite 2 - tiny launcher around Google's official Android Emulator.
// Gets you a Google Play image, GPU-accelerated graphics (DirectX through ANGLE) and fast snapshot boots.
// Single file, no installer, runs on the .NET Framework that ships with Windows 10/11.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Linq;

[assembly: System.Reflection.AssemblyTitle("DroidLite")]
[assembly: System.Reflection.AssemblyVersion("2.0.0.0")]

namespace DroidLite
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args));
        }
    }

    class Config
    {
        public string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DroidLite");
        public const string Base = "https://dl.google.com/android/repository/";
        public string AdbUrl = Base + "platform-tools-latest-windows.zip";
        public int RamMb = 4096;
        public int Cores = 4;
        public int DiskGb = 12;
        public int Api = 34;
        public string Gpu = "auto";      // auto | host | angle_indirect | swiftshader_indirect
        public string Layout = "phone";  // phone | tablet
        public bool Audio = true;

        public string P(string n) { return Path.Combine(Dir, n); }
        string Ini { get { return P("config.ini"); } }

        public void Load()
        {
            Directory.CreateDirectory(Dir);
            if (!File.Exists(Ini)) { Save(); return; }
            foreach (var line in File.ReadAllLines(Ini))
            {
                int i = line.IndexOf('=');
                if (i < 1) continue;
                string k = line.Substring(0, i).Trim().ToLower(), v = line.Substring(i + 1).Trim();
                int n;
                switch (k)
                {
                    case "ram": if (int.TryParse(v, out n) && n >= 2048) RamMb = n; break;
                    case "cores": if (int.TryParse(v, out n) && n >= 1) Cores = n; break;
                    case "disk": if (int.TryParse(v, out n) && n >= 6) DiskGb = n; break;
                    case "api": if (int.TryParse(v, out n) && n >= 24) Api = n; break;
                    case "gpu": if (v.Length > 0) Gpu = v; break;
                    case "layout": if (v == "phone" || v == "tablet") Layout = v; break;
                    case "audio": Audio = v == "1"; break;
                    case "adburl": if (v.Length > 0) AdbUrl = v; break;
                }
            }
        }

        public void Save()
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllLines(Ini, new[] {
                "ram=" + RamMb, "cores=" + Cores, "disk=" + DiskGb, "api=" + Api,
                "gpu=" + Gpu, "layout=" + Layout, "audio=" + (Audio ? "1" : "0"), "adburl=" + AdbUrl });
        }
    }

    class Pkg
    {
        public string Path, Url, Sha1;
        public long Size, Rev;
    }

    class MainForm : Form
    {
        readonly Config cfg = new Config();
        readonly Label status = new Label();
        readonly ProgressBar bar = new ProgressBar();
        readonly Button btnLaunch = new Button(), btnApk = new Button(), btnSet = new Button(), btnHv = new Button();
        Process vm;
        bool busy;

        string Sdk { get { return cfg.P("sdk"); } }
        string AvdHome { get { return cfg.P("avd"); } }
        string AvdDir { get { return Path.Combine(AvdHome, "DroidLite.avd"); } }
        string EmuExe { get { return Path.Combine(Sdk, "emulator", "emulator.exe"); } }
        string Adb { get { return Path.Combine(Sdk, "platform-tools", "adb.exe"); } }
        string ImgMarker { get { return cfg.P("image.txt"); } }

        public MainForm(string[] args)
        {
            cfg.Load();
            Text = "DroidLite";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(24, 28, 32);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            AllowDrop = true;
            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) => { foreach (var f in (string[])e.Data.GetData(DataFormats.FileDrop)) if (f.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) InstallApk(f); };

            var title = new Label { Text = "DroidLite", Font = new Font("Segoe UI", 20f, FontStyle.Bold), ForeColor = Color.FromArgb(61, 220, 132), AutoSize = true, Location = new Point(20, 14) };
            var sub = new Label { Text = "Android with Google Play, on your GPU.", ForeColor = Color.Silver, AutoSize = true, Location = new Point(23, 56) };
            Style(btnLaunch, "Launch Android", 20, 90, 340, 48, true);
            Style(btnApk, "Install APK", 20, 148, 165, 34, false);
            Style(btnSet, "Settings", 195, 148, 165, 34, false);
            Style(btnHv, "Turn on virtualization (needed)", 20, 188, 340, 30, false);
            btnLaunch.Click += (s, e) => Launch();
            btnApk.Click += (s, e) =>
            {
                using (var d = new OpenFileDialog { Filter = "Android apps (*.apk)|*.apk" })
                    if (d.ShowDialog() == DialogResult.OK) InstallApk(d.FileName);
            };
            btnSet.Click += (s, e) => ShowSettings();
            btnHv.Click += (s, e) => OpenFeatures();

            status.Location = new Point(20, 224); status.Size = new Size(340, 20); status.ForeColor = Color.Silver; status.Text = "Ready.";
            bar.Location = new Point(20, 246); bar.Size = new Size(340, 4); bar.Visible = false;
            Controls.AddRange(new Control[] { title, sub, btnLaunch, btnApk, btnSet, btnHv, status, bar });
            ClientSize = new Size(380, 260);

            FormClosing += (s, e) =>
            {
                if (vm != null && !vm.HasExited &&
                    MessageBox.Show("Android is still running. Close it too?", "DroidLite", MessageBoxButtons.YesNo) == DialogResult.Yes)
                    try { vm.Kill(); } catch { }
            };
            if (args.Length > 0 && args[0].EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                Shown += (s, e) => InstallApk(args[0]);
        }

        void Style(Button b, string t, int x, int y, int w, int h, bool primary)
        {
            b.Text = t; b.Location = new Point(x, y); b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0;
            b.BackColor = primary ? Color.FromArgb(61, 220, 132) : Color.FromArgb(48, 54, 61);
            b.ForeColor = primary ? Color.Black : Color.White;
            b.Font = new Font("Segoe UI", primary ? 12f : 9.5f, primary ? FontStyle.Bold : FontStyle.Regular);
            b.Cursor = Cursors.Hand;
        }

        void OpenFeatures()
        {
            MessageBox.Show("In the window that opens, tick \"Windows Hypervisor Platform\" (and \"Virtual Machine Platform\"), press OK, then restart Windows.\nAlso make sure virtualization is enabled in your BIOS.", "DroidLite");
            try { Process.Start("OptionalFeatures.exe"); } catch { }
        }

        // ---------- UI helpers ----------
        void Say(string t, int pct = -1)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => Say(t, pct))); return; }
            status.Text = t;
            bar.Visible = pct >= 0;
            if (pct >= 0) bar.Value = Math.Min(100, pct);
        }

        void SetBusy(bool b)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => SetBusy(b))); return; }
            busy = b; btnLaunch.Enabled = !b; btnApk.Enabled = !b;
        }

        void Fail(string msg)
        {
            Say("Something went wrong.");
            Action a = () => MessageBox.Show(msg, "DroidLite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (InvokeRequired) BeginInvoke(a); else a();
        }

        // ---------- downloads ----------
        void Download(string url, string dest, string label, string sha1 = null)
        {
            string part = dest + ".part";
            long have = File.Exists(part) ? new FileInfo(part).Length : 0;
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "DroidLite/2.0";
            if (have > 0) req.AddRange(have);
            HttpWebResponse res;
            try { res = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                var r = ex.Response as HttpWebResponse;
                if (r != null && (int)r.StatusCode == 416) { if (File.Exists(dest)) File.Delete(dest); File.Move(part, dest); return; }
                throw;
            }
            using (res)
            {
                bool resumed = res.StatusCode == HttpStatusCode.PartialContent;
                if (!resumed) have = 0;
                long total = res.ContentLength > 0 ? res.ContentLength + have : -1;
                using (var inp = res.GetResponseStream())
                using (var outp = new FileStream(part, resumed ? FileMode.Append : FileMode.Create, FileAccess.Write))
                {
                    var buf = new byte[81920]; int n; long done = have; int last = -1;
                    while ((n = inp.Read(buf, 0, buf.Length)) > 0)
                    {
                        outp.Write(buf, 0, n); done += n;
                        int pct = total > 0 ? (int)(done * 100 / total) : 0;
                        if (pct != last) { last = pct; Say(label + " " + (done >> 20) + " of " + (total > 0 ? (total >> 20).ToString() : "?") + " MB", pct); }
                    }
                }
            }
            if (sha1 != null)
            {
                Say("Checking download...", 100);
                string got;
                using (var fs = File.OpenRead(part)) got = BitConverter.ToString(new SHA1Managed().ComputeHash(fs)).Replace("-", "").ToLower();
                if (got != sha1.ToLower()) { File.Delete(part); throw new Exception("The download of " + label + " was corrupted. Press Launch to try again."); }
            }
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(part, dest);
        }

        XDocument Xml(string url)
        {
            using (var w = new WebClient()) { w.Headers["User-Agent"] = "DroidLite/2.0"; return XDocument.Parse(w.DownloadString(url)); }
        }

        static string Child(XElement e, string name)
        {
            var c = e.Descendants().FirstOrDefault(x => x.Name.LocalName == name);
            return c == null ? null : c.Value.Trim();
        }

        // Reads Google's SDK catalog and returns candidate packages (newest revision first).
        List<Pkg> Catalog(string xmlUrl, Func<string, bool> pathOk, Func<XElement, bool> archiveOk)
        {
            var doc = Xml(xmlUrl);
            var list = new List<Pkg>();
            var pk = doc.Descendants().Where(x => x.Name.LocalName == "remotePackage").ToList();
            bool stableExists = pk.Any(p => p.Descendants().Any(c => c.Name.LocalName == "channelRef" && (string)c.Attribute("ref") == "channel-0"));
            foreach (var p in pk)
            {
                string path = (string)p.Attribute("path");
                if (path == null || !pathOk(path)) continue;
                var ch = p.Descendants().FirstOrDefault(c => c.Name.LocalName == "channelRef");
                if (stableExists && (ch == null || (string)ch.Attribute("ref") != "channel-0")) continue;
                var rev = p.Elements().FirstOrDefault(c => c.Name.LocalName == "revision");
                long r = 0;
                if (rev != null)
                {
                    long a = 0, b = 0, c2 = 0;
                    long.TryParse(Child(rev, "major"), out a); long.TryParse(Child(rev, "minor"), out b); long.TryParse(Child(rev, "micro"), out c2);
                    r = a * 1000000 + b * 1000 + c2;
                }
                foreach (var ar in p.Descendants().Where(x => x.Name.LocalName == "archive"))
                {
                    if (!archiveOk(ar)) continue;
                    string url = Child(ar, "url");
                    if (url == null) continue;
                    long size; long.TryParse(Child(ar, "size"), out size);
                    var cs = ar.Descendants().FirstOrDefault(x => x.Name.LocalName == "checksum");
                    list.Add(new Pkg { Path = path, Url = url, Size = size, Sha1 = cs == null ? null : cs.Value.Trim(), Rev = r });
                    break;
                }
            }
            return list.OrderByDescending(x => x.Rev).ToList();
        }

        // ---------- setup steps ----------
        void EnsureTools()
        {
            if (File.Exists(Adb)) return;
            string zip = cfg.P("platform-tools.zip");
            Download(cfg.AdbUrl, zip, "Downloading adb");
            Say("Unpacking adb...");
            Directory.CreateDirectory(Sdk);
            ZipFile.ExtractToDirectory(zip, Sdk);
            File.Delete(zip);
        }

        void EnsureEmulator()
        {
            if (File.Exists(EmuExe)) return;
            Say("Finding the Android emulator...");
            var c = Catalog(Config.Base + "repository2-3.xml", p => p == "emulator", ar =>
            {
                string os = Child(ar, "host-os"), arch = Child(ar, "host-arch");
                return os == "windows" && (arch == null || !arch.ToLower().Contains("aarch") && !arch.ToLower().Contains("arm"));
            });
            if (c.Count == 0) throw new Exception("Google's catalog has no Windows emulator build right now.");
            string zip = cfg.P("emulator.zip");
            Download(Config.Base + c[0].Url, zip, "Downloading emulator", c[0].Sha1);
            Say("Unpacking emulator...");
            Directory.CreateDirectory(Sdk);
            ZipFile.ExtractToDirectory(zip, Sdk);
            File.Delete(zip);
            if (!File.Exists(EmuExe)) throw new Exception("The emulator did not unpack correctly.");
        }

        string SysDirRel()
        {
            return File.Exists(ImgMarker) ? File.ReadAllText(ImgMarker).Trim() : null;
        }

        void EnsureImage()
        {
            string rel = SysDirRel();
            if (rel != null && File.Exists(Path.Combine(Sdk, rel, "system.img"))) return;
            Say("Finding the Google Play image...");
            var c = Catalog(Config.Base + "sys-img/google_apis_playstore/sys-img2-3.xml", p =>
            {
                var s = p.Split(';');
                return s.Length == 4 && s[0] == "system-images" && s[2] == "google_apis_playstore" && s[3] == "x86_64" && s[1] == "android-" + cfg.Api;
            }, ar => true);
            if (c.Count == 0)
            {
                c = Catalog(Config.Base + "sys-img/google_apis_playstore/sys-img2-3.xml", p =>
                {
                    var s = p.Split(';'); int n;
                    return s.Length == 4 && s[0] == "system-images" && s[2] == "google_apis_playstore" && s[3] == "x86_64" && s[1].StartsWith("android-") && int.TryParse(s[1].Substring(8), out n);
                }, ar => true);
                c = c.OrderByDescending(x => int.Parse(x.Path.Split(';')[1].Substring(8))).ThenByDescending(x => x.Rev).ToList();
            }
            if (c.Count == 0) throw new Exception("Could not find a Google Play image in Google's catalog.");
            var parts = c[0].Path.Split(';');
            string zip = cfg.P("image.zip");
            Download(Config.Base + "sys-img/google_apis_playstore/" + c[0].Url, zip, "Downloading Android", c[0].Sha1);
            Say("Unpacking Android (a few minutes)...", 100);
            string target = Path.Combine(Sdk, "system-images", parts[1], parts[2]);
            Directory.CreateDirectory(target);
            ZipFile.ExtractToDirectory(zip, target);
            File.Delete(zip);
            string relDir = Path.Combine("system-images", parts[1], parts[2], "x86_64");
            if (!File.Exists(Path.Combine(Sdk, relDir, "system.img"))) throw new Exception("The Android image did not unpack correctly.");
            File.WriteAllText(ImgMarker, relDir);
        }

        string HwSignature()
        {
            return cfg.RamMb + "|" + cfg.Cores + "|" + cfg.Layout + "|" + cfg.DiskGb;
        }

        // Returns true when hardware settings changed and the saved snapshot must be skipped.
        bool WriteAvd()
        {
            Directory.CreateDirectory(AvdDir);
            string rel = SysDirRel();
            string w = cfg.Layout == "tablet" ? "1920" : "1080", h = cfg.Layout == "tablet" ? "1080" : "1920", d = cfg.Layout == "tablet" ? "280" : "420";
            string tag = rel.Split('\\').Length > 2 ? rel.Split('\\')[2] : "google_apis_playstore";
            var ini = new StringBuilder();
            ini.AppendLine("avd.ini.encoding=UTF-8");
            ini.AppendLine("path=" + AvdDir);
            ini.AppendLine("target=" + rel.Split('\\')[1]);
            File.WriteAllText(Path.Combine(AvdHome, "DroidLite.ini"), ini.ToString());

            var c = new StringBuilder();
            c.AppendLine("AvdId=DroidLite");
            c.AppendLine("avd.ini.displayname=DroidLite");
            c.AppendLine("PlayStore.enabled=true");
            c.AppendLine("abi.type=x86_64");
            c.AppendLine("hw.cpu.arch=x86_64");
            c.AppendLine("hw.cpu.ncore=" + cfg.Cores);
            c.AppendLine("hw.ramSize=" + cfg.RamMb);
            c.AppendLine("disk.dataPartition.size=" + cfg.DiskGb + "G");
            c.AppendLine("hw.lcd.width=" + w);
            c.AppendLine("hw.lcd.height=" + h);
            c.AppendLine("hw.lcd.density=" + d);
            c.AppendLine("hw.gpu.enabled=yes");
            c.AppendLine("hw.gpu.mode=auto");
            c.AppendLine("hw.keyboard=yes");
            c.AppendLine("hw.audioOutput=yes");
            c.AppendLine("hw.audioInput=yes");
            c.AppendLine("hw.sdCard=no");
            c.AppendLine("showDeviceFrame=no");
            c.AppendLine("tag.id=" + tag);
            c.AppendLine("tag.display=Google Play");
            c.AppendLine("image.sysdir.1=" + rel + "\\");
            File.WriteAllText(Path.Combine(AvdDir, "config.ini"), c.ToString());

            string sigFile = cfg.P("hw.sig");
            string sig = HwSignature();
            bool changed = !File.Exists(sigFile) || File.ReadAllText(sigFile) != sig;
            File.WriteAllText(sigFile, sig);
            return changed;
        }

        // ---------- actions ----------
        void Launch()
        {
            if (busy) return;
            if (vm != null && !vm.HasExited) { Say("Android is already running."); return; }
            SetBusy(true);
            new Thread(() =>
            {
                try
                {
                    EnsureTools();
                    EnsureEmulator();
                    EnsureImage();
                    bool coldBoot = WriteAvd();

                    var a = new List<string> { "-avd DroidLite", "-gpu " + cfg.Gpu, "-no-boot-anim", "-netdelay none", "-netspeed full", "-accel auto" };
                    if (!cfg.Audio) a.Add("-no-audio");
                    if (coldBoot) a.Add("-no-snapshot-load");

                    Say("Starting Android...");
                    var psi = new ProcessStartInfo(EmuExe, string.Join(" ", a.ToArray())) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    psi.EnvironmentVariables["ANDROID_SDK_ROOT"] = Sdk;
                    psi.EnvironmentVariables["ANDROID_HOME"] = Sdk;
                    psi.EnvironmentVariables["ANDROID_AVD_HOME"] = AvdHome;
                    vm = Process.Start(psi);
                    var log = new StringBuilder();
                    DataReceivedEventHandler h = (s, e) => { if (e.Data != null) lock (log) { log.AppendLine(e.Data); if (log.Length > 6000) log.Remove(0, log.Length - 4000); } };
                    vm.OutputDataReceived += h; vm.ErrorDataReceived += h;
                    vm.BeginOutputReadLine(); vm.BeginErrorReadLine();
                    SetBusy(false);
                    Say("Android is running. First boot takes a minute.");
                    vm.WaitForExit();
                    string text; lock (log) text = log.ToString();
                    if (vm.ExitCode != 0)
                    {
                        if (text.IndexOf("hardware acceleration", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("WHPX", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("Hyper-V", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            Fail("Android needs Windows virtualization to run.\n\nPress \"Turn on virtualization\" in DroidLite, enable Windows Hypervisor Platform, restart Windows, and make sure virtualization is on in your BIOS.");
                            return;
                        }
                        Fail("Android stopped with an error:\n\n" + text);
                        return;
                    }
                    Say("Ready.");
                }
                catch (Exception ex) { SetBusy(false); Fail(ex.Message); }
            }) { IsBackground = true }.Start();
        }

        void InstallApk(string apk)
        {
            if (busy) return;
            if (vm == null || vm.HasExited || !File.Exists(Adb)) { MessageBox.Show("Launch Android first, wait for the home screen, then install the APK.", "DroidLite"); return; }
            SetBusy(true);
            new Thread(() =>
            {
                try
                {
                    Say("Installing " + Path.GetFileName(apk) + "...");
                    Run(Adb, "wait-for-device");
                    string o = Run(Adb, "install -r \"" + apk + "\"");
                    SetBusy(false);
                    if (o.Contains("Success")) Say("Installed. Find it in the app drawer.");
                    else Fail("adb said:\n" + o);
                }
                catch (Exception ex) { SetBusy(false); Fail(ex.Message); }
            }) { IsBackground = true }.Start();
        }

        string Run(string exe, string args)
        {
            var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
            string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(120000);
            return o;
        }

        void ShowSettings()
        {
            var f = new Form { Text = "DroidLite settings", ClientSize = new Size(360, 300), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
            var ram = new NumericUpDown { Minimum = 2048, Maximum = 32768, Increment = 512, Value = cfg.RamMb, Location = new Point(170, 15), Width = 90 };
            var cores = new NumericUpDown { Minimum = 1, Maximum = 16, Value = cfg.Cores, Location = new Point(170, 50), Width = 90 };
            var layout = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(170, 85), Width = 150 };
            layout.Items.AddRange(new object[] { "Phone (portrait)", "Tablet (landscape)" });
            layout.SelectedIndex = cfg.Layout == "tablet" ? 1 : 0;
            var gpu = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(170, 120), Width = 150 };
            gpu.Items.AddRange(new object[] { "Automatic", "Hardware (OpenGL)", "DirectX (ANGLE)", "Software (slow)" });
            string[] gv = { "auto", "host", "angle_indirect", "swiftshader_indirect" };
            gpu.SelectedIndex = Math.Max(0, Array.IndexOf(gv, cfg.Gpu));
            var audio = new CheckBox { Text = "Sound", Checked = cfg.Audio, Location = new Point(20, 155), AutoSize = true };
            var reset = new Button { Text = "Reset Android (wipes apps and data)", Location = new Point(20, 190), Width = 250 };
            var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, Location = new Point(270, 260) };
            f.Controls.AddRange(new Control[] {
                new Label { Text = "Memory (MB)", Location = new Point(20, 18), AutoSize = true },
                new Label { Text = "CPU cores", Location = new Point(20, 53), AutoSize = true },
                new Label { Text = "Screen", Location = new Point(20, 88), AutoSize = true },
                new Label { Text = "Graphics (try DirectX if games glitch)", Location = new Point(20, 123), AutoSize = true, MaximumSize = new Size(145, 0) },
                ram, cores, layout, gpu, audio, reset, ok });
            reset.Click += (s, e) =>
            {
                if (vm != null && !vm.HasExited) { MessageBox.Show("Close Android first."); return; }
                if (MessageBox.Show("This deletes all apps and data inside Android. Continue?", "DroidLite", MessageBoxButtons.YesNo) == DialogResult.Yes)
                { try { if (Directory.Exists(AvdHome)) Directory.Delete(AvdHome, true); } catch { } Say("Android reset."); }
            };
            f.AcceptButton = ok;
            if (f.ShowDialog(this) == DialogResult.OK)
            {
                cfg.RamMb = (int)ram.Value; cfg.Cores = (int)cores.Value; cfg.Audio = audio.Checked;
                cfg.Layout = layout.SelectedIndex == 1 ? "tablet" : "phone";
                cfg.Gpu = gv[gpu.SelectedIndex];
                cfg.Save();
            }
        }
    }
}
