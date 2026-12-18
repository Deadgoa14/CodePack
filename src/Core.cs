using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace CodePack
{
    public sealed class Rules
    {
        public const string Defaults =
            ".git, .gitignore, .idea, .vscode, .vs\r\n" +
            ".Build, .bin, build, bin, obj, out, dist\r\n" +
            "node_modules, .next, .nuxt, .cache\r\n" +
            ".svn, .hg, target, .gradle, .pytest_cache\r\n" +
            ".venv, venv, __pycache__, .mypy_cache\r\n" +
            "Binaries, Intermediate, DerivedDataCache\r\n" +
            "*.min.js, *.min.css, *.map, *.lock\r\n" +
            "package-lock.json, .env, .env.*, .npmrc\r\n" +
            ".pypirc, *.pem, *.key, id_rsa*, id_ed25519*\r\n" +
            "credentials.json, secrets.json\r\n" +
            "*-代码合并.txt";

        readonly HashSet<string> exact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly List<Regex> masks = new List<Regex>();
        public Rules(string text)
        {
            foreach (string raw in text.Split(',', ';', '\r', '\n', '，', '；'))
            {
                string term = raw.Trim().Replace('\\','/').TrimEnd('/');
                if (term.Length == 0) continue;
                if (term.StartsWith("./")) term = term.Substring(2);
                bool path = term.Contains("/");
                term = term.TrimStart('/');
                if (!path && term.IndexOfAny(new [] {'*','?'}) < 0) exact.Add(term);
                else
                {
                    var pattern = Regex.Escape(term).Replace(@"\*\*/", "(?:.*/)?")
                        .Replace(@"\*\*", ".*").Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]");
                    masks.Add(new Regex((path ? "^" : "(?:^|/)") + pattern + "$",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)));
                }
            }
        }
        public bool Excludes(string name, string relative)
        {
            return exact.Contains(name) || masks.Any(m => m.IsMatch(relative));
        }
    }

    public sealed class Entry : INotifyPropertyChanged
    {
        public Entry Parent { get; private set; }
        public readonly FileSystemInfo Info;
        public string Name { get { return Info.Name; } }
        public string Relative { get; private set; }
        public bool Folder { get { return Info is DirectoryInfo; } }
        public List<Entry> Children { get; private set; }
        public string Reason { get; private set; }
        public bool Code { get; private set; }
        public long Size { get; private set; }
        public long Bytes { get; private set; }
        public int Count { get; private set; }
        public int Available { get; private set; }
        public bool Enabled { get { return Available > 0; } }
        public string Detail
        {
            get
            {
                if (Reason != null) return Reason;
                if (Folder) return Available == 0 ? "无可选文件" : Count + " / " + Available;
                return Format(Size);
            }
        }
        public string Hint { get { return Relative + (Reason == null ? "" : "  ·  " + Reason)
            + (Reason=="已排除" ? "。如需选择，请移除对应规则并点击「应用规则」。" : ""); } }
        public static string Format(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1048576) return (bytes / 1024d).ToString("0.#") + " KB";
            return (bytes / 1048576d).ToString("0.##") + " MB";
        }

        public Entry(Entry parent, FileSystemInfo file)
        {
            Parent = parent;
            Info = file;
            Relative = parent == null ? "" : (parent.Parent == null ? "" : parent.Relative + "/") + file.Name;
            if (Folder) Children = new List<Entry>();
        }
        public void Block(string reason) { Reason = reason; }
        public void InitFile(bool code)
        {
            Size = ((FileInfo)Info).Length;
            Code = code;
            Available = 1;
            Count = code ? 1 : 0;
            Bytes = code ? Size : 0;
        }
        public void Add(Entry item)
        {
            Children.Add(item);
            Available += item.Available;
            Count += item.Count;
            Bytes += item.Bytes;
        }
        public bool? Checked
        {
            get { return Count == 0 ? false : Count == Available ? true : (bool?)null; }
            set { Select(value == true); }
        }
        public event PropertyChangedEventHandler PropertyChanged;
        public event Action<Entry,bool?> SelectionChanged;
        void Notify()
        {
            var handler = PropertyChanged;
            if (handler == null) return;
            handler(this, new PropertyChangedEventArgs("Checked"));
            handler(this, new PropertyChangedEventArgs("Detail"));
        }
        // A file click only changes totals along its ancestor chain.
        public void Select(bool? include)
        {
            int before = Count;
            long oldSize = Bytes;
            SetSubtree(include);
            Entry root=this;
            for (Entry p = Parent; p != null; p = p.Parent)
            {
                root=p;
                p.Count += Count - before;
                p.Bytes += Bytes - oldSize;
                p.Notify();
            }
            if(root.SelectionChanged!=null) root.SelectionChanged(this,include);
        }
        void SetSubtree(bool? include)
        {
            if (!Enabled) return;
            if (Folder)
            {
                Count = 0; Bytes = 0;
                foreach (var child in Children)
                {
                    child.SetSubtree(include);
                    Count += child.Count;
                    Bytes += child.Bytes;
                }
            }
            else
            {
                Count = (include ?? Code) ? 1 : 0;
                Bytes = Count == 1 ? Size : 0;
            }
            Notify();
        }
        public IEnumerable<Entry> Files(bool onlySelected)
        {
            if (onlySelected && Count == 0) yield break;
            if (!Folder) { yield return this; yield break; }
            foreach (var child in Children)
                foreach (var item in child.Files(onlySelected)) yield return item;
        }
    }

    public sealed class Scan
    {
        static HashSet<string> Names(string words)
        {
            return new HashSet<string>(words.Split(' '), StringComparer.OrdinalIgnoreCase);
        }
        static readonly HashSet<string> code = Names(
            "c cc cpp cxx c++ h hh hpp hxx h++ inl ipp tpp ixx cppm m mm cu cuh rc def asm s inc " +
            "cs csx vb fs fsi fsx xaml razor cshtml vbhtml aspx ascx resx csproj fsproj vbproj sln slnx props targets config manifest vcxproj filters xamlx " +
            "py pyw pyi pyx pxd ipynb js jsx mjs cjs ts tsx mts cts ets vue svelte astro wxml wxss wxs nvue html htm xhtml css scss sass less styl " +
            "go mod sum rs java kt kts scala groovy gradle swift dart lua luau rb php phtml pl pm r jl clj cljs ex exs erl hrl hs elm " +
            "ml mli nim zig pas d ada adb ads v sv vhd vhdl f f90 f95 sol solidity lisp el lsp clj gd gdshader gml hx " +
            "json jsonc json5 xml yaml yml toml ini conf cfg properties plist sql graphql gql proto thrift prisma " +
            "sh bash zsh fish bat cmd ps1 psm1 psd1 cmake mk bazel dockerfile make bzl tf tfvars nix " +
            "hlsl hlsli glsl frag vert shader compute cginc usf ush uproject uplugin uefn verse uassetmeta " +
            "jsp erb twig tmpl mdx wasmtext wat tex qml coffee cr tcl awk ino pde ahk au3 smali asmdef asmref");
        static readonly HashSet<string> special = Names(
            "Makefile GNUmakefile Dockerfile Containerfile CMakeLists.txt Jenkinsfile Gemfile Rakefile Procfile Vagrantfile " +
            "BUILD WORKSPACE Justfile .editorconfig .gitattributes .dockerignore .babelrc .eslintrc .prettierrc");
        static readonly HashSet<string> binary = Names(
            "exe dll pdb obj lib bin class jar war pyc pyo o so a dylib wasm db sqlite sqlite3 mdb ico png apng jpg jpeg gif bmp webp psd avif heic tga dds tif tiff " +
            "zip 7z rar tar gz tgz xz bz2 cab iso msi doc docx xls xlsx ppt pptx pdf woff woff2 ttf otf eot pfx p12 " +
            "mp3 wav flac ogg aac mp4 avi mkv mov webm blend blend1 fbx glb uasset umap pak");
        public readonly List<string> Issues = new List<string>();
        public Entry Root { get; private set; }
        public int Visited { get; private set; }
        public int Excluded { get; private set; }
        readonly Rules rules;
        readonly CancellationToken token;
        readonly IProgress<int> progress;
        public Scan(string folder, string filters, CancellationToken cancel, IProgress<int> report = null)
        {
            rules = new Rules(filters);
            token = cancel;
            progress = report;
            Root = new Entry(null,new DirectoryInfo(folder));
            ReadDirectory(Root);
        }
        void ReadDirectory(Entry parent)
        {
            var items = ((DirectoryInfo)parent.Info).GetFileSystemInfos();
            foreach (var f in items)
            {
                token.ThrowIfCancellationRequested();
                Entry e = new Entry(parent,f);
                if (++Visited % 1000 == 0 && progress != null) progress.Report(Visited);
                try
                {
                    string ext = f.Extension.TrimStart('.');
                    if ((f.Attributes & FileAttributes.ReparsePoint) != 0) e.Block("链接");
                    else if (rules.Excludes(f.Name,e.Relative)) { e.Block("已排除"); Excluded++; }
                    else if (e.Folder) ReadDirectory(e);
                    else if (binary.Contains(ext)) e.Block("二进制");
                    else e.InitFile(code.Contains(ext) || special.Contains(f.Name) ||
                            f.Name.StartsWith("Dockerfile.",StringComparison.OrdinalIgnoreCase));
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is System.Security.SecurityException)) throw;
                    Issues.Add(e.Relative + "  " + ex.Message);
                    e.Block("无法访问");
                }
                parent.Add(e);
            }
            parent.Children.Sort((a,b)=>{
                int order=b.Enabled.CompareTo(a.Enabled);
                if(order==0) order=b.Folder.CompareTo(a.Folder);
                return order!=0 ? order : StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name);
            });
        }
    }

    public sealed class Export
    {
        public const string Signature = "===== 代码合并 TXT =====";
        public int Written { get; private set; }
        public readonly List<string> Issues = new List<string>();
        public static string Header(Entry e) { return "===== 文件: " + e.Relative + " ====="; }

        static Encoding EncodingFor(Stream s, bool fallback)
        {
            byte[] b = new byte[4];
            int n = s.Read(b,0,4);
            if (n >= 4 && b[0]==255 && b[1]==254 && b[2]==0 && b[3]==0) return new UTF32Encoding(false,false,true);
            if (n >= 4 && b[0]==0 && b[1]==0 && b[2]==254 && b[3]==255) return new UTF32Encoding(true,false,true);
            if (n >= 2 && b[0]==255 && b[1]==254) { s.Position=2; return new UnicodeEncoding(false,false,true); }
            if (n >= 2 && b[0]==254 && b[1]==255) { s.Position=2; return new UnicodeEncoding(true,false,true); }
            if (n >= 3 && b[0]==239 && b[1]==187 && b[2]==191) { s.Position=3; return new UTF8Encoding(false,true); }
            s.Position=0;
            return fallback ? Encoding.GetEncoding(54936,EncoderFallback.ExceptionFallback,DecoderFallback.ExceptionFallback) : new UTF8Encoding(false,true);
        }
        // Decode in bounded chunks. A failed attempt is rolled back before retrying GB18030.
        static void Copy(Entry e, Stream output, CancellationToken token, bool preview)
        {
            for (Entry p=e; p.Parent!=null; p=p.Parent)
                if ((File.GetAttributes(p.Info.FullName) & FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException("路径已变为链接");
            long start = output.Position;
            FileStream input;
            try { input = new FileStream(e.Info.FullName,FileMode.Open,FileAccess.Read,FileShare.Read); }
            catch(IOException ex) { throw new InvalidDataException("读取失败：" + ex.Message,ex); }
            using (input)
            {
                for (int attempt=0; attempt<2; attempt++)
                {
                    input.Position=0;
                    var enc=EncodingFor(input, attempt!=0);
                    bool hasBom=input.Position>0;
                    try
                    {
                        using (var reader=new StreamReader(input,enc,false,8192,true))
                        using (var writer=new StreamWriter(output,new UTF8Encoding(false),8192,true))
                        {
                            writer.WriteLine(Header(e));
                            var buf=new char[8192];
                            bool first=true;
                            int n;
                            char last='\n';
                            while ((n=reader.Read(buf,0,buf.Length))>0)
                            {
                                token.ThrowIfCancellationRequested();
                                if (first && new string(buf,0,Math.Min(n,Signature.Length))==Signature)
                                    throw new InvalidDataException("已生成的合并文件");
                                first=false;
                                for(int i=0;i<n;i++)
                                {
                                    char c=buf[i];
                                    if (c<32 && c!='\r' && c!='\n' && c!='\t' && c!='\f')
                                        throw new InvalidDataException("检测到二进制内容或不支持的编码");
                                }
                                writer.Write(buf,0,n);
                                last=buf[n-1];
                                if (preview) break;
                            }
                            if (last!='\n') writer.WriteLine();
                            writer.WriteLine();
                        }
                        return;
                    }
                    catch (DecoderFallbackException)
                    {
                        output.SetLength(start); output.Position=start;
                        if(attempt!=0 || enc.CodePage!=65001 || hasBom)
                            throw new InvalidDataException("无法识别文件编码");
                    }
                }
            }
        }
        public static string Preview(Entry file)
        {
            using(var s=new MemoryStream())
            {
                Copy(file,s,CancellationToken.None,true);
                return Encoding.UTF8.GetString(s.ToArray());
            }
        }

        public Export(Entry root, string path, CancellationToken token, IProgress<int> progress = null)
        {
            path=Path.GetFullPath(path);
            if (!String.Equals(Path.GetExtension(path),".txt",StringComparison.OrdinalIgnoreCase))
                throw new IOException("输出文件扩展名必须是 .txt");
            if (root.Files(true).Any(e=>String.Equals(e.Info.FullName,path,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("目标文件也被勾选了，请换一个文件名或取消勾选该文件。");
            string temp=Path.Combine(Path.GetDirectoryName(path),".codepack-"+Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using (var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    using(var w=new StreamWriter(output,new UTF8Encoding(true),4096,true))
                    {
                        w.WriteLine(Signature);
                        w.WriteLine("项目: "+root.Name);
                        w.WriteLine();
                    }
                    foreach(var file in root.Files(true))
                    {
                        token.ThrowIfCancellationRequested();
                        long start=output.Position;
                        try
                        {
                            Copy(file,output,token,false);
                            Written++;
                        }
                        catch(Exception ex)
                        {
                            if (!(ex is InvalidDataException || ex is FileNotFoundException || ex is DirectoryNotFoundException ||
                                  ex is UnauthorizedAccessException || ex is System.Security.SecurityException)) throw;
                            output.SetLength(start); output.Position=start;
                            Issues.Add(file.Relative+"  "+ex.Message);
                        }
                        if(progress!=null && (Written+Issues.Count)%50==0) progress.Report(Written+Issues.Count);
                    }
                }
                token.ThrowIfCancellationRequested();
                if(Written==0) return;
                if(File.Exists(path)) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }
}
