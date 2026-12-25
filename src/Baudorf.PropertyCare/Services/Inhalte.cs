namespace Baudorf.PropertyCare.Services;

// Alle öffentlichen Inhalte stammen aus Andreas Vorlage (BAUDORF_Property_Care_Website_V7).
// Regeln: keine erfundenen Referenzen, Garantien oder Reaktionszeiten; Nachlass ausschließlich
// immobilienbezogen; kein 24-Stunden-Notdienst; keine Bauabnahme; keine Personenpflege.

public record Leistung(
    string Slug, string Nummer, string Kennung, Txt Titel, Txt Claim, Txt Intro, Txt Kurz,
    Txt Tag, Txt[] FuerWen, Txt[] Punkte, Txt? Grenze, string Bild);

public record MandatInfo(string Name, Txt Fuer, Txt Text, Txt[] Punkte, Txt Abschluss, bool Hervorgehoben);

public record Frage(Txt F, Txt A);

public record Artikel(string Slug, Txt Kategorie, Txt Titel, Txt Teaser, int Minuten, string Bild, Txt[] Absaetze, Txt[]? Checkliste);

public static class Inhalte
{
    public static readonly Leistung[] Leistungen =
    [
        new("nachlassbetreuung", "01", "Inherited Property Care",
            new("Immobilien-Nachlassbetreuung", "Inherited property care"),
            new("Wenn ein Zuhause voller Erinnerungen zurückbleibt.", "When a home full of memories is left behind."),
            new("Für Erben, Erbengemeinschaften und beauftragende Nachlassvertreter. Wir kümmern uns ausschließlich um die Immobilie selbst, diskret, persönlich und mit Verständnis für Ihre Situation.",
                "For heirs, communities of heirs and commissioning estate representatives. We look after the property itself only, discreetly, personally and with understanding for your situation."),
            new("Wenn ein Zuhause voller Erinnerungen zurückbleibt. Wir kümmern uns ausschließlich um die Immobilie selbst.",
                "When a home full of memories is left behind. We look after the property itself, and only the property."),
            new("Für Erben", "For heirs"),
            [new("Erben, die weit entfernt leben", "Heirs living far away"), new("Erbengemeinschaften", "Communities of heirs"), new("Nachlassvertreter", "Estate representatives")],
            [
                new("Gebäudezustand, Schlüsselbestand und Zählerstände nach Auftrag dokumentieren", "Documenting building condition, keys and meter readings as instructed"),
                new("Regelmäßige Sichtkontrollen innen und außen, Lüftung und Raumklima", "Regular visual checks inside and out, ventilation and indoor climate"),
                new("Immobilienbezogene Unterlagen erfassen, scannen und geschützt bereitstellen", "Capturing, scanning and securely providing property documents"),
                new("Wartungsbedarf und sichtbare Auffälligkeiten melden; Fachbetriebe nach Freigabe koordinieren", "Reporting maintenance needs and visible findings; coordinating specialists after your approval"),
                new("Digitale Objektberichte mit Fotos, auf Wunsch vereinbarte Zutrittsdokumentation", "Digital property reports with photos, agreed entry records on request"),
                new("Abgestimmte Maßnahmen zum Erhalt der Immobilie bis zur Entscheidung", "Agreed measures to preserve the property until a decision is made"),
            ],
            new("Keine allgemeine Nachlassverwaltung, keine Inventarisierung, Bewertung, Räumung oder Verwertung persönlicher Gegenstände, keine Erbteilung und keine Rechts- oder Steuerberatung.",
                "No general estate administration, no inventory, valuation, clearance or sale of personal belongings, no division of the estate and no legal or tax advice."),
            "interior"),

        new("leerstand-abwesenheit", "02", "Home Watch",
            new("Leerstand & Abwesenheit", "Vacancy & absence"),
            new("Ein gutes Gefühl, auch wenn Sie weit weg sind.", "Peace of mind, even when you are far away."),
            new("Für Eigentümer leerstehender Wohnungen, Häuser, Villen und Zweitwohnsitze. Ein individueller Kontrollplan schafft Nähe, auch aus der Ferne.",
                "For owners of vacant flats, houses, villas and second homes. An individual inspection plan keeps you close, even from afar."),
            new("Ein gutes Gefühl, auch wenn Sie weit weg sind. Ein individueller Kontrollplan für Häuser, Villen und Zweitwohnsitze.",
                "Peace of mind, even when you are far away. An individual inspection plan for houses, villas and second homes."),
            new("Für Eigentümer in der Ferne", "For owners far away"),
            [new("Leerstehende Häuser und Wohnungen", "Vacant houses and flats"), new("Zweitwohnsitze", "Second homes"), new("Längere Abwesenheit", "Longer absence")],
            [
                new("Digitale Besuchsprotokolle mit Datum, Uhrzeit, Fotos und optional vereinbarter Ortsbestätigung", "Digital visit logs with date, time, photos and optionally agreed location confirmation"),
                new("Briefkasten, Lüftung, Wasser- und Zählerstände nach Vereinbarung", "Mailbox, ventilation, water and meter readings as agreed"),
                new("Raumklima und sichtbare Schäden erfassen; optionale Wasser-, Temperatur- und Feuchtesensoren", "Recording indoor climate and visible damage; optional water, temperature and humidity sensors"),
                new("Zusätzliche Kontrollen nach Unwettern; auf Wunsch Außen- und Dachaufnahmen über geeignete Drohnenpartner, soweit zulässig", "Additional checks after storms; exterior and roof shots via suitable drone partners on request, where permitted"),
                new("Wartungskalender, Fachbetriebe und Zugangstermine koordinieren", "Coordinating maintenance calendar, specialists and access appointments"),
                new("Vorbereitung auf Ihre Rückkehr mit Reinigung, Raumklima und gewünschten Lieferungen", "Preparing for your return with cleaning, indoor climate and requested deliveries"),
            ],
            null, "hero"),

        new("angehoerige", "03", "Family Home Care",
            new("Immobilienfürsorge für Angehörige", "Property care for relatives"),
            new("Nähe zeigen, auch wenn Entfernung dazwischenliegt.", "Being close, even across distance."),
            new("Wenn Eltern ins Pflegeheim ziehen, länger abwesend sind oder Angehörige die Aufgaben rund um das Haus nicht selbst übernehmen können.",
                "When parents move into a care home, are away for a long time or relatives cannot take care of the house themselves."),
            new("Nähe zeigen, auch wenn Entfernung dazwischenliegt. Wenn Eltern ins Pflegeheim ziehen oder lange abwesend sind.",
                "Being close, even across distance. When parents move into a care home or are away for a long time."),
            new("Für Familien", "For families"),
            [new("Kinder, die weit entfernt leben", "Children living far away"), new("Eltern im Pflegeheim", "Parents in a care home"), new("Längere Krankenhausaufenthalte", "Longer hospital stays")],
            [
                new("Persönliches Erstgespräch und abgestimmter Betreuungsplan", "Personal first consultation and an agreed care plan"),
                new("Zustand des Hauses, Garten, Haustechnik und laufende Termine im Blick behalten", "Keeping an eye on the house, garden, building services and ongoing appointments"),
                new("Ansprechpartner für Fachbetriebe und Lieferungen vor Ort", "On-site contact for specialists and deliveries"),
                new("Unterlagen nach Auftrag scannen, durchsuchbar ordnen und Wartungstermine digital sammeln", "Scanning documents as instructed, organising them searchably and collecting maintenance dates digitally"),
                new("Geschützte Berichte und persönliche Live-Video-Rundgänge für berechtigte Familienmitglieder", "Protected reports and personal live video walk-throughs for authorised family members"),
                new("Vorbereitung auf Rückkehr oder Übergabe", "Preparing for a return or handover"),
            ],
            new("Keine Personen- oder medizinische Pflege.", "No personal or medical care."),
            "interior"),

        new("neubau-bautraeger", "04", "New Development Care",
            new("Neubauwohnungen & Bauträger", "New-build flats & developers"),
            new("Fertiggestellt. Bis zur Übergabe betreut.", "Completed. Looked after until handover."),
            new("Für Bauträger und Projektentwickler: Wir betreuen fertiggestellte, noch ungenutzte Wohnungen und die Zeit zwischen Fertigstellung und Einzug.",
                "For developers and project developers: we look after completed, still unused flats and the period between completion and move-in."),
            new("Fertiggestellt. Bis zur Übergabe betreut. Pflege und Kontrolle ungenutzter Einheiten bis zum Einzug.",
                "Completed. Looked after until handover. Care and inspection of unused units until move-in."),
            new("Für Bauträger", "For developers"),
            [new("Bauträger", "Developers"), new("Projektentwickler", "Project developers"), new("Eigentümer neuer Einheiten", "Owners of new units")],
            [
                new("Kontroll- und Pflegerhythmus je Einheit, zentral koordiniert", "Inspection and care rhythm per unit, coordinated centrally"),
                new("Fenster, Türen, Terrassen, Sanitärräume und Eingänge gepflegt halten", "Keeping windows, doors, terraces, bathrooms and entrances well maintained"),
                new("Raumklima und sichtbare Auffälligkeiten digital dokumentieren; optional 360°-Raumaufnahmen", "Documenting indoor climate and visible findings digitally; optional 360° room shots"),
                new("Offene Punkte und Mängelhinweise je Einheit erfassen und Nachkontrollen abstimmen", "Recording open items and defect notes per unit and agreeing follow-up checks"),
                new("Fachfirmen, Lieferungen und Übergabetermine koordinieren", "Coordinating contractors, deliveries and handover appointments"),
                new("Digitale Berichte und vergleichbare Fotodokumentation je Einheit für Projektleitung und Eigentümer", "Digital reports and comparable photo documentation per unit for project management and owners"),
            ],
            new("Keine automatische Bauabnahme.", "No automatic building acceptance."),
            "hero"),

        new("auszug-express", "05", "Move-out Express",
            new("Wohnungsübergabe & Auszug Express", "Flat handover & Move-out Express"),
            new("Ein Umzug ist anstrengend genug.", "Moving is stressful enough."),
            new("Wenn die alte Wohnung noch übergeben werden muss und Zeit oder Kraft fehlen: Wir organisieren die vereinbarten Restaufgaben.",
                "When the old flat still has to be handed over and time or energy are short: we organise the agreed remaining tasks."),
            new("Ein Umzug ist anstrengend genug. Wir organisieren die vereinbarten Restaufgaben bis zur Übergabe.",
                "Moving is stressful enough. We organise the agreed remaining tasks up to the handover."),
            new("Für Mieter & Eigentümer", "For tenants & owners"),
            [new("Mieter beim Auszug", "Tenants moving out"), new("Eigentümer bei Verkauf", "Owners selling"), new("Kurzfristige Umzüge", "Short-notice moves")],
            [
                new("Rückgabeanforderungen und Termin vorab mit Ihnen abstimmen", "Agreeing handover requirements and date with you in advance"),
                new("Besenreinigung, Endreinigung und Restarbeiten koordinieren", "Coordinating basic cleaning, final cleaning and remaining work"),
                new("Restmüll und freigegebene Gegenstände fachgerecht entsorgen lassen", "Having residual waste and approved items disposed of properly"),
                new("Digitales Übergabeprotokoll mit Zählerständen, Schlüsselbestand und Fotos; optional Video-Rundgang", "Digital handover record with meter readings, keys and photos; optional video walk-through"),
                new("Übergabe nach Auftrag und entsprechender Vollmacht begleiten", "Accompanying the handover as instructed and with the corresponding power of attorney"),
                new("Kurzfristige Einsätze auf Anfrage, auch am Wochenende", "Short-notice assignments on request, weekends included"),
            ],
            null, "interior"),
    ];

