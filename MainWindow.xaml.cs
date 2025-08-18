using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Forms;
using MessageBox = System.Windows.Forms.MessageBox;
using Path = System.IO.Path;

namespace FileExtensionDetetor
{
    public struct AllFileResult
    {
        public double Percent;
        public string FileType;
        public string Extension;
        public int Points;
    }
    public class FileResult
    {
        public FileResult()
        {
            this.ShowDetails = new ObservableCollection<FileResultDetail>();
        }
        public double Percent { get; set; }
        public string FileType { get; set; }

        public ObservableCollection<FileResultDetail> ShowDetails { get; set; }
    }
    public class FileResultDetail
    {
        public string Extension { get; set; }
        public int Points { get; set; }
    }
    public class FileTypeInfo
    {
        public FileTypeInfo()
        {
            this.ShowResult = new ObservableCollection<FileResult>();
        }
        public ObservableCollection<FileResult> ShowResult { get; set; }
        public string FilePath { get; set; }
    }
    public static class TrIDHelper
    {
        // 常量定义
        public const int TRID_GET_RES_NUM = 1;
        public const int TRID_GET_RES_FILETYPE = 2;
        public const int TRID_GET_RES_FILEEXT = 3;
        public const int TRID_GET_RES_POINTS = 4;
        public const int TRID_GET_VER = 1001;
        public const int TRID_GET_DEFSNUM = 1004;

        // 缓冲区大小（根据文档至少4KB）
        private const int BUFFER_SIZE = 4096;

        // 特殊值表示成功（根据文档分析）
        private const int TRID_FAILED = 0;

        private static byte[] temp = new byte[BUFFER_SIZE];
        // --- 安全的P/Invoke声明 ---

        [DllImport("TrIDLib.dll", CharSet = CharSet.Ansi, CallingConvention = CallingConvention.StdCall)]
        private static extern int TrID_LoadDefsPack(string path);

        [DllImport("TrIDLib.dll", CharSet = CharSet.Ansi, CallingConvention = CallingConvention.StdCall)]
        private static extern int TrID_SubmitFileA(string filename);

        [DllImport("TrIDLib.dll", CallingConvention = CallingConvention.StdCall)]
        private static extern int TrID_Analyze();

        [DllImport("TrIDLib.dll", CharSet = CharSet.Ansi, CallingConvention = CallingConvention.StdCall)]
        private static extern int TrID_GetInfo(int infoType, int infoIdx, [Out] byte[] GetInfo);

        // --- 诊断和状态方法 ---
        public static void LoadDefinitions(string defsPath)
        {
            // 规范化路径
            defsPath = Path.GetFullPath(defsPath);

            // 确保路径以目录分隔符结尾
            if (!defsPath.EndsWith(Path.DirectorySeparatorChar.ToString()))
                defsPath += Path.DirectorySeparatorChar;

            // 加载定义
            int result = TrID_LoadDefsPack(defsPath);
            if (result <= 0)
            {
                throw new Exception($"无法加载TrID定义 (返回值: {result})。路径: {defsPath}");
            }
        }

        // 安全获取字符串信息
        private static string GetStringInfoSafe(int infoType, int infoIdx)
        {
            byte[] buffer = new byte[BUFFER_SIZE];
            int result = TrID_GetInfo(infoType, infoIdx, buffer);

            if (result <= 0) return string.Empty;

            // 找到第一个空字符的位置
            int length = 0;
            while (length < buffer.Length && buffer[length] != 0)
            {
                ++length;
            }

            return Encoding.ASCII.GetString(buffer, 0, length);
        }

        public static AllFileResult[] IdentifyFile(string filePath)
        {
            // 提交文件
            int submitResult = TrID_SubmitFileA(filePath);
            if (submitResult == 0)
                throw new Exception($"提交文件失败: {filePath} (返回值: {submitResult})");

            // 分析文件
            int analyzeResult = TrID_Analyze();
            if (analyzeResult == TRID_FAILED)
                throw new Exception($"文件分析失败: {filePath} (返回值: {analyzeResult})");

            // 获取结果数量
            int numResults = TrID_GetInfo(TRID_GET_RES_NUM, 0, temp);
            if (numResults <= 0) return Array.Empty<AllFileResult>();

            // 处理结果
            AllFileResult[] results = new AllFileResult[numResults];
            int TotalPoints = 0;
            for (int i = 0; i < numResults; ++i)
            {
                results[i].FileType = GetStringInfoSafe(TRID_GET_RES_FILETYPE, i + 1);
                results[i].Extension = GetStringInfoSafe(TRID_GET_RES_FILEEXT, i + 1);
                results[i].Points = TrID_GetInfo(TRID_GET_RES_POINTS, i + 1, temp);
                TotalPoints += results[i].Points;
            }
            for (int i = 0; i < numResults; ++i)
            {
                results[i].Percent = Math.Round((double)results[i].Points / TotalPoints * 100, 2);
            }
            return results;
        }
    }
    public partial class MainWindow : Window
    {
        public ObservableCollection<FileTypeInfo> Files = new ObservableCollection<FileTypeInfo>();
        public static bool FileIsExist(ref string basePath, string fileName, string fileType)
        {
            string filePath = basePath + fileName;
            if (!File.Exists(filePath))
            {
                MessageBox.Show($"文件: {filePath} 不存在!\n请指定文件位置.", filePath);
                OpenFileDialog fdlg = new OpenFileDialog();
                fdlg.Title = "打开文件";
                fdlg.Filter = fileType;
                if (fdlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    basePath = Path.GetDirectoryName(fdlg.FileName);
                }
                else
                {
                    return false;
                }
                if (!File.Exists(fdlg.FileName))
                {
                    MessageBox.Show($"文件: {fdlg.FileName} 不存在!\n请检查文件位置.", filePath);
                    return false;
                }
            }
            return true;
        }
        
