using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QingArchive {
    internal sealed class MainWindow : Form {
        readonly Color ink=Color.FromArgb(23,48,54), accent=Color.FromArgb(15,105,95);
        readonly Label title=new Label(), subtitle=new Label(), empty=new Label();
        readonly ToolStripStatusLabel status=new ToolStripStatusLabel();
        readonly ToolStripProgressBar progress=new ToolStripProgressBar();
        readonly ListView table=new ListView();
        readonly FlowLayoutPanel actions=new FlowLayoutPanel();
        readonly Button open=new Button(), create=new Button(), all=new Button(), selected=new Button(), here=new Button(), named=new Button(), settings=new Button();
        readonly ContextMenuStrip creation=new ContextMenuStrip(), options=new ContextMenuStrip();
        readonly ToolStripMenuItem explorer=new ToolStripMenuItem("启用资源管理器右键菜单");
        readonly string[] arguments;
        string archive;
        bool busy;
        public MainWindow(string[] args) {
            arguments=args;
            Text="轻档 · 压缩管理器";
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font=new Font("Microsoft YaHei UI",9F);
            AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(960,560); MinimumSize=new Size(840,400);
            BackColor=Color.White;
            var header=new Panel{Dock=DockStyle.Top, Height=106, BackColor=ink,Padding=new Padding(22,15,22,13)};
            title.Text="轻档"; title.Dock=DockStyle.Fill; title.TextAlign=ContentAlignment.MiddleLeft;
            title.Font=new Font(Font.FontFamily,19,FontStyle.Bold); title.ForeColor=Color.White;
            title.AutoEllipsis=true;
            subtitle.Text="ZIP  /  7z  /  RAR"; subtitle.Dock=DockStyle.Bottom; subtitle.Height=26;
            subtitle.ForeColor=Color.FromArgb(177,217,211); subtitle.TextAlign=ContentAlignment.MiddleLeft; subtitle.AutoEllipsis=true;
            header.Controls.Add(title); header.Controls.Add(subtitle);
            actions.Dock=DockStyle.Top; actions.AutoSize=true; actions.AutoSizeMode=AutoSizeMode.GrowAndShrink;
            actions.Padding=new Padding(16,12,8,8); actions.WrapContents=true;
            Configure(open,"打开压缩包",true); Configure(create,"新建压缩包 ▾",false);
            Configure(all,"全部解压…",false); Configure(selected,"解压所选…",false);
            Configure(here,"解压到当前文件夹",false); Configure(named,"解压到同名文件夹",false);
            Configure(settings,"设置 ▾",false);
            var body=new Panel{Dock=DockStyle.Fill,Padding=new Padding(18,2,18,12)};
            table.Dock=DockStyle.Fill; table.View=View.Details; table.FullRowSelect=true; table.HideSelection=false;
            table.BorderStyle=BorderStyle.FixedSingle; table.MultiSelect=true;
            table.Columns.Add("包内路径",375); table.Columns.Add("类型",72); table.Columns.Add("原始大小",98,HorizontalAlignment.Right);
            table.Columns.Add("修改时间",150); table.Columns.Add("CRC-32",96);
            table.Resize+=delegate { table.Columns[0].Width=Math.Max(150,table.ClientSize.Width-441); };
            table.SelectedIndexChanged+=delegate { UpdateButtons(); };
            empty.Dock=DockStyle.Fill; empty.TextAlign=ContentAlignment.MiddleCenter; empty.ForeColor=ink;
            empty.Font=new Font(Font.FontFamily,12);
            empty.Text="将压缩包拖到这里查看内容\r\n\r\n也可以拖入文件或文件夹来创建压缩包";
            body.Controls.Add(table); body.Controls.Add(empty); empty.BringToFront();
            var bar=new StatusStrip{SizingGrip=false,BackColor=Color.FromArgb(239,245,244),Padding=new Padding(16,3,16,3)};
            status.Spring=true; status.TextAlign=ContentAlignment.MiddleLeft; status.Text="就绪"; status.ForeColor=ink;
            progress.Style=ProgressBarStyle.Marquee; progress.Visible=false;
            bar.Items.Add(status); bar.Items.Add(progress);
            Controls.Add(body); Controls.Add(actions); Controls.Add(header); Controls.Add(bar);
            creation.Items.Add("选择文件…",null,delegate { ChooseFiles(); });
            creation.Items.Add("选择文件夹…",null,delegate { ChooseFolder(); });
            options.Items.Add(explorer); options.Opening+=delegate { explorer.Checked=ExplorerMenu.Enabled; };
            explorer.Click+=delegate {
                try { bool enable=!ExplorerMenu.Enabled; ExplorerMenu.SetEnabled(enable);
                    status.Text=enable?"已启用右键菜单。可在 Windows 的“打开方式”中选择轻档。":"已关闭轻档右键菜单。";
                } catch(Exception ex) { ShowError(ex); }
            };
            open.Click+=delegate { ChooseArchive(); };
            create.Click+=delegate { creation.Show(create,0,create.Height); };
            all.Click+=delegate { ChooseDestination(false); }; selected.Click+=delegate { ChooseDestination(true); };
            here.Click+=async delegate { await ExtractTo(Path.GetDirectoryName(archive),null); };
            named.Click+=async delegate { await ExtractToNamedFolder(); };
            settings.Click+=delegate { options.Show(settings,0,settings.Height); };
            AllowDrop=true; DragEnter+=delegate(object sender,DragEventArgs e) {
                e.Effect=!busy && e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
            };
            DragDrop+=async delegate(object sender,DragEventArgs e) {
                if (busy) return;
                var paths=(string[])e.Data.GetData(DataFormats.FileDrop);
                if (paths.Length==1 && File.Exists(paths[0]) && ArchiveJobs.Supported(paths[0])) await OpenArchive(paths[0]);
                else CreateFrom(paths);
            };
            KeyPreview=true; KeyDown+=delegate(object sender,KeyEventArgs e) {
                if (busy) return;
                if (e.Control && e.KeyCode==Keys.O) { e.SuppressKeyPress=true; ChooseArchive(); }
                if (e.Control && e.KeyCode==Keys.A && table.Focused) { foreach(ListViewItem item in table.Items) item.Selected=true; e.SuppressKeyPress=true; }
            };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) { if (busy) { e.Cancel=true; status.Text="正在处理，请等待操作结束。"; } };
            Shown+=async delegate {
                try { ExplorerMenu.UpgradeRegisteredMenus(); }
                catch (Exception ex) { status.Text="右键菜单更新失败："+ex.Message; }
                if (arguments.Length==1) await OpenArchive(arguments[0]);
                else if(arguments.Length==2 && arguments[0]=="--create") CreateFrom(new[]{arguments[1]});
            };
            UpdateButtons();
        }
        void Configure(Button button,string label,bool primary) {
            button.Text=label; button.AutoSize=true; button.Height=34;
            button.Padding=new Padding(9,2,9,2); button.Margin=new Padding(0,0,7,0);
            button.FlatStyle=FlatStyle.Flat; button.FlatAppearance.BorderColor=Color.FromArgb(201,217,214);
            button.BackColor=primary?accent:Color.White; button.ForeColor=primary?Color.White:ink;
            actions.Controls.Add(button);
        }
        void UpdateButtons() {
            open.Enabled=create.Enabled=settings.Enabled=!busy;
            all.Enabled=here.Enabled=named.Enabled=!busy && archive!=null;
            selected.Enabled=all.Enabled && table.SelectedItems.Count>0;
        }
        void ShowError(Exception ex) {
            status.Text="操作未完成";
            MessageBox.Show(this,ex.Message,"轻档",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
        async Task Work(string message, Func<Task<string>> job) {
            if (busy) return;
            busy=true; UpdateButtons(); progress.Visible=true; status.Text=message;
            try { status.Text=await job(); }
            catch(Exception ex) { ShowError(ex); }
            finally { busy=false; progress.Visible=false; UpdateButtons(); }
        }
        static string SizeText(long size) {
            if(size<1024) return size+" B";
            double n=size; var units=new[]{"KiB","MiB","GiB","TiB","PiB"}; int i=0;
            n/=1024; while(n>=1024 && i<units.Length-1) {n/=1024;i++;}
            return n.ToString("0.##")+" "+units[i];
        }
        void Display(string path,List<Entry> entries) {
            table.BeginUpdate();
            try {
                table.Items.Clear();
                foreach (var e in entries) {
                    var row=new ListViewItem(new[]{e.Name,e.Directory?"文件夹":e.Encrypted?"加密文件":"文件",
                        e.Directory?"":SizeText(e.Size),e.Modified.HasValue?e.Modified.Value.ToString("yyyy-MM-dd HH:mm"):"",
                        e.Crc.HasValue?e.Crc.Value.ToString("X8"):""}) {Tag=e};
                    table.Items.Add(row);
                }
            } finally { table.EndUpdate(); }
            archive=path; title.Text=Path.GetFileName(path); subtitle.Text=path; Text=title.Text+" · 轻档";
            empty.Visible=entries.Count==0; if(empty.Visible) empty.Text="这是一个空压缩包";
        }
        async Task OpenArchive(string input) {
            await Work("正在读取目录…",async delegate {
                var path=Path.GetFullPath(input);
                var entries=await Task.Run(()=>ArchiveJobs.List(path)); Display(path,entries);
                return entries.Count+" 个条目";
            });
        }
        void ChooseArchive() {
            using (var dlg=new OpenFileDialog{Title="打开压缩包",Filter="压缩包 (*.zip;*.7z;*.rar)|*.zip;*.7z;*.rar"})
                if(dlg.ShowDialog(this)==DialogResult.OK) { var ignored=OpenArchive(dlg.FileName); }
        }
        void ChooseFiles() {
            using(var dlg=new OpenFileDialog{Title="选择要压缩的文件",Multiselect=true})
                if(dlg.ShowDialog(this)==DialogResult.OK) CreateFrom(dlg.FileNames);
        }
        void ChooseFolder() {
            using(var dlg=new FolderBrowserDialog{Description="选择要压缩的文件夹",ShowNewFolderButton=false})
                if(dlg.ShowDialog(this)==DialogResult.OK) CreateFrom(new[]{dlg.SelectedPath});
        }
        async void CreateFrom(string[] sources) {
            if(sources.Length==0) return;
            string output;
            using(var dlg=new SaveFileDialog{Title="创建压缩包",Filter="ZIP 压缩包 (*.zip)|*.zip|7z 压缩包 (*.7z)|*.7z",
                InitialDirectory=Path.GetDirectoryName(sources[0]),FileName=Directory.Exists(sources[0])?Path.GetFileName(sources[0]):Path.GetFileNameWithoutExtension(sources[0]),
                AddExtension=true,OverwritePrompt=false}) {
                if(dlg.ShowDialog(this)!=DialogResult.OK) return;
                output=dlg.FileName;
                if (!new[]{".zip",".7z"}.Contains(Path.GetExtension(output),StringComparer.OrdinalIgnoreCase))
                    output+=dlg.FilterIndex==2?".7z":".zip";
            }
            await Work("正在压缩…",async delegate {
                await Task.Run(()=>ArchiveJobs.Create(sources,output));
                Display(output,await Task.Run(()=>ArchiveJobs.List(output))); return "已创建 "+output;
            });
        }
        async void ChooseDestination(bool onlySelected) {
            var selection=onlySelected?table.SelectedItems.Cast<ListViewItem>().Select(x=>(Entry)x.Tag).ToArray():null;
            using(var dlg=new FolderBrowserDialog{Description="选择解压目标文件夹，同名文件会自动跳过。",SelectedPath=Path.GetDirectoryName(archive)})
                if(dlg.ShowDialog(this)==DialogResult.OK) await ExtractTo(dlg.SelectedPath,selection);
        }
        async Task ExtractTo(string folder,Entry[] selection) {
            await Work("正在解压并校验…",async delegate {
                var result=await Task.Run(()=>ArchiveJobs.Extract(archive,folder,selection));
                return result+"  "+folder;
            });
        }
        async Task ExtractToNamedFolder() {
            try { await ExtractTo(ArchiveJobs.NamedExtractionFolder(archive),null); }
            catch (IOException ex) { ShowError(ex); }
        }
    }
    internal static class Program {
        [STAThread] static int Main(string[] args) {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length==2 && (args[0]=="--here" || args[0]=="--named-folder")) {
                try {
                    var archive=Path.GetFullPath(args[1]);
                    var folder=args[0]=="--here" ? Path.GetDirectoryName(archive) : ArchiveJobs.NamedExtractionFolder(archive);
                    Task.Run(()=>ArchiveJobs.Extract(archive,folder,null)).GetAwaiter().GetResult();
                    return 0;
                } catch (Exception ex) {
                    MessageBox.Show(ex.Message,"轻档 · 解压失败",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                    return 1;
                }
            }
            Application.Run(new MainWindow(args));
            return 0;
        }
    }
}
