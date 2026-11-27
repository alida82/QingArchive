using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace QingArchive {
    // Vtable order and GUIDs follow the 7-Zip SDK (IStream.h and IArchive.h).
    [ComVisible(true), Guid("23170F69-40C1-278A-0000-000300030000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IInput {
        [PreserveSig] int Read(IntPtr data, uint size, IntPtr done);
        [PreserveSig] int Seek(long offset, uint origin, IntPtr position);
    }
    [ComVisible(true), Guid("23170F69-40C1-278A-0000-000300020000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOutput {
        [PreserveSig] int Write(IntPtr data, uint size, IntPtr done);
    }
    [ComVisible(true), Guid("23170F69-40C1-278A-0000-000600200000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IExtract {
        [PreserveSig] int SetTotal(ulong total);
        [PreserveSig] int SetCompleted(IntPtr value);
        [PreserveSig] int GetStream(uint index, [MarshalAs(UnmanagedType.Interface)] out IOutput stream, int mode);
        [PreserveSig] int PrepareOperation(int mode);
        [PreserveSig] int SetOperationResult(int result);
    }
    [ComImport, Guid("23170F69-40C1-278A-0000-000600600000"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IArchive {
        [PreserveSig] int Open(IInput stream, IntPtr maxCheck, IntPtr callback);
        [PreserveSig] int Close();
        [PreserveSig] int GetNumberOfItems(out uint count);
        [PreserveSig] int GetProperty(uint index, uint property, out Property value);
        [PreserveSig] int Extract([In, MarshalAs(UnmanagedType.LPArray, SizeParamIndex=1)] uint[] indices, uint count, int test, IExtract callback);
    }
    [StructLayout(LayoutKind.Explicit, Size=24)]
    struct Property {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public long Number;
        [FieldOffset(8)] public IntPtr Pointer;
    }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class Input : IInput {
        readonly FileStream file;
        readonly byte[] buffer = new byte[131072];
        public Input(FileStream file) { this.file = file; }
        public int Read(IntPtr data, uint size, IntPtr done) {
            int n = file.Read(buffer, 0, (int)Math.Min(size, (uint)buffer.Length));
            Marshal.Copy(buffer, 0, data, n);
            if (done != IntPtr.Zero) Marshal.WriteInt32(done, n);
            return 0;
        }
        public int Seek(long offset, uint origin, IntPtr position) {
            long n = file.Seek(offset, (SeekOrigin)origin);
            if (position != IntPtr.Zero) Marshal.WriteInt64(position, n);
            return 0;
        }
    }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class Output : IOutput, IDisposable {
        readonly FileStream file;
        readonly byte[] buffer = new byte[131072];
        public Output(string path) { file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
        public int Write(IntPtr data, uint size, IntPtr done) {
            int n = (int)Math.Min(size, (uint)buffer.Length);
            Marshal.Copy(data, buffer, 0, n);
            file.Write(buffer, 0, n);
            if (done != IntPtr.Zero) Marshal.WriteInt32(done, n);
            return 0;
        }
        public void Dispose() { file.Dispose(); }
    }
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class ExtractCallback : IExtract, IDisposable {
        readonly Dictionary<uint,string> files;
        Output current;
        internal string Error;
        internal HashSet<uint> Verified = new HashSet<uint>();
        uint currentIndex;
        int currentMode;
        internal ExtractCallback(Dictionary<uint,string> files) { this.files = files; }
        public int SetTotal(ulong total) { return 0; }
        public int SetCompleted(IntPtr value) { return 0; }
        public int GetStream(uint index, out IOutput stream, int mode) {
            Dispose();
            stream = null;
            currentIndex = index;
            currentMode = mode;
            string path;
            if (mode == 0 && files.TryGetValue(index, out path)) {
                current = new Output(path);
                stream = current;
            }
            return 0;
        }
        public int PrepareOperation(int mode) { return 0; }
        public int SetOperationResult(int result) {
            Dispose();
            if (result != 0) Error = result == 3 ? "CRC 校验失败，文件可能已损坏。" : "解码失败，文件可能损坏、加密或缺少分卷（错误 " + result + "）。";
            else if (currentMode == 0) Verified.Add(currentIndex);
            return 0;
        }
        public void Dispose() { if (current != null) { current.Dispose(); current = null; } }
    }

    internal sealed class Entry {
        public uint Index;
        public string Name;
        public bool Directory, Encrypted, Special;
        public long Size;
        public DateTime? Modified;
        public uint? Crc;
    }

    internal sealed class ArchiveReader : IDisposable {
        [DllImport("kernel32", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
        [DllImport("kernel32", CharSet=CharSet.Ansi, ExactSpelling=true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("ole32")] static extern int PropVariantClear(ref Property value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int Factory(ref Guid format, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IArchive archive);
        static readonly Factory Create = Load();
        static Factory Load() {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"engine","7z.dll");
            IntPtr dll = LoadLibraryEx(path, IntPtr.Zero, 0x00001100);
            if (dll == IntPtr.Zero) throw new IOException("无法加载压缩引擎：" + path);
            return (Factory)Marshal.GetDelegateForFunctionPointer(GetProcAddress(dll,"CreateObject"), typeof(Factory));
        }
        FileStream file;
        IArchive archive;
        public readonly List<Entry> Entries = new List<Entry>();
        public ArchiveReader(string path) {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            string[] formats;
            switch (ext) {
                case ".zip": formats = new[]{"01"}; break;
                case ".7z": formats = new[]{"07"}; break;
                case ".rar": formats = new[]{"CC","03"}; break;
                default: throw new IOException("请选择 ZIP、7z 或 RAR 压缩包。");
            }
            try {
                file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var input = new Input(file);
                foreach (var format in formats) {
                    Guid id = new Guid("23170F69-40C1-278A-1000-000110"+format+"0000"), iid = typeof(IArchive).GUID;
                    Check(Create(ref id, ref iid, out archive));
                    file.Position = 0;
                    if (archive.Open(input, IntPtr.Zero, IntPtr.Zero) == 0) break;
                    Release();
                }
                if (archive == null) throw new IOException("无法读取压缩包。请检查格式、文件完整性，以及文件名是否经过加密。");
                uint count;
                Check(archive.GetNumberOfItems(out count));
                for (uint i=0; i<count; i++) {
                    long? time = Num(i,12), crc = Num(i,19);
                    var entry = new Entry { Index=i, Name=(Str(i,3) ?? "").Replace('/','\\'), Directory=Num(i,6).GetValueOrDefault()!=0,
                        Size=Num(i,7).GetValueOrDefault(), Encrypted=Num(i,15).GetValueOrDefault()!=0, Crc=crc.HasValue?(uint?)crc.Value:null };
                    if (time.HasValue && time.Value > 0 && time.Value < 2650467743999999999L) entry.Modified=DateTime.FromFileTimeUtc(time.Value).ToLocalTime();
                    entry.Special=(Num(i,9).GetValueOrDefault() & 1024)!=0 || (Num(i,53).GetValueOrDefault() & 0xf000)==0xa000
                        || Str(i,54)!=null || Str(i,90)!=null || Str(i,95)!=null || Num(i,21).GetValueOrDefault()!=0 || Num(i,63).GetValueOrDefault()!=0;
                    Entries.Add(entry);
                }
                GC.KeepAlive(input);
            } catch { Dispose(); throw; }
        }
        static void Check(int result) { if (result != 0) throw new IOException("压缩引擎错误 0x"+result.ToString("X8")); }
        long? Num(uint i,uint key) {
            Property p; Check(archive.GetProperty(i,key,out p));
            try {
                switch (p.Type) {
                    case 11: return (short)p.Number;
                    case 19: return (uint)p.Number;
                    case 21: case 64: return p.Number;
                    default: return null;
                }
            } finally { PropVariantClear(ref p); }
        }
        string Str(uint i,uint key) {
            Property p; Check(archive.GetProperty(i,key,out p));
            try { return p.Type==8 && p.Pointer!=IntPtr.Zero ? Marshal.PtrToStringBSTR(p.Pointer) : null; }
            finally { PropVariantClear(ref p); }
        }
        public void Decode(Dictionary<uint,string> files) {
            if (files.Count == 0) return;
            var ids = files.Keys.OrderBy(x=>x).ToArray();
            using (var cb = new ExtractCallback(files)) {
                int result=archive.Extract(ids,(uint)ids.Length,0,cb);
                if (cb.Error!=null) throw new IOException(cb.Error);
                Check(result);
                if (!cb.Verified.IsSupersetOf(ids)) throw new IOException("部分文件缺少解码完成记录。");
            }
        }
        void Release() { if (archive!=null) { archive.Close(); Marshal.FinalReleaseComObject(archive); archive=null; } }
        public void Dispose() { Release(); if (file!=null) file.Dispose(); }
    }
}
