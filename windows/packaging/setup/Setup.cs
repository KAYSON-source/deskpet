using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows.Forms;
[assembly:AssemblyTitle("Tufty Setup")]
[assembly:AssemblyCompany("Tufty")]
[assembly:AssemblyProduct("Tufty")]
[assembly:AssemblyDescription("Tufty VERSION_LABEL x64 - Current user")]
[assembly:AssemblyVersion("FILE_VERSION")]
[assembly:AssemblyFileVersion("FILE_VERSION")]
[assembly:AssemblyInformationalVersion("VERSION_LABEL")]
static class Setup {
    const string Title = "Tufty VERSION_LABEL · x64";
    [STAThread]
    static int Main() {
        string folder = null;
        string temp = null;
        try {
            if (!Environment.Is64BitOperatingSystem) throw new PlatformNotSupportedException("此安装包需要 64 位 Windows。");
            string destination = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Tufty");
            if (MessageBox.Show("仅为当前用户安装 Tufty VERSION_LABEL？\r\n\r\n" + destination + "\r\n\r\n请先退出 Tufty。将创建桌面和开始菜单快捷方式。建议先备份桌宠存档。\r\n此候选版未签名，仅供预览测试。", Title,
                MessageBoxButtons.OKCancel,MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) != DialogResult.OK) return 1602;
            if(Process.GetProcessesByName("Tufty").Length != 0) throw new InvalidOperationException("请先手动退出正在运行的 Tufty。");
            folder = Path.Combine(Path.GetTempPath(), "Tufty-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            temp = Path.Combine(folder, "Tufty.msi");
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("Tufty.msi"))
            using (var file = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                input.CopyTo(file);
            using(var file = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read))
            using(var hash = SHA256.Create()) {
                if (BitConverter.ToString(hash.ComputeHash(file)).Replace("-","") != "MSIHASH") throw new InvalidDataException("安装文件校验失败。");
            }
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"), "/i \""+temp+"\" /passive /norestart");
            start.UseShellExecute = false;
            start.WorkingDirectory = folder;
            using (Process install = Process.Start(start)) {
                install.WaitForExit();
                int code = install.ExitCode;
                if (code == 0 || code == 3010)
                    MessageBox.Show("安装完成。请从桌面或开始菜单打开 Tufty。"+(code==3010?"\r\n系统提示需要重启，方便时请自行重启。":""),Title);
                else if (code != 1602)
                    MessageBox.Show("Windows Installer 未完成安装，返回代码 "+code+"。",Title,MessageBoxButtons.OK,MessageBoxIcon.Error);
                return code;
            }
        } catch(Exception e) {
            MessageBox.Show(e.Message,Title,MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1603;
        } finally {
            try { if(temp!=null) File.Delete(temp); if(folder!=null) Directory.Delete(folder,false); } catch(IOException){} catch(UnauthorizedAccessException){}
        }
    }
}
