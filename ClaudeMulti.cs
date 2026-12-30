// Claude Multi : plusieurs Claude sur un PC, chacun avec son compte, son raccourci et sa couleur.
//   (sans option)        fenetre de gestion
//   --open ID            ouvre un compte et colore ses fenetres
//   --watch ID           colore, et rouvre le compte si une mise a jour de Claude l'a ferme
//   --watch-all          lance --watch pour chaque compte (apres une installation)
//   --url LIEN           demande a quel compte envoyer un lien claude://
//   --create NOM RRGGBB  cree un compte
//   --deplacer           range les profils existants la ou Linux fonctionne
//   --install            raccourci du Bureau et reprise de l'ancien "Claude Perso"
//   --version            code de sortie = numero de version
//   --apres-maj [comptes] fin d'une mise a jour, avec rangement des comptes si demande
// Projet personnel, sans lien avec Anthropic.
using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.Drawing.Drawing2D;
using System.Drawing.Imaging; using System.IO; using System.Linq; using System.Management; using System.Reflection;
using System.Runtime.InteropServices; using System.Runtime.InteropServices.ComTypes; using System.Text; using System.Text.RegularExpressions;
using System.Threading; using System.Windows.Forms; using Microsoft.Win32; using System.Net; using System.Security.Cryptography;

public class Compte {
  public string Id, Nom, Hex, Profil, Code;
  public string Titre { get { return "Claude " + Nom; } }
  public string AppId { get { return Id == "perso" ? "Perso.Claude.Bleu" : "ClaudeMulti.Compte." + Id; } }
  public Color Couleur { get { return ColorTranslator.FromHtml("#" + Hex); } }
  public string Ico { get { return Path.Combine(Base.Dossier, "icones", Id + "-" + Hex + ".ico"); } }
  public string Lnk { get { return Path.Combine(Base.Bureau, Titre + ".lnk"); } }
}