    public static Leistung? Leistung(string? slug) => Leistungen.FirstOrDefault(l => l.Slug == slug);

    public static readonly MandatInfo[] Mandate =
    [
        new("Presence", new("Für regelmäßige Präsenz", "For regular presence"),
            new("Für leerstehende Immobilien und Eigentümer, die nicht vor Ort sein können.", "For vacant properties and owners who cannot be on site."),
            [new("Vereinbarte Objektkontrollen", "Agreed property inspections"), new("Fotobericht und Meldung von Auffälligkeiten", "Photo report and notification of findings"),
             new("Briefkasten, Lüftung und Sichtkontrolle nach Vereinbarung", "Mailbox, ventilation and visual check as agreed"), new("Persönlicher Ansprechpartner", "Personal contact")],
            new("Individuelles Angebot", "Individual offer"), false),
        new("Signature", new("Für umfassende Entlastung", "For comprehensive relief"),
            new("Für Familien und Immobilienbesitzer mit laufendem Betreuungsbedarf.", "For families and property owners with ongoing care needs."),
            [new("Alle Leistungen aus Presence", "Everything in Presence"), new("Handwerker- und Liefertermine koordinieren", "Coordinating trades and deliveries"),
             new("Pflege und laufende Objektkontrollen", "Care and ongoing property inspections"), new("Individueller Maßnahmenplan und digitale Objektakte", "Individual action plan and digital property file"),
             new("Wochenendtermine nach Vereinbarung", "Weekend appointments by arrangement")],
            new("Individuelles Angebot", "Individual offer"), true),
        new("Private Office", new("Für besondere Situationen", "For special situations"),
            new("Für Erbengemeinschaften, Investoren und komplexe Immobilienaufgaben.", "For communities of heirs, investors and complex property tasks."),
            [new("Maßgeschneiderte Objektvertretung", "Tailored property representation"), new("Gebäudezustandsberichte und objektbezogene Dokumentation", "Building condition reports and property documentation"),
             new("Abgestimmte Dienstleisterkoordination", "Coordinated service providers"), new("Berichte für benannte Auftraggeber", "Reports for named clients"),
             new("All-in-Service mit koordinierten Einzelaufträgen", "All-in service with coordinated individual assignments")],
            new("Individuelles Mandat", "Individual mandate"), false),
    ];

