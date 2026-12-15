namespace TRUST.Services
{
    // Scam wording in languages other than English. Each constant is added to the English
    // pattern of the matching rule in ScamAnalyzer, so it gives the same warning and the same score.
    //
    // RULES FOR EDITING THIS FILE
    // - Write everything lower case and WITHOUT accents. The analyzer strips accents before matching:
    //   "felicitations", not "félicitations". Arabic is written without short vowels or hamza marks.
    // - isiZulu, isiXhosa, Sesotho and Setswana glue prefixes onto words, so those patterns
    //   deliberately do not start with \b.
    // - This is a STARTING POINT. Have a native speaker of each language read their lines before
    //   launch: a wrong phrase can flag an honest seller as a scammer.
    internal static class ScamLang
    {
        private static string Any(params string[] parts) => string.Join("|", parts);

        // "Asks for money before you get anything"
        public static readonly string MoneyFirst = Any(
            // English wording the main rule misses
            @"\b(?:send|wire) (?:me |us )?(?:the )?(?:money|funds|cash|payment) (?:first|upfront|up front|before)\b",
            // Afrikaans
            @"\b(?:betaal eers|betaal vooruit|vooruitbetaling|deposito eers|administrasiefooi|vrystellingsfooi)\b",
            // isiZulu, isiXhosa, siSwati, isiNdebele
            @"khokha (?:imali )?(?:kuqala|kucala)|thumela imali kuqala|hlawula kuqala|idiphozithi|idiposithi",
            // Sesotho, Setswana, Sepedi
            @"lefa pele|lefela pele|duela pele|duelela pele|romela (?:chelete|tsh?elete|madi) pele",
            // Swahili
            @"\b(?:lipa kwanza|tuma (?:pesa|hela|fedha) kwanza|malipo ya (?:awali|mapema)|amana|ada ya (?:usajili|usafirishaji|forodha|kuachilia))\b",
            // Hausa, Yoruba
            @"biya kudi tukuna|tura kudi tukuna|san owo saaju",
            // French
            @"\b(?:payer d'abord|payez d'abord|payer a l'avance|payez a l'avance|paiement (?:anticipe|d'avance)|acompte|frais de (?:dossier|livraison|douane|dedouanement|deblocage|transport)|virement d'abord)\b",
            // Portuguese
            @"\b(?:pagar primeiro|pague primeiro|pagamento (?:antecipado|adiantado)|adiantamento|taxa (?:de )?(?:alfandega|alfandegaria|desalfandegamento|levantamento|transporte|processamento)|transferencia primeiro)\b",
            // Arabic
            @"ادفع\s*اولا|الدفع\s*المسبق|دفع\s*مقدم|عربون|رسوم\s*(?:الشحن|الجمارك|التوصيل|التخليص|الافراج)|حول\s*(?:المبلغ|الفلوس|المال)\s*اولا",
            // Amharic
            @"ቅድመ\s*ክፍያ|በቅድሚያ\s*ክፈል"
        );

        // "Wants payment that can't be traced or reversed"
        public static readonly string Untraceable = Any(
            @"\b(?:geskenkkaart|geskenkbewys|geskenkkaarte)\b",
            @"\b(?:carte cadeau|cartes cadeaux|carte prepayee|transcash|neosurf|paysafecard)\b",
            @"\b(?:cartao presente|cartao-presente|cartao de oferta|vale presente)\b",
            @"\b(?:kadi ya zawadi|vocha)\b",
            @"بطاقة\s*(?:هدايا|هدية|شحن)|بيتكوين|عملات\s*رقمية|ويسترن\s*يونيون"
        );

        // "Asks for your PIN, OTP, password or ID"
        public static readonly string Credentials = Any(
            // Afrikaans
            @"\bwagwoord\b|\b(?:jou|u) (?:pin|otp|kaartnommer|bankbesonderhede)\b|\bkopie van (?:jou|u) id\b",
            // isiZulu, isiXhosa
            @"i-?(?:pin|otp) yakho|iphasiwedi|ipasiwedi",
            // Sesotho, Setswana
            @"phasewete|\b(?:pin|otp) (?:ea hao|ya gago)\b",
            // Swahili
            @"nenosiri|(?:namba|nambari) ya (?:siri|uthibitisho)|nakala ya kitambulisho",
            // Hausa, Yoruba, Amharic
            @"kalmar sirri|lambar sirri|oro igbaniwole|የይለፍ\s*ቃል|ሚስጥር\s*ቁጥር",
            // French
            @"\b(?:mot de passe|code (?:pin|secret|de verification|de validation|otp)|numero de carte|copie de (?:votre|ta|ton) (?:carte d'identite|piece d'identite|passeport))\b",
            // Portuguese
            @"\b(?:palavra-?passe|senha|codigo (?:de verificacao|sms|de seguranca|pin)|copia do (?:seu )?(?:bi|bilhete de identidade|passaporte))\b",
            // Arabic
            @"كلمة\s*(?:المرور|السر)|رمز\s*(?:التحقق|التفعيل)|الرقم\s*السري|كود\s*(?:التحقق|التفعيل)|صورة\s*(?:من\s*)?(?:البطاقة|الهوية|جواز)"
        );

        // "Fake proof of payment or overpayment story" (includes the "I sent it by mistake" scam)
        public static readonly string FakeProof = Any(
            // English wording the main rule misses
            @"\b(?:sent|transferred|paid) (?:it |the money |you money |you |some money )?(?:by mistake|in error|to the wrong (?:number|account|person))|(?:by mistake|in error)[^.]{0,40}(?:send|return|refund)|reverse (?:the )?(?:transaction|transfer|payment)",
            // Afrikaans
            @"\bbewys van betaling\b|\bte veel betaal\b|\bstuur (?:die )?(?:verskil|balans|kleingeld) terug\b|\bper ongeluk (?:gestuur|oorgeplaas|betaal)\b",
            // isiZulu, isiXhosa
            @"ubufakazi bokukhokha|ubungqina bentlawulo|ngikhokhe ngephutha|ndihlawule ngempazamo|ngithumele ngephutha|ndithumele ngempazamo|ngibuyisele imali|ndibuyisele imali",
            // Swahili (includes the M-Pesa "sent by mistake" scam)
            @"uthibitisho wa malipo|(?:pesa|hela|fedha)[^.]{0,30}kimakosa|kimakosa[^.]{0,30}(?:pesa|hela|fedha)|nirudishie|nirejeshee|malipo yamefanyika",
            // French
            @"\b(?:preuve de paiement|paye en trop|trop[- ]percu|renvoyez[- ]moi (?:le|la) (?:reste|difference|monnaie)|envoye par erreur)|par erreur[^.]{0,40}(?:renvoy|rembours)",
            // Portuguese
            @"\b(?:comprovativo de (?:pagamento|transferencia)|comprovante de pagamento|paguei a mais|devolva (?:a )?diferenca|enviei por engano|transferi por engano)\b",
            // Arabic
            @"اثبات\s*(?:الدفع|التحويل)|ايصال\s*(?:الدفع|التحويل)|دفعت\s*(?:مبلغا\s*)?(?:زائدا|اكثر)|(?:ارجع|رجع|اعد)\s*(?:لي)?\s*(?:الباقي|الفرق)|حولت\s*(?:المبلغ\s*)?بالخطا"
        );

        // "Can't meet, or says someone else will collect"
        public static readonly string CantMeet = Any(
            // Afrikaans
            @"\bek is (?:tans )?(?:oorsee|in die buiteland|buite die land)\b|\bmy (?:agent|bestuurder|koerier|neef|broer|man|vrou|vriend) (?:sal|gaan) (?:kom )?(?:haal|optel|afhaal)\b|\bkan nie ontmoet nie\b",
            // isiZulu, isiXhosa
            @"ngiphesheya|ndiphesheya|ndingaphesheya|ngise-?(?:overseas|abroad)|ndise-?(?:overseas|abroad)",
            // Sesotho, Setswana
            @"ke kantle ho naha|ke kwa ntle ga naga",
            // Swahili
            @"\b(?:niko|nipo|nimo) (?:nje ya nchi|ughaibuni)|\b(?:wakala|dereva|ndugu|rafiki) wangu (?:atakuja|atachukua|atakuchukulia)",
            // French
            @"\bje suis (?:actuellement )?(?:a l'etranger|hors du pays|en voyage|a l'exterieur)\b|\b(?:mon|ma) (?:agent|transporteur|transitaire|chauffeur|cousin|frere|ami|epouse|mari) (?:viendra|passera|va (?:venir|passer|recuperer)|recuperera)",
            // Portuguese
            @"\bestou (?:atualmente )?(?:no estrangeiro|fora do pais|no exterior)\b|\bo meu (?:agente|motorista|primo|irmao|amigo|transportador) (?:vai|ira) (?:buscar|levantar|recolher)\b",
            // Arabic (both spellings of the hamza, because the original text is also checked)
            @"انا\s*(?:حاليا\s*)?(?:خارج\s*(?:البلاد|البلد)|مسافر|في\s*الخارج)|(?:مندوبي|وكيلي|سائقي|شركة\s*الشحن)\s*(?:سيستلم|سيأتي|سياتي|سيمر)"
        );

        // "Pushes you to hurry"
        public static readonly string Urgency = Any(
            @"\b(?:dringend|dadelik|binne \d+ ?uur)\b",
            @"ngokushesha|ngokuphuthumayo|ngokukhawuleza",
            @"ka potlako|kapele",
            @"\b(?:haraka|mara moja|sasa hivi|ndani ya (?:saa|masaa) \d+)\b",
            @"\b(?:urgent|urgemment|immediatement|sans delai|dans les \d+ ?(?:heures|h)|dernier avertissement|derniere chance)\b",
            @"\b(?:urgente|imediatamente|ultima chance|nas proximas \d+ ?horas|dentro de \d+ ?horas)\b",
            @"عاجل|فورا|خلال\s*\d+\s*ساعة|اخر\s*فرصة"
        );

        // "Wants to move the chat somewhere else" (also catches phone numbers from outside South Africa)
        public static readonly string MoveChat = Any(
            @"\+\d{1,3}[ -]?\d(?:[ -]?\d){7,12}",
            @"\b(?:stuur (?:vir )?my (?:'n )?whatsapp|whatsapp (?:vir )?my)\b",
            @"\b(?:nitumie|niandikie|nipigie) (?:ujumbe )?(?:kwenye |kwa |on )?(?:whatsapp|telegram)\b",
            @"\b(?:contactez[- ]moi|ecrivez[- ]moi|appelez[- ]moi) (?:sur|au|a)\b",
            @"\b(?:fale comigo|contacte-me|escreva-me) (?:no|pelo|por)\b",
            @"تواصل\s*معي\s*(?:على|علي|عبر)|راسلني\s*(?:على|علي|عبر)"
        );

        // "Pretends to be an official or an office"
        public static readonly string Official = Any(
            @"\b(?:prokureur|balju|hofbevel|nalatenskap|erfenis)\b",
            @"\b(?:huissier|mandat d'arret|heritage|succession|tresor public)\b",
            @"\b(?:mahakama|urithi|wakili)\b",
            @"\b(?:heranca|tribunal|advogado|oficial de justica)\b",
            @"ميراث|محامي|محكمة"
        );

        // "Says you have won something"
        public static readonly string Won = Any(
            @"\b(?:jy het gewen|u het gewen|wenner|eis jou prys|eis u prys)\b",
            @"\buwin(?:e|ile)\b|umklomelo|\bibhaso lakho",
            @"\bo hapile\b",
            @"\b(?:umeshinda|bahati nasibu|dai zawadi|zawadi yako)\b",
            @"\b(?:vous avez gagne|felicitations|tirage au sort|loterie|reclamez (?:votre|vos) (?:prix|gain|gains|cadeau))\b",
            @"\b(?:voce ganhou|ganhou um premio|parabens|lotaria|reclame (?:o seu )?premio)\b",
            @"مبروك|لقد\s*(?:ربحت|فزت)|فزت\s*بجائزة|جائزتك"
        );

        // "Promises easy money"
        public static readonly string EasyMoney = Any(
            @"\b(?:maklike geld|vinnige geld|verdubbel (?:jou|u) geld|gewaarborgde (?:wins|inkomste|opbrengs)|werk van die huis af)\b",
            @"imali elula",
            @"\b(?:pesa rahisi|pata pesa haraka|faida ya uhakika|faida iliyohakikishwa|mara mbili ya pesa)\b",
            @"\b(?:gagnez de l'argent|argent facile|doublez (?:votre|vos) (?:argent|mise)|gains? garantis?|investissement garanti|travail a domicile)\b",
            @"\b(?:dinheiro facil|ganhe dinheiro|duplique o seu dinheiro|lucro garantido|trabalhe de casa|investimento garantido)\b",
            @"اربح\s*(?:المال|الاموال|فلوس)|ارباح\s*مضمونة|ضاعف\s*(?:اموالك|فلوسك)|استثمار\s*مضمون|العمل\s*من\s*المنزل"
        );

        // "Threatens you"
        public static readonly string Threat = Any(
            @"\b(?:jou rekening (?:sal|is|word) (?:gesluit|geblokkeer|gevries|opgeskort)|finale kennisgewing|regstappe)\b",
            @"i-?akhawunti yakho (?:izovalwa|ivaliwe|ivinjiwe|iza kuvalwa)",
            @"akaunti yako (?:itafungwa|imefungwa|imezuiwa|imesimamishwa|itazuiwa)|hatua za kisheria|utakamatwa",
            @"\b(?:votre compte (?:sera|a ete|est) (?:bloque|suspendu|ferme|desactive)|poursuites judiciaires|mise en demeure|vous serez (?:poursuivi|arrete))\b",
            @"\b(?:a sua conta (?:sera|foi|esta) (?:bloqueada|suspensa|encerrada)|acao judicial|ultimo aviso)\b",
            @"(?:سيتم|تم)\s*(?:اغلاق|تعليق|ايقاف|حظر)\s*حسابك|حسابك\s*(?:مغلق|معلق|موقوف|محظور)|اجراء\s*قانوني|مذكرة\s*(?:اعتقال|توقيف)"
        );

        // "Asks you to verify or update your details"
        public static readonly string Verify = Any(
            @"\b(?:verifieer|bevestig|dateer .{0,12}op) (?:jou|u) (?:rekening|besonderhede|profiel)\b",
            @"thibitisha akaunti yako|sasisha taarifa zako",
            @"\b(?:verifiez|confirmez|mettez a jour) (?:votre|vos) (?:compte|informations|coordonnees|donnees)\b",
            @"\b(?:confirme|verifique|atualize) (?:os seus dados|a sua conta|a sua informacao)\b",
            @"تحقق\s*من\s*حسابك|حدث\s*بياناتك|تاكيد\s*بياناتك"
        );

        // "Parcel or delivery fee"
        public static readonly string Parcel = Any(
            @"\bpakket (?:is )?(?:vasgehou|opgehou)\b|\b(?:aflewerings|doeane)fooi\b",
            @"\b(?:ada ya forodha|kifurushi chako (?:kimezuiliwa|kimekwama|kinasubiri))\b",
            @"\bcolis (?:est )?(?:bloque|retenu|en attente)\b",
            @"\b(?:encomenda (?:esta )?(?:retida|bloqueada|parada)|taxa alfandegaria|taxa de desalfandegamento)\b",
            @"الشحنة\s*(?:محتجزة|متوقفة|معلقة)|رسوم\s*(?:الجمارك|التوصيل)"
        );

        // "Job offer that asks you to pay"
        public static readonly string JobFee = Any(
            @"\b(?:registrasiefooi|opleidingsfooi|aansoekfooi)\b",
            @"\bada ya (?:kujiunga|usajili|mafunzo)\b",
            @"\bfrais d'(?:inscription|embauche)|frais de (?:formation|recrutement)\b",
            @"\btaxa de (?:inscricao|formacao|recrutamento)\b",
            @"رسوم\s*(?:التسجيل|التدريب|التوظيف)"
        );

        // "Rental or booking that asks for money before viewing"
        public static readonly string Rental = Any(
            @"\b(?:deposito om te bespreek|sleutels sal gepos)\b",
            @"\b(?:funguo zitatumwa|lipa amana kuhifadhi)\b",
            @"\b(?:acompte pour reserver|versez (?:un |l')acompte|les cles (?:seront|vous seront) envoyees)\b",
            @"\b(?:sinal para reservar|as chaves serao enviadas)\b"
        );
    }
}
