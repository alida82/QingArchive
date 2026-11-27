using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;

namespace QingArchive {
    class Smoke {
        static void Require(bool ok,string what) { if (!ok) throw new Exception(what); }
        static string Digest(string path) {
            using(var s=File.OpenRead(path)) using(var h=SHA256.Create()) return BitConverter.ToString(h.ComputeHash(s));
        }
        static void Run(string exe,string cwd,string args) {
            using(var p=Process.Start(new ProcessStartInfo(exe,args){WorkingDirectory=cwd,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})) {
                p.StandardOutput.ReadToEnd(); p.WaitForExit(); Require(p.ExitCode==0,"fixture creation");
            }
        }
        static int Main(string[] args) {
            var root=Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
            var src=Directory.CreateDirectory(Path.Combine(root,"中文 资料")).FullName;
            var sub=Directory.CreateDirectory(Path.Combine(src,"nested")).FullName;
            Directory.CreateDirectory(Path.Combine(src,"empty"));
            var data=new byte[1024*1024+7]; new Random(22).NextBytes(data);
            File.WriteAllBytes(Path.Combine(sub,"data.bin"),data);
            File.WriteAllText(Path.Combine(src,"@新建.txt"),"Open archive, test CRC-32.",new UTF8Encoding(false));
            File.WriteAllBytes(Path.Combine(src,"zero.dat"),new byte[0]);
            foreach(var ext in new[]{"zip","7z","rar"}) {
                var arc=Path.Combine(root,"fixture."+ext);
                if (ext=="rar") Run(args[1],root,"a -ma5 -idq \""+arc+"\" \"中文 资料\"");
                else ArchiveJobs.Create(new[]{src},arc);
                var list=ArchiveJobs.List(arc);
                var text=list.Single(e=>e.Name.EndsWith("@新建.txt"));
                Require(text.Crc.HasValue && text.Size>0,"metadata "+ext);
                var dest=Path.Combine(root,"out-"+ext);
                ArchiveJobs.Extract(arc,dest,null);
                foreach(var input in Directory.GetFiles(src,"*",SearchOption.AllDirectories))
                    Require(Digest(input)==Digest(Path.Combine(dest,input.Substring(root.Length+1))),"round trip "+ext);
                Require(Directory.Exists(Path.Combine(dest,"中文 资料","empty")),"empty folder");
                var saved=Path.Combine(dest,text.Name);
                File.WriteAllText(saved,"keep me");
                ArchiveJobs.Extract(arc,dest,null);
                Require(File.ReadAllText(saved)=="keep me","collision");
                var pick=Path.Combine(root,"pick-"+ext);
                ArchiveJobs.Extract(arc,pick,new[]{text});
                Require(Directory.GetFiles(pick,"*",SearchOption.AllDirectories).Length==1 && File.Exists(Path.Combine(pick,text.Name)),"selected file");
                var folder=list.Single(e=>e.Directory && e.Name.EndsWith("nested"));
                var nested=Path.Combine(root,"folder-"+ext);
                ArchiveJobs.Extract(arc,nested,new[]{folder});
                Require(Directory.GetFiles(nested,"*",SearchOption.AllDirectories).Length==1,"selected folder");
                Console.WriteLine(ext+": browse, CRC, extraction, selection, collisions and SHA-256 round trip passed");
            }
            // A stored ZIP keeps the fixture bytes verbatim so a single accidental bit flip is easy to simulate.
            string bad=Path.Combine(root,"damaged.zip");
            Run(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"engine","7z.exe"),src,"a -tzip -mx=0 \""+bad+"\" \"zero.dat\" \"@新建.txt\"".Replace("\"@新建.txt\"","\".\\@新建.txt\""));
            byte[] zip=File.ReadAllBytes(bad), marker=Encoding.UTF8.GetBytes("Open archive, test CRC-32.");
            int pos=Enumerable.Range(0,zip.Length-marker.Length+1).First(i=>marker.SequenceEqual(zip.Skip(i).Take(marker.Length)));
            zip[pos]^=1;File.WriteAllBytes(bad,zip);
            string failed=Path.Combine(root,"damaged-out"); bool caught=false;
            try { ArchiveJobs.Extract(bad,failed,null); } catch(IOException e) { caught=e.Message.Contains("CRC"); }
            Require(caught && !Directory.EnumerateFileSystemEntries(failed).Any(),"CRC rejection");
            Console.WriteLine("CRC mismatch detected, no output committed");
            return 0;
        }
    }
}
