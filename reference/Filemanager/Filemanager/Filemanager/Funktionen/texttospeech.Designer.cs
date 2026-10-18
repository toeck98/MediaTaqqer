namespace Filemanager.Funktionen
{
    partial class texttospeech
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
            this.text = new System.Windows.Forms.TextBox();
            this.speech = new System.Windows.Forms.Button();
            this.SuspendLayout();
            // 
            // text
            // 
            this.text.Location = new System.Drawing.Point(12, 12);
            this.text.Name = "text";
            this.text.Size = new System.Drawing.Size(260, 20);
            this.text.TabIndex = 0;
            // 
            // speech
            // 
            this.speech.Location = new System.Drawing.Point(98, 39);
            this.speech.Name = "speech";
            this.speech.Size = new System.Drawing.Size(75, 23);
            this.speech.TabIndex = 1;
            this.speech.Text = "Vorlesen";
            this.speech.UseVisualStyleBackColor = true;
            this.speech.Click += new System.EventHandler(this.speech_Click);
            // 
            // texttospeech
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(284, 86);
            this.Controls.Add(this.speech);
            this.Controls.Add(this.text);
            this.Name = "texttospeech";
            this.Text = "Text zu Sprache";
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.TextBox text;
        private System.Windows.Forms.Button speech;
    }
}