    public static readonly Frage[] Fragen =
    [
        new(new("Muss ich BAUDORF auch mit dem Verkauf beauftragen?", "Do I also have to hire BAUDORF to sell?"),
            new("Nein. PROPERTY CARE ist unabhängig von einer Maklerbeauftragung buchbar. Sie beauftragen ausschließlich die vereinbarten Betreuungsaufgaben.",
                "No. PROPERTY CARE can be booked independently of any brokerage mandate. You only commission the agreed care tasks.")),
        new(new("Kann ich nur einen einzelnen Einsatz buchen?", "Can I book a single assignment only?"),
            new("Ja. Ob Übergabe, Handwerkertermin, Fotodokumentation oder kurzfristige Vorbereitung: Wir prüfen den Auftrag und die Verfügbarkeit und unterbreiten ein individuelles Angebot.",
                "Yes. Whether a handover, a tradesman appointment, photo documentation or short-notice preparation: we review the assignment and availability and make you an individual offer.")),
        new(new("Wo sind Sie tätig?", "Where do you operate?"),
            new("Unser Schwerpunkt ist das Ruhrgebiet sowie der Großraum Essen, Düsseldorf und Wuppertal.",
                "Our focus is the Ruhr region and the greater Essen, Düsseldorf and Wuppertal area.")),
        new(new("Übernehmen Sie die Nachlassverwaltung?", "Do you handle estate administration?"),
            new("Nein. Wir betreuen ausschließlich die Immobilie nach einem klar abgegrenzten Auftrag. Wir übernehmen keine persönlichen Nachlassgegenstände, Inventarisierung, Vermögensverwaltung, Erbteilung oder rechtliche Vertretung. Sofern ein Nachlassverwalter oder eine andere zuständige Person eingesetzt ist, stimmen wir den konkreten Auftrag mit der verfügungs- und auftragsberechtigten Person ab.",
                "No. We look after the property only, based on a clearly defined assignment. We do not handle personal estate items, inventories, asset management, division of the estate or legal representation. Where an estate administrator or another responsible person has been appointed, we agree the specific assignment with the person authorised to decide and to instruct.")),
        new(new("Können Sie auch Immobilienunterlagen digitalisieren?", "Can you also digitise property documents?"),
            new("Ja. Auf Auftrag erfassen, sortieren und scannen wir beispielsweise Pläne, Verträge, Wartungsbelege und Schriftverkehr. Wir vereinbaren die geschützte Übergabe und den Empfängerkreis. Rechtsberatung, Vollständigkeitsgarantien und amtliche Beglaubigungen sind nicht Teil dieses Services.",
                "Yes. On request we capture, sort and scan plans, contracts, maintenance records and correspondence, for example. We agree the secure handover and the circle of recipients. Legal advice, guarantees of completeness and official certification are not part of this service.")),
        new(new("Wie werden Schlüssel und sensible Daten behandelt?", "How are keys and sensitive data handled?"),
            new("Schlüsselübergabe, Zugangsrechte, Dokumentation und Empfänger der Berichte werden vorab verbindlich abgestimmt. Es werden nur die für das Mandat erforderlichen Informationen verarbeitet.",
                "Key handover, access rights, documentation and the recipients of reports are agreed bindingly in advance. Only the information required for the mandate is processed.")),
        new(new("Sind Sie auch am Wochenende erreichbar?", "Are you available at weekends?"),
            new("Ja, wir sind auch samstags und sonntags erreichbar. Unser Ziel ist eine persönliche Rückmeldung innerhalb von fünf Stunden während unserer Servicezeiten, täglich 9 bis 18 Uhr. Kurzfristige Termine stimmen wir nach Verfügbarkeit ab. Wir sind kein 24-Stunden-Notdienst und kein Ersatz für Rettungs- oder Sicherheitsdienste.",
                "Yes, we are also available on Saturdays and Sundays. Our aim is a personal reply within five hours during our service hours, daily 9 am to 6 pm. Short-notice appointments are agreed subject to availability. We are not a 24-hour emergency service and no substitute for rescue or security services.")),
        new(new("Wie werden die Kosten festgelegt?", "How are the costs determined?"),
            new("Objektgröße, Lage, Art und Rhythmus der Leistungen bestimmen die Vergütung. Sie erhalten vor Auftragserteilung ein individuelles Angebot; Zusatzleistungen werden abgestimmt.",
                "Property size, location, type and frequency of services determine the fee. You receive an individual offer before placing the order; additional services are agreed separately.")),
    ];

