namespace Filemanager.Funktionen
{
    partial class txtlisttotitle
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.select_folder = new System.Windows.Forms.Button();
            this.start = new System.Windows.Forms.Button();
            this.ordner = new System.Windows.Forms.Label();
            this.txtfile = new System.Windows.Forms.ListBox();
            this.radioButton1 = new System.Windows.Forms.RadioButton();
            this.radioButton2 = new System.Windows.Forms.RadioButton();
            this.radioButton3 = new System.Windows.Forms.RadioButton();
            this.groupBox1 = new System.Windows.Forms.GroupBox();
            this.dateien = new System.Windows.Forms.ListBox();
            this.up = new System.Windows.Forms.Button();
            this.down = new System.Windows.Forms.Button();
            this.down2 = new System.Windows.Forms.Button();
            this.up2 = new System.Windows.Forms.Button();
            this.cuthere = new System.Windows.Forms.Button();
            this.connected = new System.Windows.Forms.CheckBox();
            this.fusion = new System.Windows.Forms.Button();
            this.cutbefore = new System.Windows.Forms.Button();
            this.select_file = new System.Windows.Forms.Button();
            this.last = new System.Windows.Forms.Button();
            this.serienname = new System.Windows.Forms.TextBox();
            this.label1 = new System.Windows.Forms.Label();
            this.label2 = new System.Windows.Forms.Label();
            this.isFilm = new System.Windows.Forms.CheckBox();
            this.staffel = new System.Windows.Forms.TextBox();
            this.isDoku = new System.Windows.Forms.CheckBox();
            this.groupBox1.SuspendLayout();
            this.SuspendLayout();
            // 
            // select_folder
            // 
            this.select_folder.Location = new System.Drawing.Point(13, 13);
            this.select_folder.Name = "select_folder";
            this.select_folder.Size = new System.Drawing.Size(106, 23);
            this.select_folder.TabIndex = 0;
            this.select_folder.Text = "Ordner wählen";
            this.select_folder.UseVisualStyleBackColor = true;
            this.select_folder.Click += new System.EventHandler(this.select_folder_Click);
            // 
            // start
            // 
            this.start.Location = new System.Drawing.Point(12, 450);
            this.start.Name = "start";
            this.start.Size = new System.Drawing.Size(75, 23);
            this.start.TabIndex = 1;
            this.start.Text = "Start";
            this.start.UseVisualStyleBackColor = true;
            this.start.Click += new System.EventHandler(this.start_Click);
            // 
            // ordner
            // 
            this.ordner.AutoSize = true;
            this.ordner.Location = new System.Drawing.Point(13, 43);
            this.ordner.Name = "ordner";
            this.ordner.Size = new System.Drawing.Size(0, 13);
            this.ordner.TabIndex = 2;
            // 
            // txtfile
            // 
            this.txtfile.FormattingEnabled = true;
            this.txtfile.Location = new System.Drawing.Point(1023, 14);
            this.txtfile.Name = "txtfile";
            this.txtfile.SelectionMode = System.Windows.Forms.SelectionMode.MultiExtended;
            this.txtfile.Size = new System.Drawing.Size(308, 459);
            this.txtfile.TabIndex = 3;
            this.txtfile.SelectedIndexChanged += new System.EventHandler(this.txtfile_SelectedIndexChanged);
            // 
            // radioButton1
            // 
            this.radioButton1.AutoSize = true;
            this.radioButton1.Location = new System.Drawing.Point(6, 23);
            this.radioButton1.Name = "radioButton1";
            this.radioButton1.Size = new System.Drawing.Size(48, 17);
            this.radioButton1.TabIndex = 4;
            this.radioButton1.TabStop = true;
            this.radioButton1.Text = ".mkv";
            this.radioButton1.UseVisualStyleBackColor = true;
            this.radioButton1.CheckedChanged += new System.EventHandler(this.radioButton1_CheckedChanged);
            // 
            // radioButton2
            // 
            this.radioButton2.AutoSize = true;
            this.radioButton2.Location = new System.Drawing.Point(6, 46);
            this.radioButton2.Name = "radioButton2";
            this.radioButton2.Size = new System.Drawing.Size(48, 17);
            this.radioButton2.TabIndex = 5;
            this.radioButton2.TabStop = true;
            this.radioButton2.Text = ".mp4";
            this.radioButton2.UseVisualStyleBackColor = true;
            this.radioButton2.CheckedChanged += new System.EventHandler(this.radioButton2_CheckedChanged);
            // 
            // radioButton3
            // 
            this.radioButton3.AutoSize = true;
            this.radioButton3.Location = new System.Drawing.Point(6, 69);
            this.radioButton3.Name = "radioButton3";
            this.radioButton3.Size = new System.Drawing.Size(42, 17);
            this.radioButton3.TabIndex = 6;
            this.radioButton3.TabStop = true;
            this.radioButton3.Text = ".avi";
            this.radioButton3.UseVisualStyleBackColor = true;
            this.radioButton3.CheckedChanged += new System.EventHandler(this.radioButton3_CheckedChanged);
            // 
            // groupBox1
            // 
            this.groupBox1.Controls.Add(this.radioButton1);
            this.groupBox1.Controls.Add(this.radioButton3);
            this.groupBox1.Controls.Add(this.radioButton2);
            this.groupBox1.Location = new System.Drawing.Point(13, 73);
            this.groupBox1.Name = "groupBox1";
            this.groupBox1.Size = new System.Drawing.Size(60, 100);
            this.groupBox1.TabIndex = 7;
            this.groupBox1.TabStop = false;
            // 
            // dateien
            // 
            this.dateien.FormattingEnabled = true;
            this.dateien.Location = new System.Drawing.Point(369, 13);
            this.dateien.Name = "dateien";
            this.dateien.Size = new System.Drawing.Size(512, 459);
            this.dateien.TabIndex = 8;
            this.dateien.SelectedIndexChanged += new System.EventHandler(this.dateien_SelectedIndexChanged);
            // 
            // up
            // 
            this.up.Location = new System.Drawing.Point(288, 14);
            this.up.Name = "up";
            this.up.Size = new System.Drawing.Size(75, 23);
            this.up.TabIndex = 9;
            this.up.Text = "up";
            this.up.UseVisualStyleBackColor = true;
            this.up.Click += new System.EventHandler(this.up_Click);
            // 
            // down
            // 
            this.down.Location = new System.Drawing.Point(288, 49);
            this.down.Name = "down";
            this.down.Size = new System.Drawing.Size(75, 23);
            this.down.TabIndex = 10;
            this.down.Text = "down";
            this.down.UseVisualStyleBackColor = true;
            this.down.Click += new System.EventHandler(this.down_Click);
            // 
            // down2
            // 
            this.down2.Location = new System.Drawing.Point(942, 49);
            this.down2.Name = "down2";
            this.down2.Size = new System.Drawing.Size(75, 23);
            this.down2.TabIndex = 14;
            this.down2.Text = "down";
            this.down2.UseVisualStyleBackColor = true;
            this.down2.Click += new System.EventHandler(this.down2_Click);
            // 
            // up2
            // 
            this.up2.Location = new System.Drawing.Point(942, 14);
            this.up2.Name = "up2";
            this.up2.Size = new System.Drawing.Size(75, 23);
            this.up2.TabIndex = 13;
            this.up2.Text = "up";
            this.up2.UseVisualStyleBackColor = true;
            this.up2.Click += new System.EventHandler(this.up2_Click);
            // 
            // cuthere
            // 
            this.cuthere.ForeColor = System.Drawing.Color.Red;
            this.cuthere.Location = new System.Drawing.Point(941, 433);
            this.cuthere.Name = "cuthere";
            this.cuthere.Size = new System.Drawing.Size(75, 39);
            this.cuthere.TabIndex = 15;
            this.cuthere.Text = "nach hier abschneiden";
            this.cuthere.UseVisualStyleBackColor = true;
            this.cuthere.Click += new System.EventHandler(this.cuthere_Click);
            // 
            // connected
            // 
            this.connected.AutoSize = true;
            this.connected.Location = new System.Drawing.Point(888, 191);
            this.connected.Name = "connected";
            this.connected.Size = new System.Drawing.Size(77, 17);
            this.connected.TabIndex = 16;
            this.connected.Text = "connected";
            this.connected.UseVisualStyleBackColor = true;
            this.connected.CheckedChanged += new System.EventHandler(this.connected_CheckedChanged);
            // 
            // fusion
            // 
            this.fusion.Location = new System.Drawing.Point(942, 79);
            this.fusion.Name = "fusion";
            this.fusion.Size = new System.Drawing.Size(75, 34);
            this.fusion.TabIndex = 17;
            this.fusion.Text = "zusammenfassen";
            this.fusion.UseVisualStyleBackColor = true;
            this.fusion.Click += new System.EventHandler(this.fusion_Click);
            // 
            // cutbefore
            // 
            this.cutbefore.ForeColor = System.Drawing.Color.Red;
            this.cutbefore.Location = new System.Drawing.Point(942, 388);
            this.cutbefore.Name = "cutbefore";
            this.cutbefore.Size = new System.Drawing.Size(75, 39);
            this.cutbefore.TabIndex = 18;
            this.cutbefore.Text = "vor hier abschneiden";
            this.cutbefore.UseVisualStyleBackColor = true;
            this.cutbefore.Click += new System.EventHandler(this.cutbefore_Click);
            // 
            // select_file
            // 
            this.select_file.Location = new System.Drawing.Point(126, 13);
            this.select_file.Name = "select_file";
            this.select_file.Size = new System.Drawing.Size(75, 23);
            this.select_file.TabIndex = 19;
            this.select_file.Text = "Datei wählen";
            this.select_file.UseVisualStyleBackColor = true;
            this.select_file.Click += new System.EventHandler(this.select_file_Click);
            // 
            // last
            // 
            this.last.Location = new System.Drawing.Point(288, 85);
            this.last.Name = "last";
            this.last.Size = new System.Drawing.Size(75, 23);
            this.last.TabIndex = 20;
            this.last.Text = "ganz down";
            this.last.UseVisualStyleBackColor = true;
            this.last.Click += new System.EventHandler(this.last_Click);
            // 
            // serienname
            // 
            this.serienname.Location = new System.Drawing.Point(12, 203);
            this.serienname.Name = "serienname";
            this.serienname.Size = new System.Drawing.Size(260, 20);
            this.serienname.TabIndex = 21;
            // 
            // label1
            // 
            this.label1.AutoSize = true;
            this.label1.Location = new System.Drawing.Point(13, 187);
            this.label1.Name = "label1";
            this.label1.Size = new System.Drawing.Size(66, 13);
            this.label1.TabIndex = 22;
            this.label1.Text = "Serienname:";
            // 
            // label2
            // 
            this.label2.AutoSize = true;
            this.label2.Location = new System.Drawing.Point(14, 266);
            this.label2.Name = "label2";
            this.label2.Size = new System.Drawing.Size(40, 13);
            this.label2.TabIndex = 24;
            this.label2.Text = "Staffel:";
            // 
            // isFilm
            // 
            this.isFilm.AutoSize = true;
            this.isFilm.Location = new System.Drawing.Point(12, 242);
            this.isFilm.Name = "isFilm";
            this.isFilm.Size = new System.Drawing.Size(74, 17);
            this.isFilm.TabIndex = 25;
            this.isFilm.Text = "ist ein Film";
            this.isFilm.UseVisualStyleBackColor = true;
            this.isFilm.CheckedChanged += new System.EventHandler(this.isFilm_CheckedChanged);
            // 
            // staffel
            // 
            this.staffel.Location = new System.Drawing.Point(12, 283);
            this.staffel.Name = "staffel";
            this.staffel.Size = new System.Drawing.Size(260, 20);
            this.staffel.TabIndex = 26;
            // 
            // isDoku
            // 
            this.isDoku.AutoSize = true;
            this.isDoku.Location = new System.Drawing.Point(92, 242);
            this.isDoku.Name = "isDoku";
            this.isDoku.Size = new System.Drawing.Size(88, 17);
            this.isDoku.TabIndex = 27;
            this.isDoku.Text = "ist eine Doku";
            this.isDoku.UseVisualStyleBackColor = true;
            // 
            // txtlisttotitle
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(1343, 485);
            this.Controls.Add(this.isDoku);
            this.Controls.Add(this.staffel);
            this.Controls.Add(this.isFilm);
            this.Controls.Add(this.label2);
            this.Controls.Add(this.label1);
            this.Controls.Add(this.serienname);
            this.Controls.Add(this.last);
            this.Controls.Add(this.select_file);
            this.Controls.Add(this.cutbefore);
            this.Controls.Add(this.fusion);
            this.Controls.Add(this.connected);
            this.Controls.Add(this.cuthere);
            this.Controls.Add(this.down2);
            this.Controls.Add(this.up2);
            this.Controls.Add(this.down);
            this.Controls.Add(this.up);
            this.Controls.Add(this.dateien);
            this.Controls.Add(this.groupBox1);
            this.Controls.Add(this.txtfile);
            this.Controls.Add(this.ordner);
            this.Controls.Add(this.start);
            this.Controls.Add(this.select_folder);
            this.Name = "txtlisttotitle";
            this.Text = "txtlisttotitle";
            this.groupBox1.ResumeLayout(false);
            this.groupBox1.PerformLayout();
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Button select_folder;
        private System.Windows.Forms.Button start;
        private System.Windows.Forms.Label ordner;
        private System.Windows.Forms.ListBox txtfile;
        private System.Windows.Forms.RadioButton radioButton1;
        private System.Windows.Forms.RadioButton radioButton2;
        private System.Windows.Forms.RadioButton radioButton3;
        private System.Windows.Forms.GroupBox groupBox1;
        private System.Windows.Forms.ListBox dateien;
        private System.Windows.Forms.Button up;
        private System.Windows.Forms.Button down;
        private System.Windows.Forms.Button down2;
        private System.Windows.Forms.Button up2;
        private System.Windows.Forms.Button cuthere;
        private System.Windows.Forms.CheckBox connected;
        private System.Windows.Forms.Button fusion;
        private System.Windows.Forms.Button cutbefore;
        private System.Windows.Forms.Button select_file;
        private System.Windows.Forms.Button last;
        private System.Windows.Forms.TextBox serienname;
        private System.Windows.Forms.Label label1;
        private System.Windows.Forms.Label label2;
        private System.Windows.Forms.CheckBox isFilm;
        private System.Windows.Forms.TextBox staffel;
        private System.Windows.Forms.CheckBox isDoku;
    }
}