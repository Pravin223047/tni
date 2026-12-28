namespace TNI.Blazor.Services.Certifications;
public sealed record CertificationSuggestion(string Name, string ExamCode, string Provider, string Category, string Aliases);
public static class CertificationCatalog
{
    private static readonly CertificationSuggestion[] Items =
    [
        new("Microsoft Certified: Azure Fundamentals", "AZ-900", "Microsoft", "Cloud Computing", "azure fundamentals"),
        new("Microsoft Certified: Azure Administrator Associate", "AZ-104", "Microsoft", "Cloud Computing", "azure administrator"),
        new("Microsoft Certified: Azure Developer Associate", "AZ-204", "Microsoft", "Development", "azure developer"),
        new("Microsoft Certified: Azure Solutions Architect Expert", "AZ-305", "Microsoft", "Cloud Computing", "azure architect"),
        new("Microsoft Certified: Azure AI Engineer Associate", "AI-102", "Microsoft", "Artificial Intelligence", "azure ai engineer"),
        new("Microsoft Certified: Agentic AI Business Solutions Architect Expert", "AB-100", "Microsoft", "Artificial Intelligence", "agentic ai architect"),
        new("AWS Certified Cloud Practitioner", "CLF-C02", "Amazon Web Services", "Cloud Computing", "aws cloud practitioner"),
        new("AWS Certified Solutions Architect – Associate", "SAA-C03", "Amazon Web Services", "Cloud Computing", "aws architect associate"),
        new("AWS Certified Developer – Associate", "DVA-C02", "Amazon Web Services", "Development", "aws developer"),
        new("Google Associate Cloud Engineer", "ACE", "Google Cloud", "Cloud Computing", "google cloud engineer"),
        new("Google Professional Cloud Architect", "PCA", "Google Cloud", "Cloud Computing", "google cloud architect"),
        new("Google Professional Machine Learning Engineer", "PMLE", "Google Cloud", "Artificial Intelligence", "google ml engineer"),
        new("Certified Kubernetes Administrator", "CKA", "Cloud Native Computing Foundation", "Cloud Computing", "kubernetes administrator"),
        new("CompTIA Security+", "SY0-701", "CompTIA", "Cybersecurity", "security plus"),
        new("Certified Information Systems Security Professional", "CISSP", "ISC2", "Cybersecurity", "cissp"),
        new("Microsoft Certified: Power BI Data Analyst Associate", "PL-300", "Microsoft", "Data & Analytics", "power bi analyst")
    ];
    public static IReadOnlyList<CertificationSuggestion> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2) return [];
        var q = query.Trim();
        return Items.Where(x => x.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
            || x.ExamCode.Contains(q, StringComparison.OrdinalIgnoreCase)
            || x.Provider.Contains(q, StringComparison.OrdinalIgnoreCase)
            || x.Aliases.Contains(q, StringComparison.OrdinalIgnoreCase)).Take(8).ToList();
    }
}