public static class Base {
  public static string Home = Environment.GetEnvironmentVariable("CLAUDE_MULTI_HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
  public static string Bureau = Environment.GetEnvironmentVariable("CLAUDE_MULTI_BUREAU") ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
  public static string Dossier = Environment.GetEnvironmentVariable("CLAUDE_MULTI_DOSSIER") ?? Path.Combine(Home, "Claude Multi");
  public static string Exe = Path.Combine(Dossier, "Claude Multi.exe");
  public static string Fichier = Path.Combine(Dossier, "comptes.txt");
  static string Dernier = Path.Combine(Dossier, "dernier.txt");
  static string Local = Environment.GetEnvironmentVariable("CLAUDE_MULTI_LOCAL") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  static string Profils = Path.Combine(Local, "Claude-Multi-");

  public static List<Compte> Lire() {
    var r = new List<Compte>();
    if (File.Exists(Fichier)) foreach (var l in File.ReadAllLines(Fichier)) {
      var c = l.Split('\t');
      if (c.Length == 5 && Regex.IsMatch(c[2], "^[0-9A-F]{6}$")) r.Add(new Compte { Id = c[0], Nom = c[1], Hex = c[2], Profil = c[3], Code = c[4] });
    }
    return r;
  }
  static void Ecrire(List<Compte> l) {
    Directory.CreateDirectory(Dossier);
    var tmp = Fichier + ".tmp";
    File.WriteAllLines(tmp, l.Select(c => string.Join("\t", c.Id, c.Nom, c.Hex, c.Profil, c.Code)).ToArray());
    if (File.Exists(Fichier)) File.Replace(tmp, Fichier, null); else File.Move(tmp, Fichier);
  }
  public static Compte Trouver(string id) { return Lire().FirstOrDefault(c => c.Id == id); }
  public static string DernierOuvert { get { try { return File.ReadAllText(Dernier); } catch (IOException) { return ""; } } set { try { File.WriteAllText(Dernier, value); } catch (IOException) { } } }

  public static string Erreur(string nom, string idActuel) {
    if (nom.Trim().Length == 0) return "Donne un nom au compte.";
    if (nom.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "Le nom contient un caractère interdit.";
    if (nom.Trim().Equals("Multi", StringComparison.OrdinalIgnoreCase)) return "Ce nom est réservé.";
    if (Lire().Any(c => c.Id != idActuel && c.Nom.Equals(nom.Trim(), StringComparison.OrdinalIgnoreCase))) return "Un compte porte déjà ce nom.";
    return null;
  }
  public static Compte Creer(string nom, string hex) {
    var l = Lire();
    var b = Regex.Replace(nom.ToLowerInvariant().Normalize(NormalizationForm.FormD), "[^a-z0-9]", ""); if (b == "" || b == "perso") b += "compte";
    var id = b; var racine = Path.Combine(Home, ".claude_multi");
    // Le service Linux de Claude ne retrouve un profil que directement sous AppData\Local (un sous-dossier est refuse). Le nom du dossier sert aussi de nom d'appareil : il doit etre unique.
    var profils = Profils;
    // Un dossier existant garde la connexion d'un compte retire : ne jamais le reutiliser par surprise.
    for (int n = 2; l.Any(c => c.Id == id) || Directory.Exists(Path.Combine(racine, id)) || Directory.Exists(profils + id); n++) id = b + n;
    var x = new Compte { Id = id, Nom = nom.Trim(), Hex = hex.ToUpperInvariant(), Profil = profils + id, Code = Path.Combine(racine, id, "code") };
    Directory.CreateDirectory(x.Profil); Directory.CreateDirectory(x.Code);
    Icones.Creer(x); l.Add(x); Ecrire(l); Win.Raccourci(x); return x;
  }
  public static void Modifier(string id, string nom, string hex) {
    var l = Lire(); var c = l.First(x => x.Id == id);
    if (File.Exists(c.Lnk)) File.Delete(c.Lnk);
    c.Nom = nom.Trim(); c.Hex = hex.ToUpperInvariant(); Icones.Creer(c); Ecrire(l); Win.Raccourci(c);
  }
  public static void Retirer(string id) {
    var l = Lire(); var c = l.First(x => x.Id == id); l.Remove(c); Ecrire(l);
    if (File.Exists(c.Lnk)) File.Delete(c.Lnk);
  }
  static bool EstLien(string d) { return Directory.Exists(d) && (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0; }
  static void Lien(string lien, string cible) {
    using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + lien + "\" \"" + cible + "\"") { UseShellExecute = false, CreateNoWindow = true })) p.WaitForExit();
    if (!EstLien(lien)) throw new IOException("le renvoi depuis l'ancien dossier n'a pas pu etre cree");
  }
  // Claude Code classe ses sessions par chemin reel : celles rangees dans le profil gardent leur historique grace a un renvoi.
  static void Historique(string code, string de, string vers) {
    var dir = Path.Combine(code, "projects"); if (!Directory.Exists(dir)) return;
    string a = Regex.Replace(de, "[^a-zA-Z0-9]", "-"), b = Regex.Replace(vers, "[^a-zA-Z0-9]", "-");
    foreach (var d in Directory.GetDirectories(dir)) {
      var n = Path.GetFileName(d); if (EstLien(d) || !(n + "-").StartsWith(a + "-", StringComparison.OrdinalIgnoreCase)) continue;
      var x = b + n.Substring(a.Length); if (x.Length <= 200 && !Directory.Exists(Path.Combine(dir, x))) Lien(Path.Combine(dir, x), d);
    }
  }
  // Copie un profil ferme avant de le deplacer. Seul ce que Claude retelecharge ou recalcule est laisse de cote.
  static void Sauvegarder(Compte c, string de) {
    var vers = Path.Combine(Dossier, "sauvegardes", c.Id + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
    Directory.CreateDirectory(vers);
    var a = "\"" + de + "\" \"" + vers + "\" /E /XJ /R:2 /W:1 /NFL /NDL /NJH /NJS /NP /XD Cache \"Code Cache\" GPUCache GrShaderCache ShaderCache DawnGraphiteCache DawnWebGPUCache claude-code claude-code-vm /XF rootfs.vhdx rootfs.vhdx.zst";
    using (var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "robocopy.exe"), a) { UseShellExecute = false, CreateNoWindow = true })) {
      p.WaitForExit(); if (p.ExitCode >= 8) throw new IOException("la sauvegarde a echoue, rien n'a ete deplace");
    }
  }
  // Range les profils existants la ou le service Linux les trouve. Simple renommage : rien n'est copie ni recree.
  // L'ancien chemin devient un renvoi, car des sessions le gardent en memoire. Peut etre relance sans risque.
  public static int Deplacer() {
    var bilan = new List<string>(); int rate = 0;
    foreach (var c in Lire()) {
      string de = c.Profil.TrimEnd('\\'), vers = Profils + c.Id;
      var racine = Local.TrimEnd('\\') + "\\"; if (de.StartsWith(racine, StringComparison.OrdinalIgnoreCase) && de.IndexOf('\\', racine.Length) < 0) { bilan.Add(c.Titre + " : deja bien range."); continue; }
      bool ouvert = false, bouge = false;
      try {
        bool lien = EstLien(de);
        if (Directory.Exists(vers) && Directory.Exists(de) && !lien) throw new IOException("le dossier " + vers + " existe deja");
        if (!Directory.Exists(vers) && (lien || !Directory.Exists(de))) throw new IOException("profil introuvable : " + de);
        ouvert = Win.Fermer(c);
        if (!Directory.Exists(vers)) {
          Sauvegarder(c, de);
          for (int n = 0; ; n++) { try { Directory.Move(de, vers); bouge = true; break; } catch (IOException) { if (n >= 16) throw; } catch (UnauthorizedAccessException) { if (n >= 16) throw; } Thread.Sleep(500); }
        }
        if (!lien) Lien(de, vers);
        var l = Lire(); l.First(x => x.Id == c.Id).Profil = vers; Ecrire(l);
        bilan.Add(c.Titre + " : range, compte conserve.");
        try { Historique(c.Code, de, vers); } catch (Exception x) { bilan.Add("  Historique de sessions Code a verifier : " + x.Message.Trim()); }
      } catch (Exception x) {
        rate++; bilan.Add(c.Titre + " : PAS DEPLACE, laisse comme avant (" + x.Message.Trim() + ")");
        if (bouge) try { if (EstLien(de)) Directory.Delete(de); if (!Directory.Exists(de)) Directory.Move(vers, de); } catch (Exception y) { bilan.Add("  Retour en arriere incomplet, relance ce fichier : " + y.Message.Trim()); }
      }
      if (ouvert) Process.Start(Exe, "--open " + c.Id);
    }
    File.WriteAllLines(Path.Combine(Dossier, "bilan.txt"), bilan.ToArray(), Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage));
    return rate == 0 ? 0 : 1;
  }
  public static void Installer() {
    Directory.CreateDirectory(Dossier);
    var ancien = Path.Combine(Home, ".claude_perso_app");
    if (!File.Exists(Fichier)) {
      var l = new List<Compte>();
      if (Directory.Exists(ancien)) l.Add(new Compte { Id = "perso", Nom = "Perso", Hex = "2F6FDB", Profil = ancien, Code = Path.Combine(Home, ".claude_perso") });
      Ecrire(l);
    }
    foreach (var c in Lire()) { Icones.Creer(c); Win.Raccourci(c); }
    Win.Raccourci(Path.Combine(Bureau, "Claude Multi.lnk"), "", Exe, "ClaudeMulti.App", "Gérer mes comptes Claude");
    // Une icone epinglee peut encore viser l'ancien "Claude Perso.exe".
    var vieux = Path.Combine(Home, "Claude Perso", "Claude Perso.exe");
    if (File.Exists(vieux)) {
      Nettoyer(Path.GetDirectoryName(vieux));
      File.Move(vieux, Path.Combine(Path.GetDirectoryName(vieux), Guid.NewGuid().ToString("N") + ".ancien")); File.Copy(Exe, vieux);
    }
  }
  // Un programme ouvert peut etre renomme mais pas efface : on efface au passage suivant.
  public static void Nettoyer(string d) { foreach (var f in Directory.GetFiles(d, "*.ancien")) try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}

