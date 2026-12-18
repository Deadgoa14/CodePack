using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CodePack
{
    public sealed class Desktop
    {
        public Window Window { get; private set; }
        public Scan Project { get; private set; }
        TextBox path, filters, search, preview;
        TextBlock status, summary, ruleStatus, empty;
        Button save, details, open;
        TreeView tree;
        string lastPath, lastRules, output;
        List<string> issues = new List<string>();
        CancellationTokenSource job;
        bool closing;
        int previewId;
        DispatcherTimer delay;
        readonly string registryKey;
        ProjectSettings settings;
        readonly DispatcherTimer autosave=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(350) };
        T Find<T>(string name) where T:FrameworkElement { return (T)Window.FindName(name); }
        Button Button(string name) { return Find<Button>(name); }

        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling",false);
                AppContext.SetSwitch("Switch.System.IO.BlockLongPaths",false);
                var app=new Application();
                var ui=new Desktop(args.Length>0 ? args[0] : Environment.CurrentDirectory);
                app.Run(ui.Window);
            }
            catch(Exception ex) { MessageBox.Show(ex.ToString(),"代码合并 · 启动出错",MessageBoxButton.OK,MessageBoxImage.Error); }
        }

        public Desktop(string folder, string registryKey=ProjectSettings.DefaultKey)
        {
            this.registryKey=registryKey;
            autosave.Tick+=(s,e)=>{ FlushSettings(); Update(); };
            using(var s=typeof(Desktop).Assembly.GetManifestResourceStream("Window.xaml"))
                Window=(Window)XamlReader.Load(s);
            Window.MinHeight=Math.Min(Window.MinHeight,SystemParameters.WorkArea.Height);
            Window.MinWidth=Math.Min(Window.MinWidth,SystemParameters.WorkArea.Width);
            Window.Height=Math.Min(Window.Height,SystemParameters.WorkArea.Height);
            Window.Width=Math.Min(Window.Width,SystemParameters.WorkArea.Width);
            path=Find<TextBox>("FolderPath");
            filters=Find<TextBox>("Filters");
            search=Find<TextBox>("Search");
            preview=Find<TextBox>("Preview");
            tree=Find<TreeView>("Tree");
            status=Find<TextBlock>("Status");
            summary=Find<TextBlock>("Summary");
            ruleStatus=Find<TextBlock>("RuleStatus");
            empty=Find<TextBlock>("Empty");
            save=Button("Save"); details=Button("Details"); open=Button("Open");
            filters.Text=Rules.Defaults;
            path.Text=folder;
            path.TextChanged+=(s,e)=>Update();
            filters.TextChanged+=(s,e)=>Update();
            Window.Loaded+=async (s,e)=>await Rescan();
            Window.Closing+=(s,e)=>{
                FlushSettings();
                if(job==null) return;
                closing=true;
                e.Cancel=true;
                job.Cancel();
            };
            Window.PreviewKeyDown+=async(s,e)=>{
                if(e.Key==Key.F5 && job==null) { e.Handled=true; await Rescan(); }
                if(e.Key==Key.Escape && job!=null) job.Cancel();
            };
            path.KeyDown+=async(s,e)=>{ if(e.Key==Key.Enter) { e.Handled=true; await Rescan(); } };
            Window.PreviewDragOver+=(s,e)=>{
                e.Effects=job==null && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled=true;
            };
            Window.PreviewDrop+=async(s,e)=>{
                e.Handled=true;
                string[] files=e.Data.GetData(DataFormats.FileDrop) as string[];
                if (job!=null || files==null || files.Length==0) return;
                path.Text=Directory.Exists(files[0]) ? files[0] : Path.GetDirectoryName(files[0]);
                await Rescan();
            };
            Button("Browse").Click+=async(s,e)=>{
                try
                {
                    var selected=FolderPicker.Choose(new WindowInteropHelper(Window).Handle,path.Text);
                    if(selected!=null){ path.Text=selected; await Rescan(); }
                }
                catch(Exception ex){ Error(ex.Message); }
            };
            Button("Apply").Click+=async(s,e)=>await Rescan();
            Button("Refresh").Click+=async(s,e)=>await Rescan();
            Button("DefaultRules").Click+=(s,e)=>filters.Text=Rules.Defaults;
            Button("Reset").Click+=(s,e)=>{ if(Project!=null) Project.Root.Select(null); };
            Button("ClearAll").Click+=(s,e)=>{ if(Project!=null) Project.Root.Select(false); };
            Button("ClearSearch").Click+=(s,e)=>search.Clear();
            delay=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(220) };
            delay.Tick+=(s,e)=>{ delay.Stop(); ShowTree(); };
            search.TextChanged+=(s,e)=>{
                Find<TextBlock>("Watermark").Visibility=search.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed;
                Button("ClearSearch").Visibility=search.Text.Length==0 ? Visibility.Collapsed : Visibility.Visible;
                delay.Stop(); delay.Start();
            };
            tree.SelectedItemChanged+=(s,e)=>{
                var item=e.NewValue as Entry;
                if(item!=null && !item.Folder) ShowPreview(item);
            };
            save.Click+=async(s,e)=>{
                if(job!=null){ job.Cancel(); return; }
                if(Project==null || Project.Root.Count==0) return;
                var dialog=new SaveFileDialog
                {
                    Title="保存合并后的代码", Filter="文本文档 (*.txt)|*.txt", DefaultExt=".txt",
                    InitialDirectory=lastPath, FileName=Project.Root.Name.Replace(":","").Replace("\\","")+"-代码合并.txt",
                    AddExtension=true, OverwritePrompt=true
                };
                if(dialog.ShowDialog(Window)==true) await SaveAs(dialog.FileName);
            };
            open.Click+=(s,e)=>{
                try { Process.Start("explorer.exe","/select,\""+output+"\""); } catch(Exception ex){ Error(ex.Message); }
            };
            details.Click+=(s,e)=>{
                var box=new TextBox { Text=String.Join(Environment.NewLine,issues), IsReadOnly=true, TextWrapping=TextWrapping.Wrap,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Auto, Padding=new Thickness(14), FontSize=14 };
                new Window { Title="未处理的文件和目录", Content=box, Owner=Window, Width=650,Height=400,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner }.ShowDialog();
            };
        }

        void Error(string message) { MessageBox.Show(Window,message,"代码合并",MessageBoxButton.OK,MessageBoxImage.Warning); }
        void FlushSettings()
        {
            autosave.Stop();
            if(settings!=null) settings.Flush();
        }
        void SetJob(CancellationTokenSource next)
        {
            if(job!=null) job.Dispose();
            job=next;
            Find<Grid>("Work").IsEnabled=job==null;
            Find<DockPanel>("Location").IsEnabled=job==null;
            save.Content=job==null ? "合并为 TXT" : "取消";
            Update();
            if(closing && job==null) Window.Dispatcher.BeginInvoke(new Action(Window.Close));
        }
        void Update()
        {
            bool changed=Project==null || path.Text!=lastPath || filters.Text!=lastRules;
            save.IsEnabled=job!=null || (!changed && Project!=null && Project.Root.Count>0);
            if(job!=null)
            {
                details.Visibility=open.Visibility=Visibility.Collapsed;
                return;
            }
            Button("Apply").IsEnabled=changed;
            ruleStatus.Text=changed ? "按项目保存，应用后重新扫描" :
                settings.Warning ?? ("排除 "+Project.Excluded+" 项  ·  "+(settings.Dirty ? "保存中…" : "自动记住勾选"));
            summary.Text=Project==null ? "尚未扫描" : "已选 "+Project.Root.Count+" 个文件    ·    "+Entry.Format(Project.Root.Bytes);
            details.Visibility=issues.Count>0 ? Visibility.Visible : Visibility.Collapsed;
            open.Visibility=output!=null ? Visibility.Visible : Visibility.Collapsed;
            if(Project!=null && output==null)
            {
                status.ToolTip=null;
                status.Text=changed ? "目录或规则已修改，请应用后再合并" :
                   "UTF-8   ·   默认勾选代码与配置文件，请在上传前检查密钥"+(issues.Count==0 ? "" : "   ·   "+issues.Count+" 项无法访问");
            }
        }

        public async Task Rescan()
        {
            if(job!=null) return;
            FlushSettings();
            var source=new CancellationTokenSource();
            SetJob(source);
            string rules=filters.Text;
            summary.Text="正在扫描项目文件…";
            status.Text="可按 Esc 取消扫描";
            try
            {
                string input=path.Text.Trim().Trim('"');
                string folder=Path.GetFullPath(input.Length>0 ? input : Environment.CurrentDirectory);
                if(!Directory.Exists(folder)) throw new DirectoryNotFoundException("找不到文件夹或没有访问权限。\n"+folder);
                string id=ProjectSettings.Identify(folder);
                var next=settings!=null && id==settings.Id ? settings : new ProjectSettings(registryKey,id);
                if(next!=settings) rules=next.Filters;
                var report=new Progress<int>(count=>{ if(job==source) summary.Text="正在扫描…  "+count+" 项"; });
                var result=await Task.Run(()=>{
                    var scan=new Scan(folder,rules,source.Token,report);
                    next.Restore(scan.Root);
                    return scan;
                });
                source.Token.ThrowIfCancellationRequested();
                Project=result;
                settings=next;
                settings.SetRules(rules);
                FlushSettings();
                lastPath=path.Text=folder;
                lastRules=filters.Text=rules;
                issues=new List<string>(result.Issues);
                output=null;
                Project.Root.SelectionChanged+=(item,selected)=>{
                    settings.Record(item,selected);
                    autosave.Stop(); autosave.Start();
                    output=null; issues=Project.Issues; Update();
                };
                search.Clear(); delay.Stop(); ShowTree();
                ShowPreview(Project.Root.Files(true).FirstOrDefault());
            }
            catch(OperationCanceledException){ status.Text="已取消扫描"; }
            catch(Exception ex){ status.Text="扫描失败，请检查目录和排除规则"; Error(ex.Message); }
            finally { SetJob(null); }
        }

        void ShowTree()
        {
            if(Project==null) return;
            var query=search.Text.Trim().Replace('\\','/');
            tree.Tag=query.Length>0 ? "Search" : "";
            tree.ItemsSource=query.Length==0 ? Project.Root.Children :
                Project.Root.Files(false).Where(f=>f.Relative.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            empty.Text=tree.Items.Count>0 ? "" : query.Length==0 ? "文件夹为空，可拖入项目文件夹" : "没有匹配的文件";
        }

        async void ShowPreview(Entry item)
        {
            int request=++previewId;
            string value="选择一个文件，查看相对路径和内容。";
            if(item!=null)
            {
                try { value=item.Enabled ? await Task.Run(()=>Export.Preview(item)) : item.Hint; }
                catch(Exception ex) { value="无法预览："+ex.Message; }
            }
            if(request==previewId) { preview.Text=value; preview.ScrollToHome(); }
        }

        public async Task SaveAs(string target)
        {
            if(job!=null || Project==null || path.Text!=lastPath || filters.Text!=lastRules) return;
            var source=new CancellationTokenSource();
            SetJob(source);
            status.Text="正在写入 TXT…";
            output=null;
            issues=new List<string>(Project.Issues);
            string message;
            try
            {
                var report=new Progress<int>(n=>{ if(job==source) status.Text="正在合并 "+n+" / "+Project.Root.Count; });
                var result=await Task.Run(()=>new Export(Project.Root,target,source.Token,report));
                issues.AddRange(result.Issues);
                message=result.Written==0 ? "没有可写入的文件，未生成 TXT" : "已合并 "+result.Written+" 个文件";
                if(result.Written>0) output=target;
                if(result.Issues.Count>0) message+="，跳过 "+result.Issues.Count+" 个，请查看详情";
                if(output!=null) message+="   ·   "+target;
            }
            catch(OperationCanceledException){ message="已取消合并，目标文件未更改"; }
            catch(Exception ex){ message="合并失败"; Error(ex.Message); }
            finally { SetJob(null); }
            status.Text=message;
            status.ToolTip=message;
        }
    }
}
