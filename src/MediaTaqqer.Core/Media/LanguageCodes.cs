namespace MediaTaqqer.Core.Media;

/// <summary>
/// Vergleicht Sprachangaben unabhängig von der Schreibweise. Für dieselbe Sprache sind bis zu drei Codes in Umlauf:
/// ISO 639-1 („de“), ISO 639-2/T („deu“) und ISO 639-2/B („ger“, so schreibt es Matroska). Dazu kommen
/// Sprach-Tags mit Region wie „de-AT“.
/// </summary>
public static class LanguageCodes
{
    /// <summary>Code für „Sprache nicht angegeben“.</summary>
    public const string Undefined = "und";

    /// <summary>Alle Sprachen mit zweistelligem Code: ISO 639-1 / 639-2/T und, falls abweichend, / 639-2/B.</summary>
    private const string Codes =
        """
        aa/aar ab/abk ae/ave af/afr ak/aka am/amh an/arg ar/ara as/asm av/ava ay/aym az/aze ba/bak be/bel bg/bul
        bi/bis bm/bam bn/ben bo/bod/tib br/bre bs/bos ca/cat ce/che ch/cha co/cos cr/cre cs/ces/cze cu/chu
        cv/chv cy/cym/wel da/dan de/deu/ger dv/div dz/dzo ee/ewe el/ell/gre en/eng eo/epo es/spa et/est
        eu/eus/baq fa/fas/per ff/ful fi/fin fj/fij fo/fao fr/fra/fre fy/fry ga/gle gd/gla gl/glg gn/grn gu/guj
        gv/glv ha/hau he/heb hi/hin ho/hmo hr/hrv ht/hat hu/hun hy/hye/arm hz/her ia/ina id/ind ie/ile ig/ibo
        ii/iii ik/ipk io/ido is/isl/ice it/ita iu/iku ja/jpn jv/jav ka/kat/geo kg/kon ki/kik kj/kua kk/kaz
        kl/kal km/khm kn/kan ko/kor kr/kau ks/kas ku/kur kv/kom kw/cor ky/kir la/lat lb/ltz lg/lug li/lim ln/lin
        lo/lao lt/lit lu/lub lv/lav mg/mlg mh/mah mi/mri/mao mk/mkd/mac ml/mal mn/mon mr/mar ms/msa/may mt/mlt
        my/mya/bur na/nau nb/nob nd/nde ne/nep ng/ndo nl/nld/dut nn/nno no/nor nr/nbl nv/nav ny/nya oc/oci
        oj/oji om/orm or/ori os/oss pa/pan pi/pli pl/pol ps/pus pt/por qu/que rm/roh rn/run ro/ron/rum ru/rus
        rw/kin sa/san sc/srd sd/snd se/sme sg/sag si/sin sk/slk/slo sl/slv sm/smo sn/sna so/som sq/sqi/alb
        sr/srp ss/ssw st/sot su/sun sv/swe sw/swa ta/tam te/tel tg/tgk th/tha ti/tir tk/tuk tl/tgl tn/tsn to/ton
        tr/tur ts/tso tt/tat tw/twi ty/tah ug/uig uk/ukr ur/urd uz/uzb ve/ven vi/vie vo/vol wa/wln wo/wol xh/xho
        yi/yid yo/yor za/zha zh/zho/chi zu/zul
        """;

    private static readonly Dictionary<string, string> ToTwoLetter = BuildMap();

    private static Dictionary<string, string> BuildMap()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in Codes.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var variants = entry.Split('/');
            foreach (var variant in variants)
            {
                map.Add(variant, variants[0]);
            }
        }

        // TMDb kennt nur „Norwegisch“ und schreibt „cn“ für Kantonesisch, Dateien unterscheiden genauer
        foreach (var code in (string[])["nb", "nob", "nn", "nno"]) map[code] = "no";
        foreach (var code in (string[])["cn", "cmn", "yue"]) map[code] = "zh";
        return map;
    }

    /// <summary>
    /// Einheitliche Form einer Sprachangabe: der zweistellige Code, wenn es einen gibt, sonst der Code selbst.
    /// Leere Angaben werden zu <see cref="Undefined"/>.
    /// </summary>
    public static string Normalize(string? language)
    {
        var primary = (language ?? string.Empty).Trim().Split('-', '_')[0].ToLowerInvariant();
        if (primary.Length == 0) return Undefined;

        return ToTwoLetter.GetValueOrDefault(primary, primary);
    }

    /// <summary>Deutscher Name für die Oberfläche, bei unbekannten Codes der Code selbst.</summary>
    public static string GetName(string? language)
    {
        var code = Normalize(language);
        return code == Undefined ? "ohne Angabe" : Names.GetValueOrDefault(code, code);
    }

    /// <summary>Häufige Sprachen mit deutschem Namen, z. B. für Auswahllisten. Ohne Zugriff auf die Sprachdaten des Systems, die im Container fehlen.</summary>
    public static IReadOnlyDictionary<string, string> Names { get; } = new Dictionary<string, string>
    {
        ["de"] = "Deutsch", ["en"] = "Englisch", ["ja"] = "Japanisch", ["fr"] = "Französisch", ["es"] = "Spanisch", ["it"] = "Italienisch",
        ["ko"] = "Koreanisch", ["zh"] = "Chinesisch", ["da"] = "Dänisch", ["sv"] = "Schwedisch", ["no"] = "Norwegisch", ["fi"] = "Finnisch",
        ["is"] = "Isländisch", ["nl"] = "Niederländisch", ["pl"] = "Polnisch", ["cs"] = "Tschechisch", ["ru"] = "Russisch", ["uk"] = "Ukrainisch",
        ["tr"] = "Türkisch", ["pt"] = "Portugiesisch", ["hu"] = "Ungarisch", ["ro"] = "Rumänisch", ["el"] = "Griechisch", ["ar"] = "Arabisch",
        ["he"] = "Hebräisch", ["hi"] = "Hindi", ["th"] = "Thailändisch", ["vi"] = "Vietnamesisch", ["id"] = "Indonesisch"
    };

    /// <summary>Ist das einer der bekannten Codes? (ohne „und“)</summary>
    public static bool IsKnown(string code) => ToTwoLetter.ContainsKey(code);

    /// <summary>Bezeichnen beide Angaben dieselbe Sprache? Zwei fehlende Angaben gelten als gleich.</summary>
    public static bool AreSame(string? first, string? second) => Normalize(first) == Normalize(second);
}