// Mises a jour : un seul fichier maj.txt, dont la premiere ligne est la signature RSA-SHA256 de tout le reste.
// Il contient l'empreinte du programme : rien n'est execute avant ces deux verifications.
public class Info { public int Version; public string Sha256, Notes; public int Taille; public bool Comptes; }
public static class Maj {
  public const int Version = 6;
  const int Max = 20 * 1024 * 1024;
  static string Ressource(string n) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(n)) { if (s == null) return ""; using (var r = new StreamReader(s)) return r.ReadToEnd().Trim(); } }
  static string Depot { get { return Ressource("depot.txt"); } }
  static string Racine { get { return Environment.GetEnvironmentVariable("CLAUDE_MULTI_MAJ") ?? "https://raw.githubusercontent.com/" + Depot + "/main/maj/"; } }
  public static bool Configuree { get { return Regex.IsMatch(Depot, "^[A-Za-z0-9-]+/[A-Za-z0-9._-]+$") && Ressource("cle-publique.xml") != ""; } }

  static byte[] Telecharger(string nom, int max) {
    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
    var q = WebRequest.Create(Racine + nom); q.Timeout = 15000;
    using (var r = q.GetResponse()) using (var s = r.GetResponseStream()) using (var m = new MemoryStream()) {
      var t = new byte[65536]; int n; while ((n = s.Read(t, 0, t.Length)) > 0) { m.Write(t, 0, n); if (m.Length > max) throw new InvalidDataException("Fichier de mise à jour trop gros."); }
      return m.ToArray();
    }
  }
  public static Info Verifier(byte[] f, string cle) {
    int p = Array.IndexOf(f, (byte)'\n'); if (p <= 0) throw new CryptographicException("Mise à jour refusée : signature absente.");
    var corps = new byte[f.Length - p - 1]; Array.Copy(f, p + 1, corps, 0, corps.Length); byte[] sig;
    try { sig = Convert.FromBase64String(Encoding.ASCII.GetString(f, 0, p).Trim()); } catch (FormatException) { throw new CryptographicException("Mise à jour refusée : signature illisible."); }
    using (var rsa = new RSACryptoServiceProvider()) { rsa.PersistKeyInCsp = false; rsa.FromXmlString(cle); if (!rsa.VerifyData(corps, "SHA256", sig)) throw new CryptographicException("Mise à jour refusée : la signature n'est pas la bonne."); }
    var d = new Dictionary<string, string>();
    foreach (var l in Encoding.UTF8.GetString(corps).Split('\n')) { int e = l.IndexOf('='); if (e > 0) d[l.Substring(0, e)] = l.Substring(e + 1).Trim(); }
    if (d["format"] != "ClaudeMulti-maj-1" || !Regex.IsMatch(d["sha256"], "^[0-9a-f]{64}$")) throw new InvalidDataException("Format de mise à jour inconnu.");
    return new Info { Version = int.Parse(d["version"]), Sha256 = d["sha256"], Taille = int.Parse(d["taille"]), Comptes = d["comptes"] != "non", Notes = d["notes"] };
  }
  // null : deja a jour. Une version plus ancienne, meme bien signee, est ignoree.
  public static Info Chercher() { var i = Verifier(Telecharger("maj.txt", 65536), Ressource("cle-publique.xml")); return i.Version > Version ? i : null; }

  static int Lancer(string exe, string args, int ms) { using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false })) { if (!p.WaitForExit(ms)) { p.Kill(); return -1; } return p.ExitCode; } }
  public static void Installer(Info i) {
    if (i.Version <= Version) throw new InvalidOperationException("Cette version est déjà installée.");
    var b = Telecharger("ClaudeMulti-" + i.Version + ".bin", Max); string h;
    using (var s = SHA256.Create()) h = BitConverter.ToString(s.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
    if (b.Length != i.Taille || h != i.Sha256) throw new CryptographicException("Mise à jour refusée : le programme reçu n'est pas celui qui a été signé.");
    Base.Nettoyer(Base.Dossier);
    string neuf = Path.Combine(Base.Dossier, "nouveau.exe"), vieux = Path.Combine(Base.Dossier, Guid.NewGuid().ToString("N") + ".ancien");
    File.WriteAllBytes(neuf, b);
    if (Lancer(neuf, "--version", 15000) != i.Version) { File.Delete(neuf); throw new InvalidDataException("La nouvelle version ne démarre pas. L'ancienne est conservée."); }
    File.Move(Base.Exe, vieux);
    try { File.Move(neuf, Base.Exe); if (Lancer(Base.Exe, "--install --muet", 60000) != 0) throw new InvalidDataException("L'installation a échoué. L'ancienne version est conservée."); }
    catch (Exception) { if (File.Exists(Base.Exe)) File.Move(Base.Exe, Path.Combine(Base.Dossier, Guid.NewGuid().ToString("N") + ".ancien")); File.Move(vieux, Base.Exe); throw; }
  }
}

