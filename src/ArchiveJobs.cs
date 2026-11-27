using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace QingArchive {
    internal static class ArchiveJobs {
        static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
        static readonly Regex Device = new Regex(@"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9¹²³]|LPT[1-9¹²³])(?: *\.|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        internal static List<Entry> List(string path) { using (var reader=new ArchiveReader(path)) return reader.Entries; }
        static bool Within(string path, string parent) {
            return path.StartsWith(parent.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
        }
        internal static bool Supported(string path) {
            return new[]{".zip",".7z",".rar"}.Contains(Path.GetExtension(path), Names);
        }
        internal static string NamedExtractionFolder(string archive) {
            var name=Path.GetFileNameWithoutExtension(archive);
            if (name.Length==0 || name.EndsWith(".") || name.EndsWith(" "))
                throw new IOException("压缩包名称无法直接用作文件夹名，请打开压缩包，使用“全部解压…”选择目录。");
            return Path.Combine(Path.GetDirectoryName(archive),name);
        }
        internal static void Create(string[] sources, string output) {
            var inputs=sources.Select(Path.GetFullPath).Distinct(Names).ToArray();
            if (inputs.Length==0) throw new IOException("请选择要压缩的文件或文件夹。");
            output=Path.GetFullPath(output);
            var format=Path.GetExtension(output).ToLowerInvariant();
            if (format!=".zip" && format!=".7z") throw new IOException("文件扩展名须为 .zip 或 .7z。");
            if (File.Exists(output) || Directory.Exists(output)) throw new IOException("该名称已存在，请使用新名称。");
            var parent=Path.GetDirectoryName(inputs[0]);
            foreach (var path in inputs) {
                if (parent==null || !Names.Equals(parent,Path.GetDirectoryName(path))) throw new IOException("请从同一个目录选择文件或文件夹。");
                if (Directory.Exists(path) && Within(output,path)) throw new IOException("请把压缩包保存到源文件夹以外的位置。");
                if (!File.Exists(path) && !Directory.Exists(path)) throw new FileNotFoundException("源文件已移动或删除。",path);
            }
            var folder=Path.GetDirectoryName(output);
            var temp=Path.Combine(folder,".qing-"+Guid.NewGuid().ToString("N")+".tmp");
            var list=Path.GetTempFileName();
            try {
                File.WriteAllLines(list,inputs.Select(Path.GetFileName),new UTF8Encoding(false));
                var info=new ProcessStartInfo {
                    FileName=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"engine","7z.exe"),
                    WorkingDirectory=parent,
                    Arguments="a -t"+format.Substring(1)+" -sse -snl -spd -scsUTF-8 -sccUTF-8 -bso0 -bsp0 -y -i@\""+list+"\" -- \""+temp+"\"",
                    UseShellExecute=false, CreateNoWindow=true, RedirectStandardInput=true,
                    RedirectStandardOutput=true, RedirectStandardError=true, StandardErrorEncoding=Encoding.UTF8
                };
                using (var process=Process.Start(info)) {
                    process.StandardInput.Close();
                    var errors=process.StandardError.ReadToEndAsync();
                    process.StandardOutput.ReadToEnd();
                    process.WaitForExit();
                    if (process.ExitCode!=0) throw new IOException("压缩失败："+errors.Result.Trim());
                }
                File.Move(temp,output);
            } finally { File.Delete(list); File.Delete(temp); }
        }
        static void ValidateName(string name) {
            if (name.Split('\\').Any(p=>p.Length==0 || p=="." || p==".." || p.EndsWith(" ") || p.EndsWith(".")
                || p.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || Device.IsMatch(p)))
                throw new IOException("压缩包包含无法在 Windows 中安全保存的路径："+name);
        }
        static FileAttributes? Attributes(string path) {
            try { return File.GetAttributes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }
        static void EnsureFolder(string path) {
            var dir=new DirectoryInfo(path);
            if (dir.Parent!=null) EnsureFolder(dir.Parent.FullName);
            var attr=Attributes(dir.FullName);
            if (!attr.HasValue) { dir.Create(); attr=File.GetAttributes(dir.FullName); }
            if ((attr.Value & FileAttributes.ReparsePoint)!=0 || (attr.Value & FileAttributes.Directory)==0)
                throw new IOException("目标路径不是普通文件夹："+dir.FullName);
        }
        internal static string Extract(string archive,string destination,IEnumerable<Entry> selection) {
            destination=Path.GetFullPath(destination);
            using (var reader=new ArchiveReader(archive)) {
                var selected=selection==null?null:selection.ToArray();
                var ids=selected==null?null:new HashSet<uint>(selected.Select(e=>e.Index));
                if (selected!=null && selected.Any(e=>e.Index>=reader.Entries.Count || reader.Entries[(int)e.Index].Name!=e.Name))
                    throw new IOException("压缩包内容已更改，请重新打开后选择。");
                var folders=selected==null?new string[0]:selected.Where(e=>e.Directory).Select(e=>e.Name).ToArray();
                var entries=reader.Entries.Where(e=>ids==null || ids.Contains(e.Index) || folders.Any(d=>Within(e.Name,d))).ToList();
                var seen=new Dictionary<string,bool>(Names);
                foreach (var e in entries) {
                    ValidateName(e.Name);
                    if (e.Special || e.Encrypted) throw new IOException("此版本支持普通文件和文件夹，所选内容含有链接、特殊条目或加密文件："+e.Name);
                    bool folder;
                    if (seen.TryGetValue(e.Name,out folder) && !(folder && e.Directory)) throw new IOException("包内含有重名条目："+e.Name);
                    seen[e.Name]=e.Directory;
                }
                foreach (var name in seen.Keys)
                    for (var p=Path.GetDirectoryName(name);!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))
                        if (seen.ContainsKey(p) && !seen[p]) throw new IOException("包内文件和文件夹同名："+p);
                EnsureFolder(destination);
                string stage=Path.Combine(destination,".qing-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(stage);
                var staged=new Dictionary<uint,string>();
                int skipped=0, written=0;
                try {
                    foreach (var e in entries.Where(x=>!x.Directory)) {
                        var target=Path.Combine(destination,e.Name);
                        if (Attributes(target).HasValue) { skipped++; continue; }
                        staged.Add(e.Index,Path.Combine(stage,e.Index.ToString()));
                    }
                    reader.Decode(staged);
                    foreach (var e in entries) {
                        string temp;
                        var target=Path.Combine(destination,e.Name);
                        if (e.Directory) { EnsureFolder(target); continue; }
                        if (!staged.TryGetValue(e.Index,out temp)) continue;
                        EnsureFolder(Path.GetDirectoryName(target));
                        if (e.Modified.HasValue) File.SetLastWriteTime(temp,e.Modified.Value);
                        try { File.Move(temp,target); written++; }
                        catch (IOException) { if (!Attributes(target).HasValue) throw; skipped++; }
                    }
                    return "已解压 "+written+" 个文件，跳过 "+skipped+" 个同名项。";
                } catch (Exception ex) {
                    if (written>0) throw new IOException("已保存 "+written+" 个文件，随后停止："+ex.Message,ex);
                    throw;
                } finally {
                    foreach (var temp in staged.Values) File.Delete(temp);
                    Directory.Delete(stage);
                }
            }
        }
    }
}
