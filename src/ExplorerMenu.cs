using Microsoft.Win32;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QingArchive {
    internal static class ExplorerMenu {
        const string Classes=@"Software\Classes\";
        const string ProgId="QingArchive.Archive.1";
        static readonly string[] Formats={".zip",".7z",".rar"};
        [DllImport("shell32")] static extern void SHChangeNotify(uint id,uint flags,IntPtr a,IntPtr b);
        static void Value(string path,string name,string value) {
            using (var key=Registry.CurrentUser.CreateSubKey(Classes+path)) key.SetValue(name,value);
        }
        static void Remove(string path) { Registry.CurrentUser.DeleteSubKeyTree(Classes+path,false); }
        internal static bool Enabled {
            get { using (var key=Registry.CurrentUser.OpenSubKey(Classes+@"Directory\shell\QingArchive.Create")) return key!=null; }
        }
        static void InstallNamedVerb(string key,string exe) {
            Value(key,null,"用轻档解压到同名文件夹"); Value(key,"Icon",exe);
            Value(key,"MultiSelectModel","Single");
            Value(key+@"\command",null,exe+" --named-folder \"%1\"");
        }
        internal static void UpgradeRegisteredMenus() {
            string exe="\""+Application.ExecutablePath+"\"";
            bool changed=false;
            foreach (var ext in Formats) {
                string shell=@"SystemFileAssociations\"+ext+@"\shell\QingArchive.";
                using (var here=Registry.CurrentUser.OpenSubKey(Classes+shell+@"Here\command"))
                using (var named=Registry.CurrentUser.OpenSubKey(Classes+shell+@"NamedFolder\command")) {
                    if (here==null || !String.Equals(here.GetValue(null) as string,exe+" --here \"%1\"",StringComparison.OrdinalIgnoreCase) || named!=null) continue;
                }
                InstallNamedVerb(shell+"NamedFolder",exe);
                changed=true;
            }
            if(changed) SHChangeNotify(0x08000000,0,IntPtr.Zero,IntPtr.Zero);
        }
        internal static void SetEnabled(bool enable) {
            string exe="\""+Application.ExecutablePath+"\"";
            foreach (var scope in new[]{"*","Directory"}) {
                string key=scope+@"\shell\QingArchive.Create";
                if (enable) {
                    Value(key,null,"用轻档压缩…"); Value(key,"Icon",exe);
                    Value(key,"MultiSelectModel","Single");
                    Value(key+@"\command",null,exe+" --create \"%1\"");
                } else Remove(key);
            }
            foreach (var ext in Formats) {
                var key=@"SystemFileAssociations\"+ext+@"\shell\QingArchive.Here";
                var named=@"SystemFileAssociations\"+ext+@"\shell\QingArchive.NamedFolder";
                var openWith=ext+@"\OpenWithProgids";
                if (enable) {
                    Value(key,null,"用轻档解压到当前文件夹"); Value(key,"Icon",exe);
                    Value(key,"MultiSelectModel","Single");
                    Value(key+@"\command",null,exe+" --here \"%1\"");
                    InstallNamedVerb(named,exe);
                    using (var k=Registry.CurrentUser.CreateSubKey(Classes+openWith)) k.SetValue(ProgId,new byte[0],RegistryValueKind.None);
                } else {
                    Remove(key); Remove(named);
                    using (var k=Registry.CurrentUser.OpenSubKey(Classes+openWith,true)) if(k!=null) k.DeleteValue(ProgId,false);
                }
            }
            if (enable) {
                Value(ProgId,null,"轻档压缩包");
                Value(ProgId+@"\DefaultIcon",null,exe+",0");
                Value(ProgId+@"\shell\open\command",null,exe+" \"%1\"");
            } else Remove(ProgId);
            SHChangeNotify(0x08000000,0,IntPtr.Zero,IntPtr.Zero);
        }
    }
}
