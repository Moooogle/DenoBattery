using System.Net.Http;
using System.Security.Cryptography;
#if NETFRAMEWORK
using System.Drawing;
using System.Windows.Forms;
#endif

namespace DenoBattery;

sealed partial class UpdateFeed
{
    // The normal updater must still require a newer version. This operation
    // can only fill empty slots beside the exact executable in a signed release.
    internal static async Task RepairStartup(string root, IProgress<UpdateProgress> progress,
        CancellationToken token, HttpClient? client=null)
    {
        using var own=client==null ? Client() : null;
        var http=client ?? own!;
        string github=$"https://github.com/Moooogle/DenoBattery/releases/download/v{Current}/stable.txt";
        UpdateFeed? feed=null;
        foreach (string url in new[]{Host+"/stable.txt",github,Accelerator+github})
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var signed=await UpdateTransfer.Fetch(http,url,MaxFeed,12,null,token).ConfigureAwait(false);
                var candidate=Verify(signed);
                if (candidate.Version!=Current || candidate.mirror!="DenoBattery" || candidate.files==null) continue;
                candidate.Route=UpdateTransfer.Route(url);
                feed=candidate;
                break;
            }
            catch (Exception ex) when (UpdateTransfer.CanRetry(ex) || ex is FormatException or System.Runtime.Serialization.SerializationException)
            { token.ThrowIfCancellationRequested(); }
        }
        if (feed?.files==null) throw new InvalidDataException();
        var entries=feed.files.Where(f=>LaunchDiagnostics.IsStartupFile(f.name)).ToArray();
        var exe=feed.files.Single(f=>f.name==PortableUpdate.Exe);
        string Local(FileEntry f)=>Path.Combine(root,f.name);
        void CheckExisting()
        {
            if ((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0) throw new IOException();
            PortableUpdate.CheckDirectory(root);
            if (!exe.Matches(Local(exe)) || entries.Any(f=>File.Exists(Local(f)) && !f.Matches(Local(f))))
                throw new CryptographicException();
        }
        CheckExisting();
        var staged=new Dictionary<FileEntry,string>();
        try
        {
            foreach (var f in entries.Where(f=>!File.Exists(Local(f))))
            {
                var packed=await feed.FetchAsset(http,f.Asset(Current),f.packed,f.VerifyPacked,
                    progress,token,false,null,f.name).ConfigureAwait(false);
                var bytes=f.Extract(packed);
                token.ThrowIfCancellationRequested();
                string temp=Path.Combine(root,".deno-"+Guid.NewGuid().ToString("N")+".tmp");
                using var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                staged.Add(f,temp);
                stream.Write(bytes,0,bytes.Length);
            }
            CheckExisting();
            foreach (var item in staged)
                if ((File.GetAttributes(item.Value)&FileAttributes.ReparsePoint)!=0 || !item.Key.Matches(item.Value))
                    throw new CryptographicException();
            token.ThrowIfCancellationRequested();
            // Same-directory moves never expose partially written libraries.
            // If another process creates a file first, leave that file alone.
            foreach (var item in staged) File.Move(item.Value,Local(item.Key));
            CheckExisting();
            LaunchDiagnostics.CheckFiles(root);
        }
        finally
        {
            foreach (string path in staged.Values)
                try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}

#if NETFRAMEWORK
static partial class LaunchDiagnostics
{
    // Use only framework controls until the renderer has been restored.
    internal static bool RepairDialog(string root,bool en)
    {
        string T(string zh,string english)=>en ? english : zh;
        using var font=new Font("Segoe UI",10);
        using var form=new Form {
            Text=T("电乃 · 启动文件缺失","Deno · Missing startup files"),Font=font,
            FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
            AutoScaleMode=AutoScaleMode.Dpi,AutoScaleDimensions=new SizeF(96,96),
            ClientSize=new Size(454,192),StartPosition=FormStartPosition.CenterScreen
        };
        var info=new Label { Left=20,Top=16,Width=414,Height=92,Text=T(
            "电乃缺少启动所需的文件。可以完整解压下载的 ZIP，或选择在线修复。修复只下载并校验当前版本缺少的组件，不会替换已有文件。",
            "Deno needs additional files to start. Extract the entire ZIP or choose Repair online to download and verify missing components for this version. Existing files will stay untouched.") };
        var bar=new ProgressBar {Left=20,Top=110,Width=414,Height=8,Visible=false};
        var close=new Button {Left=184,Top=138,Width=104,Height=36,Text=T("退出","Exit")};
        var repair=new Button {Left=298,Top=138,Width=136,Height=36,Text=T("在线修复","Repair online")};
        using var cancel=new CancellationTokenSource();
        bool busy=false,success=false;
        form.Controls.AddRange([info,bar,close,repair]);
        close.Click+=(_,_)=>form.Close();
        form.FormClosing+=(_,e)=> {
            if (!busy) return;
            e.Cancel=true;
            cancel.Cancel();
            close.Enabled=false;
        };
        repair.Click+=async (_,_)=>{
            busy=true;
            repair.Enabled=false;
            close.Text=T("取消","Cancel");
            info.Text=T("正在核对版本和更新签名…","Verifying the version and signature…");
            var progress=new Progress<UpdateProgress>(p=>{
                if (!busy || form.IsDisposed) return;
                bar.Visible=true;
                bar.Value=p.Percent;
                info.Text=T("正在修复启动文件","Restoring startup files")+"\r\n"+p.File+"  "+p.Percent+"%";
            });
            try
            {
                await Task.Run(()=>UpdateFeed.RepairStartup(root,progress,cancel.Token));
                success=true;
            }
            catch (Exception)
            {
                info.Text=T("无法安全补齐文件。请把官方 Windows x64 压缩包完整解压到新文件夹，再打开 DenoBattery.exe。",
                    "Repair could not finish safely. Extract the entire official Windows x64 ZIP to a new folder and open DenoBattery.exe there.");
                bar.Visible=false;
                repair.Text=T("重试","Retry");
                repair.Enabled=true;
                close.Text=T("退出","Exit");
            }
            finally { busy=false; }
            if (success || cancel.IsCancellationRequested) form.Close();
        };
        form.ShowDialog();
        return success && !cancel.IsCancellationRequested;
    }
}
#endif
