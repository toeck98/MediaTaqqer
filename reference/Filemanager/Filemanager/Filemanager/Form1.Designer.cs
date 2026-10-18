namespace Filemanager
{
    partial class Form1
    {
        /// <summary>
        /// Erforderliche Designervariable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Verwendete Ressourcen bereinigen.
        /// </summary>
        /// <param name="disposing">True, wenn verwaltete Ressourcen gelöscht werden sollen; andernfalls False.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Vom Windows Form-Designer generierter Code

        /// <summary>
        /// Erforderliche Methode für die Designerunterstützung.
        /// Der Inhalt der Methode darf nicht mit dem Code-Editor geändert werden.
        /// </summary>
        private void InitializeComponent()
        {
            this.menuStrip1 = new System.Windows.Forms.MenuStrip();
            this.funktionenToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.nameTitelToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.txtListeTitelToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.namenlisteErstellenToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.textSpeechToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.änderungsdatumAnpassenToolStripMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.nametotitle = new System.Windows.Forms.Button();
            this.groupBox1 = new System.Windows.Forms.GroupBox();
            this.groupBox2 = new System.Windows.Forms.GroupBox();
            this.mkvtool = new System.Windows.Forms.Button();
            this.changedate = new System.Windows.Forms.Button();
            this.txtlisttotitle = new System.Windows.Forms.Button();
            this.createnamelist = new System.Windows.Forms.Button();
            this.groupBox3 = new System.Windows.Forms.GroupBox();
            this.texttospeech = new System.Windows.Forms.Button();
            this.groupBox4 = new System.Windows.Forms.GroupBox();
            this.button1 = new System.Windows.Forms.Button();
            this.groupBox5 = new System.Windows.Forms.GroupBox();
            this.SeriesFolderPacker = new System.Windows.Forms.Button();
            this.seriestojellyfin = new System.Windows.Forms.Button();
            this.menuStrip1.SuspendLayout();
            this.groupBox1.SuspendLayout();
            this.groupBox2.SuspendLayout();
            this.groupBox3.SuspendLayout();
            this.groupBox4.SuspendLayout();
            this.groupBox5.SuspendLayout();
            this.SuspendLayout();
            // 
            // menuStrip1
            // 
            this.menuStrip1.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.funktionenToolStripMenuItem});
            this.menuStrip1.Location = new System.Drawing.Point(0, 0);
            this.menuStrip1.Name = "menuStrip1";
            this.menuStrip1.Size = new System.Drawing.Size(768, 24);
            this.menuStrip1.TabIndex = 0;
            this.menuStrip1.Text = "menuStrip1";
            // 
            // funktionenToolStripMenuItem
            // 
            this.funktionenToolStripMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.nameTitelToolStripMenuItem,
            this.txtListeTitelToolStripMenuItem,
            this.namenlisteErstellenToolStripMenuItem,
            this.textSpeechToolStripMenuItem,
            this.änderungsdatumAnpassenToolStripMenuItem});
            this.funktionenToolStripMenuItem.Name = "funktionenToolStripMenuItem";
            this.funktionenToolStripMenuItem.Size = new System.Drawing.Size(79, 20);
            this.funktionenToolStripMenuItem.Text = "Funktionen";
            // 
            // nameTitelToolStripMenuItem
            // 
            this.nameTitelToolStripMenuItem.Name = "nameTitelToolStripMenuItem";
            this.nameTitelToolStripMenuItem.Size = new System.Drawing.Size(219, 22);
            this.nameTitelToolStripMenuItem.Text = "Name -> Titel";
            this.nameTitelToolStripMenuItem.Click += new System.EventHandler(this.nameTitelToolStripMenuItem_Click);
            // 
            // txtListeTitelToolStripMenuItem
            // 
            this.txtListeTitelToolStripMenuItem.Name = "txtListeTitelToolStripMenuItem";
            this.txtListeTitelToolStripMenuItem.Size = new System.Drawing.Size(219, 22);
            this.txtListeTitelToolStripMenuItem.Text = "txt.Liste -> Titel";
            this.txtListeTitelToolStripMenuItem.Click += new System.EventHandler(this.txtListeTitelToolStripMenuItem_Click);
            // 
            // namenlisteErstellenToolStripMenuItem
            // 
            this.namenlisteErstellenToolStripMenuItem.Name = "namenlisteErstellenToolStripMenuItem";
            this.namenlisteErstellenToolStripMenuItem.Size = new System.Drawing.Size(219, 22);
            this.namenlisteErstellenToolStripMenuItem.Text = "Namenliste erstellen";
            this.namenlisteErstellenToolStripMenuItem.Click += new System.EventHandler(this.namenlisteErstellenToolStripMenuItem_Click);
            // 
            // textSpeechToolStripMenuItem
            // 
            this.textSpeechToolStripMenuItem.Name = "textSpeechToolStripMenuItem";
            this.textSpeechToolStripMenuItem.Size = new System.Drawing.Size(219, 22);
            this.textSpeechToolStripMenuItem.Text = "text -> speech";
            this.textSpeechToolStripMenuItem.Click += new System.EventHandler(this.textSpeechToolStripMenuItem_Click);
            // 
            // änderungsdatumAnpassenToolStripMenuItem
            // 
            this.änderungsdatumAnpassenToolStripMenuItem.Name = "änderungsdatumAnpassenToolStripMenuItem";
            this.änderungsdatumAnpassenToolStripMenuItem.Size = new System.Drawing.Size(219, 22);
            this.änderungsdatumAnpassenToolStripMenuItem.Text = "Änderungsdatum anpassen";
            this.änderungsdatumAnpassenToolStripMenuItem.Click += new System.EventHandler(this.änderungsdatumAnpassenToolStripMenuItem_Click);
            // 
            // nametotitle
            // 
            this.nametotitle.Location = new System.Drawing.Point(6, 19);
            this.nametotitle.Name = "nametotitle";
            this.nametotitle.Size = new System.Drawing.Size(86, 23);
            this.nametotitle.TabIndex = 1;
            this.nametotitle.Text = "name->title";
            this.nametotitle.UseVisualStyleBackColor = true;
            this.nametotitle.Click += new System.EventHandler(this.nametotitle_Click);
            // 
            // groupBox1
            // 
            this.groupBox1.Controls.Add(this.nametotitle);
            this.groupBox1.Location = new System.Drawing.Point(12, 27);
            this.groupBox1.Name = "groupBox1";
            this.groupBox1.Size = new System.Drawing.Size(98, 51);
            this.groupBox1.TabIndex = 2;
            this.groupBox1.TabStop = false;
            this.groupBox1.Text = "Musik";
            // 
            // groupBox2
            // 
            this.groupBox2.Controls.Add(this.seriestojellyfin);
            this.groupBox2.Controls.Add(this.mkvtool);
            this.groupBox2.Controls.Add(this.changedate);
            this.groupBox2.Controls.Add(this.txtlisttotitle);
            this.groupBox2.Controls.Add(this.createnamelist);
            this.groupBox2.Location = new System.Drawing.Point(117, 27);
            this.groupBox2.Name = "groupBox2";
            this.groupBox2.Size = new System.Drawing.Size(142, 169);
            this.groupBox2.TabIndex = 3;
            this.groupBox2.TabStop = false;
            this.groupBox2.Text = "Serien";
            // 
            // mkvtool
            // 
            this.mkvtool.Location = new System.Drawing.Point(6, 135);
            this.mkvtool.Name = "mkvtool";
            this.mkvtool.Size = new System.Drawing.Size(130, 23);
            this.mkvtool.TabIndex = 4;
            this.mkvtool.Text = "Probleme beheben";
            this.mkvtool.UseVisualStyleBackColor = true;
            this.mkvtool.Click += new System.EventHandler(this.mkvtool_Click);
            // 
            // changedate
            // 
            this.changedate.Location = new System.Drawing.Point(6, 106);
            this.changedate.Name = "changedate";
            this.changedate.Size = new System.Drawing.Size(130, 23);
            this.changedate.TabIndex = 3;
            this.changedate.Text = "Datum ändern";
            this.changedate.UseVisualStyleBackColor = true;
            this.changedate.Click += new System.EventHandler(this.changedate_Click);
            // 
            // txtlisttotitle
            // 
            this.txtlisttotitle.Location = new System.Drawing.Point(6, 48);
            this.txtlisttotitle.Name = "txtlisttotitle";
            this.txtlisttotitle.Size = new System.Drawing.Size(130, 23);
            this.txtlisttotitle.TabIndex = 2;
            this.txtlisttotitle.Text = "Namenliste->Titel";
            this.txtlisttotitle.UseVisualStyleBackColor = true;
            this.txtlisttotitle.Click += new System.EventHandler(this.txtlisttotitle_Click);
            // 
            // createnamelist
            // 
            this.createnamelist.Location = new System.Drawing.Point(6, 19);
            this.createnamelist.Name = "createnamelist";
            this.createnamelist.Size = new System.Drawing.Size(130, 23);
            this.createnamelist.TabIndex = 1;
            this.createnamelist.Text = "Namenliste erstellen";
            this.createnamelist.UseVisualStyleBackColor = true;
            this.createnamelist.Click += new System.EventHandler(this.createnamelist_Click);
            // 
            // groupBox3
            // 
            this.groupBox3.Controls.Add(this.texttospeech);
            this.groupBox3.Location = new System.Drawing.Point(265, 28);
            this.groupBox3.Name = "groupBox3";
            this.groupBox3.Size = new System.Drawing.Size(114, 100);
            this.groupBox3.TabIndex = 4;
            this.groupBox3.TabStop = false;
            this.groupBox3.Text = "Sinnlos Funktionen";
            // 
            // texttospeech
            // 
            this.texttospeech.Location = new System.Drawing.Point(6, 18);
            this.texttospeech.Name = "texttospeech";
            this.texttospeech.Size = new System.Drawing.Size(102, 23);
            this.texttospeech.TabIndex = 2;
            this.texttospeech.Text = "text->speech";
            this.texttospeech.UseVisualStyleBackColor = true;
            this.texttospeech.Click += new System.EventHandler(this.texttospeech_Click);
            // 
            // groupBox4
            // 
            this.groupBox4.Controls.Add(this.button1);
            this.groupBox4.Location = new System.Drawing.Point(386, 28);
            this.groupBox4.Name = "groupBox4";
            this.groupBox4.Size = new System.Drawing.Size(135, 50);
            this.groupBox4.TabIndex = 5;
            this.groupBox4.TabStop = false;
            this.groupBox4.Text = "GoPro";
            // 
            // button1
            // 
            this.button1.Location = new System.Drawing.Point(6, 18);
            this.button1.Name = "button1";
            this.button1.Size = new System.Drawing.Size(126, 23);
            this.button1.TabIndex = 0;
            this.button1.Text = "Automatisch umbennen";
            this.button1.UseVisualStyleBackColor = true;
            this.button1.Click += new System.EventHandler(this.button1_Click);
            // 
            // groupBox5
            // 
            this.groupBox5.Controls.Add(this.SeriesFolderPacker);
            this.groupBox5.Location = new System.Drawing.Point(12, 85);
            this.groupBox5.Name = "groupBox5";
            this.groupBox5.Size = new System.Drawing.Size(98, 100);
            this.groupBox5.TabIndex = 6;
            this.groupBox5.TabStop = false;
            this.groupBox5.Text = "Organisation";
            // 
            // SeriesFolderPacker
            // 
            this.SeriesFolderPacker.Location = new System.Drawing.Point(6, 20);
            this.SeriesFolderPacker.Name = "SeriesFolderPacker";
            this.SeriesFolderPacker.Size = new System.Drawing.Size(86, 37);
            this.SeriesFolderPacker.TabIndex = 0;
            this.SeriesFolderPacker.Text = "Staffelordner packen";
            this.SeriesFolderPacker.UseVisualStyleBackColor = true;
            this.SeriesFolderPacker.Click += new System.EventHandler(this.SeriesFolderPacker_Click);
            // 
            // seriestojellyfin
            // 
            this.seriestojellyfin.Location = new System.Drawing.Point(6, 77);
            this.seriestojellyfin.Name = "seriestojellyfin";
            this.seriestojellyfin.Size = new System.Drawing.Size(130, 23);
            this.seriestojellyfin.TabIndex = 5;
            this.seriestojellyfin.Text = "Serienordner -> Jellyfin";
            this.seriestojellyfin.UseVisualStyleBackColor = true;
            this.seriestojellyfin.Click += new System.EventHandler(this.seriestojellyfin_Click);
            // 
            // Form1
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(768, 353);
            this.Controls.Add(this.groupBox5);
            this.Controls.Add(this.groupBox4);
            this.Controls.Add(this.groupBox3);
            this.Controls.Add(this.groupBox2);
            this.Controls.Add(this.groupBox1);
            this.Controls.Add(this.menuStrip1);
            this.MainMenuStrip = this.menuStrip1;
            this.Name = "Form1";
            this.Text = "Form1";
            this.menuStrip1.ResumeLayout(false);
            this.menuStrip1.PerformLayout();
            this.groupBox1.ResumeLayout(false);
            this.groupBox2.ResumeLayout(false);
            this.groupBox3.ResumeLayout(false);
            this.groupBox4.ResumeLayout(false);
            this.groupBox5.ResumeLayout(false);
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.MenuStrip menuStrip1;
        private System.Windows.Forms.ToolStripMenuItem funktionenToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem nameTitelToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem txtListeTitelToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem namenlisteErstellenToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem textSpeechToolStripMenuItem;
        private System.Windows.Forms.ToolStripMenuItem änderungsdatumAnpassenToolStripMenuItem;
        private System.Windows.Forms.Button nametotitle;
        private System.Windows.Forms.GroupBox groupBox1;
        private System.Windows.Forms.GroupBox groupBox2;
        private System.Windows.Forms.Button changedate;
        private System.Windows.Forms.Button txtlisttotitle;
        private System.Windows.Forms.Button createnamelist;
        private System.Windows.Forms.GroupBox groupBox3;
        private System.Windows.Forms.Button texttospeech;
        private System.Windows.Forms.GroupBox groupBox4;
        private System.Windows.Forms.Button button1;
        private System.Windows.Forms.Button mkvtool;
        private System.Windows.Forms.GroupBox groupBox5;
        private System.Windows.Forms.Button SeriesFolderPacker;
        private System.Windows.Forms.Button seriestojellyfin;
    }
}