        public MainWindow()
        {
            InitializeComponent();
            string basePath = AppDomain.CurrentDomain.BaseDirectory;
            if (!File.Exists("TrIDLib.dll"))
            {
                MessageBox.Show("TrIDLib.dll 文件不存在，请将其放在应用程序目录下。");
                this.Close();
                Environment.Exit(0);
                return;
            }
            if (!FileIsExist(ref basePath, "triddefs.trd", "TrID Definitions (*.trd)|*.trd")) { 
                this.Close();
                Environment.Exit(0);
                return;
            }
            TrIDHelper.LoadDefinitions(basePath);
            this.AllFiles.ItemsSource = Files;
        }
        public void DoActionFunc(FileTypeInfo item)
        {
            try
            {
                if (!File.Exists(item.FilePath))
                {
                    MessageBox.Show($"文件不存在: {Path.GetFileName(item.FilePath)}");
                    return;
                }
                AllFileResult[] results = TrIDHelper.IdentifyFile(item.FilePath);
                item.ShowResult.Clear();
                if (results.Length == 0)
                {
                    MessageBox.Show($"无法识别文件类型: {Path.GetFileName(item.FilePath)}, 可能是文本文件.");
                    return;
                }
                foreach (AllFileResult r in results)
                {
                    FileResultDetail fileResultDetail = new FileResultDetail
                    {
                        Extension = r.Extension,
                        Points = r.Points
                    };
                    FileResult fileResult = new FileResult
                    {
                        Percent = r.Percent,
                        FileType = r.FileType,
                    };
                    fileResult.ShowDetails.Add(fileResultDetail);
                    item.ShowResult.Add(fileResult);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("文件识别失败！\n错误: {ex.Message}", ex.Message);
            }
        }

        private void mainwindow_Drop(object sender, System.Windows.DragEventArgs e)
        {
            try
            {
                foreach (var path in ((System.Array)e.Data.GetData(System.Windows.Forms.DataFormats.FileDrop)))
                {
                    if (Directory.Exists(path.ToString()))
                    {
                        ProcessDirectory(path.ToString());
                    }
                    else if (File.Exists(path.ToString()))
                    {
                        ProcessFile(path.ToString());
                    }
                    else
                    {
                        System.Windows.Forms.MessageBox.Show($"路径不存在: {path}");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Windows.Forms.MessageBox.Show(ex.Message);
            }

        }

        private void ProcessDirectory(string targetDirectory)
        {
            string[] fileEntries = Directory.GetFiles(targetDirectory);
            foreach (string fileName in fileEntries)
            {
                ProcessFile(fileName);
            }

            // 递归处理子目录
            string[] subdirectoryEntries = Directory.GetDirectories(targetDirectory);
            foreach (string subdirectory in subdirectoryEntries)
            {
                ProcessDirectory(subdirectory);
            }
        }

        private void ProcessFile(string v)
        {
            FileTypeInfo fileInfo = new FileTypeInfo
            {
                FilePath = v
            };
            Files.Add(fileInfo);
        }

        private void detect_Click(object sender, RoutedEventArgs e)
        {
            foreach (var item in Files)
            {
                DoActionFunc(item);
            }
        }

        private void DeleteFile_Click(object sender, RoutedEventArgs e)
        {
            FileTypeInfo fileTypeInfo = this.AllFiles.SelectedItem as FileTypeInfo;
            if (fileTypeInfo == null)
            {
                MessageBox.Show("请选择一个文件进行删除");
                return;
            }
            Files.Remove(fileTypeInfo);
        }

        private void ClearFile_Click(object sender, RoutedEventArgs e)
        {
            Files.Clear();
        }

        private void Sha256Detect_Click(object sender, RoutedEventArgs e)
        {
            FileTypeInfo fileTypeInfo = this.AllFiles.SelectedItem as FileTypeInfo;
            if (fileTypeInfo == null)
            {
                MessageBox.Show("请选择一个文件进行SHA256计算");
                return;
            }
            string path = fileTypeInfo.FilePath;
            if (!File.Exists(path))
            {
                return;
            }
            using (SHA256 mySHA256 = SHA256.Create())
            {
                using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read))
                {
                    byte[] hashBytes = mySHA256.ComputeHash(fileStream);
                    StringBuilder sb = new StringBuilder();
                    foreach (byte b in hashBytes)
                    {
                        sb.Append(b.ToString("x2"));
                    }
                    MessageBox.Show($"SHA256: {sb.ToString()}", "SHA256 Hash");
                }
            }
        }
    }
}
