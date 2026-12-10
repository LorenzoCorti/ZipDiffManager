using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using ZipDiff.Core;
namespace ZipDiff.App;
public partial class MainWindow : Window {
 Scan? scan; CancellationTokenSource? operation; int previewId; bool dark; string? activeStrip; bool ready; List<DiffRow> rows=[];
 public MainWindow(){InitializeComponent();try{var p=Path.Combine(Engine.Storage,"recent.txt");if(File.Exists(p)){var a=File.ReadAllLines(p);if(a.Length>1){ZipPath.Text=a[0];RootPath.Text=a[1];}}}catch{} ready=true; }
 void BrowseZip(object s,RoutedEventArgs e){var d=new Microsoft.Win32.OpenFileDialog{Filter="Archivi ZIP|*.zip"};if(d.ShowDialog()==true)ZipPath.Text=d.FileName;}
 void BrowseRoot(object s,RoutedEventArgs e){var d=new Microsoft.Win32.OpenFolderDialog();if(d.ShowDialog()==true)RootPath.Text=d.FolderName;}
 void OnDrop(object s,DragEventArgs e){if(operation!=null)return;if(e.Data.GetData(DataFormats.FileDrop) is string[] a)foreach(var p in a){if(Directory.Exists(p))RootPath.Text=p;else if(Path.GetExtension(p).Equals(".zip",StringComparison.OrdinalIgnoreCase))ZipPath.Text=p;}}
 void OnClosing(object? s,System.ComponentModel.CancelEventArgs e){if(operation!=null){e.Cancel=true;MessageBox.Show("Annullare o attendere la fine dell'operazione.");}}
 void Busy(bool value){AnalyzeButton.IsEnabled=!value;CancelButton.IsEnabled=value;Files.IsEnabled=!value;ZipPath.IsEnabled=!value;RootPath.IsEnabled=!value;Strip.IsEnabled=!value;BrowseZipButton.IsEnabled=!value;BrowseRootButton.IsEnabled=!value;HistoryButton.IsEnabled=!value;Summary();}
 void ResetScan(){scan=null;previewId++;rows=[];Files.ItemsSource=null;DiffGrid.ItemsSource=null;Details.Text="Seleziona un file per visualizzare le differenze";Summary();}
 void PathsChanged(object s,RoutedEventArgs e){if(!ready||operation!=null)return;ResetScan();Status.Text="Percorsi modificati: eseguire l'analisi.";Progress.Value=0;}
 // Riutilizza la stessa mappatura dopo l'applicazione, senza chiedere una nuova conferma.
 async Task Reload(string zip,string root,string? strip,CancellationToken ct,HashSet<string>? remaining=null){
  ResetScan();Progress.Value=0;var progress=new Progress<int>(v=>Progress.Value=v);
  var result=await Task.Run(()=>Engine.Analyze(zip,root,strip,ct,progress));
  if(remaining!=null)foreach(var f in result.Files)f.Selected=f.Selected&&remaining.Contains(f.Path);
  scan=result;activeStrip=strip;Files.ItemsSource=scan.Files;UpdateFilter();Summary();Progress.Value=100;
 }
 async void AnalyzeClick(object s,RoutedEventArgs e){if(operation!=null)return;ResetScan();operation=new();Busy(true);Status.Text="Analisi in corso…";try{var zip=Path.GetFullPath(ZipPath.Text);var root=Path.GetFullPath(RootPath.Text);var common=await Task.Run(()=>Engine.DetectRoot(zip));string? strip=null;if(common!=null&&(Strip.IsChecked==true||MessageBox.Show($"Radice comune: {common}. Rimuoverla dai percorsi?", "Mappatura",MessageBoxButton.YesNo)==MessageBoxResult.Yes))strip=common;await Reload(zip,root,strip,operation.Token);Status.Text="Analisi completata";try{Directory.CreateDirectory(Engine.Storage);File.WriteAllLines(Path.Combine(Engine.Storage,"recent.txt"),[zip,root]);}catch{} }catch(Exception ex){Status.Text=ex.Message;}finally{operation.Dispose();operation=null;Busy(false);}}
 void Summary(){var files=scan?.Files;ModifiedCount.Text=files==null?"—":files.Count(f=>f.State==FileState.Modificato).ToString();NewCount.Text=files==null?"—":files.Count(f=>f.State==FileState.Nuovo).ToString();SameCount.Text=files==null?"—":files.Count(f=>f.State==FileState.Identico).ToString();ErrorCount.Text=files==null?"—":files.Count(f=>f.State==FileState.Errore).ToString();int selected=files?.Count(f=>f.Selected&&(f.State is FileState.Nuovo or FileState.Modificato))??0;Counts.Text=$"{selected} file selezionati · Backup automatico";ApplyButton.IsEnabled=operation==null&&selected>0;}
 void UpdateFilter(){if(scan==null||Filter==null||StateFilter==null)return;var state=(StateFilter.SelectedItem as ComboBoxItem)?.Content?.ToString();CollectionViewSource.GetDefaultView(scan.Files).Filter=o=>o is FileItem f && f.Path.Contains(Filter.Text,StringComparison.OrdinalIgnoreCase)&&(state=="Tutti"||state==f.State.ToString());}
 void FilterChanged(object s,RoutedEventArgs e)=>UpdateFilter();
 void SelectionEdited(object s,DataGridCellEditEndingEventArgs e)=>Dispatcher.BeginInvoke(new Action(()=>{if(e.Row.Item is FileItem f && f.State is not (FileState.Nuovo or FileState.Modificato)){f.Selected=false;Files.Items.Refresh();}Summary();}));
 void SelectAllClick(object s,RoutedEventArgs e){if(operation!=null||scan==null)return;foreach(var f in scan.Files)f.Selected=f.State is FileState.Nuovo or FileState.Modificato;Files.Items.Refresh();Summary();}
 void ClearClick(object s,RoutedEventArgs e){if(operation!=null||scan==null)return;foreach(var f in scan.Files)f.Selected=false;Files.Items.Refresh();Summary();}
 async void FileClick(object s,SelectionChangedEventArgs e){if(DiffGrid==null||Files==null)return;int id=++previewId;rows=[];DiffGrid.ItemsSource=null;if(scan==null||Files.SelectedItem is not FileItem f)return;var current=scan;Details.Text=$"{f.Path} · {f.Size:N0} byte ZIP\nPC: {f.Before??"—"}\nZIP: {f.After??"—"} {f.Error}";if(f.State==FileState.Errore)return;try{var ignore=Ignore.IsChecked==true;var result=await Task.Run(()=>{var (a,b)=Diff.Read(current,f);return a==null||b==null?null:Diff.Compare(a,b,ignore);});if(id!=previewId)return;if(result==null){Details.Text+="\nAnteprima binaria o troppo grande.";return;}rows=result;ShowRows();}catch(Exception ex){if(id==previewId)Details.Text+="\n"+ex.Message;}}
 void ShowRows()=>DiffGrid.ItemsSource=ChangesOnly.IsChecked==true?rows.Where(r=>r.Kind!="Uguale").ToList():rows;
 void RefreshDiff(object s,RoutedEventArgs e)=>FileClick(s,new SelectionChangedEventArgs(SelectorEvent(),Array.Empty<object>(),Array.Empty<object>()));
 static RoutedEvent SelectorEvent()=>System.Windows.Controls.Primitives.Selector.SelectionChangedEvent;
 void Navigate(int step){var n=DiffGrid.Items.Count;for(int i=DiffGrid.SelectedIndex+step;i>=0&&i<n;i+=step){if(DiffGrid.Items[i] is DiffRow r&&r.Kind!="Uguale"){DiffGrid.SelectedIndex=i;DiffGrid.ScrollIntoView(r);break;}}}
 void PrevClick(object s,RoutedEventArgs e)=>Navigate(-1);void NextClick(object s,RoutedEventArgs e)=>Navigate(1);
 async void ApplyClick(object s,RoutedEventArgs e){
  if(operation!=null||scan==null)return;
  Files.CommitEdit(DataGridEditingUnit.Cell,true);Files.CommitEdit(DataGridEditingUnit.Row,true);
  var current=scan;var selected=current.Files.Where(f=>f.Selected&&(f.State is FileState.Nuovo or FileState.Modificato)).ToList();if(selected.Count==0)return;
  if(MessageBox.Show($"Applicare {selected.Count} file ({selected.Count(f=>f.State==FileState.Nuovo)} nuovi) a:\n{current.Root}\nBackup automatico incluso.","Conferma patch",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
  var strip=activeStrip;operation=new();Busy(true);Status.Text="Applicazione patch in corso…";Progress.Value=0;string? backup=null;
  try{var progress=new Progress<int>(v=>Progress.Value=v);backup=await Task.Run(()=>Engine.Apply(current,operation.Token,progress));
   Status.Text="Patch applicata. Verifica del confronto in corso…";
   // Non riseleziona automaticamente i file esclusi dall'utente.
   await Reload(current.Zip,current.Root,strip,operation.Token,new HashSet<string>(StringComparer.OrdinalIgnoreCase));
   Status.Text="Patch applicata · confronto aggiornato. Backup: "+backup;
  }catch(Exception ex){ResetScan();Status.Text=backup==null?ex.Message:"Patch applicata; nuova analisi non completata: "+ex.Message+". Backup: "+backup;MessageBox.Show(Status.Text);}
  finally{operation.Dispose();operation=null;Busy(false);}
 }
 void CancelClick(object s,RoutedEventArgs e)=>operation?.Cancel();
 async void HistoryClick(object s,RoutedEventArgs e){if(operation!=null)return;try{var root=Path.Combine(Engine.Storage,"backups");var dirs=Directory.Exists(root)?Directory.GetDirectories(root).Where(d=>File.Exists(Path.Combine(d,"manifest.json"))).OrderByDescending(d=>d).ToArray():[];var list=new ListBox{Margin=new Thickness(10)};foreach(var d in dirs){var m=Engine.ReadManifest(d);list.Items.Add(new ListBoxItem{Content=$"{m.Date:g} | {m.Status} | {Path.GetFileName(m.Zip)} | {m.Root}",Tag=d});}var btn=new Button{Content="Ripristina patch selezionata",Margin=new Thickness(10)};var panel=new DockPanel();DockPanel.SetDock(btn,Dock.Bottom);panel.Children.Add(btn);panel.Children.Add(list);var w=new Window{Title="Storico patch",Width=900,Height=450,Owner=this,Content=panel};btn.Click+=(_,_)=>{if(list.SelectedItem!=null)w.DialogResult=true;};if(w.ShowDialog()!=true||list.SelectedItem is not ListBoxItem item)return;if(MessageBox.Show("Ripristinare la patch? In caso di conflitto il ripristino si arresta.","Conferma",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;operation=new();Busy(true);try{await Task.Run(()=>Engine.Restore((string)item.Tag));Status.Text="Patch ripristinata";}finally{operation.Dispose();operation=null;ResetScan();Busy(false);}}catch(Exception ex){MessageBox.Show(ex.Message);}}
 void ThemeClick(object s,RoutedEventArgs e){
  dark=!dark;
  var colors=dark?new[]{"#151C27","#202A38","#E6EDF6","#AAB9CD","#39485D","#334D70","#245EB5","#214936","#572F38","#584925","#F3F4F6"}:new[]{"#F1F4F8","#FFFFFF","#182638","#536579","#D6DEE8","#E4ECF6","#245EB5","#DDF4E5","#FBE2E2","#FFF1CC","#182638"};
  var keys=new[]{"Canvas","Panel","Ink","Muted","Line","Hover","Accent","Added","Removed","Changed","DiffInk"};
  for(int i=0;i<keys.Length;i++)Resources[keys[i]]=new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
  ThemeButton.Content=dark?"Tema chiaro":"Tema scuro";
 }
}
