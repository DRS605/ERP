namespace AlxorCore.Nucleo.Comun;

/// <summary>
/// Cómo se llama cada país en los idiomas de los documentos. Los de la ISO 3166-1, más Kosovo e Irlanda del Norte: los mismos que se pueden
/// elegir en una ficha.
/// </summary>
public static class NombresDePais
{
    private static readonly Dictionary<string, string[]> Nombres = Tabla.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(l => l.Split('|')).ToDictionary(c => c[0], c => c[1..], StringComparer.OrdinalIgnoreCase);

    // De lo que se puede leer en un domicilio (el código o el nombre en español) a su código.
    private static readonly Dictionary<string, string> Codigos = Nombres.Select(p => (Escrito: p.Value[0], Codigo: p.Key)).Append((Escrito: "EL", Codigo: "GR"))
        .Concat(Nombres.Keys.Select(c => (Escrito: c, Codigo: c))).GroupBy(p => p.Escrito, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First().Codigo, StringComparer.OrdinalIgnoreCase);

    /// <summary>El nombre del país en ese idioma. Admite su código o su nombre en español; lo que no reconoce lo deja como está.</summary>
    /// <param name="idioma">Null = en español.</param>
    public static string En(string? idioma, string pais)
    {
        ArgumentNullException.ThrowIfNull(pais);
        return Codigos.TryGetValue(pais.Trim(), out var codigo) ? Nombres[codigo][Idiomas.Posicion(idioma)] : pais.Trim();
    }

    /// <summary>¿Es el código ISO 3166 de un país?</summary>
    public static bool Existe(string? codigo) => codigo is not null && Nombres.ContainsKey(codigo);

