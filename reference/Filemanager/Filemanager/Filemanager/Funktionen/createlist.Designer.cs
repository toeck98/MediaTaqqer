namespace Filemanager.Funktionen
{
    partial class createlist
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
            this.readhtml = new System.Windows.Forms.Button();
            this.txtfile = new System.Windows.Forms.ListBox();
            this.create = new System.Windows.Forms.Button();
            this.cuthere = new System.Windows.Forms.Button();
            this.delete = new System.Windows.Forms.Button();
            this.count = new System.Windows.Forms.TextBox();
            this.label1 = new System.Windows.Forms.Label();
            this.internet = new System.Windows.Forms.TextBox();
            this.SuspendLayout();
            // 
            // readhtml
            // 
            this.readhtml.Location = new System.Drawing.Point(13, 13);
            this.readhtml.Name = "readhtml";
            this.readhtml.Size = new System.Drawing.Size(75, 23);
            this.readhtml.TabIndex = 0;
            this.readhtml.Text = "HTML";
            this.readhtml.UseVisualStyleBackColor = true;
            this.readhtml.Click += new System.EventHandler(this.readhtml_Click);
            // 
            // txtfile
            // 
            this.txtfile.Anchor = ((System.Windows.Forms.AnchorStyles)(((System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left) 
            | System.Windows.Forms.AnchorStyles.Right)));
            this.txtfile.FormattingEnabled = true;
            this.txtfile.Location = new System.Drawing.Point(506, 13);
            this.txtfile.Name = "txtfile";
            this.txtfile.Size = new System.Drawing.Size(334, 407);
            this.txtfile.TabIndex = 2;
            this.txtfile.DataSourceChanged += new System.EventHandler(this.txtfile_DataSourceChanged);
            // 
            // create
            // 
            this.create.Location = new System.Drawing.Point(13, 396);
            this.create.Name = "create";
            this.create.Size = new System.Drawing.Size(75, 23);
            this.create.TabIndex = 3;
            this.create.Text = "Erzeugen";
            this.create.UseVisualStyleBackColor = true;
            this.create.Click += new System.EventHandler(this.create_Click);
            // 
            // cuthere
            // 
            this.cuthere.ForeColor = System.Drawing.Color.Red;
            this.cuthere.Location = new System.Drawing.Point(413, 354);
            this.cuthere.Name = "cuthere";
            this.cuthere.Size = new System.Drawing.Size(87, 39);
            this.cuthere.TabIndex = 16;
            this.cuthere.Text = "nach hier abschneiden";
            this.cuthere.UseVisualStyleBackColor = true;
            this.cuthere.Click += new System.EventHandler(this.cuthere_Click);
            // 
            // delete
            // 
            this.delete.ForeColor = System.Drawing.Color.Red;
            this.delete.Location = new System.Drawing.Point(413, 325);
            this.delete.Name = "delete";
            this.delete.Size = new System.Drawing.Size(87, 23);
            this.delete.TabIndex = 17;
            this.delete.Text = "Löschen";
            this.delete.UseVisualStyleBackColor = true;
            this.delete.Click += new System.EventHandler(this.delete_Click);
            // 
            // count
            // 
            this.count.Enabled = false;
            this.count.Location = new System.Drawing.Point(413, 400);
            this.count.Name = "count";
            this.count.Size = new System.Drawing.Size(87, 20);
            this.count.TabIndex = 18;
            // 
            // label1
            // 
            this.label1.AutoSize = true;
            this.label1.Location = new System.Drawing.Point(105, 18);
            this.label1.Name = "label1";
            this.label1.Size = new System.Drawing.Size(371, 13);
            this.label1.TabIndex = 19;
            this.label1.Text = "HTML Datei von wunschliste.de Episodenguide runterladen und hier einlesen";
            // 
            // internet
            // 
            this.internet.Location = new System.Drawing.Point(13, 43);
            this.internet.Name = "internet";
            this.internet.Size = new System.Drawing.Size(471, 20);
            this.internet.TabIndex = 20;
            // 
            // createlist
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(852, 430);
            this.Controls.Add(this.internet);
            this.Controls.Add(this.label1);
            this.Controls.Add(this.count);
            this.Controls.Add(this.delete);
            this.Controls.Add(this.cuthere);
            this.Controls.Add(this.create);
            this.Controls.Add(this.txtfile);
            this.Controls.Add(this.readhtml);
            this.Name = "createlist";
            this.Text = "createlist";
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.Button readhtml;
        private System.Windows.Forms.ListBox txtfile;
        private System.Windows.Forms.Button create;
        private System.Windows.Forms.Button cuthere;
        private System.Windows.Forms.Button delete;
        private System.Windows.Forms.TextBox count;
        private System.Windows.Forms.Label label1;
        private System.Windows.Forms.TextBox internet;
    }
}