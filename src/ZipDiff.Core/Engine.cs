using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
namespace ZipDiff.Core;
public enum FileState { Nuovo, Modificato, Identico, Errore, SoloLocale }
public sealed class FileItem {
 public string Path {get;set;}=""; public string Entry {get;set;}=""; public string? Before {get;set;} public string? After {get;set;} public long Size {get;set;} public FileState State {get;set;} public bool Selected {get;set;} public string? Error {get;set;}
}
public sealed record Scan(string Zip,string Root,List<FileItem> Files);
public sealed class Manifest {
 public string Zip {get;set;}=""; public string Root {get;set;}=""; public DateTime Date {get;set;}=DateTime.Now; public string Status {get;set;}="Preparazione"; public List<FileItem> Files {get;set;}=[]; public List<string> Excluded {get;set;}=[]; public List<string> Applied {get;set;}=[]; public string? Error {get;set;}
}
public static class Engine {
 public static string Storage => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ZipDiffManager");
 public const long MaxEntry= 1024L*1024*1024, MaxTotal= 8L*1024*1024*1024;
 // Rifiuta nomi ambigui e attraversamenti di directory, anche su sistemi non Windows.
 public static string Relative(string name) {
  var p=name.Replace('\\','/'); var parts=p.Split('/');
  if(parts.Any(s=>s.Length==0 || s=="." || s==".." || s.EndsWith('.') || s.EndsWith(' ') || s.Any(c=>c<32 || "<>:\"|?*".Contains(c)) || IsReserved(s))) throw new IOException("Percorso ZIP non valido: "+name);
  return string.Join('/',parts);
 }
 static bool IsReserved(string s) {var n=s.Split('.')[0].ToUpperInvariant(); return n is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" || (n.Length==4 && (n.StartsWith("COM")||n.StartsWith("LPT")) && "123456789¹²³".Contains(n[3]));}
 public static void CheckLinks(string path) {
  for(string? p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p)) {try {if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0) throw new IOException("Collegamento non consentito: "+p);} catch(FileNotFoundException){} catch(DirectoryNotFoundException){} }
 }
 public static string Safe(string root,string relative) {var p=Path.GetFullPath(Path.Combine(root,Relative(relative))); var prefix=Path.GetFullPath(root);if(!Path.EndsInDirectorySeparator(prefix))prefix+=Path.DirectorySeparatorChar; if(!p.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) throw new IOException("Percorso esterno"); CheckLinks(p);return p;}
 public static string Hash(Stream s)=>Convert.ToHexString(SHA256.HashData(s));
 public static string? LocalHash(string p) {CheckLinks(p);if(Directory.Exists(p))throw new IOException("Collisione con cartella: "+p);try {using var s=File.OpenRead(p);return Hash(s);}catch(FileNotFoundException){return null;}catch(DirectoryNotFoundException){return null;}}
 static Dictionary<string,ZipArchiveEntry> Entries(ZipArchive z) {
  var map=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase); var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
  if(z.Entries.Count>100000)throw new IOException("Troppi elementi ZIP");
  foreach(var e in z.Entries){var directory=e.FullName.EndsWith('/')||e.FullName.EndsWith('\\'); var p=Relative(directory?e.FullName[..^1]:e.FullName); if(((e.ExternalAttributes>>16)&0xF000)==0xA000 || (e.ExternalAttributes&0x400)!=0)throw new IOException("Collegamento nello ZIP"); if(directory){dirs.Add(p);continue;} if(!map.TryAdd(p,e))throw new IOException("Duplicato ZIP: "+p); if(e.Length>MaxEntry || (total+=e.Length)>MaxTotal)throw new IOException("Limite dimensione ZIP superato"); }
  foreach(var p in map.Keys){if(dirs.Contains(p))throw new IOException("Collisione file/cartella: "+p);var q=p;while(q.Contains('/')){q=q[..q.LastIndexOf('/')];if(map.ContainsKey(q))throw new IOException("Collisione file/cartella: "+q);}} return map;
 }
 public static string? DetectRoot(string zip){using var z=ZipFile.OpenRead(zip);var keys=Entries(z).Keys.ToArray();if(keys.Length==0||!keys[0].Contains('/'))return null;var first=keys[0].Split('/')[0];return keys.All(k=>k.StartsWith(first+"/",StringComparison.Ordinal))?first:null;}
 public static Scan Analyze(string zip,string root,string? strip,CancellationToken ct,IProgress<int>? progress=null){
  root=Path.GetFullPath(root);if(!Directory.Exists(root))throw new IOException("Cartella inesistente");CheckLinks(root);using var z=ZipFile.OpenRead(zip);var entries=Entries(z);var list=new List<FileItem>();int i=0;
  foreach(var (key,e) in entries){ct.ThrowIfCancellationRequested();var p=key;if(!string.IsNullOrEmpty(strip)){if(!key.StartsWith(strip+"/",StringComparison.Ordinal))throw new IOException("Radice non corrispondente");p=key[(strip.Length+1)..];}var f=new FileItem{Path=p,Entry=e.FullName,Size=e.Length};try{var local=Safe(root,p);using var s=e.Open();f.After=HashBounded(s,e.Length,ct);f.Before=LocalHash(local);f.State=f.Before==null?FileState.Nuovo:f.Before==f.After?FileState.Identico:FileState.Modificato;f.Selected=f.State is FileState.Nuovo or FileState.Modificato;}catch(Exception ex) when(ex is not OperationCanceledException){f.State=FileState.Errore;f.Error=ex.Message;}list.Add(f);progress?.Report(++i*100/Math.Max(1,entries.Count));}return new(zip,root,list);
 }
 static string HashBounded(Stream s,long expected,CancellationToken ct,Stream? output=null){using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);byte[] b=new byte[65536];long n=0;int r;while((r=s.Read(b,0,b.Length))>0){ct.ThrowIfCancellationRequested();n+=r;if(n>expected||n>MaxEntry)throw new IOException("Dimensione decompressa non valida");h.AppendData(b,0,r);output?.Write(b,0,r);}if(n!=expected)throw new IOException("ZIP incompleto");return Convert.ToHexString(h.GetHashAndReset());}
 static void Save(string dir,Manifest m){var p=Path.Combine(dir,"manifest.json");File.WriteAllText(p+".tmp",JsonSerializer.Serialize(m,new JsonSerializerOptions{WriteIndented=true}));File.Move(p+".tmp",p,true);}
 public static Manifest ReadManifest(string dir)=>JsonSerializer.Deserialize<Manifest>(File.ReadAllText(Path.Combine(dir,"manifest.json")))??throw new IOException("Manifest non valido");
 public static string Apply(Scan scan,CancellationToken ct,IProgress<int>? progress=null){
  var selected=scan.Files.Where(f=>f.Selected && f.State is FileState.Nuovo or FileState.Modificato).ToList();if(selected.Count==0)throw new IOException("Nessun file selezionato");
  var dir=Path.Combine(Storage,"backups",DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N"));CheckLinks(dir);Directory.CreateDirectory(dir);
  var m=new Manifest{Zip=scan.Zip,Root=scan.Root,Files=selected,Excluded=scan.Files.Where(f=>!selected.Contains(f)).Select(f=>f.Path).ToList()};Save(dir,m);
  try {using var z=ZipFile.OpenRead(scan.Zip);Entries(z);long needed=selected.Sum(f=>f.Size);if(new DriveInfo(Path.GetPathRoot(scan.Root)!).AvailableFreeSpace<needed)throw new IOException("Spazio insufficiente");
   // Prepara e verifica tutti i backup e i contenuti prima di scrivere nella destinazione.
   foreach(var f in selected){ct.ThrowIfCancellationRequested();var dest=Safe(scan.Root,f.Path);if(dest.StartsWith(Path.GetFullPath(Storage)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Destinazione interna al programma non consentita");if(LocalHash(dest)!=f.Before)throw new IOException("File cambiato dopo analisi: "+f.Path);if(f.Before!=null){var b=Safe(Path.Combine(dir,"original"),f.Path);Directory.CreateDirectory(Path.GetDirectoryName(b)!);File.Copy(dest,b);if(LocalHash(b)!=f.Before)throw new IOException("Backup non integro");}var staged=Safe(Path.Combine(dir,"staged"),f.Path);Directory.CreateDirectory(Path.GetDirectoryName(staged)!);using var input=(z.GetEntry(f.Entry)??throw new IOException("ZIP cambiato")).Open();using var output=File.Create(staged);if(HashBounded(input,f.Size,ct,output)!=f.After)throw new IOException("ZIP cambiato: "+f.Path);}
   m.Status="Applicazione";Save(dir,m);int i=0;
   foreach(var f in selected){ct.ThrowIfCancellationRequested();var dest=Safe(scan.Root,f.Path);if(dest.StartsWith(Path.GetFullPath(Storage)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Destinazione interna al programma non consentita");if(LocalHash(dest)!=f.Before)throw new IOException("File cambiato: "+f.Path);m.Applied.Add(f.Path);Save(dir,m);Replace(Safe(Path.Combine(dir,"staged"),f.Path),dest,f.Before,f.After!);progress?.Report(++i*100/selected.Count);}
   m.Status="Completata";Save(dir,m);return dir;
  }catch(Exception ex){m.Error=ex.Message;try{Undo(dir,m,false);m.Status="Annullata";}catch(Exception rollback){m.Status="Rollback incompleto";m.Error+=" | "+rollback.Message;}Save(dir,m);throw new IOException(m.Error+" — "+m.Status+" — "+dir,ex);}
 }
 static void Replace(string source,string dest,string? expected,string hash){CheckLinks(dest);Directory.CreateDirectory(Path.GetDirectoryName(dest)!);var temp=Path.Combine(Path.GetDirectoryName(dest)!,".zipdiff-"+Guid.NewGuid().ToString("N")+".tmp");try{File.Copy(source,temp);if(LocalHash(temp)!=hash||LocalHash(dest)!=expected)throw new IOException("Verifica copia fallita: "+dest);CheckLinks(dest);File.Move(temp,dest,expected!=null);if(LocalHash(dest)!=hash)throw new IOException("Verifica destinazione fallita: "+dest);}finally{if(File.Exists(temp))File.Delete(temp);}}
 static void Undo(string dir,Manifest m,bool strict){
  var files=m.Files.Where(f=>m.Applied.Contains(f.Path)).Reverse().ToList();
  foreach(var f in files){var p=Safe(m.Root,f.Path);var h=LocalHash(p);if(h!=f.After && (strict||h!=f.Before))throw new IOException("Conflitto ripristino: "+f.Path);if(f.Before!=null && LocalHash(Safe(Path.Combine(dir,"original"),f.Path))!=f.Before)throw new IOException("Backup non integro: "+f.Path);}
  foreach(var f in files){var p=Safe(m.Root,f.Path);var h=LocalHash(p);if(h==f.Before)continue;if(h!=f.After)throw new IOException("Conflitto ripristino: "+f.Path);if(f.Before==null)File.Delete(p);else Replace(Safe(Path.Combine(dir,"original"),f.Path),p,f.After,f.Before);m.Applied.Remove(f.Path);Save(dir,m);}
 }
 public static void Restore(string dir){var m=ReadManifest(dir);if(m.Status is not ("Completata" or "Rollback incompleto" or "Applicazione" or "Ripristino incompleto"))throw new IOException("Patch non ripristinabile");try{Undo(dir,m,m.Status=="Completata");m.Status="Ripristinata";m.Error=null;}catch(Exception ex){m.Status="Ripristino incompleto";m.Error=ex.Message;throw;}finally{Save(dir,m);}}
}
