namespace Filemanager.Funktionen
{
    partial class nametotitle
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
            this.foldersearch = new System.Windows.Forms.Button();
            this.folderpathtext = new System.Windows.Forms.Label();
            this.start = new System.Windows.Forms.Button();
            this.delete_titles = new System.Windows.Forms.Button();
            this.SuspendLayout();
            // 
            // foldersearch
            // 
            this.foldersearch.Location = new System.Drawing.Point(108, 84);
            this.foldersearch.Name = "foldersearch";
            this.foldersearch.Size = new System.Drawing.Size(126, 23);
            this.foldersearch.TabIndex = 0;
            this.foldersearch.Text = "Ordner auswählen";
            this.foldersearch.UseVisualStyleBackColor = true;
            this.foldersearch.Click += new System.EventHandler(this.foldersearch_Click);
            // 
            // folderpathtext
            // 
            this.folderpathtext.AutoSize = true;
            this.folderpathtext.Location = new System.Drawing.Point(105, 68);
            this.folderpathtext.Name = "folderpathtext";
            this.folderpathtext.Size = new System.Drawing.Size(0, 13);
            this.folderpathtext.TabIndex = 1;
            // 
            // start
            // 
            this.start.Enabled = false;
            this.start.Location = new System.Drawing.Point(134, 139);
            this.start.Name = "start";
            this.start.Size = new System.Drawing.Size(75, 23);
            this.start.TabIndex = 2;
            this.start.Text = "Start";
            this.start.UseVisualStyleBackColor = true;
            this.start.Click += new System.EventHandler(this.start_Click);
            // 
            // delete_titles
            // 
            this.delete_titles.Location = new System.Drawing.Point(119, 168);
            this.delete_titles.Name = "delete_titles";
            this.delete_titles.Size = new System.Drawing.Size(100, 23);
            this.delete_titles.TabIndex = 3;
            this.delete_titles.Text = "Lösche alle Titel";
            this.delete_titles.UseVisualStyleBackColor = true;
            this.delete_titles.Click += new System.EventHandler(this.delete_titles_Click);
            // 
            // nametotitle
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(345, 253);
            this.Controls.Add(this.delete_titles);
            this.Controls.Add(this.start);
            this.Controls.Add(this.folderpathtext);
            this.Controls.Add(this.foldersearch);
            this.Name = "nametotitle";
            this.Text = "nametotitle";
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Button foldersearch;
        private System.Windows.Forms.Label folderpathtext;
        private System.Windows.Forms.Button start;
        private System.Windows.Forms.Button delete_titles;
    }
}