public static class Icones {
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackagesByPackageFamily(string f, ref uint n, IntPtr[] noms, ref uint t, IntPtr tampon);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackagePathByFullName(string n, ref uint t, StringBuilder p);
  // Le dessin vient de l'app Claude installee sur ce PC : il n'est pas distribue avec ce programme.
  static string DansClaude() {
    uint n = 0, t = 0; const string f = "Claude_pzs8sxrjxfjjc"; GetPackagesByPackageFamily(f, ref n, null, ref t, IntPtr.Zero); if (n == 0) return null;
    var noms = new IntPtr[n]; var m = Marshal.AllocHGlobal((int)t * 2);
    try {
      if (GetPackagesByPackageFamily(f, ref n, noms, ref t, m) != 0) return null;
      uint l = 1024; var p = new StringBuilder(1024); if (GetPackagePathByFullName(Marshal.PtrToStringUni(noms[0]), ref l, p) != 0) return null;
      var x = Path.Combine(p.ToString(), "assets", "Square44x44Logo.targetsize-256_altform-unplated.png"); return File.Exists(x) ? x : null;
    } finally { Marshal.FreeHGlobal(m); }
  }
  static Bitmap Modele() {
    var garde = Path.Combine(Base.Dossier, "modele.png");
    try {
      if (!File.Exists(garde)) { var x = DansClaude(); if (x != null) { Directory.CreateDirectory(Base.Dossier); File.Copy(x, garde); } }
      if (File.Exists(garde)) using (var b = new Bitmap(garde)) return new Bitmap(b);
    } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { }
    // Secours : un carre avec un rond.
    var r = new Bitmap(256, 256, PixelFormat.Format32bppArgb);
    using (var g = Graphics.FromImage(r)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.FillRectangle(new SolidBrush(Color.FromArgb(217, 119, 87)), 8, 8, 240, 240); g.FillEllipse(Brushes.White, 78, 78, 100, 100); }
    return r;
  }
  public static Bitmap Image(Color c, int t) {
    using (var b = Modele()) {
      bool clair = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 185; Color g = clair ? Color.FromArgb(45, 40, 38) : Color.FromArgb(255, 252, 250);
      for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++) {
        var p = b.GetPixel(x, y); if (p.A == 0) continue;
        int max = Math.Max(p.R, Math.Max(p.G, p.B)), min = Math.Min(p.R, Math.Min(p.G, p.B));
        double k = max == 0 ? 1 : Math.Max(0, Math.Min(1, ((max - min) / (double)max - 0.06) / 0.44)); // 1 = fond, 0 = motif
        b.SetPixel(x, y, Color.FromArgb(p.A, (int)(g.R + (c.R - g.R) * k), (int)(g.G + (c.G - g.G) * k), (int)(g.B + (c.B - g.B) * k)));
      }
      var r = new Bitmap(t, t, PixelFormat.Format32bppArgb);
      using (var q = Graphics.FromImage(r)) { q.InterpolationMode = InterpolationMode.HighQualityBicubic; q.PixelOffsetMode = PixelOffsetMode.HighQuality; q.DrawImage(b, new Rectangle(0, 0, t, t)); }
      return r;
    }
  }
  public static void Creer(Compte c) {
    if (File.Exists(c.Ico)) return;
    Directory.CreateDirectory(Path.GetDirectoryName(c.Ico));
    int[] ts = { 16, 20, 24, 32, 40, 48, 64, 256 }; var blocs = new List<byte[]>();
    foreach (int t in ts) using (var b = Image(c.Couleur, t)) using (var m = new MemoryStream()) {
      if (t == 256) b.Save(m, ImageFormat.Png);
      else {
        var w = new BinaryWriter(m); w.Write(40); w.Write(t); w.Write(t * 2); w.Write((short)1); w.Write((short)32); for (int i = 0; i < 6; i++) w.Write(0);
        for (int y = t - 1; y >= 0; y--) for (int x = 0; x < t; x++) w.Write(b.GetPixel(x, y).ToArgb());
        w.Write(new byte[((t + 31) / 32) * 4 * t]); w.Flush();
      }
      blocs.Add(m.ToArray());
    }
    using (var w = new BinaryWriter(File.Create(c.Ico))) {
      w.Write((short)0); w.Write((short)1); w.Write((short)ts.Length); int pos = 6 + 16 * ts.Length;
      for (int i = 0; i < ts.Length; i++) { w.Write((byte)ts[i]); w.Write((byte)ts[i]); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(blocs[i].Length); w.Write(pos); pos += blocs[i].Length; }
      foreach (var x in blocs) w.Write(x);
    }
  }
}