    /// <summary>Auswahl im Anfrageformular (Schlüssel wird gespeichert).</summary>
    public static readonly (string Key, Txt Text)[] Anliegen =
    [
        ("nachlass", new("Immobilien-Nachlassbetreuung", "Inherited property care")),
        ("leerstand", new("Leerstand & Abwesenheit", "Vacancy & absence")),
        ("angehoerige", new("Immobilienfürsorge für Angehörige", "Property care for relatives")),
        ("neubau", new("Neubauwohnungen & Bauträger", "New-build flats & developers")),
        ("auszug", new("Wohnungsübergabe & Auszug Express", "Flat handover & Move-out Express")),
        ("mandat", new("Mandat (Presence, Signature, Private Office)", "Mandate (Presence, Signature, Private Office)")),
        ("sonstiges", new("Individuelle Anfrage", "Individual request")),
    ];

    public static Txt AnliegenText(string key) =>
        Anliegen.FirstOrDefault(a => a.Key == key).Text is { De: not null } t ? t : new(key, key);

    public static readonly Artikel[] Ratgeber =
    [
        new("leerstand-wohngebaeudeversicherung", new("Versicherung", "Insurance"),
            new("Leerstand und Wohngebäudeversicherung: Was Eigentümer wissen sollten", "Vacancy and home insurance: what owners should know"),
            new("Meldepflicht, Frostschutz, Kontrollintervalle. Worauf es bei leerstehenden Häusern ankommt.", "Duty to notify, frost protection, inspection intervals. What matters with vacant houses."),
            6, "hero",
            [
                new("Steht ein Haus oder eine Wohnung länger leer, verändert sich aus Sicht vieler Versicherer das Risiko: Leitungswasserschäden bleiben länger unbemerkt, Frost kann Leitungen beschädigen, und ein unbewohntes Gebäude zieht eher ungebetene Gäste an.",
                    "When a house or flat stands empty for a longer period, many insurers see a changed risk: water damage goes unnoticed for longer, frost can damage pipes, and an unoccupied building is more likely to attract unwanted visitors."),
                new("Viele Wohngebäudeversicherungen enthalten deshalb Obliegenheiten für den Leerstand, zum Beispiel die Pflicht, einen längeren Leerstand mitzuteilen, das Gebäude in angemessenen Abständen zu kontrollieren und in der kalten Jahreszeit ausreichend zu beheizen oder wasserführende Anlagen abzusperren und zu entleeren.",
                    "Many home insurance policies therefore contain obligations for vacancy, for example the duty to report a longer vacancy, to check the building at reasonable intervals and to heat it sufficiently in the cold season or to shut off and drain water-bearing installations."),
                new("Welche Fristen und Intervalle gelten, steht in Ihrem Vertrag und den Versicherungsbedingungen. Sie unterscheiden sich von Versicherer zu Versicherer. Klären Sie die Einzelheiten deshalb direkt mit Ihrer Versicherung oder Ihrem Makler.",
                    "Which deadlines and intervals apply is set out in your policy and the insurance conditions. They differ from insurer to insurer. Please therefore clarify the details directly with your insurer or broker."),
                new("Wir unterstützen Sie bei der praktischen Seite: vereinbarte Kontrollgänge mit Datum, Uhrzeit und Fotos, Prüfung von Heizung, Wasserhaupthahn und Feuchtigkeit sowie ein nachvollziehbarer Bericht in Ihrem Kundenbereich. Eine Rechts- oder Versicherungsberatung ersetzt das nicht.",
                    "We support you with the practical side: agreed inspections with date, time and photos, checks of heating, main water valve and damp, and a traceable report in your client area. This does not replace legal or insurance advice."),
            ],
            [new("Leerstand der Versicherung mitteilen", "Report the vacancy to your insurer"), new("Vertragliche Kontrollintervalle prüfen", "Check the contractual inspection intervals"),
             new("Frostschutz: heizen oder Leitungen absperren und entleeren", "Frost protection: heat or shut off and drain the pipes"), new("Kontrollen nachvollziehbar dokumentieren", "Document inspections traceably")]),

        new("geerbtes-haus-erste-wochen", new("Erbimmobilie", "Inherited property"),
            new("Geerbtes Haus: Die ersten Wochen als Checkliste", "Inherited house: the first weeks as a checklist"),
            new("Schlüssel, Zähler, Versicherung, Unterlagen. Was zuerst geklärt werden sollte.", "Keys, meters, insurance, documents. What to clarify first."),
            8, "interior",
            [
                new("Nach einem Todesfall ist das Elternhaus oft plötzlich eine große Verantwortung, während gleichzeitig vieles andere zu regeln ist. Die folgenden Punkte helfen, die Immobilie in den ersten Wochen im Blick zu behalten.",
                    "After a bereavement, the family home often suddenly becomes a big responsibility while many other things need to be settled at the same time. The following points help to keep an eye on the property in the first weeks."),
                new("Wer handeln darf, hängt von der erbrechtlichen Situation ab, etwa vom Erbschein, einem Testament oder einer eingesetzten Nachlassverwaltung. Klären Sie diese Frage zuerst, gegebenenfalls mit einem Notar oder Rechtsanwalt.",
                    "Who may act depends on the inheritance situation, for example on the certificate of inheritance, a will or an appointed estate administrator. Clarify this question first, with a notary or lawyer if necessary."),
                new("Danach geht es um das Gebäude selbst: Wer hat Schlüssel? Welche Zählerstände gelten am Stichtag? Ist die Wohngebäudeversicherung informiert? Läuft die Heizung, und ist das Haus gegen Frost und Feuchtigkeit geschützt?",
                    "Then it is about the building itself: who has keys? What are the meter readings on the key date? Has the home insurer been informed? Is the heating running, and is the house protected against frost and damp?"),
                new("Wir übernehmen auf Wunsch die immobilienbezogenen Aufgaben: Bestandsaufnahme, Schlüsselprotokoll, regelmäßige Kontrollen und eine digitale Akte mit freigegebenen Unterlagen. Persönliche Gegenstände, Erbteilung und Rechtsfragen bleiben bei den dafür zuständigen Personen.",
                    "On request, we take over the property-related tasks: initial survey, key log, regular inspections and a digital file with approved documents. Personal belongings, division of the estate and legal questions remain with the persons responsible for them."),
            ],
            [new("Berechtigung klären (Erbschein, Testament, Vollmacht)", "Clarify authorisation (certificate of inheritance, will, power of attorney)"),
             new("Schlüssel zusammentragen und protokollieren", "Collect and log all keys"), new("Zählerstände ablesen und melden", "Read and report meter readings"),
             new("Wohngebäudeversicherung informieren", "Inform the home insurer"), new("Heizung, Wasser und Frostschutz prüfen", "Check heating, water and frost protection"),
             new("Wichtige Unterlagen sichern", "Secure important documents")]),

        new("frostschutz-leeres-haus", new("Winter", "Winter"),
            new("Frostschutz im leeren Haus", "Frost protection in an empty house"),
            new("Heizung, Wasserleitungen und Kontrollgänge in der kalten Jahreszeit.", "Heating, water pipes and inspections in the cold season."),
            4, "hero",
            [
                new("Ein geplatztes Wasserrohr gehört zu den teuersten Schäden in einem leerstehenden Haus, vor allem, wenn es tagelang niemand bemerkt.",
                    "A burst water pipe is one of the most expensive types of damage in an empty house, especially when nobody notices it for days."),
                new("Grundsätzlich gibt es zwei Wege: Das Haus bleibt ausreichend beheizt, oder wasserführende Leitungen werden abgesperrt und entleert. Welcher Weg sinnvoll ist, hängt vom Gebäude, der Heizungsanlage und den Bedingungen Ihrer Versicherung ab.",
                    "There are basically two ways: the house stays sufficiently heated, or water-bearing pipes are shut off and drained. Which way makes sense depends on the building, the heating system and the conditions of your insurance."),
                new("In beiden Fällen helfen regelmäßige Kontrollgänge: Läuft die Heizung? Gibt es Feuchtigkeit im Keller? Sind Fenster und Türen geschlossen? Nach Frostnächten oder Unwettern lohnt sich ein zusätzlicher Blick.",
                    "In both cases regular inspections help: is the heating running? Is there damp in the basement? Are windows and doors closed? After frosty nights or storms an additional check is worthwhile."),
            ],
            [new("Heizung auf Frostschutz prüfen lassen", "Have the heating checked for frost protection"), new("Wasserhaupthahn und Außenleitungen prüfen", "Check the main water valve and outdoor pipes"),
             new("Kontrollgänge nach Frostnächten", "Inspections after frosty nights"), new("Ergebnisse dokumentieren", "Document the results")]),
    ];

    public static Artikel? Artikel(string? slug) => Ratgeber.FirstOrDefault(a => a.Slug == slug);
}
