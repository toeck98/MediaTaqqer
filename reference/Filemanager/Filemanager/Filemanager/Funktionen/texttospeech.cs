using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Speech.Synthesis;

namespace Filemanager.Funktionen
{
    public partial class texttospeech : Form
    {
        private static SpeechSynthesizer speaker;

        public texttospeech()
        {
            InitializeComponent();
        }

        private void speech_Click(object sender, EventArgs e)
        {
            speaker = new SpeechSynthesizer();

            //In dem Fall unnötig, aber falls zB vorher OutputToWav eingestellt war
            speaker.SetOutputToDefaultAudioDevice();
            //Geschwindigkeit (-10 - 10)
            speaker.Rate = 1;
            //Lautstärke (0-100)
            speaker.Volume = 100;
            //Such passende Stimme zu angegebenen Argumenten
            speaker.SelectVoiceByHints(VoiceGender.Male, VoiceAge.Adult);
            //Text wird ausgegeben (abbrechen mit speaker.CancelAsync())
            speaker.SpeakAsync(text.Text.ToString());
        }
    }
}
