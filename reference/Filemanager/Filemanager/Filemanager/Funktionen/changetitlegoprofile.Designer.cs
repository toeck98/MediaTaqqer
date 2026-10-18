namespace Filemanager.Funktionen
{
    partial class changetitlegoprofile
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
            this.finddirectory = new System.Windows.Forms.Button();
            this.folderpathtext = new System.Windows.Forms.Label();
            this.start = new System.Windows.Forms.Button();
            this.nameforfiles = new System.Windows.Forms.TextBox();
            this.label2 = new System.Windows.Forms.Label();
            this.SuspendLayout();
            // 
            // finddirectory
            // 
            this.finddirectory.Location = new System.Drawing.Point(13, 13);
            this.finddirectory.Name = "finddirectory";
            this.finddirectory.Size = new System.Drawing.Size(86, 23);
            this.finddirectory.TabIndex = 0;
            this.finddirectory.Text = "Ordner wählen";
            this.finddirectory.UseVisualStyleBackColor = true;
            this.finddirectory.Click += new System.EventHandler(this.finddirectory_Click);
            // 
            // folderpathtext
            // 
            this.folderpathtext.AutoSize = true;
            this.folderpathtext.Location = new System.Drawing.Point(13, 43);
            this.folderpathtext.Name = "folderpathtext";
            this.folderpathtext.Size = new System.Drawing.Size(0, 13);
            this.folderpathtext.TabIndex = 1;
            // 
            // start
            // 
            this.start.Location = new System.Drawing.Point(12, 102);
            this.start.Name = "start";
            this.start.Size = new System.Drawing.Size(86, 23);
            this.start.TabIndex = 2;
            this.start.Text = "Umbennen";
            this.start.UseVisualStyleBackColor = true;
            this.start.Click += new System.EventHandler(this.start_Click);
            // 
            // nameforfiles
            // 
            this.nameforfiles.Location = new System.Drawing.Point(13, 76);
            this.nameforfiles.Name = "nameforfiles";
            this.nameforfiles.Size = new System.Drawing.Size(480, 20);
            this.nameforfiles.TabIndex = 3;
            // 
            // label2
            // 
            this.label2.AutoSize = true;
            this.label2.Location = new System.Drawing.Point(499, 79);
            this.label2.Name = "label2";
            this.label2.Size = new System.Drawing.Size(119, 13);
            this.label2.TabIndex = 4;
            this.label2.Text = "+ \"#*fortlaufende zahl*\"";
            // 
            // changetitlegoprofile
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(635, 136);
            this.Controls.Add(this.label2);
            this.Controls.Add(this.nameforfiles);
            this.Controls.Add(this.start);
            this.Controls.Add(this.folderpathtext);
            this.Controls.Add(this.finddirectory);
            this.Name = "changetitlegoprofile";
            this.Text = "changetitlegoprofile";
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Button finddirectory;
        private System.Windows.Forms.Label folderpathtext;
        private System.Windows.Forms.Button start;
        private System.Windows.Forms.TextBox nameforfiles;
        private System.Windows.Forms.Label label2;
    }
}