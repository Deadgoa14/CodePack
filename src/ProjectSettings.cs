using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace CodePack
{
    // Record actions on paths rather than snapshotting every file in a project.
    internal sealed class ProjectSettings
    {
        internal const string DefaultKey = @"Software\CodePack\Projects";
        readonly string key;
        readonly Dictionary<string,bool> choices = new Dictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        public readonly string Id;
        public string Filters = Rules.Defaults;
        public bool Dirty { get; private set; }
        public string Warning { get; private set; }

        public static string Identify(string folder)
        {
            string normalized=Path.GetFullPath(folder).TrimEnd('\\','/').ToUpperInvariant();
            using(var hash=SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(normalized))).Replace("-","");
        }

        public ProjectSettings(string key, string id)
        {
            this.key=key;
            Id=id;
            try
            {
                using(var reg=Registry.CurrentUser.OpenSubKey(key))
                {
                    if(reg==null) return;
                    var value=reg.GetValue(id);
                    if(value==null) return;
                    var rows=value as string[];
                    if(rows==null || rows.Length==0 || !rows[0].StartsWith("v1:")) throw new InvalidDataException();
                    Filters=rows[0].Substring(3);
                    foreach(var row in rows.Skip(1))
                    {
                        if(row.Length==0 || (row[0]!='+' && row[0]!='-')) throw new InvalidDataException();
                        choices[row.Substring(1)]=row[0]=='+';
                    }
                }
            }
            catch(Exception)
            {
                choices.Clear();
                Filters=Rules.Defaults;
                Warning="设置读取失败，请核对勾选";
            }
        }

        public void SetRules(string applied)
        {
            if(Filters==applied) return;
            Filters=applied;
            Dirty=true;
        }

        static string PathKey(Entry item)
        {
            return item.Parent==null ? "" : item.Relative+(item.Folder ? "/" : "");
        }

        public void Record(Entry item, bool? selected)
        {
            string name=PathKey(item);
            if(item.Parent==null) choices.Clear();
            else if(item.Folder)
                foreach(string path in choices.Keys.Where(p=>p.StartsWith(name,StringComparison.OrdinalIgnoreCase)).ToArray())
                    choices.Remove(path);
            if(selected.HasValue) choices[name]=selected.Value;
            else choices.Remove(name);
            Dirty=true;
        }

        public void Restore(Entry item, bool? inherited=null)
        {
            if(choices.Count==0 || !item.Enabled) return;
            bool include;
            if(choices.TryGetValue(PathKey(item),out include)) inherited=include;
            if(item.Folder)
            {
                foreach(var child in item.Children) Restore(child,inherited);
            }
            else if(inherited.HasValue && inherited!=item.Checked) item.Select(inherited);
        }

        public void Flush()
        {
            if(!Dirty) return;
            try
            {
                using(var reg=Registry.CurrentUser.CreateSubKey(key))
                {
                    if(choices.Count==0 && Filters==Rules.Defaults) reg.DeleteValue(Id,false);
                    else
                    {
                        var rows=new List<string> { "v1:"+Filters };
                        rows.AddRange(choices.Select(pair=>(pair.Value?"+":"-")+pair.Key));
                        reg.SetValue(Id,rows.ToArray(),RegistryValueKind.MultiString);
                    }
                }
                Dirty=false;
                Warning=null;
            }
            catch(Exception) { Warning="设置保存失败，请检查注册表权限"; }
        }
    }
}
