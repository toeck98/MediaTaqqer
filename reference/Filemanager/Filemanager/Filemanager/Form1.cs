using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Filemanager
{
    public partial class Form1 : Form
    {
        public Form1()
        {
            InitializeComponent();
        }

        private void nameTitelToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Funktionen.nametotitle dlg = new Funktionen.nametotitle();
            dlg.Show();
        }

        private void txtListeTitelToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Funktionen.txtlisttotitle dlg = new Funktionen.txtlisttotitle();
            dlg.Show();
        }

        private void namenlisteErstellenToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Funktionen.createlist dlg = new Funktionen.createlist();
            dlg.Show();
        }

        private void textSpeechToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Funktionen.texttospeech dlg = new Funktionen.texttospeech();
            dlg.Show();
        }

        private void änderungsdatumAnpassenToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Funktionen.changeeditdate dlg = new Funktionen.changeeditdate();
            dlg.Show();
        }

        private void nametotitle_Click(object sender, EventArgs e)
        {
            Funktionen.nametotitle dlg = new Funktionen.nametotitle();
            dlg.Show();
        }

        private void createnamelist_Click(object sender, EventArgs e)
        {
            Funktionen.createlist dlg = new Funktionen.createlist();
            dlg.Show();
        }

        private void txtlisttotitle_Click(object sender, EventArgs e)
        {
            Funktionen.txtlisttotitle dlg = new Funktionen.txtlisttotitle();
            dlg.Show();
        }

        private void changedate_Click(object sender, EventArgs e)
        {
            Funktionen.changeeditdate dlg = new Funktionen.changeeditdate();
            dlg.Show();
        }

        private void texttospeech_Click(object sender, EventArgs e)
        {
            Funktionen.texttospeech dlg = new Funktionen.texttospeech();
            dlg.Show();
        }

        private void button1_Click(object sender, EventArgs e)
        {
            Funktionen.changetitlegoprofile dlg = new Funktionen.changetitlegoprofile();
            dlg.Show();
        }

        private void mkvtool_Click(object sender, EventArgs e)
        {
            Process.Start("mkvtoolnix-gui.exe");
        }

        private void button2_Click(object sender, EventArgs e)
        {
            System.Diagnostics.Process.Start("http://google.de");
        }

        private void SeriesFolderPacker_Click(object sender, EventArgs e)
        {
            Funktionen.SeriesFolderPacker dlg = new Funktionen.SeriesFolderPacker();
            dlg.Show();
        }

        private void seriestojellyfin_Click(object sender, EventArgs e)
        {
            Funktionen.seriestojellyfin dlg = new Funktionen.seriestojellyfin();
            dlg.Show();
        }
    }
}
