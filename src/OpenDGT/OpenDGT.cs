// SPDX-License-Identifier: MIT
// https://github.com/sharkk09/OpenDGT
// OpenDGT - replacement for "JL DGT software" (DeviceDriver.exe) of the Jungle Leopard KF420 DGT cooler display
// Reads CPU/GPU temperature itself with the open-source LibreHardwareMonitorLib (MPL-2.0, bundled inside this exe)
// and shows it on the cooler display (USB VID 1A2C / PID 4184).
// Display protocol: HID feature report 07 FF FF <hundreds> <tens> <ones> 00..., interface usage page 0xFF01 / usage 1.
// No internet access. Needs admin rights (to read CPU sensors through the PawnIO driver).

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using LibreHardwareMonitor.Hardware;

[assembly: AssemblyTitle("OpenDGT")]
[assembly: AssemblyProduct("OpenDGT")]
[assembly: AssemblyDescription("Cooler display driver with built-in LibreHardwareMonitor sensors")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace OpenDGT
{
    static class Program
    {
        static readonly Dictionary<string, Assembly> loaded = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

        [STAThread]
        static int Main(string[] args)
        {
            // Bundled libraries live inside the exe as compressed resources.
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbedded;

            // Used by the installer: OpenDGT.exe /autostart on|off  (needs admin, shows no window)
            if (args.Length >= 2 && string.Equals(args[0], "/autostart", StringComparison.OrdinalIgnoreCase))
                return SetAutostartFromCommandLine(string.Equals(args[1], "on", StringComparison.OrdinalIgnoreCase));

            if (!IsAdmin())
            {
                // Sensors need admin rights: restart elevated (one UAC prompt when started by hand;
                // the autostart task runs elevated without a prompt).
                try
                {
                    Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true, Verb = "runas" });
                }
                catch { MessageBox.Show("OpenDGT needs administrator rights to read the CPU temperature.", "OpenDGT"); }
                return 0;
            }

            bool created;
            using (var mutex = new Mutex(true, "Global\\OpenDGTDisplay", out created))
            {
                if (!created) return 0; // already running
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Run();
            }
            return 0;
        }

        // Sets up or removes the autostart task and marks first-run setup as done,
        // so the app does not change the installer's choice on its first start.
        static int SetAutostartFromCommandLine(bool on)
        {
            if (!IsAdmin()) return 2;
            try
            {
                Autostart.CleanUpOldVersions();
                if (on) Autostart.Enable(); else Autostart.Disable();
                var s = Settings.Load();
                s.FirstRun = false;
                s.TaskVersion = 3;
                s.Save();
                return 0;
            }
            catch { return 1; }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Run() { Application.Run(new TrayApp()); }

        static bool IsAdmin()
        {
            using (var id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }

        static Assembly ResolveEmbedded(object sender, ResolveEventArgs e)
        {
            string name = new AssemblyName(e.Name).Name;
            lock (loaded)
            {
                Assembly a;
                if (loaded.TryGetValue(name, out a)) return a;
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("lib." + name + ".dll.gz"))
                {
                    if (s == null) return null;
                    using (var gz = new GZipStream(s, CompressionMode.Decompress))
                    using (var ms = new MemoryStream())
                    {
                        gz.CopyTo(ms);
                        a = Assembly.Load(ms.ToArray());
                    }
                }
                loaded[name] = a;
                return a;
            }
        }
    }

    // ---------------------------------------------------------------- settings
    enum Source { Cpu, Gpu, Hottest }

    class Settings
    {
        public Source Source = Source.Cpu;
        public bool Smooth = true;
        public bool Warn = true;
        public int WarnAt = 90;
        public bool FirstRun = true;
        public int TaskVersion = 0;
        public bool FromLegacy;   // settings were read from the old CoolerTemp folder

        static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenDGT"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        static string LegacyFilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Autostart.LegacyName, "settings.ini"); } }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                string file = File.Exists(FilePath) ? FilePath : LegacyFilePath; // take over CoolerTemp's settings once
                if (!File.Exists(file)) return s;
                s.FromLegacy = file == LegacyFilePath;
                foreach (var line in File.ReadAllLines(file))
                {
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    switch (k)
                    {
                        case "source": try { s.Source = (Source)Enum.Parse(typeof(Source), v, true); } catch { } break;
                        case "smooth": s.Smooth = v == "1"; break;
                        case "warn": s.Warn = v == "1"; break;
                        case "warnAt": int.TryParse(v, out s.WarnAt); if (s.WarnAt < 50 || s.WarnAt > 99) s.WarnAt = 90; break;
                        case "version": if (v == "2") s.FirstRun = false; break;
                        case "task": int.TryParse(v, out s.TaskVersion); break;
                    }
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(FilePath, new[] {
                    "version=2", "task=" + TaskVersion, "source=" + Source, "smooth=" + (Smooth ? 1 : 0), "warn=" + (Warn ? 1 : 0), "warnAt=" + WarnAt });
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- autostart (scheduled task, elevated, no prompt)
    static class Autostart
    {
        const string TaskName = "OpenDGT";
        public const string LegacyName = "CoolerTemp"; // the app's name before version 1.1

        // True when the autostart of the old CoolerTemp is still set up.
        public static bool LegacyTaskExists
        {
            get { string o; try { return Schtasks("/Query /TN \"" + LegacyName + "\"", out o) == 0; } catch { return false; } }
        }

        static int Schtasks(string args, out string output)
        {
            var psi = new ProcessStartInfo("schtasks.exe", args)
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit(10000);
                return p.ExitCode;
            }
        }

        public static bool Enabled
        {
            get { string o; try { return Schtasks("/Query /TN \"" + TaskName + "\"", out o) == 0; } catch { return false; } }
        }

        public static void Enable()
        {
            string user = WindowsIdentity.GetCurrent().Name;
            string exe = Application.ExecutablePath;
            // XML instead of /SC ONLOGON so that: no 3-day run limit, runs on battery, starts right at logon.
            string xml =
"<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
"<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
"  <RegistrationInfo><Description>Shows the CPU temperature on the cooler display.</Description></RegistrationInfo>\r\n" +
"  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + Esc(user) + "</UserId></LogonTrigger></Triggers>\r\n" +
"  <Principals><Principal id=\"Author\"><UserId>" + Esc(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
"  <Settings>\r\n" +
"    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
"    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
"    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
"    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
"    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
"    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
"    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>\r\n" +
"    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
"    <Enabled>true</Enabled>\r\n" +
"    <Hidden>false</Hidden>\r\n" +
"    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n" +
"    <WakeToRun>false</WakeToRun>\r\n" +
"    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
"    <Priority>7</Priority>\r\n" +
"  </Settings>\r\n" +
"  <Actions Context=\"Author\"><Exec><Command>\"" + Esc(exe) + "\"</Command></Exec></Actions>\r\n" +
"</Task>\r\n";
            string tmp = Path.Combine(Path.GetTempPath(), "OpenDGT-task.xml");
            File.WriteAllText(tmp, xml, System.Text.Encoding.Unicode);
            try
            {
                string o;
                if (Schtasks("/Create /TN \"" + TaskName + "\" /XML \"" + tmp + "\" /F", out o) != 0)
                    throw new Exception(o.Trim());
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static void Disable() { string o; Schtasks("/Delete /TN \"" + TaskName + "\" /F", out o); }

        // Removes the autostarts of older versions (when the app was called OpenDGT) and of the PowerShell script.
        public static void CleanUpOldVersions()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    if (k != null) k.DeleteValue(LegacyName, false);
            }
            catch { }
            try { string o; Schtasks("/Delete /TN \"Cooler Temperature Display\" /F", out o); } catch { }
            try { string o; Schtasks("/Delete /TN \"" + LegacyName + "\" /F", out o); } catch { }
            // Close a still running old version, so the two do not both write to the display
            try { foreach (var p in Process.GetProcessesByName(LegacyName)) using (p) { p.Kill(); p.WaitForExit(3000); } } catch { }
        }

        static string Esc(string s) { return System.Security.SecurityElement.Escape(s); }
    }

    // ---------------------------------------------------------------- sensors (LibreHardwareMonitorLib)
    class Temps { public double? Cpu, Gpu; public string CpuName, GpuName; }

    class Sensors : IDisposable
    {
        static readonly string[] CpuPreferred = { "CPU Package", "Core (Tctl/Tdie)", "Core (Tctl)", "Package", "CPU CCD1", "Core Max", "Core Average" };
        static readonly string[] GpuPreferred = { "GPU Core", "GPU Temperature", "GPU Hot Spot" };

        Computer cpuComp, gpuComp;
        IHardware cpuHw, gpuHw;
        ISensor cpuSensor, gpuSensor;
        volatile bool gpuReady;
        public string CpuModel = "", GpuModel = "";

        // Opens only the CPU (fast). Call StartGpu() afterwards to bring up the GPU in the background.
        public Sensors()
        {
            cpuComp = new Computer { IsCpuEnabled = true };
            cpuComp.Open();
            foreach (var hw in cpuComp.Hardware)
                if (hw.HardwareType == HardwareType.Cpu) { cpuHw = hw; break; }
            if (cpuHw != null) { CpuModel = cpuHw.Name; cpuHw.Update(); cpuSensor = Pick(cpuHw, CpuPreferred); }
        }

        public void StartGpu()
        {
            var t = new Thread(delegate ()
            {
                try
                {
                    var c = new Computer { IsGpuEnabled = true };
                    c.Open();
                    IHardware best = null;
                    foreach (var hw in c.Hardware)
                    {
                        if (hw.HardwareType == HardwareType.GpuNvidia || hw.HardwareType == HardwareType.GpuAmd)
                        { if (best == null || best.HardwareType == HardwareType.GpuIntel) best = hw; } // prefer the dedicated GPU
                        else if (best == null && hw.HardwareType == HardwareType.GpuIntel) best = hw;
                    }
                    if (best != null) { best.Update(); gpuSensor = Pick(best, GpuPreferred); GpuModel = best.Name; }
                    gpuComp = c; gpuHw = best;
                    gpuReady = true;
                }
                catch { }
            }) { IsBackground = true, Name = "OpenDGT GPU init", Priority = ThreadPriority.BelowNormal };
            t.Start();
        }

        public bool GpuReady { get { return gpuReady; } }

        static ISensor Pick(IHardware hw, string[] preferred)
        {
            var temps = new List<ISensor>();
            Collect(hw, temps);
            foreach (var p in preferred)
                foreach (var s in temps)
                    if (string.Equals(s.Name, p, StringComparison.OrdinalIgnoreCase) && s.Value.HasValue && s.Value.Value > 0) return s;
            ISensor best = null;
            foreach (var s in temps)
                if (s.Value.HasValue && s.Value.Value > 0 && (best == null || s.Value.Value > best.Value.Value)) best = s;
            return best;
        }

        static void Collect(IHardware hw, List<ISensor> into)
        {
            foreach (var s in hw.Sensors) if (s.SensorType == SensorType.Temperature) into.Add(s);
            foreach (var sub in hw.SubHardware) { sub.Update(); Collect(sub, into); }
        }

        public bool HasCpu { get { return cpuSensor != null; } }
        public bool HasGpu { get { return gpuSensor != null; } }

        public Temps Read(bool cpu, bool gpu)
        {
            var t = new Temps();
            if (cpu && cpuHw != null)
            {
                cpuHw.Update();
                if (cpuSensor == null) cpuSensor = Pick(cpuHw, CpuPreferred); // e.g. driver became ready later
                if (cpuSensor != null && cpuSensor.Value.HasValue) { t.Cpu = cpuSensor.Value.Value; t.CpuName = cpuSensor.Name; }
            }
            if (gpu && gpuReady && gpuHw != null)
            {
                gpuHw.Update();
                if (gpuSensor == null) gpuSensor = Pick(gpuHw, GpuPreferred);
                if (gpuSensor != null && gpuSensor.Value.HasValue) { t.Gpu = gpuSensor.Value.Value; t.GpuName = gpuSensor.Name; }
            }
            return t;
        }

        public void Dispose()
        {
            try { if (cpuComp != null) cpuComp.Close(); } catch { }
            try { if (gpuComp != null) gpuComp.Close(); } catch { }
        }
    }

    // ---------------------------------------------------------------- tray app
    class TrayApp : ApplicationContext
    {
        readonly Settings settings = Settings.Load();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly SynchronizationContext ui;
        readonly ToolStripMenuItem statusItem, cpuItem, gpuItem, hotItem, smoothItem, warnItem, autoItem;
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly Thread worker;
        IntPtr iconHandle = IntPtr.Zero;
        volatile bool running = true;
        DateTime lastWarn = DateTime.MinValue;
        bool sensorWarned;
        string lastIconText;
        Color lastIconColor;
        Temps lastTemps = new Temps();

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

        public TrayApp()
        {
            ui = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(ui);

            var menu = new ContextMenuStrip();
            statusItem = new ToolStripMenuItem("Starting sensors...") { Enabled = false };
            cpuItem = new ToolStripMenuItem("CPU", null, delegate { SetSource(Source.Cpu); });
            gpuItem = new ToolStripMenuItem("GPU", null, delegate { SetSource(Source.Gpu); });
            hotItem = new ToolStripMenuItem("Hottest of both", null, delegate { SetSource(Source.Hottest); });
            var show = new ToolStripMenuItem("Show on display");
            show.DropDownItems.AddRange(new ToolStripItem[] { cpuItem, gpuItem, hotItem });
            smoothItem = new ToolStripMenuItem("Smooth readings (less flicker)", null, delegate { settings.Smooth = !settings.Smooth; settings.Save(); RefreshMenu(); });
            warnItem = new ToolStripMenuItem("", null, delegate { settings.Warn = !settings.Warn; settings.Save(); RefreshMenu(); });
            autoItem = new ToolStripMenuItem("Start with Windows", null, delegate { ToggleAutostart(); });
            menu.Items.AddRange(new ToolStripItem[] {
                statusItem, new ToolStripSeparator(), show, smoothItem, warnItem, autoItem,
                new ToolStripSeparator(), new ToolStripMenuItem("Exit", null, delegate { ExitApp(); }) });
            menu.Opening += delegate { RefreshMenu(); };

            tray.ContextMenuStrip = menu;
            tray.Text = "OpenDGT";
            SetIcon("--", Color.Gray);
            tray.Visible = true;

            if ((settings.FirstRun || settings.FromLegacy) && Autostart.LegacyTaskExists)
            {
                // Coming from CoolerTemp: move its autostart over to OpenDGT
                Autostart.CleanUpOldVersions();
                try { Autostart.Enable(); } catch (Exception ex) { tray.ShowBalloonTip(8000, "OpenDGT", "Could not set up autostart: " + ex.Message, ToolTipIcon.Warning); }
                settings.FirstRun = false;
                settings.Save();
                tray.ShowBalloonTip(6000, "CoolerTemp is now OpenDGT",
                    "Same app, new name. Your settings and the autostart were taken over.", ToolTipIcon.Info);
            }
            else if (settings.FirstRun)
            {
                Autostart.CleanUpOldVersions();
                try { Autostart.Enable(); } catch (Exception ex) { tray.ShowBalloonTip(8000, "OpenDGT", "Could not set up autostart: " + ex.Message, ToolTipIcon.Warning); }
                settings.FirstRun = false;
                settings.Save();
                tray.ShowBalloonTip(6000, "OpenDGT is running",
                    "It lives here in the tray. Right-click the number for options.", ToolTipIcon.Info);
            }
            else if (settings.TaskVersion < 3 && Autostart.Enabled)
            {
                try { Autostart.Enable(); } catch { } // re-register without the old 5 s delay
            }
            if (settings.TaskVersion < 3) { settings.TaskVersion = 3; settings.Save(); }
            RefreshMenu();

            worker = new Thread(Worker) { IsBackground = true, Name = "OpenDGT worker", Priority = ThreadPriority.BelowNormal };
            worker.Start();
        }

        void SetSource(Source s) { settings.Source = s; settings.Save(); RefreshMenu(); }

        void ToggleAutostart()
        {
            try { if (Autostart.Enabled) Autostart.Disable(); else Autostart.Enable(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "OpenDGT"); }
            RefreshMenu();
        }

        void RefreshMenu()
        {
            cpuItem.Checked = settings.Source == Source.Cpu;
            gpuItem.Checked = settings.Source == Source.Gpu;
            hotItem.Checked = settings.Source == Source.Hottest;
            smoothItem.Checked = settings.Smooth;
            warnItem.Text = "Warn me above " + settings.WarnAt + " °C";
            warnItem.Checked = settings.Warn;
            autoItem.Checked = Autostart.Enabled;
        }

        void ExitApp()
        {
            running = false;
            stop.Set();
            worker.Join(3000);
            tray.Visible = false;
            tray.Dispose();
            if (iconHandle != IntPtr.Zero) DestroyIcon(iconHandle);
            ExitThread();
        }

        // ------------------------------------------------------------ worker
        void Worker()
        {
            // Display first (instant), then the CPU sensor; the GPU comes up in the background
            // after the first temperature has been sent.
            SafeFileHandle dev = CoolerHid.Open(0x1A2C, 0x4184);
            Sensors sensors = null;
            try { sensors = new Sensors(); }
            catch (Exception ex)
            {
                ui.Post(delegate { ShowSensorError("Could not start the sensors: " + ex.Message); }, null);
            }
            bool gpuStarted = false;

            double smoothed = double.NaN;
            int lastSent = 0, tick = 0;
            bool haveValue = false;

            while (running)
            {
                var started = DateTime.UtcNow;
                if (dev == null) dev = CoolerHid.Open(0x1A2C, 0x4184);

                Temps temps = null;
                if (sensors != null)
                {
                    Source src = settings.Source;
                    // Only update what is needed. The other sensor is refreshed every 5 s for the tooltip.
                    bool needCpu = src != Source.Gpu || tick % 5 == 0;
                    bool needGpu = src != Source.Cpu || tick % 5 == 0;
                    try { temps = sensors.Read(needCpu, needGpu); } catch { temps = null; }
                    if (temps != null)
                    {
                        if (!temps.Cpu.HasValue && !needCpu) { temps.Cpu = lastTemps.Cpu; temps.CpuName = lastTemps.CpuName; }
                        if (!temps.Gpu.HasValue && !needGpu) { temps.Gpu = lastTemps.Gpu; temps.GpuName = lastTemps.GpuName; }
                        lastTemps = temps;
                    }

                    double? pick = null;
                    if (temps != null)
                    {
                        if (src == Source.Cpu) pick = temps.Cpu;
                        else if (src == Source.Gpu) pick = temps.Gpu;
                        else if (temps.Cpu.HasValue && temps.Gpu.HasValue) pick = Math.Max(temps.Cpu.Value, temps.Gpu.Value);
                        else pick = temps.Cpu ?? temps.Gpu;
                    }
                    if (pick.HasValue)
                    {
                        double v = pick.Value;
                        // Smoothing, but sudden rises show immediately.
                        if (!settings.Smooth || double.IsNaN(smoothed) || v - smoothed > 8) smoothed = v;
                        else smoothed += (v - smoothed) * 0.35;
                        lastSent = Math.Max(0, Math.Min(99, (int)Math.Round(smoothed)));
                        haveValue = true;
                    }
                }

                // Keep sending the last good value so the display never goes stale.
                if (dev != null && haveValue && !CoolerHid.SendTemperature(dev, lastSent))
                { dev.Dispose(); dev = null; } // unplugged / resumed from sleep: reconnect next round

                bool devOk = dev != null, hv = haveValue, hasSensors = sensors != null;
                int shown = lastSent;
                Temps tc = temps;
                string cpuModel = sensors != null ? sensors.CpuModel : "";
                int tk = tick;
                ui.Post(delegate { UpdateUi(tc, shown, hv, devOk, hasSensors, cpuModel, tk); }, null);

                if (!gpuStarted && sensors != null) { gpuStarted = true; sensors.StartGpu(); }
                tick++;
                int wait = 1000 - (int)(DateTime.UtcNow - started).TotalMilliseconds;
                if (stop.WaitOne(Math.Max(wait, 50))) break;
            }
            if (dev != null) dev.Dispose();
            if (sensors != null) sensors.Dispose();
        }

        void ShowSensorError(string msg)
        {
            statusItem.Text = msg;
            SetIcon("!", Color.Gold);
            tray.ShowBalloonTip(8000, "OpenDGT", msg, ToolTipIcon.Error);
        }

        void UpdateUi(Temps temps, int shown, bool haveValue, bool devOk, bool hasSensors, string cpuModel, int tick)
        {
            if (!running || !hasSensors) return;
            string what = settings.Source == Source.Cpu ? "CPU" : settings.Source == Source.Gpu ? "GPU" : "Hottest";

            if (!haveValue)
            {
                statusItem.Text = tick < 10 ? "Starting sensors..." : "No temperature yet - is the PawnIO driver installed?";
                SetIcon("!", Color.Gold);
                if (!sensorWarned && temps != null && tick >= 10)
                {
                    sensorWarned = true;
                    tray.ShowBalloonTip(8000, "OpenDGT: no " + what + " temperature",
                        "Make sure the PawnIO driver is installed (pawnio.eu). CPU: " + cpuModel, ToolTipIcon.Warning);
                }
            }
            else
            {
                Color c = shown >= 80 ? Color.FromArgb(255, 80, 70) : shown >= 65 ? Color.FromArgb(255, 170, 40) : Color.White;
                SetIcon(shown.ToString(), c);
                Temps t = temps ?? lastTemps;
                statusItem.Text = "CPU " + Fmt(t.Cpu) + "   GPU " + Fmt(t.Gpu) + (devOk ? "" : "   (display not found)");

                if (settings.Warn && shown >= settings.WarnAt && DateTime.Now - lastWarn > TimeSpan.FromMinutes(5))
                {
                    lastWarn = DateTime.Now;
                    tray.ShowBalloonTip(8000, "High temperature: " + shown + " °C",
                        what + " has reached " + shown + " °C. Check your cooling or what is running.", ToolTipIcon.Warning);
                }
            }
            string tip = what + ": " + (haveValue ? shown + " °C" : "--") + "\n" + (devOk ? "Display connected" : "Display not found");
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        static string Fmt(double? v) { return v.HasValue ? Math.Round(v.Value) + " °C" : "--"; }

        void SetIcon(string text, Color color)
        {
            if (text == lastIconText && color == lastIconColor) return;
            lastIconText = text; lastIconColor = color;
            Size sz = System.Windows.Forms.SystemInformation.SmallIconSize;
            using (var bmp = new Bitmap(sz.Width, sz.Height))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                float size = sz.Height * (text.Length > 1 ? 0.62f : 0.8f);
                using (var f = new Font("Segoe UI", size, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var shadow = new SolidBrush(Color.FromArgb(200, 0, 0, 0)))
                using (var brush = new SolidBrush(color))
                {
                    g.DrawString(text, f, shadow, new RectangleF(1, 1, sz.Width, sz.Height), sf);
                    g.DrawString(text, f, brush, new RectangleF(0, 0, sz.Width, sz.Height), sf);
                }
                IntPtr h = bmp.GetHicon();
                tray.Icon = Icon.FromHandle(h);
                if (iconHandle != IntPtr.Zero) DestroyIcon(iconHandle);
                iconHandle = h;
            }
        }
    }

    // ---------------------------------------------------------------- USB HID
    static class CoolerHid
    {
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr enumerator, IntPtr hwnd, int flags);

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid g, int index, ref SP_DEVICE_INTERFACE_DATA data);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int size, out int required, IntPtr devInfo);

        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);

        [StructLayout(LayoutKind.Sequential)]
        struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID; public ushort ProductID; public ushort VersionNumber; }

        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);

        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
                          NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
                          NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, ref HIDP_CAPS caps);
        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);

        const int DIGCF_PRESENT = 0x2, DIGCF_DEVICEINTERFACE = 0x10;
        const uint GENERIC_RW = 0xC0000000, SHARE_RW = 3, OPEN_EXISTING = 3;

        static int featureLength = 65;
        static byte[] report;

        public static SafeFileHandle Open(ushort vid, ushort pid)
        {
            Guid g; HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1)) return null;
            string vidTag = "vid_" + vid.ToString("x4"), pidTag = "pid_" + pid.ToString("x4");
            try
            {
                for (int i = 0; ; i++)
                {
                    var d = new SP_DEVICE_INTERFACE_DATA(); d.cbSize = Marshal.SizeOf(d);
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d)) break;

                    int req;
                    SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req <= 0) continue;
                    IntPtr buf = Marshal.AllocHGlobal(req);
                    string path;
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref d, buf, req, out req, IntPtr.Zero)) continue;
                        path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                    }
                    finally { Marshal.FreeHGlobal(buf); }

                    string lp = path.ToLowerInvariant();
                    if (!lp.Contains(vidTag) || !lp.Contains(pidTag)) continue;

                    SafeFileHandle h = CreateFile(path, GENERIC_RW, SHARE_RW, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                    if (h.IsInvalid) h = CreateFile(path, 0, SHARE_RW, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                    if (h.IsInvalid) continue;

                    var a = new HIDD_ATTRIBUTES(); a.Size = Marshal.SizeOf(a);
                    IntPtr pp;
                    if (HidD_GetAttributes(h, ref a) && a.VendorID == vid && a.ProductID == pid && HidD_GetPreparsedData(h, out pp))
                    {
                        var caps = new HIDP_CAPS();
                        HidP_GetCaps(pp, ref caps);
                        HidD_FreePreparsedData(pp);
                        if (caps.UsagePage == 0xFF01 && caps.Usage == 1)
                        {
                            featureLength = Math.Max((int)caps.FeatureReportByteLength, 65);
                            report = new byte[featureLength];
                            return h;
                        }
                    }
                    h.Dispose();
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return null;
        }

        public static bool SendTemperature(SafeFileHandle h, int t)
        {
            if (t < 0) t = 0;
            if (t > 99) t = 99;
            Array.Clear(report, 0, report.Length);
            report[0] = 0x07; report[1] = 0xFF; report[2] = 0xFF;
            report[3] = (byte)(t / 100 % 10);
            report[4] = (byte)(t / 10 % 10);
            report[5] = (byte)(t % 10);
            return HidD_SetFeature(h, report, report.Length);
        }
    }
}
