namespace ClippyJobs.SyntheticData.Cv;

public sealed record AchievementTemplate(string Text, int Min, int Max, IReadOnlyList<string>? SkillList = null)
{
    public IReadOnlyList<string> Skills => SkillList ?? [];

    public bool NeedsSkill => Text.Contains("{skill}", StringComparison.Ordinal);
}

public static class CvTemplates
{
    public static IReadOnlyList<string> StrongSummaries { get; } =
    [
        "{title} z {years} doświadczenia komercyjnego. Pracowa{łem|łam} przy systemach o dużej skali, na co dzień używam {skills}. Cenię czysty kod i automatyzację testów.",
        "{title} z {years} praktyki w zespołach produktowych. Odpowiada{łem|łam} za projektowanie i rozwój rozwiązań w technologiach: {skills}.",
    ];

    public static IReadOnlyList<string> PartialSummaries { get; } =
    [
        "{title} z {years} doświadczenia. Pracowa{łem|łam} głównie z {skills} i chętnie rozwijam kolejne obszary. Jestem zmotywowan{y|a} do dalszej nauki.",
        "{title} z {years} praktyki. Znam {skills}, a w nowych technologiach uczę się szybko.",
    ];

    public static IReadOnlyList<string> WeakSummaries { get; } =
    [
        "Zmieniam branżę – ukończy{łem|łam} kurs programowania i uczę się podstaw. Mam {years} doświadczenia zawodowego w innej dziedzinie.",
        "Początkując{y|a} kandydat{|ka} do pracy w IT. Dotychczas pracowa{łem|łam} w obszarze niezwiązanym z programowaniem ({years} doświadczenia).",
    ];

    public static IReadOnlyDictionary<SyntheticRole, IReadOnlyList<AchievementTemplate>> Achievements { get; } =
        new Dictionary<SyntheticRole, IReadOnlyList<AchievementTemplate>>
        {
            [SyntheticRole.Backend] =
            [
                new("Zaprojektowa{łem|łam} i wdroży{łem|łam} interfejsy REST w technologii {skill}, obsługujące ponad {n} tys. żądań dziennie.", 5, 40, ["C#", "ASP.NET Core"]),
                new("Zoptymalizowa{łem|łam} zapytania z użyciem {skill}, skracając czas odpowiedzi o {n}%.", 20, 70, ["SQL Server", "Entity Framework Core"]),
                new("Wprowadzi{łem|łam} testy automatyczne ({skill}) i podnios{łem|łam} pokrycie kodu do {n}%.", 60, 90, ["xUnit"]),
                new("Prowadzi{łem|łam} przeglądy kodu i mentoring {n} młodszych programistów.", 2, 5),
                new("Zautomatyzowa{łem|łam} wdrożenia, skracając wydanie nowej wersji z {n} godzin do kilkunastu minut.", 2, 8),
            ],
            [SyntheticRole.Frontend] =
            [
                new("Zbudowa{łem|łam} moduł aplikacji w technologii {skill}, z którego korzysta ponad {n} tys. użytkowników miesięcznie.", 5, 50, ["Angular", "TypeScript"]),
                new("Poprawi{łem|łam} wydajność ładowania strony ({skill}), skracając ją o {n}%.", 20, 60, ["Angular", "TypeScript"]),
                new("Wprowadzi{łem|łam} testy komponentów ({skill}) i podnios{łem|łam} ich pokrycie do {n}%.", 60, 90, ["Vitest", "Jest"]),
                new("Dostosowa{łem|łam} {n} widoków aplikacji do wymagań dostępności (WCAG).", 5, 30),
                new("Współpracowa{łem|łam} z projektantami UX przy wdrożeniu biblioteki {n} wspólnych komponentów.", 10, 40),
            ],
            [SyntheticRole.DataAnalyst] =
            [
                new("Przygotowa{łem|łam} raporty w narzędziu {skill}, z których korzysta {n} działów firmy.", 2, 8, ["Power BI", "Tableau"]),
                new("Napisa{łem|łam} zapytania {skill} do analizy lejka rekrutacyjnego i wskaza{łem|łam} wąskie gardła procesu.", 1, 2, ["SQL", "PostgreSQL"]),
                new("Zautomatyzowa{łem|łam} cotygodniowe zestawienia ({skill}), oszczędzając około {n} godzin pracy tygodniowo.", 3, 12, ["Python", "pandas"]),
                new("Zaprojektowa{łem|łam} i przeanalizowa{łem|łam} {n} eksperymentów, rekomendując zmiany dla zespołu produktu.", 3, 15),
            ],
        };

    public static IReadOnlyList<AchievementTemplate> UnrelatedAchievements { get; } =
    [
        new("Obsługiwa{łem|łam} średnio {n} klientów dziennie.", 20, 80),
        new("Prowadzi{łem|łam} dokumentację i rozliczenia zespołu.", 1, 1),
        new("Przeszkoli{łem|łam} {n} nowych pracowników.", 2, 10),
    ];

    public static IReadOnlyList<string> JuniorPrefixes { get; } = ["Młodsz{y|a}"];

    public static string SeniorPrefix => "Starsz{y|a}";

    public static string TechnicalDegree => "Informatyka, studia inżynierskie";

    public static string UnrelatedDegree => "Zarządzanie, studia licencjackie";

    public static IReadOnlyList<string> EnglishLevels { get; } = ["B1", "B2", "C1"];
}
