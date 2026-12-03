using System;
using System.Collections.Generic;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Net.Http;
using System.Threading.Tasks;
using System.Linq;
using System.Text.Json;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace VCXP
{
    // ---- Registers .vcxp files with this application (per-user, no admin rights needed) ----
    [SupportedOSPlatform("windows")]
    public static class FileAssociation
    {
        private const string Extension = ".vcxp";
        private const string ProgId = "VCXP.Experiment";

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, int uFlags, IntPtr dwItem1, IntPtr dwItem2);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OPENASINFO
        {
            public string pcszFile;
            public string? pcszClass;
            public uint oaifInFlags;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHOpenWithDialog(IntPtr hwndParent, ref OPENASINFO poainfo);

        private const uint OAIF_ALLOW_REGISTRATION = 0x1;
        private const uint OAIF_REGISTER_EXT = 0x2;

        private static string? GetUserChoiceProgId()
        {
            using var uc = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{Extension}\UserChoice");
            return uc?.GetValue("ProgId") as string;
        }

        // Windows protects its "default app" choice, so only the system dialog can change it reliably.
        private static void AskWindowsToSetDefault(string exePath)
        {
            try
            {
                // Ask only once per exe location, so the user isn't nagged on every start
                using var flag = Registry.CurrentUser.CreateSubKey(@"Software\VCXP");
                if (flag.GetValue("AssociationPromptedFor") as string == exePath) return;
                flag.SetValue("AssociationPromptedFor", exePath);

                MessageBox.Show(
                    "Windows is still using another app for .vcxp files.\n\n" +
                    "In the next window choose \"VCXP\" and select \"Always\" so .vcxp files open with VCXP.",
                    "VCXP - File Association", MessageBoxButtons.OK, MessageBoxIcon.Information);

                var info = new OPENASINFO
                {
                    pcszFile = Extension,
                    pcszClass = null,
                    oaifInFlags = OAIF_ALLOW_REGISTRATION | OAIF_REGISTER_EXT
                };
                SHOpenWithDialog(IntPtr.Zero, ref info);
            }
            catch { }
        }

        public static void EnsureRegistered()
        {
            try
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exePath)) return;

                string exeName = Path.GetFileName(exePath);
                string command = $"\"{exePath}\" \"%1\"";
                bool changed = false;

                // 1) ProgId: how .vcxp files look and what "open" does
                string cmdPath = $@"Software\Classes\{ProgId}\shell\open\command";
                using (var existing = Registry.CurrentUser.OpenSubKey(cmdPath))
                {
                    if (existing?.GetValue(null) as string != command) changed = true;
                }

                using (var prog = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
                {
                    prog.SetValue(null, "VCXP Experiment");
                    using (var icon = prog.CreateSubKey("DefaultIcon"))
                        icon.SetValue(null, $"\"{exePath}\",0");
                    using (var cmd = prog.CreateSubKey(@"shell\open\command"))
                        cmd.SetValue(null, command);
                }

                // 2) Extension -> ProgId (default value AND OpenWithProgids, so Windows 10/11 both accept it)
                using (var ext = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{Extension}"))
                {
                    if (ext.GetValue(null) as string != ProgId) changed = true;
                    ext.SetValue(null, ProgId);
                    using (var owp = ext.CreateSubKey("OpenWithProgids"))
                        owp.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
                }

                // 3) Application entry, so VCXP also shows up in the "Open with" list
                using (var app = Registry.CurrentUser.CreateSubKey($@"Software\Classes\Applications\{exeName}"))
                {
                    app.SetValue("FriendlyAppName", "VCXP");
                    using (var cmd = app.CreateSubKey(@"shell\open\command"))
                        cmd.SetValue(null, command);
                    using (var types = app.CreateSubKey("SupportedTypes"))
                        types.SetValue(Extension, "");
                }

                // 4) If Windows remembered another app for .vcxp earlier ("UserChoice"), it overrides everything above.
                //    .vcxp is this app's own format, so remove a stale choice that points elsewhere.
                string userChoicePath = $@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{Extension}\UserChoice";
                using (var uc = Registry.CurrentUser.OpenSubKey(userChoicePath))
                {
                    string? chosen = uc?.GetValue("ProgId") as string;
                    if (uc != null && !string.Equals(chosen, ProgId, StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            Registry.CurrentUser.DeleteSubKeyTree(userChoicePath, false);
                            changed = true;
                        }
                        catch { }
                    }
                }

                // Tell Explorer that file associations changed
                if (changed)
                    SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);

                // 5) Windows could not be overridden (protected choice): let the user confirm via the system dialog
                string? stillChosen = GetUserChoiceProgId();
                if (stillChosen != null && !string.Equals(stillChosen, ProgId, StringComparison.OrdinalIgnoreCase))
                    AskWindowsToSetDefault(exePath);
            }
            catch (Exception ex)
            {
                // Registration is optional; never stop the app because of it, but keep a log for diagnosis
                try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "association.log"), ex.ToString()); } catch { }
            }
        }
    }

    // ---- .vcxp save file structure ----
    public class VcxpAtom
    {
        public int Id { get; set; }
        public string Element { get; set; } = "";
        public float X { get; set; }
        public float Y { get; set; }
    }

    public class VcxpMolecule
    {
        public string Name { get; set; } = "";
        public float X { get; set; }
        public float Y { get; set; }
    }

    public class VcxpFile
    {
        public int Version { get; set; } = 1;
        public bool Spring { get; set; }
        public bool Omvt { get; set; }
        public List<VcxpAtom> Atoms { get; set; } = new List<VcxpAtom>();
        public List<int[]> Bonds { get; set; } = new List<int[]>();
        public Dictionary<string, int> ElementCounts { get; set; } = new Dictionary<string, int>();
        public List<VcxpMolecule> Molecules { get; set; } = new List<VcxpMolecule>();
    }

    public class MoleculeInfo
    {
        public string Name { get; set; } = "";
        public PointF Center { get; set; }
    }

    public partial class Form1 : Form
    {
        private List<Atom> atoms = new List<Atom>();
        private Atom? selectedAtom = null;
        private List<Atom> draggedGroup = new List<Atom>();
        private PointF dragOffset;
        
        private Dictionary<string, string> moleculeDatabase = new Dictionary<string, string>();
        private Dictionary<string, string> onlineCache = new Dictionary<string, string>();
        private HashSet<string> pendingRequests = new HashSet<string>();
        private Rectangle trashRect;
        private System.Windows.Forms.Timer physicsTimer;
        
        private bool isSpringActive = true;
        private bool isOmvtActive = false;
        private Button? btnSpringTool;
        private Button? btnOmvtTool;
        private string? currentFilePath = null;

        // Recent elements (last 9 used), stored in recent.dat
        private const int RecentCount = 9;
        // Data files always live next to the application (.exe), never next to saved .vcxp files
        private static readonly string RecentFile = Path.Combine(AppContext.BaseDirectory, "recent.dat");
        private static readonly string MoleculesFile = Path.Combine(AppContext.BaseDirectory, "molecules.dat");
        private List<ElementType> recentElements = new List<ElementType>();
        private List<Button> recentButtons = new List<Button>();
        private ContextMenuStrip elementMenu = new ContextMenuStrip();

        private static readonly Dictionary<ElementType, string> ElementNames = new Dictionary<ElementType, string>
        {
            { ElementType.H, "Hydrogen" },   { ElementType.O, "Oxygen" },    { ElementType.N, "Nitrogen" },
            { ElementType.C, "Carbon" },     { ElementType.Cl, "Chlorine" }, { ElementType.S, "Sulfur" },
            { ElementType.Co, "Cobalt" },    { ElementType.Na, "Sodium" },   { ElementType.Zn, "Zinc" },
            { ElementType.P, "Phosphorus" }, { ElementType.Al, "Aluminium" },{ ElementType.U, "Uranium" },
            { ElementType.F, "Fluorine" },   { ElementType.Si, "Silicon" }
        };
        
        // PubChem API requires a User-Agent header, otherwise requests are rejected.
        private static readonly HttpClient httpClient;

        static Form1()
        {
            httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            httpClient.DefaultRequestHeaders.Add("User-Agent", "VCXP-ChemistrySimulator/1.0 (EducationalApp)");
        }

        public Form1(string? startupFile = null)
        {
            InitializeComponent();

            // Opened by double-clicking a .vcxp file: load it once the window is shown
            if (!string.IsNullOrWhiteSpace(startupFile) && File.Exists(startupFile))
            {
                this.Shown += (s, e) => LoadFromPath(startupFile);
            }
            
            this.Text = "VCXP - Virtual Chemistry Lab";
            this.Size = new Size(1150, 700);
            this.BackColor = Color.FromArgb(30, 30, 36);
            this.DoubleBuffered = true;

            LoadMoleculeDatabase();
            SetupUI();
            
            this.MouseDown += OnMouseDown;
            this.MouseMove += OnMouseMove;
            this.MouseUp += OnMouseUp;

            physicsTimer = new System.Windows.Forms.Timer();
            physicsTimer.Interval = 20;
            physicsTimer.Tick += (s, e) => {
                ApplySpringPhysics();
                ApplyMetalBounce();
                this.Invalidate();
            };
            physicsTimer.Start();
        }

        private void LoadMoleculeDatabase()
        {
            string filePath = MoleculesFile;
            if (File.Exists(filePath))
            {
                foreach (var line in File.ReadAllLines(filePath))
                {
                    if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
                    var parts = line.Split('=');
                    if (parts.Length == 2)
                    {
                        string signature = parts[0].Trim();
                        string molName = parts[1].Trim();
                        if (!moleculeDatabase.ContainsKey(signature))
                        {
                            moleculeDatabase.Add(signature, molName);
                        }
                    }
                }
            }
        }

        private void SetupUI()
        {
            LoadRecentElements();
            int startX = 20;

            Font btnFont = new Font("Segoe UI", 9, FontStyle.Bold);
            // One fixed width that fits the widest symbol, so layout stays stable when recents change
            int maxTextWidth = 0;
            int btnHeight = 0;
            foreach (ElementType el in Enum.GetValues(typeof(ElementType)))
            {
                Size ts = TextRenderer.MeasureText(el.ToString(), btnFont);
                maxTextWidth = Math.Max(maxTextWidth, ts.Width);
                btnHeight = Math.Max(btnHeight, ts.Height + 8);
            }
            int btnWidth = Math.Max(30, maxTextWidth + 16);

            for (int i = 0; i < RecentCount; i++)
            {
                int index = i;
                Button btn = new Button
                {
                    Location = new Point(startX, 20),
                    Size = new Size(btnWidth, btnHeight),
                    BackColor = Color.FromArgb(50, 50, 60),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat,
                    Font = btnFont,
                    UseCompatibleTextRendering = false,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Padding = new Padding(0),
                    Margin = new Padding(0)
                };

                btn.Click += (s, e) => AddAtomToCenter(recentElements[index]);
                this.Controls.Add(btn);
                recentButtons.Add(btn);
                startX += btnWidth + 4;
            }

            // "+" button opens the full element list
            foreach (ElementType el in Enum.GetValues(typeof(ElementType)))
            {
                ElementType captured = el;
                var item = new ToolStripMenuItem($"{el}  -  {ElementNames[el]}");
                item.Click += (s, e) => AddAtomToCenter(captured);
                elementMenu.Items.Add(item);
            }

            Button btnMore = new Button
            {
                Text = "+",
                Location = new Point(startX, 20),
                Size = new Size(btnWidth, btnHeight),
                BackColor = Color.FromArgb(40, 100, 140),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = btnFont,
                UseCompatibleTextRendering = false,
                TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(0),
                Margin = new Padding(0)
            };
            btnMore.Click += (s, e) => elementMenu.Show(btnMore, new Point(0, btnMore.Height));
            this.Controls.Add(btnMore);
            startX += btnWidth + 4;

            RefreshRecentButtons();

            btnSpringTool = new Button
            {
                Text = "Spring: ON",
                Location = new Point(startX + 10, 20),
                Size = new Size(100, 35),
                BackColor = Color.FromArgb(40, 100, 140),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9, FontStyle.Bold)
            };
            btnSpringTool.Click += (s, e) => {
                isSpringActive = !isSpringActive;
                if (btnSpringTool != null)
                {
                    btnSpringTool.Text = isSpringActive ? "Spring: ON" : "Spring: OFF";
                    btnSpringTool.BackColor = isSpringActive ? Color.FromArgb(40, 100, 140) : Color.FromArgb(100, 50, 50);
                }
            };
            this.Controls.Add(btnSpringTool);
            startX += 110;

            btnOmvtTool = new Button
            {
                Text = "OMVT: OFF",
                Location = new Point(startX, 20),
                Size = new Size(130, 35),
                BackColor = Color.FromArgb(100, 50, 50),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9, FontStyle.Bold)
            };
            btnOmvtTool.Click += (s, e) => {
                isOmvtActive = !isOmvtActive;
                if (btnOmvtTool != null)
                {
                    btnOmvtTool.Text = isOmvtActive ? "OMVT: ON" : "OMVT: OFF";
                    btnOmvtTool.BackColor = isOmvtActive ? Color.FromArgb(40, 140, 80) : Color.FromArgb(100, 50, 50);
                }
                this.Invalidate();
            };
            this.Controls.Add(btnOmvtTool);
            startX += 140;

            Button btnSave = new Button
            {
                Text = "Save",
                Location = new Point(startX, 20),
                Size = new Size(70, 35),
                BackColor = Color.FromArgb(60, 60, 80),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9, FontStyle.Bold)
            };
            btnSave.Click += (s, e) => SaveToFile();
            this.Controls.Add(btnSave);
            startX += 78;

            Button btnOpen = new Button
            {
                Text = "Open",
                Location = new Point(startX, 20),
                Size = new Size(70, 35),
                BackColor = Color.FromArgb(60, 60, 80),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9, FontStyle.Bold)
            };
            btnOpen.Click += (s, e) => LoadFromFile();
            this.Controls.Add(btnOpen);

            trashRect = new Rectangle(this.ClientSize.Width - 110, 20, 80, 45);
        }

        private void AddAtomToCenter(ElementType type)
        {
            Random rnd = new Random();
            float x = (this.ClientSize.Width / 2f) + rnd.Next(-150, 150);
            float y = (this.ClientSize.Height / 2f) + rnd.Next(-100, 100);
            
            atoms.Add(new Atom(type, x, y));
            MarkRecent(type);
            this.Invalidate();
        }

        private void UpdateToggleButtons()
        {
            if (btnSpringTool != null)
            {
                btnSpringTool.Text = isSpringActive ? "Spring: ON" : "Spring: OFF";
                btnSpringTool.BackColor = isSpringActive ? Color.FromArgb(40, 100, 140) : Color.FromArgb(100, 50, 50);
            }
            if (btnOmvtTool != null)
            {
                btnOmvtTool.Text = isOmvtActive ? "OMVT: ON" : "OMVT: OFF";
                btnOmvtTool.BackColor = isOmvtActive ? Color.FromArgb(40, 140, 80) : Color.FromArgb(100, 50, 50);
            }
        }

        private void UpdateWindowTitle()
        {
            string baseTitle = "VCXP - Virtual Chemistry Lab";
            this.Text = currentFilePath == null ? baseTitle : $"{baseTitle} - {Path.GetFileName(currentFilePath)}";
        }

        private void SaveToFile()
        {
            using var dlg = new SaveFileDialog
            {
                Filter = "VCXP Files (*.vcxp)|*.vcxp",
                DefaultExt = "vcxp",
                RestoreDirectory = true,
                AddExtension = true,
                FileName = currentFilePath != null ? Path.GetFileName(currentFilePath) : "experiment.vcxp"
            };
            if (dlg.ShowDialog() != DialogResult.OK) return;

            try
            {
                var data = new VcxpFile { Spring = isSpringActive, Omvt = isOmvtActive };

                for (int i = 0; i < atoms.Count; i++)
                {
                    data.Atoms.Add(new VcxpAtom { Id = i, Element = atoms[i].Type.ToString(), X = atoms[i].X, Y = atoms[i].Y });

                    string key = atoms[i].Type.ToString();
                    data.ElementCounts[key] = data.ElementCounts.TryGetValue(key, out int c) ? c + 1 : 1;
                }

                for (int i = 0; i < atoms.Count; i++)
                {
                    foreach (var neighbor in atoms[i].ConnectedAtoms)
                    {
                        int j = atoms.IndexOf(neighbor);
                        if (j > i) data.Bonds.Add(new[] { i, j });
                    }
                }

                foreach (var mol in DetectMolecules())
                {
                    if (mol.Name == "Searching PubChem...") continue;
                    data.Molecules.Add(new VcxpMolecule { Name = mol.Name, X = mol.Center.X, Y = mol.Center.Y });
                }

                string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(dlg.FileName, json);

                currentFilePath = dlg.FileName;
                UpdateWindowTitle();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not save file:\n" + ex.Message, "Save Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LoadFromFile()
        {
            using var dlg = new OpenFileDialog
            {
                Filter = "VCXP Files (*.vcxp)|*.vcxp",
                DefaultExt = "vcxp",
                RestoreDirectory = true
            };
            if (dlg.ShowDialog() != DialogResult.OK) return;
            LoadFromPath(dlg.FileName);
        }

        private void LoadFromPath(string path)
        {
            try
            {
                string json = File.ReadAllText(path);
                var data = JsonSerializer.Deserialize<VcxpFile>(json);
                if (data == null) throw new Exception("File is empty or invalid.");

                var loaded = new List<Atom>();
                var idMap = new Dictionary<int, Atom>();
                foreach (var a in data.Atoms)
                {
                    if (!Enum.TryParse<ElementType>(a.Element, out var type) || !Enum.IsDefined(typeof(ElementType), type))
                        throw new Exception($"Unknown element in file: {a.Element}");

                    var atom = new Atom(type, a.X, a.Y);
                    loaded.Add(atom);
                    idMap[a.Id] = atom;
                }

                foreach (var bond in data.Bonds)
                {
                    if (bond.Length != 2) continue;
                    if (!idMap.TryGetValue(bond[0], out var a1) || !idMap.TryGetValue(bond[1], out var a2)) continue;
                    if (a1 == a2 || a1.ConnectedAtoms.Contains(a2)) continue;
                    a1.ConnectedAtoms.Add(a2);
                    a2.ConnectedAtoms.Add(a1);
                }

                atoms = loaded;
                selectedAtom = null;
                draggedGroup.Clear();

                isSpringActive = data.Spring;
                isOmvtActive = data.Omvt;
                UpdateToggleButtons();

                currentFilePath = path;
                UpdateWindowTitle();
                this.Invalidate();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not open file:\n" + ex.Message, "Open Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.S)) { SaveToFile(); return true; }
            if (keyData == (Keys.Control | Keys.O)) { LoadFromFile(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void LoadRecentElements()
        {
            recentElements.Clear();
            try
            {
                if (File.Exists(RecentFile))
                {
                    foreach (var line in File.ReadAllLines(RecentFile))
                    {
                        if (Enum.TryParse<ElementType>(line.Trim(), out var el) &&
                            Enum.IsDefined(typeof(ElementType), el) &&
                            !recentElements.Contains(el))
                        {
                            recentElements.Add(el);
                        }
                    }
                }
            }
            catch { }

            // Fill up to 9 with defaults if the file is missing or incomplete
            ElementType[] defaults = { ElementType.H, ElementType.O, ElementType.C, ElementType.N, ElementType.Cl,
                                       ElementType.S, ElementType.Co, ElementType.Na, ElementType.Zn };
            foreach (var d in defaults)
            {
                if (recentElements.Count >= RecentCount) break;
                if (!recentElements.Contains(d)) recentElements.Add(d);
            }
            if (recentElements.Count > RecentCount)
                recentElements = recentElements.Take(RecentCount).ToList();
        }

        private void SaveRecentElements()
        {
            try
            {
                File.WriteAllLines(RecentFile, recentElements.Select(e => e.ToString()));
            }
            catch { }
        }

        private void RefreshRecentButtons()
        {
            for (int i = 0; i < recentButtons.Count && i < recentElements.Count; i++)
                recentButtons[i].Text = recentElements[i].ToString();
        }

        private void MarkRecent(ElementType type)
        {
            recentElements.Remove(type);
            recentElements.Insert(0, type);
            if (recentElements.Count > RecentCount)
                recentElements.RemoveRange(RecentCount, recentElements.Count - RecentCount);

            RefreshRecentButtons();
            SaveRecentElements();
        }

        private void ApplyMetalBounce()
        {
            // Push overlapping metal atoms apart (impulse), then move atoms by their velocity
            for (int i = 0; i < atoms.Count; i++)
            {
                Atom a = atoms[i];
                if (!a.IsMetal) continue;

                for (int j = i + 1; j < atoms.Count; j++)
                {
                    Atom b = atoms[j];
                    if (!b.IsMetal) continue;

                    bool aDragged = draggedGroup.Contains(a);
                    bool bDragged = draggedGroup.Contains(b);
                    if (aDragged && bDragged) continue;

                    float dx = b.X - a.X;
                    float dy = b.Y - a.Y;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float minDist = a.Radius + b.Radius;

                    if (dist < minDist)
                    {
                        float nx, ny;
                        if (dist < 0.01f)
                        {
                            double ang = new Random().NextDouble() * Math.PI * 2;
                            nx = (float)Math.Cos(ang);
                            ny = (float)Math.Sin(ang);
                        }
                        else
                        {
                            nx = dx / dist;
                            ny = dy / dist;
                        }

                        float overlap = minDist - dist;
                        float push = Math.Min(overlap * 0.25f + 1.5f, 14f);

                        if (!aDragged && !bDragged)
                        {
                            a.VX -= nx * push * 0.5f; a.VY -= ny * push * 0.5f;
                            b.VX += nx * push * 0.5f; b.VY += ny * push * 0.5f;
                        }
                        else if (aDragged)
                        {
                            b.VX += nx * push; b.VY += ny * push;
                        }
                        else
                        {
                            a.VX -= nx * push; a.VY -= ny * push;
                        }
                    }
                }
            }

            foreach (var atom in atoms)
            {
                if (Math.Abs(atom.VX) < 0.05f && Math.Abs(atom.VY) < 0.05f)
                {
                    atom.VX = 0; atom.VY = 0;
                    continue;
                }
                if (!draggedGroup.Contains(atom))
                {
                    atom.X += atom.VX;
                    atom.Y += atom.VY;
                }
                atom.VX *= 0.85f;
                atom.VY *= 0.85f;
            }
        }

        private void ApplySpringPhysics()
        {
            if (!isSpringActive || atoms.Count == 0) return;

            foreach (var atom in atoms)
            {
                if (draggedGroup.Contains(atom)) continue;

                foreach (var neighbor in atom.ConnectedAtoms)
                {
                    float dx = neighbor.X - atom.X;
                    float dy = neighbor.Y - atom.Y;
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    
                    float targetDist = atom.Radius + neighbor.Radius + 20f;

                    if (dist > 0.01f)
                    {
                        float diff = dist - targetDist;
                        float force = diff * 0.04f;

                        if (!draggedGroup.Contains(neighbor))
                        {
                            float fx = (dx / dist) * force * 0.5f;
                            float fy = (dy / dist) * force * 0.5f;

                            atom.X += fx;
                            atom.Y += fy;
                        }
                        else
                        {
                            float fx = (dx / dist) * force;
                            float fy = (dy / dist) * force;

                            atom.X += fx;
                            atom.Y += fy;
                        }
                    }
                }
            }
        }

        private void OnMouseDown(object? sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                for (int i = atoms.Count - 1; i >= 0; i--)
                {
                    if (atoms[i].Contains(e.Location))
                    {
                        Atom target = atoms[i];
                        foreach (var neighbor in new List<Atom>(target.ConnectedAtoms))
                        {
                            neighbor.ConnectedAtoms.Remove(target);
                        }
                        target.ConnectedAtoms.Clear();
                        this.Invalidate();
                        break;
                    }
                }
                return;
            }

            for (int i = atoms.Count - 1; i >= 0; i--)
            {
                if (atoms[i].Contains(e.Location))
                {
                    selectedAtom = atoms[i];
                    dragOffset = new PointF(e.X - selectedAtom.X, e.Y - selectedAtom.Y);
                    
                    draggedGroup.Clear();

                    HashSet<Atom> visited = new HashSet<Atom>();
                    Queue<Atom> queue = new Queue<Atom>();
                    queue.Enqueue(selectedAtom);
                    visited.Add(selectedAtom);

                    while (queue.Count > 0)
                    {
                        var current = queue.Dequeue();
                        draggedGroup.Add(current);

                        if (ModifierKeys.HasFlag(Keys.Control))
                        {
                            foreach (var neighbor in current.ConnectedAtoms)
                            {
                                if (!visited.Contains(neighbor))
                                {
                                    visited.Add(neighbor);
                                    queue.Enqueue(neighbor);
                                }
                            }
                        }
                    }

                    foreach (var a in draggedGroup)
                    {
                        atoms.Remove(a);
                        atoms.Add(a);
                    }
                    break;
                }
            }
        }

        private void OnMouseMove(object? sender, MouseEventArgs e)
        {
            if (selectedAtom != null)
            {
                float newX = e.X - dragOffset.X;
                float newY = e.Y - dragOffset.Y;

                float dx = newX - selectedAtom.X;
                float dy = newY - selectedAtom.Y;

                foreach (var atom in draggedGroup)
                {
                    atom.X += dx;
                    atom.Y += dy;
                }

                this.Invalidate();
            }
        }

        private void OnMouseUp(object? sender, MouseEventArgs e)
        {
            if (selectedAtom != null)
            {
                trashRect = new Rectangle(this.ClientSize.Width - 110, 20, 80, 45);

                if (trashRect.Contains((int)e.X, (int)e.Y))
                {
                    bool isGroup = draggedGroup.Count > 1 || ModifierKeys.HasFlag(Keys.Control);
                    string message = isGroup 
                        ? "This molecule will be deleted and all its bonds will be broken." 
                        : "This atom will be deleted and all its bonds will be broken.";

                    var result = MessageBox.Show(message, "Confirm Deletion", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
                    
                    if (result == DialogResult.OK)
                    {
                        foreach (var target in draggedGroup)
                        {
                            foreach (var neighbor in new List<Atom>(target.ConnectedAtoms))
                            {
                                neighbor.ConnectedAtoms.Remove(target);
                            }
                            target.ConnectedAtoms.Clear();
                            atoms.Remove(target);
                        }
                    }
                }
                else
                {
                    CheckAndCreateBonds(selectedAtom);
                }

                selectedAtom = null;
                draggedGroup.Clear();
                this.Invalidate();
            }
        }

        private void CheckAndCreateBonds(Atom atom)
        {
            foreach (var other in atoms)
            {
                if (other == atom) continue;

                float threshold = atom.Radius + other.Radius + 18f;
                float dist = atom.DistanceTo(other);

                if (dist <= threshold)
                {
                    bool alreadyConnected = atom.ConnectedAtoms.Contains(other);
                    
                    // Metal-metal bonding is not allowed
                    if (atom.IsMetal && other.IsMetal) continue;

                    if (!alreadyConnected && 
                        atom.CurrentBonds < atom.MaxBonds && 
                        other.CurrentBonds < other.MaxBonds)
                    {
                        atom.ConnectedAtoms.Add(other);
                        other.ConnectedAtoms.Add(atom);
                    }
                }
            }
        }

        private List<MoleculeInfo> DetectMolecules()
        {
            List<MoleculeInfo> detected = new List<MoleculeInfo>();
            HashSet<Atom> visited = new HashSet<Atom>();

            foreach (var atom in atoms)
            {
                if (visited.Contains(atom)) continue;

                List<Atom> component = new List<Atom>();
                Queue<Atom> queue = new Queue<Atom>();
                queue.Enqueue(atom);
                visited.Add(atom);

                while (queue.Count > 0)
                {
                    var current = queue.Dequeue();
                    component.Add(current);

                    foreach (var neighbor in current.ConnectedAtoms)
                    {
                        if (!visited.Contains(neighbor))
                        {
                            visited.Add(neighbor);
                            queue.Enqueue(neighbor);
                        }
                    }
                }

                if (component.Count > 1)
                {
                    Dictionary<ElementType, int> counts = new Dictionary<ElementType, int>();
                    float sumX = 0, sumY = 0;

                    foreach (var a in component)
                    {
                        sumX += a.X;
                        sumY += a.Y;
                        if (!counts.ContainsKey(a.Type)) counts[a.Type] = 0;
                        counts[a.Type]++;
                    }

                    PointF center = new PointF(sumX / component.Count, sumY / component.Count);

                    List<string> parts = new List<string>();
                    foreach (var kvp in counts)
                    {
                        parts.Add($"{kvp.Key}:{kvp.Value}");
                    }
                    parts.Sort();
                    string signature = string.Join(",", parts);

                    string molName = "Unknown Structure";

                    if (moleculeDatabase.ContainsKey(signature))
                    {
                        molName = moleculeDatabase[signature];
                    }
                    else if (isOmvtActive)
                    {
                        if (onlineCache.ContainsKey(signature))
                        {
                            molName = onlineCache[signature];
                        }
                        else
                        {
                            molName = "Searching PubChem...";
                            if (pendingRequests.Add(signature))
                                _ = FetchFromPubChemAsync(signature, new Dictionary<ElementType, int>(counts));
                        }
                    }

                    detected.Add(new MoleculeInfo { Name = molName, Center = center });
                }
            }

            return detected;
        }

        private static string BuildHillFormula(Dictionary<ElementType, int> counts)
        {
            var sb = new System.Text.StringBuilder();
            void Add(string sym, int n)
            {
                sb.Append(sym);
                if (n > 1) sb.Append(n);
            }

            bool hasCarbon = counts.ContainsKey(ElementType.C);
            if (hasCarbon)
            {
                Add("C", counts[ElementType.C]);
                if (counts.ContainsKey(ElementType.H)) Add("H", counts[ElementType.H]);
            }

            var others = counts
                .Where(k => hasCarbon ? (k.Key != ElementType.C && k.Key != ElementType.H) : true)
                .OrderBy(k => k.Key.ToString(), StringComparer.Ordinal);

            foreach (var kvp in others) Add(kvp.Key.ToString(), kvp.Value);
            return sb.ToString();
        }

        private async Task FetchFromPubChemAsync(string signature, Dictionary<ElementType, int> counts)
        {
            string formula = BuildHillFormula(counts);
            try
            {
                string url = $"https://pubchem.ncbi.nlm.nih.gov/rest/pug/compound/fastformula/{formula}/property/Title/JSON?MaxRecords=50";
                using var response = await httpClient.GetAsync(url);

                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync();
                    using var doc = JsonDocument.Parse(json);
                    var props = doc.RootElement.GetProperty("PropertyTable").GetProperty("Properties");

                    // Several compounds share one formula (isomers, ions, odd entries).
                    // Skip unnamed entries ("CID 123...") and prefer the lowest CID,
                    // which is usually the best-known compound.
                    string? bestTitle = null;
                    long bestCid = long.MaxValue;
                    foreach (var p in props.EnumerateArray())
                    {
                        if (!p.TryGetProperty("Title", out var titleEl)) continue;
                        string? title = titleEl.GetString();
                        if (string.IsNullOrWhiteSpace(title)) continue;
                        if (title.StartsWith("CID", StringComparison.OrdinalIgnoreCase)) continue;

                        long cid = p.TryGetProperty("CID", out var cidEl) && cidEl.TryGetInt64(out long c) ? c : long.MaxValue;
                        if (cid < bestCid)
                        {
                            bestCid = cid;
                            bestTitle = title;
                        }
                    }

                    if (bestTitle != null)
                    {
                        onlineCache[signature] = $"{formula} ({bestTitle}) [OMVT]";
                        this.Invalidate();
                        return;
                    }
                    onlineCache[signature] = $"{formula} (Not found online)";
                }
                else if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    onlineCache[signature] = $"{formula} (Not found online)";
                }
                else
                {
                    // Temporary error (503 / 429): don't cache permanently, retry shortly
                    await Task.Delay(3000);
                    pendingRequests.Remove(signature);
                }
            }
            catch
            {
                // Network error / timeout: temporary, allow retry
                await Task.Delay(3000);
                pendingRequests.Remove(signature);
            }
            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            trashRect = new Rectangle(this.ClientSize.Width - 110, 20, 80, 45);
            using (Brush trashBg = new SolidBrush(Color.FromArgb(120, 180, 40, 40)))
            {
                g.FillRectangle(trashBg, trashRect);
            }
            using (Pen trashBorder = new Pen(Color.Red, 2f))
            {
                g.DrawRectangle(trashBorder, trashRect);
            }
            using (Font trashFont = new Font("Segoe UI", 10, FontStyle.Bold))
            {
                g.DrawString("Delete", trashFont, Brushes.White, trashRect.X + 28, trashRect.Y + 12);
            }

            HashSet<string> drawnBonds = new HashSet<string>();
            using (Pen bondPen = new Pen(Color.LightGray, 4))
            {
                foreach (var atom in atoms)
                {
                    foreach (var connected in atom.ConnectedAtoms)
                    {
                        string bondKey = atom.GetHashCode() < connected.GetHashCode() 
                            ? $"{atom.GetHashCode()}-{connected.GetHashCode()}" 
                            : $"{connected.GetHashCode()}-{atom.GetHashCode()}";

                        if (!drawnBonds.Contains(bondKey))
                        {
                            drawnBonds.Add(bondKey);
                            g.DrawLine(bondPen, atom.X, atom.Y, connected.X, connected.Y);
                        }
                    }
                }
            }

            var molecules = DetectMolecules();
            foreach (var mol in molecules)
            {
                using (Font molFont = new Font("Segoe UI", 11, FontStyle.Bold))
                {
                    SizeF size = g.MeasureString(mol.Name, molFont);
                    RectangleF rect = new RectangleF(mol.Center.X - size.Width / 2 - 8, mol.Center.Y - 50, size.Width + 16, size.Height + 6);
                    using (Brush bgBrush = new SolidBrush(Color.FromArgb(200, 20, 20, 25)))
                    {
                        g.FillRectangle(bgBrush, rect);
                    }
                    using (Pen borderPen = new Pen(Color.Gold, 1.5f))
                    {
                        g.DrawRectangle(borderPen, rect.X, rect.Y, rect.Width, rect.Height);
                    }
                    g.DrawString(mol.Name, molFont, Brushes.Gold, mol.Center.X - size.Width / 2, mol.Center.Y - 47);
                }
            }

            foreach (var atom in atoms)
            {
                float d = atom.Radius * 2;
                float left = atom.X - atom.Radius;
                float top = atom.Y - atom.Radius;

                using (Brush brush = new SolidBrush(atom.Color))
                {
                    g.FillEllipse(brush, left, top, d, d);
                }

                using (Pen pen = new Pen(Color.Black, 2))
                {
                    g.DrawEllipse(pen, left, top, d, d);
                }

                using (Font font = new Font("Segoe UI", 11, FontStyle.Bold))
                {
                    Brush textBrush = Brushes.White;
                    SizeF textSize = g.MeasureString(atom.Symbol, font);
                    g.DrawString(atom.Symbol, font, textBrush, 
                        atom.X - textSize.Width / 2, 
                        atom.Y - textSize.Height / 2);
                }
            }
        }
    }
}