public static class Win {
  [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PKEY { public Guid f; public uint id; public PKEY(uint i) { f = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"); id = i; } }
  [StructLayout(LayoutKind.Sequential)] struct PV { public ushort vt, a, b, c; public IntPtr p, q; }
  [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IStore { void GetCount(out uint n); void GetAt(uint i, out PKEY k); void GetValue(ref PKEY k, out PV v); void SetValue(ref PKEY k, ref PV v); void Commit(); }
  [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface ILink { void GetPath(IntPtr a, int b, IntPtr c, uint d); void GetIDList(out IntPtr p); void SetIDList(IntPtr p); void GetDescription(IntPtr s, int n);
    void SetDescription([MarshalAs(UnmanagedType.LPWStr)]string s); void GetWorkingDirectory(IntPtr s, int n); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string s);
    void GetArguments(IntPtr s, int n); void SetArguments([MarshalAs(UnmanagedType.LPWStr)]string s); void GetHotkey(out short h); void SetHotkey(short h); void GetShowCmd(out int c); void SetShowCmd(int c);
    void GetIconLocation(IntPtr s, int n, out int i); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)]string s, int i); void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)]string s, uint r); void Resolve(IntPtr h, uint f); void SetPath([MarshalAs(UnmanagedType.LPWStr)]string s); }
  delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadImage(IntPtr i, string n, uint t, int x, int y, uint f);
  [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
  [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid g, [MarshalAs(UnmanagedType.Interface)] out IStore s);
  [DllImport("shell32.dll")] static extern void SHChangeNotify(int e, uint f, IntPtr a, IntPtr b);
  [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SetCurrentProcessExplicitAppUserModelID(string id);
  [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryString(uint f, uint s, string a, string x, StringBuilder o, ref uint n);
  [DllImport("ole32.dll")] static extern int PropVariantClear(ref PV v);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();

  static void Set(IStore s, uint id, string val) { var k = new PKEY(id); var v = new PV(); v.vt = 31; v.p = Marshal.StringToCoTaskMemUni(val); try { s.SetValue(ref k, ref v); } finally { PropVariantClear(ref v); } }
  static string Get(IStore s, uint id) { var k = new PKEY(id); PV v; s.GetValue(ref k, out v); string r = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : null; PropVariantClear(ref v); return r; }

  public static void Raccourci(Compte c) { Raccourci(c.Lnk, "--open " + c.Id, c.Ico, c.AppId, c.Titre); }
  public static void Raccourci(string lnk, string args, string ico, string appId, string desc) {
    var o = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("00021401-0000-0000-C000-000000000046")));
    var k = (ILink)o; k.SetPath(Base.Exe); k.SetArguments(args); k.SetWorkingDirectory(Base.Home); k.SetIconLocation(ico, 0); k.SetDescription(desc);
    var s = (IStore)o; Set(s, 5, appId); s.Commit(); ((IPersistFile)o).Save(lnk, true);
    SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
  }

  // c == null : le Claude principal
  public static void Lancer(Compte c, string url) {
    Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", c == null ? null : c.Code);
    var a = c == null ? "" : "--user-data-dir=\"" + c.Profil + "\""; if (url != null) a += " -- \"" + url + "\"";
    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\claude-desktop.exe"), a.Trim()) { UseShellExecute = true });
  }

  static uint Processus(Compte c) {
    using (var q = new ManagementObjectSearcher("SELECT ProcessId,CommandLine FROM Win32_Process WHERE Name='claude.exe'"))
      foreach (ManagementObject o in q.Get()) {
        var l = o["CommandLine"] as string; if (l == null || l.Contains("--type=")) continue;
        var m = Regex.Match(l, "--user-data-dir=(?:\"([^\"]+)\"|(.+?))(?=\"?\\s+-|\"?\\s*$)");
        if (m.Success && (m.Groups[1].Value + m.Groups[2].Value).Trim('"', ' ', '\\').Equals(c.Profil, StringComparison.OrdinalIgnoreCase)) return (uint)o["ProcessId"];
      }
    return 0;
  }
  // Meme demande de fermeture que Windows pendant une mise a jour. Renvoie vrai si le compte etait ouvert.
  public static bool Fermer(Compte c) {
    uint pid = Processus(c); if (pid == 0) return false;
    try {
      using (var pr = Process.GetProcessById((int)pid)) {
        EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid) { IntPtr r; SendMessageTimeout(h, 0x11, IntPtr.Zero, (IntPtr)1, 2, 2000, out r); SendMessageTimeout(h, 0x16, (IntPtr)1, (IntPtr)1, 2, 2000, out r); } return true; }, IntPtr.Zero);
        if (!pr.WaitForExit(10000)) { pr.Kill(); pr.WaitForExit(5000); }
      }
    } catch (ArgumentException) { }
    Thread.Sleep(1000);
    // Programmes ranges dans le profil (Claude Code) : encore ouverts, ils bloqueraient le renommage.
    using (var q = new ManagementObjectSearcher("SELECT ProcessId,ExecutablePath FROM Win32_Process")) foreach (ManagementObject o in q.Get()) {
      var e = o["ExecutablePath"] as string; if (e == null || !e.StartsWith(c.Profil.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) continue;
      try { using (var p = Process.GetProcessById((int)(uint)o["ProcessId"])) { p.Kill(); p.WaitForExit(3000); } } catch (Exception) { }
    }
    return true;
  }
  static void Icone(IntPtr h, int type, IntPtr icon) { IntPtr r; SendMessageTimeout(h, 0x7F, (IntPtr)type, IntPtr.Zero, 2, 500, out r); if (r != icon) SendMessageTimeout(h, 0x80, (IntPtr)type, icon, 2, 500, out r); }
  static void Colorer(Compte c, uint pid, IntPtr grand, IntPtr petit) {
    EnumWindows((h, l) => {
      uint p; GetWindowThreadProcessId(h, out p); if (p != pid || !IsWindowVisible(h)) return true;
      try {
        var g = new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"); IStore s;
        if (SHGetPropertyStoreForWindow(h, ref g, out s) == 0) {
          if (Get(s, 5) != c.AppId || Get(s, 3) != c.Ico + ",0" || Get(s, 4) != c.Titre) { Set(s, 2, "\"" + Base.Exe + "\" --open " + c.Id); Set(s, 3, c.Ico + ",0"); Set(s, 4, c.Titre); Set(s, 5, c.AppId); s.Commit(); }
          Marshal.ReleaseComObject(s);
        }
        Icone(h, 1, grand); Icone(h, 0, petit);
      } catch (COMException) { }
      return true;
    }, IntPtr.Zero);
  }
  // Une mise a jour de Claude ferme tous les comptes, mais seul celui qui l'a lancee se rouvre.
  // Claude note la raison de sa fermeture dans son journal : une fermeture voulue n'y laisse pas ces lignes.
  static bool FermeParMaj(Compte c, DateTime debut, DateTime fin) {
    try {
      using (var f = new FileStream(Path.Combine(c.Profil, "logs", "main.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
        f.Seek(-Math.Min(f.Length, 262144), SeekOrigin.End);
        var min = fin.AddMinutes(-2); if (debut > min) min = debut;
        foreach (Match m in Regex.Matches(new StreamReader(f).ReadToEnd(), @"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d) [^\n]*(?:Windows session ending \(close-app\)|beforeQuitForUpdate)", RegexOptions.Multiline)) {
          DateTime q; if (DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out q) && q >= min) return true;
        }
      }
    } catch (IOException) { } catch (UnauthorizedAccessException) { }
    return false;
  }
  public static void Surveiller(string id) {
    // "v2" : prend le relais meme si un ancien lanceur sans relance tourne encore.
    bool seul; using (var m = new Mutex(true, "ClaudeMulti.v2." + id, out seul)) {
      if (!seul) return;
      int essais = 3; DateTime debut = DateTime.MinValue, fin = DateTime.MinValue;
      Compte c = null; DateTime vu = DateTime.MinValue; IntPtr grand = IntPtr.Zero, petit = IntPtr.Zero; var absent = Stopwatch.StartNew();
      while (absent.Elapsed.TotalSeconds < 90) {
        var d = File.GetLastWriteTimeUtc(Base.Fichier);
        if (d != vu) { try { c = Base.Trouver(id); } catch (IOException) { Thread.Sleep(200); continue; } vu = d; if (c == null) return; Icones.Creer(c); grand = LoadImage(IntPtr.Zero, c.Ico, 1, 48, 48, 0x10); petit = LoadImage(IntPtr.Zero, c.Ico, 1, 20, 20, 0x10); }
        uint pid = Processus(c); if (pid == 0) {
          // 15 s : laisse Windows finir l'installation. Puis deux autres essais, a 40 et 65 s.
          if (essais < 3 && absent.Elapsed.TotalSeconds >= 15 + 25 * essais) {
            if (!FermeParMaj(c, debut, fin)) essais = 3;
            else { essais++; try { Lancer(c, null); } catch (System.ComponentModel.Win32Exception) { } }
          }
          Thread.Sleep(1000); continue;
        }
        essais = 3;
        try {
          using (var pr = Process.GetProcessById((int)pid)) {
            debut = pr.StartTime; bool ferme;
            do { Colorer(c, pid, grand, petit); } while (!(ferme = pr.WaitForExit(1000)) && File.GetLastWriteTimeUtc(Base.Fichier) == vu);
            if (ferme) { essais = 0; fin = DateTime.Now; }
          }
        } catch (ArgumentException) { }
        absent.Restart();
      }
    }
  }

  const string ProgId = "ClaudeMulti.Url";
  public static bool LiensActifs() { uint n = 300; var b = new StringBuilder(300); return AssocQueryString(0x1000, 20, "claude", null, b, ref n) == 0 && b.ToString() == ProgId; }
  public static void EnregistrerLiens() {
    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgId)) {
      k.SetValue("", "URL:Claude"); k.SetValue("URL Protocol", "");
      using (var i = k.CreateSubKey("DefaultIcon")) i.SetValue("", "\"" + Base.Exe + "\",0");
      using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + Base.Exe + "\" --url \"%1\"");
    }
    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\ClaudeMulti\Capabilities")) {
      k.SetValue("ApplicationName", "Claude Multi"); k.SetValue("ApplicationDescription", "Choisit quel Claude ouvre un lien de connexion");
      using (var u = k.CreateSubKey("UrlAssociations")) u.SetValue("claude", ProgId);
    }
    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications")) k.SetValue("Claude Multi", @"Software\ClaudeMulti\Capabilities");
    SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=Claude%20Multi") { UseShellExecute = true });
  }
}

