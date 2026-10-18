namespace Filemanager.Funktionen
{
    partial class changeeditdate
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
            this.year = new System.Windows.Forms.TextBox();
            this.month = new System.Windows.Forms.TextBox();
            this.day = new System.Windows.Forms.TextBox();
            this.minute = new System.Windows.Forms.TextBox();
            this.hour = new System.Windows.Forms.TextBox();
            this.label1 = new System.Windows.Forms.Label();
            this.label2 = new System.Windows.Forms.Label();
            this.label3 = new System.Windows.Forms.Label();
            this.label4 = new System.Windows.Forms.Label();
            this.label5 = new System.Windows.Forms.Label();
            this.select_folder = new System.Windows.Forms.Button();
            this.folderpathtext = new System.Windows.Forms.Label();
            this.start = new System.Windows.Forms.Button();
            this.textBox1 = new System.Windows.Forms.TextBox();
            this.open_mkvtoolnix = new System.Windows.Forms.Button();
            this.SuspendLayout();
            // 
            // year
            // 
            this.year.Location = new System.Drawing.Point(12, 38);
            this.year.MaxLength = 4;
            this.year.Name = "year";
            this.year.Size = new System.Drawing.Size(100, 20);
            this.year.TabIndex = 0;
            this.year.KeyPress += new System.Windows.Forms.KeyPressEventHandler(this.year_KeyPress);
            // 
            // month
            // 
            this.month.Location = new System.Drawing.Point(118, 38);
            this.month.MaxLength = 2;
            this.month.Name = "month";
            this.month.Size = new System.Drawing.Size(100, 20);
            this.month.TabIndex = 1;
            this.month.KeyPress += new System.Windows.Forms.KeyPressEventHandler(this.month_KeyPress);
            // 
            // day
            // 
            this.day.Location = new System.Drawing.Point(224, 38);
            this.day.MaxLength = 2;
            this.day.Name = "day";
            this.day.Size = new System.Drawing.Size(100, 20);
            this.day.TabIndex = 2;
            this.day.KeyPress += new System.Windows.Forms.KeyPressEventHandler(this.day_KeyPress);
            // 
            // minute
            // 
            this.minute.Location = new System.Drawing.Point(436, 38);
            this.minute.MaxLength = 2;
            this.minute.Name = "minute";
            this.minute.Size = new System.Drawing.Size(100, 20);
            this.minute.TabIndex = 3;
            this.minute.KeyPress += new System.Windows.Forms.KeyPressEventHandler(this.minute_KeyPress);
            // 
            // hour
            // 
            this.hour.Location = new System.Drawing.Point(330, 38);
            this.hour.MaxLength = 2;
            this.hour.Name = "hour";
            this.hour.Size = new System.Drawing.Size(100, 20);
            this.hour.TabIndex = 4;
            this.hour.KeyPress += new System.Windows.Forms.KeyPressEventHandler(this.hour_KeyPress);
            // 
            // label1
            // 
            this.label1.AutoSize = true;
            this.label1.Location = new System.Drawing.Point(49, 22);
            this.label1.Name = "label1";
            this.label1.Size = new System.Drawing.Size(27, 13);
            this.label1.TabIndex = 5;
            this.label1.Text = "Jahr";
            // 
            // label2
            // 
            this.label2.AutoSize = true;
            this.label2.Location = new System.Drawing.Point(153, 22);
            this.label2.Name = "label2";
            this.label2.Size = new System.Drawing.Size(37, 13);
            this.label2.TabIndex = 6;
            this.label2.Text = "Monat";
            // 
            // label3
            // 
            this.label3.AutoSize = true;
            this.label3.Location = new System.Drawing.Point(261, 22);
            this.label3.Name = "label3";
            this.label3.Size = new System.Drawing.Size(26, 13);
            this.label3.TabIndex = 7;
            this.label3.Text = "Tag";
            // 
            // label4
            // 
            this.label4.AutoSize = true;
            this.label4.Location = new System.Drawing.Point(361, 22);
            this.label4.Name = "label4";
            this.label4.Size = new System.Drawing.Size(41, 13);
            this.label4.TabIndex = 8;
            this.label4.Text = "Stunde";
            // 
            // label5
            // 
            this.label5.AutoSize = true;
            this.label5.Location = new System.Drawing.Point(467, 22);
            this.label5.Name = "label5";
            this.label5.Size = new System.Drawing.Size(39, 13);
            this.label5.TabIndex = 9;
            this.label5.Text = "Minute";
            // 
            // select_folder
            // 
            this.select_folder.Location = new System.Drawing.Point(12, 81);
            this.select_folder.Name = "select_folder";
            this.select_folder.Size = new System.Drawing.Size(100, 23);
            this.select_folder.TabIndex = 10;
            this.select_folder.Text = "Ordner Wählen";
            this.select_folder.UseVisualStyleBackColor = true;
            this.select_folder.Click += new System.EventHandler(this.select_folder_Click);
            // 
            // folderpathtext
            // 
            this.folderpathtext.AutoSize = true;
            this.folderpathtext.ForeColor = System.Drawing.Color.Red;
            this.folderpathtext.Location = new System.Drawing.Point(119, 86);
            this.folderpathtext.Name = "folderpathtext";
            this.folderpathtext.Size = new System.Drawing.Size(92, 13);
            this.folderpathtext.TabIndex = 11;
            this.folderpathtext.Text = "nichts ausgewählt";
            // 
            // start
            // 
            this.start.Location = new System.Drawing.Point(461, 86);
            this.start.Name = "start";
            this.start.Size = new System.Drawing.Size(75, 23);
            this.start.TabIndex = 12;
            this.start.Text = "Starten";
            this.start.UseVisualStyleBackColor = true;
            this.start.Click += new System.EventHandler(this.start_Click);
            // 
            // textBox1
            // 
            this.textBox1.Location = new System.Drawing.Point(12, 111);
            this.textBox1.Multiline = true;
            this.textBox1.Name = "textBox1";
            this.textBox1.Size = new System.Drawing.Size(524, 473);
            this.textBox1.TabIndex = 13;
            // 
            // open_mkvtoolnix
            // 
            this.open_mkvtoolnix.Location = new System.Drawing.Point(461, 590);
            this.open_mkvtoolnix.Name = "open_mkvtoolnix";
            this.open_mkvtoolnix.Size = new System.Drawing.Size(75, 23);
            this.open_mkvtoolnix.TabIndex = 14;
            this.open_mkvtoolnix.Text = "MKVToolNix";
            this.open_mkvtoolnix.UseVisualStyleBackColor = true;
            this.open_mkvtoolnix.Click += new System.EventHandler(this.open_mkvtoolnix_Click);
            // 
            // changeeditdate
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(555, 618);
            this.Controls.Add(this.open_mkvtoolnix);
            this.Controls.Add(this.textBox1);
            this.Controls.Add(this.start);
            this.Controls.Add(this.folderpathtext);
            this.Controls.Add(this.select_folder);
            this.Controls.Add(this.label5);
            this.Controls.Add(this.label4);
            this.Controls.Add(this.label3);
            this.Controls.Add(this.label2);
            this.Controls.Add(this.label1);
            this.Controls.Add(this.hour);
            this.Controls.Add(this.minute);
            this.Controls.Add(this.day);
            this.Controls.Add(this.month);
            this.Controls.Add(this.year);
            this.Name = "changeeditdate";
            this.Text = "changeeditdate";
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.TextBox year;
        private System.Windows.Forms.TextBox month;
        private System.Windows.Forms.TextBox day;
        private System.Windows.Forms.TextBox minute;
        private System.Windows.Forms.TextBox hour;
        private System.Windows.Forms.Label label1;
        private System.Windows.Forms.Label label2;
        private System.Windows.Forms.Label label3;
        private System.Windows.Forms.Label label4;
        private System.Windows.Forms.Label label5;
        private System.Windows.Forms.Button select_folder;
        private System.Windows.Forms.Label folderpathtext;
        private System.Windows.Forms.Button start;
        private System.Windows.Forms.TextBox textBox1;
        private System.Windows.Forms.Button open_mkvtoolnix;
    }
}