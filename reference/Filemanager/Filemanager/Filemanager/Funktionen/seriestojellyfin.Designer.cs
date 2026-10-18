namespace Filemanager.Funktionen
{
    partial class seriestojellyfin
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
            this.selectseries = new System.Windows.Forms.Button();
            this.selectedSeries = new System.Windows.Forms.Label();
            this.Go = new System.Windows.Forms.Button();
            this.SuspendLayout();
            // 
            // selectseries
            // 
            this.selectseries.Location = new System.Drawing.Point(12, 12);
            this.selectseries.Name = "selectseries";
            this.selectseries.Size = new System.Drawing.Size(107, 23);
            this.selectseries.TabIndex = 0;
            this.selectseries.Text = "Serie wählen";
            this.selectseries.UseVisualStyleBackColor = true;
            this.selectseries.Click += new System.EventHandler(this.selectseries_Click);
            // 
            // selectedSeries
            // 
            this.selectedSeries.AutoSize = true;
            this.selectedSeries.Location = new System.Drawing.Point(12, 38);
            this.selectedSeries.Name = "selectedSeries";
            this.selectedSeries.Size = new System.Drawing.Size(0, 13);
            this.selectedSeries.TabIndex = 1;
            // 
            // Go
            // 
            this.Go.Location = new System.Drawing.Point(308, 68);
            this.Go.Name = "Go";
            this.Go.Size = new System.Drawing.Size(75, 23);
            this.Go.TabIndex = 2;
            this.Go.Text = "Los!";
            this.Go.UseVisualStyleBackColor = true;
            this.Go.Click += new System.EventHandler(this.Go_Click);
            // 
            // seriestojellyfin
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(395, 103);
            this.Controls.Add(this.Go);
            this.Controls.Add(this.selectedSeries);
            this.Controls.Add(this.selectseries);
            this.Name = "seriestojellyfin";
            this.Text = "seriestojellyfin";
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Button selectseries;
        private System.Windows.Forms.Label selectedSeries;
        private System.Windows.Forms.Button Go;
    }
}