using Microsoft.WindowsAPICodePack.Dialogs;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Filemanager.Funktionen
{
    public partial class SeriesFolderPacker : Form
    {

        public SeriesFolderPacker()
        {
            InitializeComponent();
        }

        private void selectFolders_Click(object sender, EventArgs e)
        {
            CommonOpenFileDialog dlg = new CommonOpenFileDialog();
            dlg.IsFolderPicker = true;
            dlg.Multiselect = true;
            if (dlg.ShowDialog() == CommonFileDialogResult.Ok)
            {
                foreach (var path in dlg.FileNames)
                {
                    FoldersBox.Items.Add(path);
                }
            }
        }

        private void SelectDestinationFolder_Click(object sender, EventArgs e)
        {
            CommonOpenFileDialog dlg = new CommonOpenFileDialog();
            dlg.IsFolderPicker = true;
            if (dlg.ShowDialog() == CommonFileDialogResult.Ok)
            {
                DestiantionFolder.Text = dlg.FileName;
            }
        }

        private void start_Click(object sender, EventArgs e)
        {
            foreach (string folder in FoldersBox.Items)
            {
                foreach (string file in Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories))
                {
                    if (file.EndsWith(".avi") || file.EndsWith(".mp4") || file.EndsWith(".mkv"))
                    {
                        if (file.Length < 260)
                        {
                            File.Move(file, DestiantionFolder.Text + "\\" + file.Substring(file.LastIndexOf('\\') + 1));
                        }
                        else
                        {
                            MessageBox.Show(file + "\n Name too long (" + file.Length.ToString() + ")");
                        }
                    }
                    else
                    {
                        if (!Directory.Exists(DestiantionFolder.Text + "\\trash"))
                        {
                            Directory.CreateDirectory(DestiantionFolder.Text + "\\trash");
                        }

                        if (!File.Exists(DestiantionFolder.Text + "\\trash\\" + file.Substring(file.LastIndexOf('\\') + 1)))
                        {
                            File.Move(file, DestiantionFolder.Text + "\\trash\\" + file.Substring(file.LastIndexOf('\\') + 1));
                        }
                    }
                }

                try
                {
                    Directory.Delete(folder);
                }
                catch
                {

                }
            }
            
            FoldersBox.Items.Clear();
        }
    }
}
