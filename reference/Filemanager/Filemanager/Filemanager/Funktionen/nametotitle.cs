using System;
using System.Data;
using System.Linq;
using System.Windows.Forms;
using System.IO;
using Shell32;
using System.Text;

namespace Filemanager.Funktionen
{
    public partial class nametotitle : Form
    {
        FolderBrowserDialog folderdlg = new FolderBrowserDialog();
        Shell sh = new Shell();

        public nametotitle()
        {
            InitializeComponent();
            folderpathtext.Text = "";
        }

        private void foldersearch_Click(object sender, EventArgs e)
        {
            folderdlg.ShowDialog();
            if (folderdlg.ToString() != "")
            {
                folderpathtext.Text = folderdlg.SelectedPath.ToString();
                start.Enabled = true;
            }
        }

        private void start_Click(object sender, EventArgs e)
        {
            Folder dir;
            FolderItem item;
            foreach (string file in Directory.GetFiles(folderdlg.SelectedPath, "*.*", SearchOption.AllDirectories))
            {
                dir = sh.NameSpace(Path.GetDirectoryName(file));
                item = dir.ParseName(Path.GetFileName(file));
                if (file.EndsWith(".avi") || file.EndsWith(".mp4") || file.EndsWith(".mkv"))
                {
                    set_new_title(file);
                }
            }
        }

        public Boolean set_new_title(string file)
        {
            try
            {
                TagLib.File tagfile = TagLib.File.Create(file);
                tagfile.Tag.Title = umlaute_austauschen(Path.GetFileNameWithoutExtension(file));
                tagfile.Save();
                tagfile.Dispose();

                return true;
            }
            catch (Exception)
            {
                return false;
                throw;
            }
        }

        public string umlaute_austauschen(string text)
        {
            text = text.Replace("ä", "ae");
            text = text.Replace("ü", "ue");
            text = text.Replace("ö", "oe");
            text = text.Replace("ß", "ss");
            text = text.Replace("Ä", "Ae");
            text = text.Replace("Ö", "Oe");
            text = text.Replace("Ü", "Ue");
            return text;
        }

        private void delete_titles_Click(object sender, EventArgs e)
        {
            Folder dir;
            FolderItem item;
            foreach (string file in Directory.GetFiles(folderdlg.SelectedPath, "*.*", SearchOption.AllDirectories))
            {
                dir = sh.NameSpace(Path.GetDirectoryName(file));
                item = dir.ParseName(Path.GetFileName(file));
                if (file.EndsWith(".avi") || file.EndsWith(".mp4") || file.EndsWith(".mkv"))
                {
                    delete_title(file);
                }
            }
        }

        public Boolean delete_title(string file)
        {
            try
            {
                TagLib.File tagfile = TagLib.File.Create(file);
                tagfile.Tag.Title = null;
                tagfile.Save();
                tagfile.Dispose();

                return true;
            }
            catch (Exception)
            {
                return false;
                throw;
            }
        }
    }
}
