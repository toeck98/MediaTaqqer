namespace Filemanager.Funktionen
{
    partial class SeriesFolderPacker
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
            this.selectFolders = new System.Windows.Forms.Button();
            this.FoldersBox = new System.Windows.Forms.ListBox();
            this.SelectDestinationFolder = new System.Windows.Forms.Button();
            this.DestiantionFolder = new System.Windows.Forms.TextBox();
            this.start = new System.Windows.Forms.Button();
            this.SuspendLayout();
            // 
            // selectFolders
            // 
            this.selectFolders.Location = new System.Drawing.Point(13, 13);
            this.selectFolders.Name = "selectFolders";
            this.selectFolders.Size = new System.Drawing.Size(103, 23);
            this.selectFolders.TabIndex = 0;
            this.selectFolders.Text = "Ordner auswählen";
            this.selectFolders.UseVisualStyleBackColor = true;
            this.selectFolders.Click += new System.EventHandler(this.selectFolders_Click);
            // 
            // FoldersBox
            // 
            this.FoldersBox.FormattingEnabled = true;
            this.FoldersBox.Location = new System.Drawing.Point(13, 43);
            this.FoldersBox.Name = "FoldersBox";
            this.FoldersBox.Size = new System.Drawing.Size(775, 394);
            this.FoldersBox.TabIndex = 1;
            // 
            // SelectDestinationFolder
            // 
            this.SelectDestinationFolder.Location = new System.Drawing.Point(653, 13);
            this.SelectDestinationFolder.Name = "SelectDestinationFolder";
            this.SelectDestinationFolder.Size = new System.Drawing.Size(25, 23);
            this.SelectDestinationFolder.TabIndex = 2;
            this.SelectDestinationFolder.Text = "...";
            this.SelectDestinationFolder.UseVisualStyleBackColor = true;
            this.SelectDestinationFolder.Click += new System.EventHandler(this.SelectDestinationFolder_Click);
            // 
            // DestiantionFolder
            // 
            this.DestiantionFolder.Location = new System.Drawing.Point(151, 15);
            this.DestiantionFolder.Name = "DestiantionFolder";
            this.DestiantionFolder.Size = new System.Drawing.Size(496, 20);
            this.DestiantionFolder.TabIndex = 3;
            this.DestiantionFolder.Text = "Zielordner wählen...";
            // 
            // start
            // 
            this.start.Location = new System.Drawing.Point(731, 13);
            this.start.Name = "start";
            this.start.Size = new System.Drawing.Size(57, 23);
            this.start.TabIndex = 4;
            this.start.Text = "Start";
            this.start.UseVisualStyleBackColor = true;
            this.start.Click += new System.EventHandler(this.start_Click);
            // 
            // SeriesFolderPacker
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(800, 450);
            this.Controls.Add(this.start);
            this.Controls.Add(this.DestiantionFolder);
            this.Controls.Add(this.SelectDestinationFolder);
            this.Controls.Add(this.FoldersBox);
            this.Controls.Add(this.selectFolders);
            this.Name = "SeriesFolderPacker";
            this.Text = "SeriesFolderPacker";
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Button selectFolders;
        private System.Windows.Forms.ListBox FoldersBox;
        private System.Windows.Forms.Button SelectDestinationFolder;
        private System.Windows.Forms.TextBox DestiantionFolder;
        private System.Windows.Forms.Button start;
    }
}