public class Fenetre : Form {
  protected float S;
  protected Fenetre(string titre) {
    using (var g = Graphics.FromHwnd(IntPtr.Zero)) S = g.DpiX / 96f;
    Text = titre; Font = new Font("Segoe UI", 10f); BackColor = Color.White; StartPosition = FormStartPosition.CenterScreen; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedDialog;
    try { Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch (Exception) { }
  }
  protected int E(int n) { return (int)(n * S); }
  protected Button Bouton(string t, int x, int y, int l, EventHandler h, Control parent) { var b = new Button { Text = t, Bounds = new Rectangle(E(x), E(y), E(l), E(34)), FlatStyle = FlatStyle.System }; b.Click += h; parent.Controls.Add(b); return b; }
  protected Label Texte(string t, int x, int y, int l, int h, Control parent) { var b = new Label { Text = t, Bounds = new Rectangle(E(x), E(y), E(l), E(h)), TextAlign = ContentAlignment.MiddleLeft }; parent.Controls.Add(b); return b; }
  protected void Image(Color c, int x, int y, int t, Control parent) { parent.Controls.Add(new PictureBox { Image = Icones.Image(c, E(t)), Bounds = new Rectangle(E(x), E(y), E(t), E(t)) }); }
  public static readonly Color Orange = Color.FromArgb(217, 119, 87);
}

public class Gestion : Fenetre {
  public Gestion() : base("Claude Multi") { Remplir(); Activated += (s, e) => { if (!Win.LiensActifs().Equals(actif)) Remplir(); }; Shown += (s, e) => Verifier(); }
  bool actif, occupe; Info maj; string etat = ""; bool alerte;
  void Fond(string message, Action travail, Action fini) {
    if (occupe) return; occupe = true; etat = message; alerte = false; Remplir();
    ThreadPool.QueueUserWorkItem(o => {
      Exception err = null; try { travail(); } catch (Exception x) { err = x; }
      try { BeginInvoke((Action)(() => {
        occupe = false;
        if (err == null) fini();
        else if (err is WebException) etat = "Mises à jour : impossible de vérifier pour l'instant (pas de connexion ?).";
        else { alerte = true; maj = null; etat = err.Message; }
        Remplir();
      })); } catch (InvalidOperationException) { } // fenetre fermee entre-temps
    });
  }
  void Verifier() {
    if (!Maj.Configuree) return; Info i = null;
    Fond("Recherche de mise à jour…", () => i = Maj.Chercher(), () => { maj = i; etat = i == null ? "✓  Claude Multi est à jour (version " + Maj.Version + ")." : "Mise à jour disponible : version " + i.Version + "."; });
  }
  void MettreAJour() {
    var i = maj; if (i == null) return;
    var t = "Installer la version " + i.Version + " de Claude Multi ?\n\n" + i.Notes + "\n\n" + (i.Comptes
      ? "ATTENTION : tes comptes Claude (sauf le principal) vont se fermer, puis se rouvrir. Attends qu'aucune tâche ne tourne. Une sauvegarde est faite avant tout déplacement."
      : "Tes comptes Claude restent ouverts et ne sont pas modifiés.");
    if (MessageBox.Show(this, t, Text, MessageBoxButtons.OKCancel, i.Comptes ? MessageBoxIcon.Warning : MessageBoxIcon.Question) != DialogResult.OK) return;
    Fond("Installation de la version " + i.Version + "…", () => Maj.Installer(i), () => { Process.Start(Base.Exe, "--apres-maj" + (i.Comptes ? " comptes" : "")); Close(); });
  }
  void Essayer(Action a) { try { a(); } catch (Exception x) { MessageBox.Show(this, x.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error); } }
  void Remplir() {
    SuspendLayout(); foreach (var c in Controls.Cast<Control>().ToArray()) c.Dispose(); Controls.Clear();
    var l = Base.Lire(); actif = Win.LiensActifs(); int y = 16;
    Texte("Mes comptes Claude", 20, y, 400, 30, this).Font = new Font("Segoe UI Semibold", 14f); y += 44;
    var liste = new Panel { Bounds = new Rectangle(0, E(y), E(560), E(Math.Min(6, l.Count + 1) * 56)), AutoScroll = l.Count + 1 > 6 }; Controls.Add(liste);
    Image(Orange, 20, 8, 40, liste); Texte("Claude principal", 72, 8, 190, 40, liste); Bouton("Ouvrir", 270, 11, 80, (s, e) => Essayer(() => Win.Lancer(null, null)), liste);
    int r = 56;
    foreach (var x in l) { var c = x;
      Image(c.Couleur, 20, r + 8, 40, liste); Texte(c.Titre, 72, r + 8, 190, 40, liste).AutoEllipsis = true;
      Bouton("Ouvrir", 270, r + 11, 80, (s, e) => Essayer(() => Process.Start(Base.Exe, "--open " + c.Id)), liste);
      Bouton("Modifier", 356, r + 11, 86, (s, e) => { using (var f = new Edition(c)) if (f.ShowDialog(this) == DialogResult.OK) Essayer(() => { Base.Modifier(c.Id, f.Nom, f.Hex); Remplir(); }); }, liste);
      Bouton("Retirer", 448, r + 11, 86, (s, e) => {
        if (MessageBox.Show(this, "Retirer « " + c.Titre + " » de la liste et du Bureau ?\n\nSes données restent sur le PC :\n" + c.Profil + "\n" + c.Code, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK) Essayer(() => { Base.Retirer(c.Id); Remplir(); });
      }, liste);
      r += 56;
    }
    y += Math.Min(6, l.Count + 1) * 56 + 10;
    Bouton("+  Ajouter un compte", 20, y, 200, (s, e) => { using (var f = new Edition(null)) if (f.ShowDialog(this) == DialogResult.OK) Essayer(() => { Base.Creer(f.Nom, f.Hex); Remplir(); }); }, this); y += 52;
    Controls.Add(new Label { BackColor = Color.Gainsboro, Bounds = new Rectangle(E(20), E(y), E(520), 1) }); y += 10;
    if (actif) { Texte("✓  Connexion : je te demande quel Claude doit recevoir le lien.", 20, y, 520, 30, this).ForeColor = Color.SeaGreen; y += 40; }
    else {
      Texte("Connexion Google : pour l'instant, le navigateur renvoie toujours vers le Claude principal. Clique ci-dessous, puis choisis Claude Multi pour les liens « CLAUDE » dans la page Windows qui s'ouvre.", 20, y, 520, 64, this); y += 70;
      Bouton("Corriger la connexion", 20, y, 200, (s, e) => Essayer(Win.EnregistrerLiens), this); y += 48;
    }
    if (Maj.Configuree) {
      Texte(etat, 20, y, 350, 40, this).ForeColor = alerte ? Color.Firebrick : maj != null ? Color.FromArgb(47, 111, 219) : Color.DimGray;
      Bouton(maj != null ? "Mettre à jour" : "Vérifier", 400, y + 3, 134, (s, e) => { if (maj != null) MettreAJour(); else Verifier(); }, this).Enabled = !occupe; y += 48;
    }
    ClientSize = new Size(E(560), E(y + 6)); ResumeLayout();
  }
}

public class Edition : Fenetre {
  static readonly string[] Palette = { "2F6FDB", "2E9E5B", "7B4FD6", "D6458B", "D13B3B", "E0A100", "119DA4", "3A3F47" };
  TextBox nom; PictureBox apercu; public string Hex; public string Nom { get { return nom.Text; } }
  public Edition(Compte c) : base(c == null ? "Ajouter un compte" : "Modifier " + c.Titre) {
    StartPosition = FormStartPosition.CenterParent; MinimizeBox = false;
    var pris = Base.Lire().Select(x => x.Hex).ToList(); Hex = c != null ? c.Hex : (Palette.FirstOrDefault(p => !pris.Contains(p)) ?? Palette[0]);
    apercu = new PictureBox { Bounds = new Rectangle(E(20), E(20), E(72), E(72)) }; Controls.Add(apercu);
    Texte("Nom (ex. Pro, Papa, Asso)", 112, 16, 300, 26, this);
    nom = new TextBox { Text = c == null ? "" : c.Nom, MaxLength = 30, Bounds = new Rectangle(E(112), E(46), E(300), E(28)) }; Controls.Add(nom);
    Texte("Couleur", 20, 104, 200, 26, this);
    for (int i = 0; i < Palette.Length; i++) { var h = Palette[i]; var b = new Button { BackColor = ColorTranslator.FromHtml("#" + h), FlatStyle = FlatStyle.Flat, Bounds = new Rectangle(E(20 + i * 38), E(134), E(32), E(32)), AccessibleName = "Couleur " + h }; b.FlatAppearance.BorderSize = 0; b.Click += (s, e) => Choisir(h); Controls.Add(b); }
    Bouton("Autre…", 328, 133, 84, (s, e) => { using (var d = new ColorDialog { FullOpen = true, Color = ColorTranslator.FromHtml("#" + Hex) }) if (d.ShowDialog(this) == DialogResult.OK) Choisir(d.Color.R.ToString("X2") + d.Color.G.ToString("X2") + d.Color.B.ToString("X2")); }, this);
    var ok = Bouton(c == null ? "Créer" : "Enregistrer", 212, 190, 100, (s, e) => { var m = Base.Erreur(Nom, c == null ? null : c.Id); if (m != null) MessageBox.Show(this, m, Text); else DialogResult = DialogResult.OK; }, this);
    CancelButton = Bouton("Annuler", 318, 190, 94, (s, e) => DialogResult = DialogResult.Cancel, this); AcceptButton = ok;
    ClientSize = new Size(E(432), E(240)); Choisir(Hex);
  }
  void Choisir(string h) { Hex = h; apercu.Image = Icones.Image(ColorTranslator.FromHtml("#" + h), E(72)); }
}

public class Choix : Fenetre {
  public Choix(string url) : base("Claude Multi") {
    TopMost = true; var l = Base.Lire(); var dernier = Base.DernierOuvert; int y = 16;
    Texte("Quel Claude doit recevoir ce lien ?", 20, y, 380, 30, this).Font = new Font("Segoe UI Semibold", 13f); y += 32;
    Texte("Choisis celui où tu étais en train de te connecter.", 20, y, 380, 26, this); y += 38;
    var p = new Panel { Bounds = new Rectangle(0, E(y), E(420), E(Math.Min(7, l.Count + 1) * 54)), AutoScroll = l.Count + 1 > 7 }; Controls.Add(p); int r = 0;
    foreach (var x in new Compte[] { null }.Concat(l)) { var c = x;
      Image(c == null ? Orange : c.Couleur, 20, r + 5, 40, p);
      var b = Bouton(c == null ? "Claude principal" : c.Titre, 72, r + 5, 320, (s, e) => { try { if (c == null) Win.Lancer(null, url); else Program.Ouvrir(c, url); } catch (Exception q) { MessageBox.Show(this, q.Message, Text); return; } Close(); }, p);
      b.Height = E(40); if (c != null && c.Id == dernier) ActiveControl = b; r += 54;
    }
    ClientSize = new Size(E(420), E(y + Math.Min(7, l.Count + 1) * 54 + 12)); Shown += (s, e) => Activate();
  }
}

public static class Program {
  public static void Ouvrir(Compte c, string url) { Win.Lancer(c, url); Process.Start(Base.Exe, "--watch " + c.Id); }
  // Le lien vient du navigateur : rien qui puisse sortir des guillemets et ajouter des options.
  public static bool LienValide(string u) { return u != null && Regex.IsMatch(u, "^claude://[^\\s\"\\\\]+$", RegexOptions.IgnoreCase); }
  [STAThread] public static int Main(string[] a) {
    Win.SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
    try {
      string o = a.Length > 0 ? a[0] : "", v = a.Length > 1 ? a[1] : null;
      // Copie posee a la place de l'ancien lanceur : garde les icones deja epinglees.
      if (o == "" && Path.GetFileName(Application.ExecutablePath) == "Claude Perso.exe") { o = "--open"; v = "perso"; }
      if (o == "--version") return Maj.Version;
      if (o == "--install") { try { Base.Installer(); return 0; } catch (Exception) { if (v == "--muet") return 3; throw; } }
      if (o == "--deplacer") return Base.Deplacer();
      if (o == "--create") { var m = Base.Erreur(v ?? "", null); if (m != null || a.Length < 3 || !Regex.IsMatch(a[2], "^[0-9A-Fa-f]{6}$")) return 2; Base.Creer(v, a[2]); return 0; }
      if (o == "--watch") { Win.Surveiller(v); return 0; }
      if (o == "--watch-all") { foreach (var c in Base.Lire()) Process.Start(Base.Exe, "--watch " + c.Id); return 0; }
      if (o == "--open") {
        var c = Base.Trouver(v); if (c == null) { MessageBox.Show("Ce compte n'est plus dans Claude Multi.", "Claude Multi"); return 1; }
        Base.DernierOuvert = c.Id; Win.Lancer(c, null); Win.Surveiller(c.Id); return 0;
      }
      Win.SetCurrentProcessExplicitAppUserModelID("ClaudeMulti.App");
      if (o == "--apres-maj") {
        if (v == "comptes") {
          int k = Base.Deplacer(); foreach (var c in Base.Lire()) Process.Start(Base.Exe, "--watch " + c.Id);
          MessageBox.Show(File.ReadAllText(Path.Combine(Base.Dossier, "bilan.txt"), Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage)), "Claude Multi", MessageBoxButtons.OK, k == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        Application.Run(new Gestion()); return 0;
      }
      if (o == "--url") { if (!LienValide(v)) { MessageBox.Show("Ce lien Claude n'est pas valide.", "Claude Multi"); return 1; } Application.Run(new Choix(v)); return 0; }
      Application.Run(new Gestion()); return 0;
    } catch (Exception x) { MessageBox.Show(x.Message, "Claude Multi", MessageBoxButtons.OK, MessageBoxIcon.Error); return 1; }
  }
}
