using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Net;
using System.IO;
using System.Text.RegularExpressions;

namespace Filemanager.Funktionen
{
    public partial class createlist : Form
    {
        FolderBrowserDialog folderdlg = new FolderBrowserDialog();
        string htmlcode = "";
        string episodenumber = "";
        int qay;
        int nextepisodenumber = 0;
        string episode = "";
        List<string> liste = new List<string>();

        public createlist()
        {
            InitializeComponent();
        }

        private void readhtml_Click(object sender, EventArgs e)
        {
            Cursor = Cursors.WaitCursor;
            if (internet.Text != "")
            {
                /*
                nextepisodenumber = 1;
                liste.Clear();
                Alte Methode, hab was besseres entdeckt
                HttpWebRequest request = (HttpWebRequest)HttpWebRequest.Create(internet.Text);
                HttpWebResponse response = (HttpWebResponse)request.GetResponse();
                StreamReader txt = new StreamReader(response.GetResponseStream());
                htmlcode = txt.ReadToEnd();
                txt.Close();
                response.Close();

                while (htmlcode.Contains("<span itemprop=\"name\">"))
                {
                    htmlcode = htmlcode.Substring(htmlcode.IndexOf("<div role=\"cell\" itemprop=\"episodeNumber\" content=\"") + 51, htmlcode.Count() - htmlcode.IndexOf("<div role=\"cell\" itemprop=\"episodeNumber\" content=\"") - 51);
                    if (int.TryParse(htmlcode.Substring(0, htmlcode.IndexOf("\"")), out qay))
                    {
                        episodenumber = nextepisodenumber.ToString();
                        nextepisodenumber++;
                    }

                    if (htmlcode.IndexOf("<span itemprop=\"name\">") < htmlcode.IndexOf("<span title=\"Titel unbekannt\">") || htmlcode.IndexOf("<span title=\"Titel unbekannt\">") == -1)
                    {
                        htmlcode = htmlcode.Substring(htmlcode.IndexOf("<span itemprop=\"name\">") + 22, htmlcode.Count() - htmlcode.IndexOf("<span itemprop=\"name\">") - 22);
                        episode = htmlcode.Substring(0, htmlcode.IndexOf("<"));
                    }
                    else
                    {
                        htmlcode = htmlcode.Substring(htmlcode.IndexOf("<span title=\"Titel unbekannt\">") + 30, htmlcode.Count() - htmlcode.IndexOf("<span title=\"Titel unbekannt\">") - 30);
                        episode = "-";
                    }

                    foreach(var x in illegal)
                    {
                        if (episode.Contains(x))
                            episode = episode.Remove(episode.IndexOfAny(illegal), 1);
                    }
                    liste.Add(fillup(episodenumber) + ". " + episode);
                }
                txtfile.DataSource = null;
                txtfile.DataSource = liste;
            }
            */
                txtfile.Items.Clear();
                var html = new HtmlAgilityPack.HtmlWeb();
                var doc = html.Load(internet.Text);

                //var episodes = doc.DocumentNode.SelectNodes("//span[@]")
                var numbers = doc.DocumentNode.SelectNodes("//span[@class='epl1']");
                var names = doc.DocumentNode.SelectNodes("//span[@class='epl3']");

                if (numbers.Count != names.Count)
                {
                    int x = 0;
                    while(numbers.Count>x)
                    if (!Regex.IsMatch(numbers[x].InnerText, @"^\d+$"))
                        {
                            numbers.Remove(x);
                        }
                    else
                        {
                            x++;
                        }
                }
                
                for (int x = 0; x < numbers.Count || x < names.Count; x++)
                {
                    string line = "";

                    line = fillup(numbers[x].InnerText.Replace(".","")) + ". ";
                    try
                    {
                        int startIndex = names[x].OuterHtml.IndexOf("<strong>") + "<strong>".Length;
                        int length = names[x].OuterHtml.IndexOf("</strong>") - startIndex;
                        line += names[x].OuterHtml.Substring(startIndex,length);
                    }
                    catch
                    {
                        line += names[x].InnerText;
                    }

                    line = prepareLine(line);

                    txtfile.Items.Add(line);
                }

                Cursor = Cursors.Default;
            }
        }

        private string prepareLine(string line)
        {
            line = replaceSonderzeichen(line);
            line = filterIllegalCharacters(line);

            return line;
        }

        private string replaceSonderzeichen(string line)
        {
            line = line.Replace("&ouml;", "ö");
            line = line.Replace("&Ouml;", "Ö");
            line = line.Replace("&uuml;", "ü");
            line = line.Replace("&Uuml;", "Ü");
            line = line.Replace("&auml;", "ä");
            line = line.Replace("&Auml;", "Ä");
            line = line.Replace("&amp;" , "&");
            line = line.Replace("&#39;", "'");
            line = line.Replace("&szlig;", "ß");
            line = line.Replace("&quot;", "\"");
            line = line.Replace("&eacute;", "é");
            line = line.Replace("&", "und");
            line = line.Replace("ndash;", "-");

            return line;
        }

        private string filterIllegalCharacters(string line)
        {
            char[] illegal = new char[15] { '~', '"', '#', '%', '&', '*', ':', '<', '>', '?', '/', '\\', '{', '|', '}' };

            while (line.IndexOfAny(illegal) != -1)
                line = line.Remove(line.IndexOfAny(illegal), 1);

            return line;
        }

        private string fillup(string number)
        {
            while (number.Length < 3) //Weil wegen dem Punkt 4
            {
                number = "0" + number;
            }
            return number;
        }

        private void cuthere_Click(object sender, EventArgs e)
        {
            while (txtfile.Items.Count - 1 > txtfile.SelectedIndex)
                txtfile.Items.RemoveAt(txtfile.SelectedIndex + 1);
        }

        private void delete_Click(object sender, EventArgs e)
        {
            txtfile.Items.RemoveAt(txtfile.SelectedIndex);
        }

        private void create_Click(object sender, EventArgs e)
        {
            if (folderdlg.ShowDialog() == DialogResult.OK)
            {
                StreamWriter file = new StreamWriter(folderdlg.SelectedPath + "\\namefile.txt");
                file.Flush();

                foreach(var item in txtfile.Items)
                    file.WriteLine(item.ToString());

                file.Close();
            }
        }

        private void txtfile_DataSourceChanged(object sender, EventArgs e)
        {
            count.Text = txtfile.Items.Count.ToString();
        }
    }
}
