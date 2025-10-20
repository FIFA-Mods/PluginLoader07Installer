using Microsoft.Win32;
using Microsoft.WindowsAPICodePack.Dialogs;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PluginLoader07Installer
{
    public partial class MainWindow : Window
    {
        bool initialized = false;
        public MainWindow()
        {
            InitializeComponent();
            initialized = true;
            string gameDir = "";
            RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\EA SPORTS\\FIFA 07");
            if (registryKey != null)
            {
                gameDir = (string)registryKey.GetValue("Install Dir");
                if (!IsCorrectFifaFolder(gameDir))
                {
                    gameDir = "";
                }
            }
            if (gameDir == "")
            {
                if (IsCorrectFifaFolder("C:\\Games\\FIFA 07"))
                {
                    gameDir = "C:\\Games\\FIFA 07";
                }
                else if (IsCorrectFifaFolder("D:\\Games\\FIFA 07"))
                {
                    gameDir = "D:\\Games\\FIFA 07";
                }
                else if (IsCorrectFifaFolder("E:\\Games\\FIFA 07"))
                {
                    gameDir = "E:\\Games\\FIFA 07";
                }
            }
            if (gameDir != "")
            {
                tbDirectory.Text = gameDir;
            }
        }

        public void Window_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
                this.DragMove();
        }

        public void RemoveReadOnly(string filename)
        {
            if (System.IO.File.Exists(filename))
            {
                System.IO.File.SetAttributes(filename, FileAttributes.Normal);
            }
        }

        public void RemoveFile(string filePath)
        {
            if (System.IO.File.Exists(filePath))
            {
                RemoveReadOnly(filePath);
                System.IO.File.Delete(filePath);
            }
        }

        void RemoveFolderIfEmpty(string folderPath)
        {
            if (Directory.Exists(folderPath) && !Directory.EnumerateFileSystemEntries(folderPath).Any())
            {
                try
                {
                    Directory.Delete(folderPath, true);
                }
                catch
                {
                }
            }
        }

        public bool PreprocessEmbeddedArchiveAssets(string resourceName, string targetFolder, out bool movedOldAssets)
        {
            movedOldAssets = false;
            var assembly = Assembly.GetExecutingAssembly();
            using (Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                    throw new InvalidOperationException($"Resource '{resourceName}' not found.");

                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (var entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name))
                            continue;
                        if (!IsEntryUnderDataAssets(entry.FullName))
                            continue;
                        HandleExistingAssetEntry(entry, targetFolder, ref movedOldAssets);
                    }
                }
            }
            return movedOldAssets;
        }

        public bool IsEntryUnderDataAssets(string entryFullName)
        {
            if (string.IsNullOrEmpty(entryFullName))
                return false;
            string p = entryFullName.Replace('/', Path.DirectorySeparatorChar)
                                    .Replace('\\', Path.DirectorySeparatorChar)
                                    .TrimStart(Path.DirectorySeparatorChar);
        
            string prefix = "data" + Path.DirectorySeparatorChar + "assets";
            return p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                   || string.Equals(p, "data" + Path.DirectorySeparatorChar + "assets", StringComparison.OrdinalIgnoreCase);
        }

        public void HandleExistingAssetEntry(ZipArchiveEntry entry, string targetFolder, ref bool movedOldAssets)
        {
            byte[] entryHash;
            using (var entryStream = entry.Open())
            using (var sha = SHA256.Create())
            {
                entryHash = sha.ComputeHash(entryStream);
            }
            string assetsRoot = Path.Combine(targetFolder, "data", "assets");
            if (!Directory.Exists(assetsRoot))
                return;
            string filename = entry.Name;
            var candidateFiles = Directory.GetFiles(assetsRoot, filename, SearchOption.AllDirectories);
            foreach (var existingPath in candidateFiles)
            {
                byte[] existingHash;
                using (var fs = File.OpenRead(existingPath))
                using (var sha = SHA256.Create())
                {
                    existingHash = sha.ComputeHash(fs);
                }
                bool identical = existingHash.SequenceEqual(entryHash);
                if (identical)
                {
                    RemoveReadOnly(existingPath);
                    File.Delete(existingPath);
                    continue;
                }
                string rel;
                string normalizedAssetsRoot = assetsRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                                   + Path.DirectorySeparatorChar;
                if (existingPath.StartsWith(normalizedAssetsRoot, StringComparison.OrdinalIgnoreCase))
                    rel = existingPath.Substring(normalizedAssetsRoot.Length);
                else
                    rel = Path.GetFileName(existingPath);
                string destOld = Path.Combine(targetFolder, "data", "assets_old", rel);
                string destDir = Path.GetDirectoryName(destOld);
                if (!Directory.Exists(destDir))
                    Directory.CreateDirectory(destDir);
                if (File.Exists(destOld))
                {
                    RemoveReadOnly(destOld);
                    File.Delete(destOld);
                }
                RemoveReadOnly(existingPath);
                File.Move(existingPath, destOld);
                movedOldAssets = true;
            }
        }
        
        public void UnpackArchiveFromEmbedded(string resourceName, string targetFolder)
        {
            var assembly = Assembly.GetExecutingAssembly();
            using (Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException($"Resource '{resourceName}' not found.");
                }
                Directory.CreateDirectory(targetFolder);
                using (var archive = new ZipArchive(stream))
                {
                    foreach (var entry in archive.Entries)
                    {
                        string destinationPath = Path.Combine(targetFolder, entry.FullName);
                        string directoryPath = Path.GetDirectoryName(destinationPath);
                        if (!string.IsNullOrEmpty(directoryPath))
                        {
                            Directory.CreateDirectory(directoryPath);
                        }
                        if (string.IsNullOrEmpty(entry.Name))
                        {
                            continue;
                        }
                        entry.ExtractToFile(destinationPath, overwrite: true);
                    }
                }
            }
        }

        public void Uninstall()
        {
            RemoveFile(System.IO.Path.Combine(tbDirectory.Text, "plugins\\AsiLoaderTest.tr"));
            RemoveFile(System.IO.Path.Combine(tbDirectory.Text, "plugins\\FIFA10KitModel.asi"));
            RemoveFile(System.IO.Path.Combine(tbDirectory.Text, "plugins\\FIFAHDMod.asi"));
            RemoveFile(System.IO.Path.Combine(tbDirectory.Text, "plugins\\AssetLoader.asi"));
            RemoveFile(System.IO.Path.Combine(tbDirectory.Text, "plugins\\CustomTextLoader.asi"));
            RemoveFile(System.IO.Path.Combine(tbDirectory.Text, "plugins\\PlayerCamera.asi"));
            RemoveFile(System.IO.Path.Combine(tbDirectory.Text, "plugins\\ScreenResolution.asi"));
            RemoveFile(System.IO.Path.Combine(tbDirectory.Text, "plugins\\translation\\test.tr"));
            RemoveFolderIfEmpty(System.IO.Path.Combine(tbDirectory.Text, "plugins\\translation"));
            RemoveFolderIfEmpty(System.IO.Path.Combine(tbDirectory.Text, "plugins"));
            RemoveFile(System.IO.Path.Combine(tbDirectory.Text, "ddraw.dll"));
			RemoveFile(System.IO.Path.Combine(tbDirectory.Text, "winmm.dll"));
        }

        public void UninstallClicked(object sender, RoutedEventArgs e)
        {
            try
            {
                Uninstall();
                MessageBox.Show(Resource.TEXT_UNINSTALLED, Resource.TEXT_MESSAGE);
                btnUninstall.IsEnabled = false;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        bool IsExeSupported(string exePath)
        {
            FileInfo fileInfo = new FileInfo(exePath);
            long sizeInBytes = fileInfo.Length;
            return sizeInBytes == 5242880;
        }

        public void InstallClicked(object sender, RoutedEventArgs e)
        {
            bool exeSupported = false;
            string exePath = System.IO.Path.Combine(tbDirectory.Text, "fifa07.exe");
            if (System.IO.File.Exists(exePath) && IsExeSupported(exePath))
            {
                exeSupported = true;
            }
            else
            {
                exePath = System.IO.Path.Combine(tbDirectory.Text, "fifa07-bigfat.exe");
                if (System.IO.File.Exists(exePath) && IsExeSupported(exePath))
                {
                    exeSupported = true;
                }

            }
            if (!exeSupported)
            {
                MessageBox.Show(Resource.TEXT_NOT_SUPPORTED, Resource.TEXT_MESSAGE);
            }
            else
            {
                try
                {
                    Uninstall();
                    bool moved = false;
                    PreprocessEmbeddedArchiveAssets("PluginLoader07Installer.plugins.bar", tbDirectory.Text, out moved);
                    UnpackArchiveFromEmbedded("PluginLoader07Installer.plugins.bar", tbDirectory.Text);
                    if (chkFacePackClassic.IsChecked == true)
                    {
                        PreprocessEmbeddedArchiveAssets("PluginLoader07Installer.facepack_classic.bar", tbDirectory.Text, out moved);
                        UnpackArchiveFromEmbedded("PluginLoader07Installer.facepack_classic.bar", tbDirectory.Text);
                    }
                    if (chkFacePack2021.IsChecked == true)
                    {
                        PreprocessEmbeddedArchiveAssets("PluginLoader07Installer.facepack_2021.bar", tbDirectory.Text, out moved);
                        UnpackArchiveFromEmbedded("PluginLoader07Installer.facepack_2021.bar", tbDirectory.Text);
                    }
                    if (moved)
                    {
                        MessageBox.Show(Resource.TEXT_INSTALLED_MOVED, Resource.TEXT_MESSAGE);
                    }
                    else
                    {
                        MessageBox.Show(Resource.TEXT_INSTALLED, Resource.TEXT_MESSAGE);
                    }
                    btnUninstall.IsEnabled = true;
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        public void ExitClicked(object sender, RoutedEventArgs e)
        {
            Close();
        }

        public bool IsCorrectFifaFolder(string dir)
        {
            if (dir != "")
            {
                if (Directory.Exists(dir)
                    && Directory.Exists(System.IO.Path.Combine(dir, "data"))
                    && (System.IO.File.Exists(System.IO.Path.Combine(dir, "fifa07.exe"))
                    || System.IO.File.Exists(System.IO.Path.Combine(dir, "fifa07-bigfat.exe")))
                    )
                {
                    return true;
                }
            }
            return false;
        }

        public void CheckInstallationDir()
        {
            bool correctDir = IsCorrectFifaFolder(tbDirectory.Text);
            if (correctDir)
            {
                btnInstall.IsEnabled = true;
                tbErrorMessage.Visibility = Visibility.Hidden;
                
                if (System.IO.File.Exists(System.IO.Path.Combine(tbDirectory.Text, "plugins\\AssetLoader.asi"))
					|| System.IO.File.Exists(System.IO.Path.Combine(tbDirectory.Text, "ddraw.dll"))
				    || System.IO.File.Exists(System.IO.Path.Combine(tbDirectory.Text, "winmm.dll")))
                {
                    btnUninstall.IsEnabled = true;
                }
                else
                {
                    btnUninstall.IsEnabled = false;
                }
            }
            else
            {
                btnInstall.IsEnabled = false;
                btnUninstall.IsEnabled = false;
                if (tbDirectory.Text == "")
                {
                    tbErrorMessage.Visibility = Visibility.Hidden;
                }
                else
                {
                    tbErrorMessage.Visibility = Visibility.Visible;
                }
            }
        }

        public void BtnBrowseGameDir_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new CommonOpenFileDialog();
            dialog.IsFolderPicker = true;
            CommonFileDialogResult result = dialog.ShowDialog();
            if (result == CommonFileDialogResult.Ok)
            {
                tbDirectory.Text = dialog.FileName;
            }
            CheckInstallationDir();
        }

        public void TbDirectory_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!initialized)
                return;
            CheckInstallationDir();
        }

        void Hyperlink_Navigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri)
            {
                UseShellExecute = true
            });
            e.Handled = true;
        }
    }
}
