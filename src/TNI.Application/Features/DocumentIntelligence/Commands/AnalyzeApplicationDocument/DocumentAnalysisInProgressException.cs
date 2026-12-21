namespace TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument;

public sealed class DocumentAnalysisInProgressException : Exception
{
    public DocumentAnalysisInProgressException() : base("Document analysis is already in progress.") { }
}