    // Código y nombre en español, inglés, francés, alemán, italiano y portugués (CLDR).
    private const string Tabla = """
        AF|Afganistán|Afghanistan|Afghanistan|Afghanistan|Afghanistan|Afeganistão
        AL|Albania|Albania|Albanie|Albanien|Albania|Albânia
        DE|Alemania|Germany|Allemagne|Deutschland|Germania|Alemanha
        AD|Andorra|Andorra|Andorre|Andorra|Andorra|Andorra
        AO|Angola|Angola|Angola|Angola|Angola|Angola
        AI|Anguila|Anguilla|Anguilla|Anguilla|Anguilla|Anguila
        AQ|Antártida|Antarctica|Antarctique|Antarktis|Antartide|Antártida
        AG|Antigua y Barbuda|Antigua & Barbuda|Antigua-et-Barbuda|Antigua und Barbuda|Antigua e Barbuda|Antígua e Barbuda
        SA|Arabia Saudí|Saudi Arabia|Arabie saoudite|Saudi-Arabien|Arabia Saudita|Arábia Saudita
        DZ|Argelia|Algeria|Algérie|Algerien|Algeria|Argélia
        AR|Argentina|Argentina|Argentine|Argentinien|Argentina|Argentina
        AM|Armenia|Armenia|Arménie|Armenien|Armenia|Arménia
        AW|Aruba|Aruba|Aruba|Aruba|Aruba|Aruba
        AU|Australia|Australia|Australie|Australien|Australia|Austrália
        AT|Austria|Austria|Autriche|Österreich|Austria|Áustria
        AZ|Azerbaiyán|Azerbaijan|Azerbaïdjan|Aserbaidschan|Azerbaigian|Azerbaijão
        BS|Bahamas|Bahamas|Bahamas|Bahamas|Bahamas|Baamas
        BD|Bangladés|Bangladesh|Bangladesh|Bangladesch|Bangladesh|Bangladeche
        BB|Barbados|Barbados|Barbade|Barbados|Barbados|Barbados
        BH|Baréin|Bahrain|Bahreïn|Bahrain|Bahrein|Barém
        BE|Bélgica|Belgium|Belgique|Belgien|Belgio|Bélgica
        BZ|Belice|Belize|Belize|Belize|Belize|Belize
        BJ|Benín|Benin|Bénin|Benin|Benin|Benim
        BM|Bermudas|Bermuda|Bermudes|Bermuda|Bermuda|Bermudas
        BY|Bielorrusia|Belarus|Biélorussie|Belarus|Bielorussia|Bielorrússia
        BO|Bolivia|Bolivia|Bolivie|Bolivien|Bolivia|Bolívia
        BA|Bosnia y Herzegovina|Bosnia & Herzegovina|Bosnie-Herzégovine|Bosnien und Herzegowina|Bosnia ed Erzegovina|Bósnia e Herzegovina
        BW|Botsuana|Botswana|Botswana|Botsuana|Botswana|Botsuana
        BR|Brasil|Brazil|Brésil|Brasilien|Brasile|Brasil
        BN|Brunéi|Brunei|Brunei|Brunei Darussalam|Brunei|Brunei
        BG|Bulgaria|Bulgaria|Bulgarie|Bulgarien|Bulgaria|Bulgária
        BF|Burkina Faso|Burkina Faso|Burkina Faso|Burkina Faso|Burkina Faso|Burquina Faso
        BI|Burundi|Burundi|Burundi|Burundi|Burundi|Burundi
        BT|Bután|Bhutan|Bhoutan|Bhutan|Bhutan|Butão
        CV|Cabo Verde|Cape Verde|Cap-Vert|Cabo Verde|Capo Verde|Cabo Verde
        KH|Camboya|Cambodia|Cambodge|Kambodscha|Cambogia|Camboja
        CM|Camerún|Cameroon|Cameroun|Kamerun|Camerun|Camarões
        CA|Canadá|Canada|Canada|Kanada|Canada|Canadá
        BQ|Caribe neerlandés|Caribbean Netherlands|Pays-Bas caribéens|Karibische Niederlande|Caraibi Olandesi|Países Baixos Caribenhos
        QA|Catar|Qatar|Qatar|Katar|Qatar|Catar
        TD|Chad|Chad|Tchad|Tschad|Ciad|Chade
        CZ|Chequia|Czechia|Tchéquie|Tschechien|Cechia|Chéquia
        CL|Chile|Chile|Chili|Chile|Cile|Chile
        CN|China|China|Chine|China|Cina|China
        CY|Chipre|Cyprus|Chypre|Zypern|Cipro|Chipre
        VA|Ciudad del Vaticano|Vatican City|État de la Cité du Vatican|Vatikanstadt|Città del Vaticano|Cidade do Vaticano
        CO|Colombia|Colombia|Colombie|Kolumbien|Colombia|Colômbia
        KM|Comoras|Comoros|Comores|Komoren|Comore|Comores
        CG|Congo|Congo|Congo|Kongo|Congo|Congo
        CD|Congo (República Democrática)|Congo (Democratic Republic)|Congo (République démocratique)|Kongo (Demokratische Republik)|Congo (Repubblica Democratica)|Congo (República Democrática)
        KP|Corea del Norte|North Korea|Corée du Nord|Nordkorea|Corea del Nord|Coreia do Norte
        KR|Corea del Sur|South Korea|Corée du Sud|Südkorea|Corea del Sud|Coreia do Sul
        CI|Costa de Marfil|Ivory Coast|Côte d'Ivoire|Elfenbeinküste|Costa d'Avorio|Costa do Marfim
        CR|Costa Rica|Costa Rica|Costa Rica|Costa Rica|Costa Rica|Costa Rica
        HR|Croacia|Croatia|Croatie|Kroatien|Croazia|Croácia
        CU|Cuba|Cuba|Cuba|Kuba|Cuba|Cuba
        CW|Curazao|Curaçao|Curaçao|Curaçao|Curaçao|Curaçau
        DK|Dinamarca|Denmark|Danemark|Dänemark|Danimarca|Dinamarca
        DM|Dominica|Dominica|Dominique|Dominica|Dominica|Domínica
        EC|Ecuador|Ecuador|Équateur|Ecuador|Ecuador|Equador
        EG|Egipto|Egypt|Égypte|Ägypten|Egitto|Egito
        SV|El Salvador|El Salvador|Salvador|El Salvador|El Salvador|Salvador
        AE|Emiratos Árabes Unidos|United Arab Emirates|Émirats arabes unis|Vereinigte Arabische Emirate|Emirati Arabi Uniti|Emirados Árabes Unidos
        ER|Eritrea|Eritrea|Érythrée|Eritrea|Eritrea|Eritreia
        SK|Eslovaquia|Slovakia|Slovaquie|Slowakei|Slovacchia|Eslováquia
        SI|Eslovenia|Slovenia|Slovénie|Slowenien|Slovenia|Eslovénia
        ES|España|Spain|Espagne|Spanien|Spagna|Espanha
        US|Estados Unidos|United States|États-Unis|Vereinigte Staaten|Stati Uniti|Estados Unidos
        EE|Estonia|Estonia|Estonie|Estland|Estonia|Estónia
        SZ|Esuatini|Eswatini|Eswatini|Eswatini|Eswatini|Essuatíni
        ET|Etiopía|Ethiopia|Éthiopie|Äthiopien|Etiopia|Etiópia
        PH|Filipinas|Philippines|Philippines|Philippinen|Filippine|Filipinas
        FI|Finlandia|Finland|Finlande|Finnland|Finlandia|Finlândia
        FJ|Fiyi|Fiji|Fidji|Fidschi|Figi|Fiji
        FR|Francia|France|France|Frankreich|Francia|França
        GA|Gabón|Gabon|Gabon|Gabun|Gabon|Gabão
        GM|Gambia|Gambia|Gambie|Gambia|Gambia|Gâmbia
        GE|Georgia|Georgia|Géorgie|Georgien|Georgia|Geórgia
        GH|Ghana|Ghana|Ghana|Ghana|Ghana|Gana
        GI|Gibraltar|Gibraltar|Gibraltar|Gibraltar|Gibilterra|Gibraltar
        GD|Granada|Grenada|Grenade|Grenada|Grenada|Granada
        GR|Grecia|Greece|Grèce|Griechenland|Grecia|Grécia
        GL|Groenlandia|Greenland|Groenland|Grönland|Groenlandia|Gronelândia
        GP|Guadalupe|Guadeloupe|Guadeloupe|Guadeloupe|Guadalupa|Guadalupe
        GU|Guam|Guam|Guam|Guam|Guam|Guame
        GT|Guatemala|Guatemala|Guatemala|Guatemala|Guatemala|Guatemala
        GF|Guayana Francesa|French Guiana|Guyane française|Französisch-Guayana|Guyana Francese|Guiana Francesa
        GG|Guernesey|Guernsey|Guernesey|Guernsey|Guernsey|Guernesey
        GN|Guinea|Guinea|Guinée|Guinea|Guinea|Guiné
        GQ|Guinea Ecuatorial|Equatorial Guinea|Guinée équatoriale|Äquatorialguinea|Guinea Equatoriale|Guiné Equatorial
        GW|Guinea-Bisáu|Guinea-Bissau|Guinée-Bissau|Guinea-Bissau|Guinea-Bissau|Guiné-Bissau
        GY|Guyana|Guyana|Guyana|Guyana|Guyana|Guiana
        HT|Haití|Haiti|Haïti|Haiti|Haiti|Haiti
        HN|Honduras|Honduras|Honduras|Honduras|Honduras|Honduras
        HK|Hong Kong|Hong Kong|Hong Kong|Hongkong|Hong Kong|Hong Kong
        HU|Hungría|Hungary|Hongrie|Ungarn|Ungheria|Hungria
        IN|India|India|Inde|Indien|India|Índia
        ID|Indonesia|Indonesia|Indonésie|Indonesien|Indonesia|Indonésia
        IQ|Irak|Iraq|Irak|Irak|Iraq|Iraque
        IR|Irán|Iran|Iran|Iran|Iran|Irão
        IE|Irlanda|Ireland|Irlande|Irland|Irlanda|Irlanda
        XI|Irlanda del Norte|Northern Ireland|Irlande du Nord|Nordirland|Irlanda del Nord|Irlanda do Norte
        BV|Isla Bouvet|Bouvet Island|Île Bouvet|Bouvetinsel|Isola Bouvet|Ilha Bouvet
        IM|Isla de Man|Isle of Man|Île de Man|Isle of Man|Isola di Man|Ilha de Man
        CX|Isla de Navidad|Christmas Island|Île Christmas|Weihnachtsinsel|Isola Christmas|Ilha do Natal
        NF|Isla Norfolk|Norfolk Island|Île Norfolk|Norfolkinsel|Isola Norfolk|Ilha Norfolk
        IS|Islandia|Iceland|Islande|Island|Islanda|Islândia
        AX|Islas Aland|Åland Islands|Îles Åland|Ålandinseln|Isole Åland|Alanda
        KY|Islas Caimán|Cayman Islands|Îles Caïmans|Kaimaninseln|Isole Cayman|Ilhas Caimão
        CC|Islas Cocos|Cocos (Keeling) Islands|Îles Cocos|Kokosinseln|Isole Cocos (Keeling)|Ilhas dos Cocos (Keeling)
        CK|Islas Cook|Cook Islands|Îles Cook|Cookinseln|Isole Cook|Ilhas Cook
        FO|Islas Feroe|Faroe Islands|Îles Féroé|Färöer|Isole Fær Øer|Ilhas Faroé
        GS|Islas Georgia del Sur y Sandwich del Sur|South Georgia & South Sandwich Islands|Géorgie du Sud-et-les Îles Sandwich du Sud|Südgeorgien und die Südlichen Sandwichinseln|Georgia del Sud e Sandwich Australi|Ilhas Geórgia do Sul e Sandwich do Sul
        HM|Islas Heard y McDonald|Heard Island & McDonald Islands|Îles Heard-et-MacDonald|Heard und McDonaldinseln|Isole Heard e McDonald|Ilhas Heard e McDonald
        FK|Islas Malvinas|Falkland Islands|Îles Malouines|Falklandinseln|Isole Falkland|Ilhas Falkland
        MP|Islas Marianas del Norte|Northern Mariana Islands|Îles Mariannes du Nord|Nördliche Marianen|Isole Marianne Settentrionali|Ilhas Marianas do Norte
        MH|Islas Marshall|Marshall Islands|Îles Marshall|Marshallinseln|Isole Marshall|Ilhas Marshall
        UM|Islas menores alejadas de EE. UU.|U.S. Outlying Islands|Îles mineures éloignées des États-Unis|Amerikanische Überseeinseln|Isole Minori Esterne degli Stati Uniti|Ilhas Menores Afastadas dos EUA
        PN|Islas Pitcairn|Pitcairn Islands|Îles Pitcairn|Pitcairninseln|Isole Pitcairn|Ilhas Pitcairn
        SB|Islas Salomón|Solomon Islands|Îles Salomon|Salomonen|Isole Salomone|Ilhas Salomão
        TC|Islas Turcas y Caicos|Turks & Caicos Islands|Îles Turques-et-Caïques|Turks- und Caicosinseln|Isole Turks e Caicos|Ilhas Turcas e Caicos
        VG|Islas Vírgenes Británicas|British Virgin Islands|Îles Vierges britanniques|Britische Jungferninseln|Isole Vergini Britanniche|Ilhas Virgens Britânicas
        VI|Islas Vírgenes de EE. UU.|U.S. Virgin Islands|Îles Vierges des États-Unis|Amerikanische Jungferninseln|Isole Vergini Americane|Ilhas Virgens dos EUA
        IL|Israel|Israel|Israël|Israel|Israele|Israel
        IT|Italia|Italy|Italie|Italien|Italia|Itália
        JM|Jamaica|Jamaica|Jamaïque|Jamaika|Giamaica|Jamaica
        JP|Japón|Japan|Japon|Japan|Giappone|Japão
        JE|Jersey|Jersey|Jersey|Jersey|Jersey|Jersey
        JO|Jordania|Jordan|Jordanie|Jordanien|Giordania|Jordânia
        KZ|Kazajistán|Kazakhstan|Kazakhstan|Kasachstan|Kazakistan|Cazaquistão
        KE|Kenia|Kenya|Kenya|Kenia|Kenya|Quénia
        KG|Kirguistán|Kyrgyzstan|Kirghizstan|Kirgisistan|Kirghizistan|Quirguistão
        KI|Kiribati|Kiribati|Kiribati|Kiribati|Kiribati|Quiribáti
        XK|Kosovo|Kosovo|Kosovo|Kosovo|Kosovo|Kosovo
        KW|Kuwait|Kuwait|Koweït|Kuwait|Kuwait|Koweit
        LA|Laos|Laos|Laos|Laos|Laos|Laos
        LS|Lesoto|Lesotho|Lesotho|Lesotho|Lesotho|Lesoto
        LV|Letonia|Latvia|Lettonie|Lettland|Lettonia|Letónia
        LB|Líbano|Lebanon|Liban|Libanon|Libano|Líbano
        LR|Liberia|Liberia|Liberia|Liberia|Liberia|Libéria
        LY|Libia|Libya|Libye|Libyen|Libia|Líbia
        LI|Liechtenstein|Liechtenstein|Liechtenstein|Liechtenstein|Liechtenstein|Listenstaine
        LT|Lituania|Lithuania|Lituanie|Litauen|Lituania|Lituânia
        LU|Luxemburgo|Luxembourg|Luxembourg|Luxemburg|Lussemburgo|Luxemburgo
        MO|Macao|Macao|Macao|Macau|Macao|Macau
        MK|Macedonia del Norte|North Macedonia|Macédoine du Nord|Nordmazedonien|Macedonia del Nord|Macedónia do Norte
        MG|Madagascar|Madagascar|Madagascar|Madagaskar|Madagascar|Madagáscar
        MY|Malasia|Malaysia|Malaisie|Malaysia|Malaysia|Malásia
        MW|Malaui|Malawi|Malawi|Malawi|Malawi|Maláui
        MV|Maldivas|Maldives|Maldives|Malediven|Maldive|Maldivas
        ML|Mali|Mali|Mali|Mali|Mali|Mali
        MT|Malta|Malta|Malte|Malta|Malta|Malta
        MA|Marruecos|Morocco|Maroc|Marokko|Marocco|Marrocos
        MQ|Martinica|Martinique|Martinique|Martinique|Martinica|Martinica
        MU|Mauricio|Mauritius|Maurice|Mauritius|Mauritius|Maurícia
        MR|Mauritania|Mauritania|Mauritanie|Mauretanien|Mauritania|Mauritânia
        YT|Mayotte|Mayotte|Mayotte|Mayotte|Mayotte|Maiote
        MX|México|Mexico|Mexique|Mexiko|Messico|México
        FM|Micronesia|Micronesia|Micronésie|Mikronesien|Micronesia|Micronésia
        MD|Moldavia|Moldova|Moldavie|Republik Moldau|Moldavia|Moldávia
        MC|Mónaco|Monaco|Monaco|Monaco|Monaco|Mónaco
        MN|Mongolia|Mongolia|Mongolie|Mongolei|Mongolia|Mongólia
        ME|Montenegro|Montenegro|Monténégro|Montenegro|Montenegro|Montenegro
        MS|Montserrat|Montserrat|Montserrat|Montserrat|Montserrat|Monserrate
        MZ|Mozambique|Mozambique|Mozambique|Mosambik|Mozambico|Moçambique
        MM|Myanmar (Birmania)|Myanmar|Myanmar|Myanmar|Myanmar|Mianmar
        NA|Namibia|Namibia|Namibie|Namibia|Namibia|Namíbia
        NR|Nauru|Nauru|Nauru|Nauru|Nauru|Nauru
        NP|Nepal|Nepal|Népal|Nepal|Nepal|Nepal
        NI|Nicaragua|Nicaragua|Nicaragua|Nicaragua|Nicaragua|Nicarágua
        NE|Níger|Niger|Niger|Niger|Niger|Níger
        NG|Nigeria|Nigeria|Nigeria|Nigeria|Nigeria|Nigéria
        NU|Niue|Niue|Niue|Niue|Niue|Niuê
        NO|Noruega|Norway|Norvège|Norwegen|Norvegia|Noruega
        NC|Nueva Caledonia|New Caledonia|Nouvelle-Calédonie|Neukaledonien|Nuova Caledonia|Nova Caledónia
        NZ|Nueva Zelanda|New Zealand|Nouvelle-Zélande|Neuseeland|Nuova Zelanda|Nova Zelândia
        OM|Omán|Oman|Oman|Oman|Oman|Omã
        NL|Países Bajos|Netherlands|Pays-Bas|Niederlande|Paesi Bassi|Países Baixos
        PK|Pakistán|Pakistan|Pakistan|Pakistan|Pakistan|Paquistão
        PW|Palaos|Palau|Palaos|Palau|Palau|Palau
        PS|Palestina|Palestine|Palestine|Palästina|Palestina|Palestina
        PA|Panamá|Panama|Panama|Panama|Panama|Panamá
        PG|Papúa Nueva Guinea|Papua New Guinea|Papouasie-Nouvelle-Guinée|Papua-Neuguinea|Papua Nuova Guinea|Papua-Nova Guiné
        PY|Paraguay|Paraguay|Paraguay|Paraguay|Paraguay|Paraguai
        PE|Perú|Peru|Pérou|Peru|Perù|Peru
        PF|Polinesia Francesa|French Polynesia|Polynésie française|Französisch-Polynesien|Polinesia Francese|Polinésia Francesa
        PL|Polonia|Poland|Pologne|Polen|Polonia|Polónia
        PT|Portugal|Portugal|Portugal|Portugal|Portogallo|Portugal
        PR|Puerto Rico|Puerto Rico|Porto Rico|Puerto Rico|Portorico|Porto Rico
        GB|Reino Unido|United Kingdom|Royaume-Uni|Vereinigtes Königreich|Regno Unito|Reino Unido
        CF|República Centroafricana|Central African Republic|République centrafricaine|Zentralafrikanische Republik|Repubblica Centrafricana|República Centro-Africana
        DO|República Dominicana|Dominican Republic|République dominicaine|Dominikanische Republik|Repubblica Dominicana|República Dominicana
        RE|Reunión|Réunion|La Réunion|Réunion|Riunione|Reunião
        RW|Ruanda|Rwanda|Rwanda|Ruanda|Ruanda|Ruanda
        RO|Rumanía|Romania|Roumanie|Rumänien|Romania|Roménia
        RU|Rusia|Russia|Russie|Russland|Russia|Rússia
        EH|Sáhara Occidental|Western Sahara|Sahara occidental|Westsahara|Sahara Occidentale|Sara Ocidental
        WS|Samoa|Samoa|Samoa|Samoa|Samoa|Samoa
        AS|Samoa Americana|American Samoa|Samoa américaines|Amerikanisch-Samoa|Samoa Americane|Samoa Americana
        BL|San Bartolomé|St. Barthélemy|Saint-Barthélemy|St. Barthélemy|Saint-Barthélemy|São Bartolomeu
        KN|San Cristóbal y Nieves|St. Kitts & Nevis|Saint-Christophe-et-Niévès|St. Kitts und Nevis|Saint Kitts e Nevis|São Cristóvão e Neves
        SM|San Marino|San Marino|Saint-Marin|San Marino|San Marino|São Marinho
        MF|San Martín|St. Martin|Saint-Martin|St. Martin|Saint Martin|São Martinho (Saint-Martin)
        PM|San Pedro y Miquelón|St. Pierre & Miquelon|Saint-Pierre-et-Miquelon|St. Pierre und Miquelon|Saint-Pierre e Miquelon|São Pedro e Miquelão
        VC|San Vicente y las Granadinas|St. Vincent & Grenadines|Saint-Vincent-et-les Grenadines|St. Vincent und die Grenadinen|Saint Vincent e Grenadine|São Vicente e Granadinas
        SH|Santa Elena|St. Helena, Ascension & Tristan da Cunha|Sainte-Hélène|St. Helena|Sant'Elena|Santa Helena
        LC|Santa Lucía|St. Lucia|Sainte-Lucie|St. Lucia|Saint Lucia|Santa Lúcia
        ST|Santo Tomé y Príncipe|São Tomé & Príncipe|Sao Tomé-et-Principe|São Tomé und Príncipe|São Tomé e Príncipe|São Tomé e Príncipe
        SN|Senegal|Senegal|Sénégal|Senegal|Senegal|Senegal
        RS|Serbia|Serbia|Serbie|Serbien|Serbia|Sérvia
        SC|Seychelles|Seychelles|Seychelles|Seychellen|Seychelles|Seicheles
        SL|Sierra Leona|Sierra Leone|Sierra Leone|Sierra Leone|Sierra Leone|Serra Leoa
        SG|Singapur|Singapore|Singapour|Singapur|Singapore|Singapura
        SX|Sint Maarten|Sint Maarten|Saint-Martin (partie néerlandaise)|Sint Maarten|Sint Maarten|São Martinho (Sint Maarten)
        SY|Siria|Syria|Syrie|Syrien|Siria|Síria
        SO|Somalia|Somalia|Somalie|Somalia|Somalia|Somália
        LK|Sri Lanka|Sri Lanka|Sri Lanka|Sri Lanka|Sri Lanka|Sri Lanca
        ZA|Sudáfrica|South Africa|Afrique du Sud|Südafrika|Sudafrica|África do Sul
        SD|Sudán|Sudan|Soudan|Sudan|Sudan|Sudão
        SS|Sudán del Sur|South Sudan|Soudan du Sud|Südsudan|Sud Sudan|Sudão do Sul
        SE|Suecia|Sweden|Suède|Schweden|Svezia|Suécia
        CH|Suiza|Switzerland|Suisse|Schweiz|Svizzera|Suíça
        SR|Surinam|Suriname|Suriname|Suriname|Suriname|Suriname
        SJ|Svalbard y Jan Mayen|Svalbard & Jan Mayen|Svalbard et Jan Mayen|Spitzbergen und Jan Mayen|Svalbard e Jan Mayen|Svalbard e Jan Mayen
        TH|Tailandia|Thailand|Thaïlande|Thailand|Thailandia|Tailândia
        TW|Taiwán|Taiwan|Taïwan|Taiwan|Taiwan|Taiwan
        TZ|Tanzania|Tanzania|Tanzanie|Tansania|Tanzania|Tanzânia
        TJ|Tayikistán|Tajikistan|Tadjikistan|Tadschikistan|Tagikistan|Tajiquistão
        IO|Territorio Británico del Océano Índico|British Indian Ocean Territory|Territoire britannique de l'océan Indien|Britisches Territorium im Indischen Ozean|Territorio Britannico dell'Oceano Indiano|Território Britânico do Oceano Índico
        TF|Territorios Australes Franceses|French Southern and Antarctic Lands|Terres australes françaises|Französische Süd- und Antarktisgebiete|Terre Australi Francesi|Territórios Austrais Franceses
        TL|Timor-Leste|Timor-Leste|Timor oriental|Timor-Leste|Timor Est|Timor-Leste
        TG|Togo|Togo|Togo|Togo|Togo|Togo
        TK|Tokelau|Tokelau|Tokelau|Tokelau|Tokelau|Toquelau
        TO|Tonga|Tonga|Tonga|Tonga|Tonga|Tonga
        TT|Trinidad y Tobago|Trinidad & Tobago|Trinité-et-Tobago|Trinidad und Tobago|Trinidad e Tobago|Trindade e Tobago
        TN|Túnez|Tunisia|Tunisie|Tunesien|Tunisia|Tunísia
        TM|Turkmenistán|Turkmenistan|Turkménistan|Turkmenistan|Turkmenistan|Turquemenistão
        TR|Turquía|Türkiye|Turquie|Türkei|Turchia|Turquia
        TV|Tuvalu|Tuvalu|Tuvalu|Tuvalu|Tuvalu|Tuvalu
        UA|Ucrania|Ukraine|Ukraine|Ukraine|Ucraina|Ucrânia
        UG|Uganda|Uganda|Ouganda|Uganda|Uganda|Uganda
        UY|Uruguay|Uruguay|Uruguay|Uruguay|Uruguay|Uruguai
        UZ|Uzbekistán|Uzbekistan|Ouzbékistan|Usbekistan|Uzbekistan|Usbequistão
        VU|Vanuatu|Vanuatu|Vanuatu|Vanuatu|Vanuatu|Vanuatu
        VE|Venezuela|Venezuela|Venezuela|Venezuela|Venezuela|Venezuela
        VN|Vietnam|Vietnam|Viêt Nam|Vietnam|Vietnam|Vietname
        WF|Wallis y Futuna|Wallis & Futuna|Wallis-et-Futuna|Wallis und Futuna|Wallis e Futuna|Wallis e Futuna
        YE|Yemen|Yemen|Yémen|Jemen|Yemen|Iémen
        DJ|Yibuti|Djibouti|Djibouti|Dschibuti|Gibuti|Jibuti
        ZM|Zambia|Zambia|Zambie|Sambia|Zambia|Zâmbia
        ZW|Zimbabue|Zimbabwe|Zimbabwe|Simbabwe|Zimbabwe|Zimbabué
        """;
}
