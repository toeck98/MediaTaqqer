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
using Shell32;
using NEbml.MkvTitleEdit.Matroska;
using Filemanager.Extensions;
using NExifTool;
using NExifTool.Writer;
using System.Diagnostics;

namespace Filemanager.Funktionen
{
    public partial class changeeditdate : Form
    {
        FolderBrowserDialog folderdlg = new FolderBrowserDialog();
        DateTime time = DateTime.Now;
        ExifToolOptions etoptions = new ExifToolOptions();
        ExifTool et = new ExifTool(new ExifToolOptions());
        List<Operation> UPDATE = new List<Operation> { new SetOperation(new Tag("hallo", 1)) };

        public changeeditdate()
        {
            InitializeComponent();
            year.Text = time.Year.ToString();
            month.Text = time.Month.ToString();
            day.Text = time.Day.ToString();
            hour.Text = "09";
            minute.Text = "00";
        }

        private void select_folder_Click(object sender, EventArgs e)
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
            Cursor.Current = Cursors.WaitCursor;
            FileInfo file;
            string changes;
            textBox1.Clear();
            time = new DateTime(Int32.Parse(year.Text), Int32.Parse(month.Text), Int32.Parse(day.Text), Int32.Parse(hour.Text), Int32.Parse(minute.Text), 0);
            etoptions.ExifToolPath = @"C:\Users\Toeck\Source\Repos\Filemanager\Filemanager\Filemanager\exiftool.exe";

            foreach (string files in Directory.GetFiles(folderdlg.SelectedPath, "*.*", SearchOption.AllDirectories))
            {
                if (files.EndsWith(".mkv"))
                {
                    file = new FileInfo(files);

                    var SegmentInfo = new SegmentInfoUpdater();
                    SegmentInfo.Open(file);
                    changes = SegmentInfo.Title + " " + SegmentInfo.Date;
                    SegmentInfo.Date = time;
                    SegmentInfo.Title = files.Substring(files.LastIndexOf('\\') +1, files.LastIndexOf('.') - files.LastIndexOf('\\')-1);
                    
                    SegmentInfo.Write();
                    changes += " > " + SegmentInfo.Title + " " + SegmentInfo.Date;

                    textBox1.AppendLine(changes);
                    SegmentInfo.Close();

                    time = time.AddMinutes(1);
                }
                if (files.EndsWith(".avi"))
                {
                    changes = files.Substring(files.LastIndexOf('\\')+1, files.LastIndexOf('.') - files.LastIndexOf('\\')-1) + " Creation Time: " + File.GetCreationTime(files);
                    File.SetCreationTime(files, time);
                    changes += " > " + File.GetCreationTime(files);
                    textBox1.AppendLine(changes);

                    changes = files.Substring(files.LastIndexOf('\\')+1, files.LastIndexOf('.') - files.LastIndexOf('\\')-1) + " Write Time: " + File.GetLastWriteTime(files);
                    File.SetLastWriteTime(files, time);
                    changes += " > " + File.GetLastWriteTime(files);
                    textBox1.AppendLine(changes);

                    time = time.AddMinutes(1);
                }
                if (files.EndsWith(".mp4"))
                {
                    Overridemp4(files);
                    time = time.AddMinutes(1);
                }
            }

            Cursor.Current = Cursors.Default;
        }

        private void year_KeyPress(object sender, KeyPressEventArgs e)
        {
            if(!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar))
            {
                e.Handled = true;
            }
            if(e.KeyChar == (char)13)
            {
                month.Focus();
            }
        }

        private void month_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar))
            {
                e.Handled = true;
            }
            if (e.KeyChar == (char)13)
            {
                day.Focus();
            }
        }

        private void day_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar))
            {
                e.Handled = true;
            }
            if (e.KeyChar == (char)13)
            {
                hour.Focus();
            }
        }

        private void hour_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar))
            {
                e.Handled = true;
            }
            if (e.KeyChar == (char)13)
            {
                minute.Focus();
            }
        }

        private void minute_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar))
            {
                e.Handled = true;
            }
        }

        public async void Overridemp4(string file)
        {
            var et = new ExifTool(etoptions);
            var tags = await et.GetTagsAsync(file);

            var res = tags
                .Where(x => (x.Id == "1" || x.Id == "2") && x.Name.Contains("Date"))
                .ToList();

            foreach (var tag in res)
            {
                UPDATE[0] = new SetOperation(new Tag(tag.Id, tag.Name, tag.Description, tag.TableName,tag.Group, time.ToString("yyyy:MM:dd HH:mm:ss"), tag.NumberValue, tag.List));
                WriteResult result = await et.OverwriteTagsAsync(file, UPDATE);
                if (result.Success)
                {
                    var changes = file.Substring(file.LastIndexOf('\\')+1, file.LastIndexOf('.') - file.LastIndexOf('\\')-1) + " - " + $"{tag.Value}" + " > " + time.ToString("yyyy:MM:dd HH:mm:ss");
                    textBox1.AppendLine(changes);
                }
                else
                {
                    var changes = file.Substring(file.LastIndexOf('\\')+1, file.LastIndexOf('.') - file.LastIndexOf('\\')-1) + " - " + $"{tag.Value}" + " > Fehler aufgetreten";
                    textBox1.AppendLine(changes);
                }
            }
        }

        private void open_mkvtoolnix_Click(object sender, EventArgs e)
        {
            Process.Start("mkvtoolnix-gui.exe");
        }
    }
}
