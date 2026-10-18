using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.IO;

namespace Filemanager.Funktionen
{
    public partial class changetitlegoprofile : Form
    {
        FolderBrowserDialog folderdlg = new FolderBrowserDialog();

        public changetitlegoprofile()
        {
            InitializeComponent();
        }

        private void finddirectory_Click(object sender, EventArgs e)
        {
            folderdlg.ShowDialog();
            if (folderdlg.ToString() != "")
            {
                folderpathtext.Text = folderdlg.SelectedPath.ToString();
                folderpathtext.ForeColor = Color.Black;
                start.Enabled = true;
            }
            else
            {
                folderpathtext.Text = "nichts ausgewählt";
                folderpathtext.ForeColor = Color.Red;
            }
        }

        private void start_Click(object sender, EventArgs e)
        {
            int number = 1;
            string temp;
            Byte[] encodebytes;
            Char[] encodechar;

            if (nameforfiles.Text != "")
            {
                foreach (string files in Directory.GetFiles(folderdlg.SelectedPath, "*.mp4", SearchOption.TopDirectoryOnly))
                {
                    if (files.Substring(files.LastIndexOf('\\') + 1, 4) == "GOPR")
                    {
                        encodebytes = Encoding.UTF8.GetBytes(files.Substring(0, files.LastIndexOf('\\') + 1) + nameforfiles.Text + " #" + number + ".mp4");
                        encodechar = Encoding.UTF8.GetChars(encodebytes);
                        temp = new string(encodechar);
                        File.Move(files, temp);
                        number++;

                        foreach (string followfiles in Directory.GetFiles(folderdlg.SelectedPath, "*.mp4", SearchOption.TopDirectoryOnly))
                        {
                            if (files.Substring(files.LastIndexOf('\\') + 5, 4) == followfiles.Substring(files.LastIndexOf('\\') + 5, 4))
                            {
                                encodebytes = Encoding.UTF8.GetBytes(followfiles.Substring(0, followfiles.LastIndexOf('\\') + 1) + nameforfiles.Text + " #" + number + ".mp4");
                                encodechar = Encoding.UTF8.GetChars(encodebytes);
                                temp = new string(encodechar);
                                File.Move(followfiles, temp);
                                number++;
                            }
                        }
                    }
                }
                this.Close();
            }
        }
    }
}
