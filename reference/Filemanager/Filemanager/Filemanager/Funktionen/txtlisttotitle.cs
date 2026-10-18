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
    public partial class txtlisttotitle : Form
    {
        OpenFileDialog findfile = new OpenFileDialog();
        FolderBrowserDialog folderdlg = new FolderBrowserDialog();
        List<string> items = new List<string>();
        List<string> _items = new List<string>();
        string temp = "";
        string filetype = "";

        public txtlisttotitle()
        {
            InitializeComponent();
            start.Enabled = false;

        }

        private void select_folder_Click(object sender, EventArgs e)
        {
            Cursor = Cursors.WaitCursor;
            if (folderdlg.ShowDialog() == DialogResult.OK)
            {
                if (folderdlg.ToString() != "")
                {
                    ordner.Text = folderdlg.SelectedPath.ToString();
                    start.Enabled = true;
                }

                //Dateien
                items.Clear();
                dateien.DataSource = null;

                foreach (string file in Directory.GetFiles(folderdlg.SelectedPath, "*.*", SearchOption.AllDirectories))
                {
                    if (file.EndsWith(".avi") || file.EndsWith(".mp4") || file.EndsWith(".mkv"))
                    {
                        items.Add(file);
                    }
                }
                dateien.DataSource = items;
                //

                //Filetyp rausfinden
                string type = items[0].Substring(items[0].Length - 3);
                bool ok = true;
                foreach (string x in items)
                {
                    if (type != items[0].Substring(items[0].Length - 3))
                    {
                        MessageBox.Show("unterschiedliche Dateitypen");
                        ok = false;
                        break;
                    }
                }
                if (ok)
                {
                    if (type == "mkv")
                        radioButton1.Checked = true;
                    if (type == "mp4")
                        radioButton2.Checked = true;
                    if (type == "avi")
                        radioButton3.Checked = true;
                }
                //

                //Staffel hochzählen
                if (staffel.Text.Length == 0)
                    staffel.Text = "01";
                else
                {
                    int qay;
                    if (int.TryParse(staffel.Text, out qay))
                        staffel.Text = qay < 9 ? "0" + (qay + 1).ToString() : (qay + 1).ToString();
                }
                txtfile.Select();
            }
            Cursor = Cursors.Default;
        }

        private void start_Click(object sender, EventArgs e)
        {
            Cursor = Cursors.WaitCursor;
            String path, temp;
            Byte[] encodebytes;
            Char[] encodechar;

            if (!isFilm.Checked && !isDoku.Checked)
            {
                foreach (var x in items)
                {
                    temp = "";
                    temp = serienname.Text + "; " + staffel.Text + " ~ " + _items[0].ToString() + filetype;
                    encodebytes = Encoding.UTF8.GetBytes(folderdlg.SelectedPath.ToString() + "\\" + temp);
                    encodechar = Encoding.UTF8.GetChars(encodebytes);
                    path = new string(encodechar);
                    File.Move(x, path);
                    _items.RemoveAt(0);
                }
            }
            else if (isFilm.Checked)
            {
                foreach (var x in items)
                {
                    temp = "";
                    temp = "Film; ";
                    if (serienname.Text.Length != 0)
                        temp += "{" + serienname.Text + "} ";
                    temp += _items[0].ToString() + filetype;
                    encodebytes = Encoding.UTF8.GetBytes(folderdlg.SelectedPath.ToString() + "\\" + temp);
                    encodechar = Encoding.UTF8.GetChars(encodebytes);
                    path = new string(encodechar);
                    File.Move(x, path);
                    _items.RemoveAt(0);
                }
            }
            //Dateien laden
            items.Clear();
            dateien.DataSource = null;

            foreach (string file in Directory.GetFiles(folderdlg.SelectedPath, "*.*", SearchOption.AllDirectories))
            {
                if (file.EndsWith(".avi") || file.EndsWith(".mp4") || file.EndsWith(".mkv"))
                {
                    items.Add(file);
                }
            }
            dateien.DataSource = items;
            //

            Cursor = Cursors.Default;
            txtfile.DataSource = null;
            txtfile.DataSource = _items;
        }

        private void radioButton1_CheckedChanged(object sender, EventArgs e)
        {
            if (radioButton1.Checked)
            {
                filetype = ".mkv";
            }
        }

        private void radioButton2_CheckedChanged(object sender, EventArgs e)
        {
            if (radioButton2.Checked)
            {
                filetype = ".mp4";
            }

        }

        private void radioButton3_CheckedChanged(object sender, EventArgs e)
        {
            if (radioButton3.Checked)
            {
                filetype = ".avi";
            }
        }

        private void up_Click(object sender, EventArgs e)
        {
            temp = "";
            if (dateien.SelectedIndex > 0)
            {
                temp = items[dateien.SelectedIndex - 1];
                items[dateien.SelectedIndex - 1] = items[dateien.SelectedIndex];
                items[dateien.SelectedIndex] = temp;
                dateien.DataSource = null;
                dateien.DataSource = items;
                dateien.SelectedIndex -= 1;
            }
        }

        private void up2_Click(object sender, EventArgs e)
        {
            temp = "";
            if (txtfile.SelectedIndex > 0)
            {
                temp = _items[txtfile.SelectedIndex - 1];
                _items[txtfile.SelectedIndex - 1] = _items[txtfile.SelectedIndex];
                _items[txtfile.SelectedIndex] = temp;
                txtfile.DataSource = null;
                txtfile.DataSource = _items;
                txtfile.SelectedIndex -= 1;
            }
        }

        private void down_Click(object sender, EventArgs e)
        {
            temp = "";
            if (dateien.SelectedIndex < dateien.Items.Count - 1)
            {
                temp = items[dateien.SelectedIndex + 1];
                items[dateien.SelectedIndex + 1] = items[dateien.SelectedIndex];
                items[dateien.SelectedIndex] = temp;
                dateien.DataSource = null;
                dateien.DataSource = items;
                dateien.SelectedIndex += 1;
            }
        }

        private void down2_Click(object sender, EventArgs e)
        {
            temp = "";
            if (txtfile.SelectedIndex < txtfile.Items.Count)
            {
                temp = _items[txtfile.SelectedIndex + 1];
                _items[txtfile.SelectedIndex + 1] = _items[txtfile.SelectedIndex];
                _items[txtfile.SelectedIndex] = temp;
                txtfile.DataSource = null;
                txtfile.DataSource = _items;
                txtfile.SelectedIndex += 1;
            }
        }

        private void cuthere_Click(object sender, EventArgs e)
        {
            _items.RemoveRange(txtfile.SelectedIndex + 1, _items.Count - txtfile.SelectedIndex - 1);
            txtfile.DataSource = null;
            txtfile.DataSource = _items;
        }

        private void dateien_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (connected.Checked && txtfile.Items.Count > dateien.SelectedIndex)
                txtfile.SelectedIndex = dateien.SelectedIndex;
        }

        private void txtfile_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (connected.Checked && dateien.Items.Count > txtfile.SelectedIndex)
                dateien.SelectedIndex = txtfile.SelectedIndex;
        }

        private void fusion_Click(object sender, EventArgs e)
        {
            if (txtfile.SelectedItems.Count == 2)
            {
                List<int> list = (from object obj in txtfile.SelectedItems select txtfile.Items.IndexOf(obj)).ToList();
                _items[list[0]] = _items[list[0]].Substring(0, _items[list[0]].IndexOf('.') + 1) + "-" + _items[list[1]].Substring(0, _items[list[1]].IndexOf('.') + 1)
                                                + " " + _items[list[0]].Substring(_items[list[0]].IndexOf('.') + 2) + " - " + _items[list[1]].Substring(_items[list[1]].IndexOf('.') + 2);
                _items.RemoveAt(list[1]);
            }
            else
            {
                _items[txtfile.SelectedIndex] = _items[txtfile.SelectedIndex].Substring(0, _items[txtfile.SelectedIndex].IndexOf('.') + 1) + "-" + _items[txtfile.SelectedIndex + 1].Substring(0, _items[txtfile.SelectedIndex + 1].IndexOf('.') + 1)
                                                + " " + _items[txtfile.SelectedIndex].Substring(_items[txtfile.SelectedIndex].IndexOf('.') + 2) + " - " + _items[txtfile.SelectedIndex + 1].Substring(_items[txtfile.SelectedIndex + 1].IndexOf('.') + 2);
                _items.RemoveAt(txtfile.SelectedIndex + 1);
            }

            txtfile.DataSource = null;
            txtfile.DataSource = _items;
            txtfile.Select();
        }

        private void connected_CheckedChanged(object sender, EventArgs e)
        {
            if (connected.Checked)
            {
                txtfile.SelectionMode = SelectionMode.One;
                txtfile.Select();
            }
            else
                txtfile.SelectionMode = SelectionMode.MultiExtended;
        }

        private void cutbefore_Click(object sender, EventArgs e)
        {
            _items.RemoveRange(0, txtfile.SelectedIndex);
            txtfile.DataSource = null;
            txtfile.DataSource = _items;
            txtfile.ClearSelected();
            txtfile.SelectedIndex = 0;
            txtfile.Select();
        }

        private void select_file_Click(object sender, EventArgs e)
        {
            if (findfile.ShowDialog() != DialogResult.Abort)
            {
                //Namen
                StreamReader txt = new StreamReader(findfile.FileName);
                _items.Clear();
                txtfile.DataSource = null;

                while (!txt.EndOfStream)
                {
                    _items.Add(txt.ReadLine());
                }
                txtfile.DataSource = _items;
                //
            }
        }

        private void last_Click(object sender, EventArgs e)
        {
            temp = "";
            do
            {
                if (dateien.SelectedIndex < dateien.Items.Count - 1)
                {
                    temp = items[dateien.SelectedIndex + 1];
                    items[dateien.SelectedIndex + 1] = items[dateien.SelectedIndex];
                    items[dateien.SelectedIndex] = temp;
                    dateien.DataSource = null;
                    dateien.DataSource = items;
                    dateien.SelectedIndex += 1;
                }
            }
            while (dateien.SelectedIndex != dateien.Items.Count - 1);
        }

        private void isFilm_CheckedChanged(object sender, EventArgs e)
        {
            if(isFilm.Checked)
            {
                staffel.Text = "-1";
                label2.Visible = false;
                staffel.Visible = false;
            }
            else
            {
                staffel.Text = "";
                label2.Visible = false;
                staffel.Visible = true;
            }
        }
    }
}
