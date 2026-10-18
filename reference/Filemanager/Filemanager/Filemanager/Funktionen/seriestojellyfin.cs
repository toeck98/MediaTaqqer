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
    public partial class seriestojellyfin : Form
    {
        FolderBrowserDialog folderdlg = new FolderBrowserDialog();
        string path;

        public seriestojellyfin()
        {
            InitializeComponent();
        }

        private void selectseries_Click(object sender, EventArgs e)
        {
            Cursor = Cursors.WaitCursor;
            if (folderdlg.ShowDialog() == DialogResult.OK)
            {
                if (folderdlg.ToString() != "")
                {
                    path = folderdlg.SelectedPath.ToString();
                    selectedSeries.Text = path.Substring(path.LastIndexOf('\\')+1);
                    Go.Enabled = true;
                }
            }
        }

        private void Go_Click(object sender, EventArgs e)
        {
            List<string> items = new List<string>();
            string actualseason = "";
            int episodeinseason = 1;

            foreach (string file in Directory.GetFiles(path, "*.*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".avi") || file.EndsWith(".mp4") || file.EndsWith(".mkv"))
                {
                    items.Add(file);
                }
            }

            foreach (string item in items)
            {
                string finalname;
                string temp;
                int ismultiple = 0;

                finalname = item.Substring(0, item.IndexOf(';')) + " ";

                temp = item.Substring(item.IndexOf(';') + 2, 2);
                if (temp != actualseason)
                {
                    actualseason = temp;
                    episodeinseason = 1;
                }
                else
                {
                    episodeinseason++;
                }

                temp= item.Substring(item.IndexOf(" ~ ") + 3, item.IndexOf(". ", item.IndexOf(" ~ ")) - item.IndexOf(" ~ ")-3);
                if (temp.Contains('-'))
                {
                    int low, high;
                    Int32.TryParse(temp.Substring(0, temp.IndexOf('.')), out low);
                    Int32.TryParse(temp.Substring(temp.IndexOf('-')+1, temp.Length - temp.IndexOf('-')-1), out high);

                    ismultiple = high - low;
                }

                if (ismultiple == 0)
                    finalname += "S" + actualseason + "E" + episodeinseason.ToString("000");
                else
                {
                    finalname += "S" + actualseason + "E" + episodeinseason.ToString("000");
                    episodeinseason += ismultiple;
                    finalname += "-E" + episodeinseason.ToString("000");
                }

                finalname += " " + item.Substring(item.IndexOf(". ", item.IndexOf(" ~ ")) + 2);

                File.Move(item, finalname);
            }
        }
    }
}
