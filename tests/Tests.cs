using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CodePack;

public static class Tests
{
    static string folder;
    static readonly string testKey=@"Software\CodePackTest_"+Guid.NewGuid().ToString("N");
    static async Task<Desktop> Reopen(string path)
    {
        var ui=new Desktop(path,testKey);
        ui.Window.WindowStartupLocation=WindowStartupLocation.Manual;
        ui.Window.Left=-16000; ui.Window.Top=-16000; ui.Window.ShowInTaskbar=false;
        ui.Window.Show();
        for(int i=0;ui.Project==null && i<100;i++) await Task.Delay(50);
        if(ui.Project==null) throw new Exception("scan timeout");
        return ui;
    }
    static async Task Persistence()
    {
        string project=Path.Combine(folder,"持久化");
        Put("持久化/源码/a.cs","a");
        Put("持久化/源码/b.cs","b");
        Put("持久化/说明.md","md");
        Put("持久化/temp.js","temp");
        var ui=await Reopen(project);
        var rules=(TextBox)ui.Window.FindName("Filters");
        rules.Text+="\r\ntemp.js";
        await ui.Rescan();
        var dir=ui.Project.Root.Children.Single(x=>x.Name=="源码");
        dir.Select(false);
        dir.Children[0].Select(true);
        ui.Project.Root.Files(false).Single(x=>x.Name=="说明.md").Select(true);
        ui.Window.Close();
        Check(Directory.GetFiles(project,"*",SearchOption.AllDirectories).Length==4 && Directory.GetDirectories(project).Length==1,"no project sidecar");
        Put("持久化/源码/c.cs","new");
        Put("持久化/free.cs","new");
        var verify=new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,"verify "+testKey+" \""+project+"\"")
            { UseShellExecute=false,CreateNoWindow=true };
        using(var process=Process.Start(verify))
        {
            if(!process.WaitForExit(10000)) throw new Exception("verification timeout");
            Check(process.ExitCode==0,"separate process restores project settings");
        }
        ui=await Reopen(project+"\\");
        Check(ui.Project.Root.Files(true).Select(x=>x.Name).OrderBy(x=>x).SequenceEqual(new[]{"a.cs","free.cs","说明.md"}.OrderBy(x=>x)),"close/reopen: custom rules, directory, exception and new files");
        rules=(TextBox)ui.Window.FindName("Filters");
        Check(rules.Text.EndsWith("temp.js"),"custom rules restored");
        rules.Text=Rules.Defaults;
        await ui.Rescan();
        Check(ui.Project.Root.Count==4,"unexclude and preserve manual choices");
        ui.Project.Root.Select(false);
        await Task.Delay(600);
        var stored=new ProjectSettings(testKey,ProjectSettings.Identify(project));
        var scan=new Scan(project,stored.Filters,CancellationToken.None);
        stored.Restore(scan.Root);
        Check(scan.Root.Count==0,"autosave without export or close");
        var path=(TextBox)ui.Window.FindName("FolderPath");
        path.Text=Path.Combine(project,"源码");
        await ui.Rescan();
        Check(ui.Project.Root.Count==3,"project isolation");
        ui.Project.Root.Children[1].Select(false);
        path.Text=project;
        await ui.Rescan();
        Check(ui.Project.Root.Count==0,"switch projects and restore all unchecked");
        ui.Project.Root.Select(null);
        ui.Window.Close();
        ui=await Reopen(project);
        Check(ui.Project.Root.Count==5,"reset removes saved overrides");
        ui.Window.Close();
    }
    static string Put(string name,string text, Encoding enc=null)
    {
        string path=Path.Combine(folder,name);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path,text,enc??new UTF8Encoding(false));
        return path;
    }
    static void Check(bool ok,string name)
    {
        if(!ok) throw new Exception(name);
        Console.WriteLine("OK "+name);
    }
    static Scan ScanNow() { return new Scan(folder,Rules.Defaults,CancellationToken.None); }
    static void Core()
    {
        foreach (var name in new[]{".idea/a.py",".Build/b.cs",".bin/drop.ts",".git/config","src/obj/c.cpp","node_modules/d.ts",".env",".gitignore"})
            Put(name,"SECRET");
        Put("src/中文/渲染.cpp","// 中文注释\nint main() {}",Encoding.GetEncoding(936));
        Put("src/App.cs","class App { }",Encoding.Unicode);
        Put("src/sub/empty.py","");
        Put("data/示例.json","{\"msg\":\"你好🌸\"}");
        Put("图标.jpg","image");
        Put("other.xyz","可选文本");
        Put("说明.txt","原始内容");
        Put("wrong.js","bad\0content");
        Put("copy.cs",Export.Signature+"\nold");
        Put("broken.ts", new string('a',18000)+"中文",Encoding.GetEncoding(936));
        Scan scan=ScanNow();
        Entry tree=scan.Root;
        Check(tree.Count==7 && tree.Available==9 && scan.Excluded==8,"default selection, binary exclusions, path rules");
        var rule=new Rules("src/**/test?.cs, specific\\x, *.bak；.LOG\nabc, 目录");
        Check(rule.Excludes("test4.cs","src/test4.cs") && rule.Excludes("test4.cs","src/foo/test4.cs") &&
              !rule.Excludes("test4.cs","different/test4.cs") && rule.Excludes("x","specific/x") && rule.Excludes("x.BAK","file/x.BAK"),"wildcards");
        var src=tree.Children.Single(f=>f.Name=="src");
        src.Select(false);
        Check(tree.Count==4 && src.Count==0 && tree.Bytes==tree.Files(true).Sum(f=>f.Size),"subtree deselect");
        tree.Select(true);
        Check(tree.Count==9 && tree.Checked==true && tree.Files(true).All(x=>x.Enabled),"select all");
        tree.Select(null);
        string target=Path.Combine(folder,"demo-代码合并.txt");
        var result=new Export(tree,target,CancellationToken.None);
        string text=File.ReadAllText(target);
        Check(result.Written==5 && result.Issues.Count==2 && !text.Contains("SECRET") && !text.Contains("wrong.js") && !text.Contains("copy.cs"),"skip binary and old output, rollback");
        Check(text.Contains("===== 文件: src/中文/渲染.cpp =====\r\n// 中文注释") && text.Contains("class App") &&
             text.Contains("你好🌸") && text.Contains("empty.py") && !text.Contains(folder) && text.Contains(new string('a',18000)+"中文"),"paths, UTF8/16, GB18030 streaming");
        Check(ScanNow().Root.Count==7,"repeat scan");
        new Export(tree,target,CancellationToken.None);
        Check(text==File.ReadAllText(target),"stable replace");
        try { new Export(tree,target,new CancellationToken(true)); throw new Exception("cancel"); } catch(OperationCanceledException){}
        Check(text==File.ReadAllText(target) && Directory.GetFiles(folder,"*.tmp").Length==0,"cancel keeps old result");
        tree.Select(true);
        try { new Export(tree,Path.Combine(folder,"说明.txt"),CancellationToken.None); throw new Exception("self overwrite"); } catch(IOException){}
        Check(File.ReadAllText(Path.Combine(folder,"说明.txt"))=="原始内容","refuse overwriting selected input");
        tree.Select(false);
        new Export(tree,target,CancellationToken.None);
        Check(text==File.ReadAllText(target),"empty batch keeps old result");
        var locked=Put("busy.py","busy");
        using(File.Open(locked,FileMode.Open,FileAccess.Read,FileShare.None))
        {
            var partial=new Export(ScanNow().Root,target,CancellationToken.None);
            Check(partial.Written==5 && partial.Issues.Any(x=>x.StartsWith("busy.py")),"report locked input");
        }
        File.Delete(locked);
    }
    static IEnumerable<T> All<T>(DependencyObject root) where T:DependencyObject
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
        {
            var c=VisualTreeHelper.GetChild(root,i);
            if(c is T) yield return (T)c;
            foreach(var item in All<T>(c)) yield return item;
        }
    }
    static void Capture(Window win,string name)
    {
        win.UpdateLayout();
        var view=(FrameworkElement)win.Content;
        var bmp=new RenderTargetBitmap((int)view.ActualWidth,(int)view.ActualHeight,96,96,PixelFormats.Pbgra32);
        bmp.Render(view);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using(var stream=File.Create(Path.Combine("tests",name+".png"))) png.Save(stream);
    }
    static void Click(CheckBox check)
    {
        typeof(CheckBox).GetMethod("OnClick",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(check,null);
    }
    static Border Row(TreeViewItem item)
    {
        return (Border)item.Template.FindName("Row",item);
    }
    static async Task Gui(Desktop ui)
    {
        var win=ui.Window;
        for(int i=0;ui.Project==null && i<100;i++) await Task.Delay(50);
        await Task.Delay(300);
        Check(ui.Project!=null && ui.Project.Root.Count==7,"startup scan");
        var tree=(TreeView)win.FindName("Tree");
        var src=ui.Project.Root.Children.Single(f=>f.Name=="src");
        var item=(TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(src);
        item.IsExpanded=true;
        await Task.Delay(150);
        var check=All<CheckBox>(tree).Single(c=>c.DataContext==src);
        var selectedBrush=Row(item).Background.ToString();
        Click(check);
        Check(ui.Project.Root.Count==4 && src.Checked==false && check.IsChecked==false,"GUI folder click");
        var uncheckedBrush=Row(item).Background.ToString();
        Check(selectedBrush=="#2614B86B" && uncheckedBrush=="#11000000","checked and unchecked backgrounds");
        Click(check);
        Check(ui.Project.Root.Count==7,"GUI restore folder");
        var file=All<CheckBox>(tree).Single(c=>((Entry)c.DataContext).Name=="App.cs");
        Click(file);
        Check(ui.Project.Root.Count==6 && !check.IsChecked.HasValue,"GUI partial folder");
        ((TreeViewItem)item.ItemContainerGenerator.ContainerFromItem(file.DataContext)).IsSelected=true;
        await Task.Delay(250);
        var active=(TreeViewItem)item.ItemContainerGenerator.ContainerFromItem(file.DataContext);
        var blocked=(TreeViewItem)item.ItemContainerGenerator.ContainerFromItem(src.Children.Single(f=>f.Name=="obj"));
        Check(Row(item).Background.ToString()=="#FFEAF1FF" && Row(active).Background.ToString()==uncheckedBrush &&
            Row(blocked).Background.ToString()=="#23000000" &&
            All<TextBlock>(active).Single(t=>t.Name=="FileName").TextDecorations.Count>0,
            "partial folder, preview outline and excluded row styles");
        Capture(win,"preview");
        var search=(TextBox)win.FindName("Search");
        search.Text="src/App";
        await Task.Delay(400);
        Check(tree.Items.Count==1 && ui.Project.Root.Count==6,"search keeps selection");
        var filters=(TextBox)win.FindName("Filters");
        filters.Text+="\nsrc";
        Check(!((Button)win.FindName("Save")).IsEnabled,"pending rule disables export");
        await ui.Rescan();
        Check(ui.Project.Root.Count==4 && search.Text=="","apply filters");
        string target=Path.Combine(folder,"ui.txt");
        await ui.SaveAs(target);
        Check(File.Exists(target) && !File.ReadAllText(target).Contains("src/"),"GUI export");
        win.Width=850; win.Height=610;
        await Task.Delay(200);
        Capture(win,"small");
        await Task.Run(()=>{
            for(int i=0;i<2500;i++) Put("many/模块"+i.ToString("0000")+".ts","export const id = "+i+";");
        });
        ((TextBox)win.FindName("FolderPath")).Text=Path.Combine(folder,"many");
        await ui.Rescan();
        await Task.Delay(200);
        Check(tree.Items.Count==2500 && All<CheckBox>(tree).Count()<100,"large list virtualization");
        var end=ui.Project.Root.Children.Last();
        ((TreeViewItem)tree.ItemContainerGenerator.ContainerFromIndex(0)).Focus();
        All<ScrollViewer>(tree).First().ScrollToEnd();
        await Task.Delay(150);
        Check(tree.ItemContainerGenerator.ContainerFromItem(end)!=null,"scroll to final file");
        search.Text="模块2499";
        await Task.Delay(400);
        Check(tree.Items.Count==1 && tree.Items[0]==end,"large project search");
        Click(All<CheckBox>(tree).First(c=>c.DataContext==end));
        await ui.SaveAs(target);
        var merged=File.ReadAllText(target);
        Check(merged.Contains("模块2498.ts") && !merged.Contains("模块2499.ts") && merged.Split(new[]{"===== 文件: "},StringSplitOptions.None).Length==2500,"large project export");
        win.Width=1060; win.Height=754;
        filters.Text=Rules.Defaults;
        ((TextBox)win.FindName("FolderPath")).Text=Environment.CurrentDirectory;
        await ui.Rescan();
        await Task.Delay(200);
        var source=ui.Project.Root.Children.Single(f=>f.Name=="src");
        var node=(TreeViewItem)tree.ItemContainerGenerator.ContainerFromItem(source);
        node.IsExpanded=true;
        await Task.Delay(150);
        var code=source.Children.Single(f=>f.Name=="Core.cs");
        ((TreeViewItem)node.ItemContainerGenerator.ContainerFromItem(code)).IsSelected=true;
        await Task.Delay(200);
        Check(((TextBox)win.FindName("Preview")).Text.StartsWith("===== 文件: src/Core.cs ====="),"preview shows relative header");
        Capture(win,"界面预览");
    }
    [STAThread]
    public static int Main(string[] args)
    {
        if(args.Length==3 && args[0]=="verify")
        {
            var state=new ProjectSettings(args[1],ProjectSettings.Identify(args[2]));
            var scan=new Scan(args[2],state.Filters,CancellationToken.None);
            state.Restore(scan.Root);
            var names=scan.Root.Files(true).Select(e=>e.Name).OrderBy(n=>n);
            return names.SequenceEqual(new[]{"a.cs","free.cs","说明.md"}.OrderBy(n=>n)) ? 0 : 1;
        }
        folder=Path.Combine(Path.GetTempPath(),"CodePackTests_"+Guid.NewGuid().ToString("N"));
        try
        {
            Core();
            var app=new Application();
            var ui=new Desktop(folder,testKey);
            ui.Window.WindowStartupLocation=WindowStartupLocation.Manual;
            ui.Window.Left=-16000; ui.Window.Top=-16000; ui.Window.ShowInTaskbar=false;
            int exit=1;
            ui.Window.Loaded+=async(s,e)=>{
                try { await Gui(ui); await Persistence(); exit=0; }
                catch(Exception err) { Console.Error.WriteLine(err); }
                finally { app.Shutdown(); }
            };
            app.Run(ui.Window);
            return exit;
        }
        catch(Exception ex){ Console.Error.WriteLine(ex); return 1; }
        finally { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(testKey,false); if(Directory.Exists(folder)) Directory.Delete(folder,true); }
    }
}
