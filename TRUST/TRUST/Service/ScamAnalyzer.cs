using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace TRUST.Services
{
    public class ScamFinding
    {
        public string Title { get; set; } = "";
        public string Explanation { get; set; } = "";
        public int Weight { get; set; }
        public string Matched { get; set; } = "";   // the words that triggered it, shown to the person
    }

    public class LinkFinding
    {
        public string Url { get; set; } = "";
        public string Host { get; set; } = "";
        public List<string> Warnings { get; set; } = new();
        public bool Suspicious => Warnings.Count > 0;
        public bool Serious { get; set; }               // fake brand, hidden address, number address, look-alike letters
    }

    public class ScamAnalysis
    {
        public int Score { get; set; }                   // 0 to 100
        public string Level { get; set; } = "None";      // None, Low, Medium, High
        public string Headline { get; set; } = "";
        public List<ScamFinding> Findings { get; set; } = new();
        public List<LinkFinding> Links { get; set; } = new();
        public List<string> Advice { get; set; } = new();
        public bool HasZaDomain { get; set; }            // a suspicious .za address was found
    }

    // Looks for common scam patterns. It is a rule-based checker: it can spot warning signs,
    // but it can never prove that something is safe, and it does not keep anything it checks.
    public class ScamAnalyzer
    {
        private sealed record Rule(string Title, string Explanation, int Weight, Regex Pattern, string Advice);

        private static Regex R(string pattern) =>
            new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

        // English pattern + the same idea in other languages (see ScamLang.cs)
        private static Regex R(string english, string other) => R(english + "|" + other);

        private static readonly Rule[] Rules =
        {
            new("Asks for money before you get anything",
                "Scammers ask for a deposit or a \"fee\" first. Real sellers let you see and check the item before you pay.",
                30,
                R(@"\b(?:deposit|booking fee|admin fee|release fee|clearance fee|customs fee|insurance fee|delivery fee|processing fee|pay (?:me )?(?:first|upfront|up front|in advance|before)|transfer (?:the )?(?:money|funds|payment) first|bank transfer first|advance payment)\b", ScamLang.MoneyFirst),
                "Never pay a deposit or a fee before you have seen and checked the item yourself."),

            new("Wants payment that can't be traced or reversed",
                "Gift cards, vouchers, cash-send, e-wallets and crypto are hard or impossible to get back once sent.",
                25,
                R(@"\b(?:gift ?cards?|e-?wallets?|cash ?send|western union|money ?gram|bitcoin|crypto(?:currency)?|usdt|airtime|vouchers?|1voucher|instant money)\b", ScamLang.Untraceable),
                "Be very careful with anyone who wants gift cards, vouchers, crypto or cash-send. These can't be reversed."),

            new("Asks for your PIN, OTP, password or ID",
                "Nobody honest needs your one-time PIN, password or a copy of your ID to sell you something or give you a prize.",
                40,
                R(@"\b(?:otp|one[- ]?time[- ]?pin|pin number|your pin|password|cvv|card number|your banking details|bank login|(?:send|share|give) (?:me |us )?(?:your |a )?(?:id|identity)(?: copy| document| number)?|copy of your id|id copy)\b", ScamLang.Credentials),
                "Never share an OTP, PIN or password with anyone, even if they say they are from your bank."),

            new("Fake proof of payment or overpayment story",
                "A screenshot or \"proof of payment\" is not payment. Scammers also \"overpay\" and ask you to send the difference back.",
                35,
                R(@"\b(?:proof of payment|\bpop\b|payment (?:is )?pending|funds? (?:will|should|is going to) (?:reflect|clear)|reflects? (?:in|within)|wrong amount|overpaid|over-?paid|paid (?:the )?wrong|(?:send|pay|refund) (?:me |you )?back (?:the )?(?:change|difference|balance|extra)|refund (?:me |you )?(?:the )?(?:change|difference|balance|extra)|reversal)\b", ScamLang.FakeProof),
                "Only trust money that is in your own bank account. Check your banking app yourself, and never send change back."),

            new("Can't meet, or says someone else will collect",
                "Scammers say they are overseas or send a \"courier\" so they never have to meet you.",
                25,
                R(@"\b(?:i'?m|i am) (?:currently |now )?(?:overseas|abroad|out of (?:the )?country|out of town|offshore)|working (?:overseas|abroad|offshore)|can'?t meet|cannot meet|courier (?:will|to) (?:collect|pick)|(?:my )?(?:agent|driver|courier|cousin|brother|husband|wife|friend) (?:will|to|is going to) (?:collect|pick)|shipping (?:company|agent)|collection agent", ScamLang.CantMeet),
                "Meet in a busy public place, in daylight, and deal with the person yourself."),

            new("Pushes you to hurry",
                "Scammers rush you so you don't stop and think.",
                15,
                R(@"\b(?:urgent(?:ly)?|act now|last chance|today only|right now|immediately|within (?:the next )?\d+ ?(?:hours?|hrs?|mins?|minutes?)|hurry|limited time|someone else (?:is )?(?:interested|wants|ready)|first (?:one )?to pay)\b", ScamLang.Urgency),
                "Take your time. A real deal will still be there after you have checked it."),

            new("Wants to move the chat somewhere else",
                "Moving to WhatsApp, Telegram or a phone call removes the record of what was promised.",
                10,
                R(@"\b(?:whats ?app me|message me on|text me on|move to whats ?app|telegram|call me on|contact me (?:on|at)|email me at|my (?:number|whats ?app) is)\b|(?:\+27|\b0)[6-8]\d[ -]?\d{3}[ -]?\d{4}\b", ScamLang.MoveChat),
                "Keep the conversation where there is a record of it, and save screenshots."),

            new("Pretends to be an official or an office",
                "Scammers pretend to be SASSA, UIF, SARS, lawyers, the sheriff or the police to get money or details.",
                15,
                R(@"\b(?:sassa|uif|sars|home affairs|grant|pension|funeral cover|insurance claim|sheriff|attorney|lawyer|law firm|court order|saps|unclaimed|beneficiary|inheritance)\b", ScamLang.Official),
                "If someone says they are from an official office, look up that office's number yourself and call it. Don't use the number they gave you."),

            new("Says you have won something",
                "You can't win a competition you never entered.",
                30,
                R(@"\b(?:you'?ve won|you have won|you won|winner|lottery|prize|congratulations|claim your (?:prize|reward|money|winnings))\b", ScamLang.Won),
                "Ignore prize messages. Real prizes never ask you to pay or send your ID."),

            new("Promises easy money",
                "\"Guaranteed\" profit, doubling your money and easy work-from-home offers are classic scams.",
                25,
                R(@"\b(?:guaranteed (?:returns?|profit|income)|double your money|easy money|quick money|get rich|work from home|no experience (?:needed|required)|earn r? ?\d{3,}|investment opportunity|forex|crypto trading)", ScamLang.EasyMoney),
                "If it sounds too good to be true it is. No honest investment guarantees profit."),

            new("Threatens you",
                "Threats about closed accounts, arrests or legal action are used to frighten you into acting.",
                20,
                R(@"\b(?:account (?:will be|has been|is) (?:closed|suspended|blocked|frozen|locked)|legal action|arrest(?:ed)?|warrant|you will be (?:charged|sued|arrested)|final notice)\b", ScamLang.Threat),
                "Real banks and offices don't threaten you by message. Phone them on a number you looked up yourself."),

            new("Asks you to \"verify\" or \"update\" your details",
                "Messages that ask you to confirm your account or card details are usually trying to steal them.",
                20,
                R(@"\b(?:verify|confirm|update|unlock|reactivate|validate) your (?:account|details|profile|bank|card|identity)\b", ScamLang.Verify),
                "Don't tap links to confirm your details. Open your bank's app or type its address yourself."),

            new("Parcel or delivery fee",
                "Scammers say a parcel is held and ask for a small \"release\" or \"redelivery\" fee.",
                25,
                R(@"\b(?:parcel|package|consignment) (?:is )?(?:held|on hold|stuck|waiting|undelivered)|redelivery fee|unpaid (?:customs|delivery)\b", ScamLang.Parcel),
                "Check a parcel with the courier using the tracking number from your own order."),

            new("Job offer that asks you to pay",
                "Honest employers never charge you to apply, train or start work.",
                25,
                R(@"\b(?:registration fee|uniform fee|training fee|application fee|police clearance fee|medical fee)\b", ScamLang.JobFee),
                "Never pay to get a job."),

            new("Rental or booking that asks for money before viewing",
                "Fake landlords ask for a deposit to \"reserve\" a place you haven't seen.",
                30,
                R(@"\b(?:deposit (?:before|to) (?:view|viewing)|pay (?:the )?deposit to (?:secure|reserve)|keys? (?:will be )?(?:posted|couriered|sent))\b", ScamLang.Rental),
                "View a property in person, and meet the owner or agent, before you pay anything."),

            new("Asks you to send back a code",
                "Scammers trigger a verification code (from Google, WhatsApp or your bank) and ask you to read it out. Whoever has the code takes over your account.",
                40,
                R(@"\b(?:i (?:just )?sent you a (?:\d+[- ]?digit |verification |security )?code|send (?:me |us )?(?:back )?the (?:\d+[- ]?digit |verification |security )?code|google voice|code (?:i|we) (?:just )?sent|read (?:me |out )?the code)\b"),
                "Never share a code that arrives by SMS or WhatsApp. Anyone who has it can take over your account."),

            new("Fake payment link or \"safe\" escrow",
                "Scammers send a link that looks like a payment or escrow page. It steals your card details or just takes your money.",
                30,
                R(@"\b(?:escrow|secure ?pay(?:ment)?|payment (?:link|portal|page)|click (?:the |this )?link to (?:receive|get|claim|confirm) (?:your |the )?(?:payment|money|funds)|pay (?:through|via|using) (?:my|our|the) (?:link|portal|website|agent))\b"),
                "Don't pay through a link or \"escrow\" site that someone sends you. Pay in person after checking the item.")
        };

        private static readonly HashSet<string> Shorteners = new(StringComparer.OrdinalIgnoreCase)
        {
            "bit.ly", "tinyurl.com", "t.co", "goo.gl", "cutt.ly", "rb.gy", "is.gd", "ow.ly"
        };

        private static readonly HashSet<string> OddTlds = new(StringComparer.OrdinalIgnoreCase)
        {
            "xyz", "top", "click", "buzz", "link", "icu", "cfd", "sbs", "cyou", "rest", "monster", "quest"
        };

        // brand word -> the real website(s) it belongs to
        private static readonly (string Brand, string Token, string[] Domains)[] Brands =
        {
            ("FNB", "fnb", new[] { "fnb.co.za" }),
            ("Absa", "absa", new[] { "absa.co.za" }),
            ("Capitec", "capitec", new[] { "capitecbank.co.za" }),
            ("Nedbank", "nedbank", new[] { "nedbank.co.za" }),
            ("Standard Bank", "standardbank", new[] { "standardbank.co.za" }),
            ("SARS", "sars", new[] { "sars.gov.za" }),
            ("SASSA", "sassa", new[] { "sassa.gov.za" }),
            ("Takealot", "takealot", new[] { "takealot.com" }),
            ("Gumtree", "gumtree", new[] { "gumtree.co.za" }),
            ("OLX", "olx", new[] { "olx.co.za" }),
            ("PayPal", "paypal", new[] { "paypal.com" })
        };

        private static readonly Regex LinkPattern = new(
            @"(?:https?://|www\.)[^\s<>""']+|\b(?:bit\.ly|tinyurl\.com|t\.co|goo\.gl|cutt\.ly|rb\.gy|is\.gd|ow\.ly)/[^\s<>""']+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

        private static readonly Regex SpacedLetters = new(@"\b(?:\p{L}[ .\-_*]){3,}\p{L}\b",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

        private static readonly Regex LeetBetweenLetters = new(@"(?<=\p{L})[01345@$]+(?=\p{L})",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

        private static readonly Regex Separators = new(@"[ .\-_*]",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250));

        public ScamAnalysis Analyze(string input)
        {
            var text = Normalize(input);
            var result = new ScamAnalysis();

            // ---------- words and phrases ----------
            // check the text as written, with accents/tricks stripped, and with letter-swaps undone
            var folded = Fold(text);
            var variants = new[] { text, folded, Deobfuscate(folded) }.Distinct().ToArray();

            foreach (var rule in Rules)
            {
                Match? m = null;
                foreach (var v in variants)
                {
                    try { m = rule.Pattern.Match(v); }
                    catch (RegexMatchTimeoutException) { m = null; continue; }
                    if (m.Success) break;
                }
                if (m is null || !m.Success) continue;

                result.Findings.Add(new ScamFinding
                {
                    Title = rule.Title,
                    Explanation = rule.Explanation,
                    Weight = rule.Weight,
                    Matched = Shorten(m.Value)
                });

                if (!result.Advice.Contains(rule.Advice)) result.Advice.Add(rule.Advice);
            }

            // shouting
            int letters = text.Count(char.IsLetter);
            int upper = text.Count(char.IsUpper);
            if ((letters > 30 && upper * 100 / letters > 50) || text.Contains("!!!"))
            {
                result.Findings.Add(new ScamFinding
                {
                    Title = "Lots of capital letters or exclamation marks",
                    Explanation = "Shouting is often used to create panic or excitement.",
                    Weight = 5
                });
            }

            // ---------- links ----------
            foreach (Match m in LinkPattern.Matches(text).Cast<Match>().Take(10))
            {
                var url = m.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']');
                var link = AnalyzeLink(url);
                result.Links.Add(link);
                if (link.Suspicious && link.Host.EndsWith(".za")) result.HasZaDomain = true;
            }

            // a fake bank or SASSA link is a strong sign on its own, so it counts for more
            int suspiciousLinks = result.Links.Count(l => l.Suspicious);
            int seriousLinks = result.Links.Count(l => l.Serious);
            int linkScore = Math.Min(40, seriousLinks * 30 + (suspiciousLinks - seriousLinks) * 15);

            if (suspiciousLinks > 0)
                result.Advice.Add("Don't tap links in messages like this. Type the real website address yourself.");

            // ---------- score ----------
            int score = result.Findings.Sum(f => f.Weight) + linkScore;

            // several different warning signs together are worse than the sum suggests
            if (result.Findings.Count >= 3) score += 10;

            result.Score = Math.Min(100, score);

            (result.Level, result.Headline) = result.Score switch
            {
                >= 60 => ("High", "This has several strong warning signs of a scam. Treat it as a scam: don't pay, don't share any details, and stop replying."),
                >= 30 => ("Medium", "This has warning signs. Be very careful, and check properly before you pay or share anything."),
                >= 1 => ("Low", "A few small warning signs. They might be innocent, but stay careful."),
                _ => ("None", "We didn't find any common scam warning signs. That does NOT prove it's safe. Scammers change their wording, so still be careful.")
            };

            return result;
        }

        private static string Normalize(string? input)
        {
            var s = (input ?? "").Replace('’', '\'').Replace('‘', '\'');
            s = Regex.Replace(s, @"\s+", " ").Trim();
            return s.Length > 3000 ? s[..3000] : s;
        }

        // lower case, no accents, no invisible characters, look-alike letters turned into plain ones
        private static string Fold(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var ch in s.Normalize(NormalizationForm.FormKD))
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat == UnicodeCategory.NonSpacingMark || cat == UnicodeCategory.Format) continue;

                var c = char.ToLowerInvariant(ch);
                sb.Append(c switch
                {
                    'ɛ' => 'e',
                    'ɔ' => 'o',
                    'а' => 'a',
                    'е' => 'e',
                    'о' => 'o',
                    'р' => 'p',
                    'с' => 'c',
                    'х' => 'x',
                    'у' => 'y',
                    'і' => 'i',
                    _ => c
                });
            }
            return sb.ToString();
        }

        // "d.e.p.o.s.i.t" -> "deposit", "g1ft c@rd" -> "gift card"
        private static string Deobfuscate(string folded)
        {
            try
            {
                var s = SpacedLetters.Replace(folded, m => Separators.Replace(m.Value, ""));
                return LeetBetweenLetters.Replace(s, m => new string(m.Value.Select(c => c switch
                {
                    '0' => 'o',
                    '1' => 'i',
                    '3' => 'e',
                    '4' => 'a',
                    '5' => 's',
                    '@' => 'a',
                    '$' => 's',
                    _ => c
                }).ToArray()));
            }
            catch (RegexMatchTimeoutException) { return folded; }
        }

        private static string Shorten(string s) => s.Length > 60 ? s[..60] + "..." : s;

        private static LinkFinding AnalyzeLink(string raw)
        {
            var finding = new LinkFinding { Url = raw.Length > 120 ? raw[..120] + "..." : raw };

            var withScheme = raw.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? raw : "https://" + raw;
            if (!Uri.TryCreate(withScheme, UriKind.Absolute, out var uri))
            {
                finding.Warnings.Add("This link looks broken or odd, so it can't be checked.");
                return finding;
            }

            var host = uri.Host.ToLowerInvariant().TrimEnd('.');
            finding.Host = host;

            if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                finding.Warnings.Add("It doesn't use https, so the connection isn't secure.");

            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                finding.Warnings.Add("It has an @ sign, which can hide the real website it goes to.");
                finding.Serious = true;
            }

            if (IPAddress.TryParse(host, out _))
            {
                finding.Warnings.Add("It uses a number address instead of a website name.");
                finding.Serious = true;
            }

            if (host.Contains("xn--"))
            {
                finding.Warnings.Add("It uses look-alike characters that can imitate a real name.");
                finding.Serious = true;
            }

            if (Shorteners.Contains(host))
                finding.Warnings.Add("A short link hides where it really goes. Ask for the full address instead.");

            // pretending to be a bank, SARS, SASSA and so on
            var labels = host.Split('.', '-');
            foreach (var (brand, token, domains) in Brands)
            {
                bool mentionsBrand = token.Length <= 5
                    ? labels.Contains(token)
                    : labels.Any(l => l.Contains(token));

                bool isReal = domains.Any(d => host == d || host.EndsWith("." + d));

                if (mentionsBrand && !isReal)
                {
                    finding.Warnings.Add($"The address uses the name \"{brand}\" but isn't {brand}'s real website. Type the real address yourself.");
                    finding.Serious = true;
                }
            }

            var tld = host.Contains('.') ? host[(host.LastIndexOf('.') + 1)..] : "";
            if (OddTlds.Contains(tld))
                finding.Warnings.Add($"It ends in \".{tld}\", which is common on throwaway scam sites.");

            if (labels.Length >= 6 || host.Count(c => c == '-') >= 3)
                finding.Warnings.Add("The address is very long or full of hyphens, a common trick to look official.");

            return finding;
        }
    }
}