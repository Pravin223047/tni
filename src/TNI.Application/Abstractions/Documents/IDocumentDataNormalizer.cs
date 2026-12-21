using TNI.Application.Features.DocumentIntelligence.DTOs;

using TNI.Domain.Enums;

namespace TNI.Application.Abstractions.Documents;

public interface IDocumentDataNormalizer

{

    NormalizedDocumentData Normalize(

        TniDocumentType documentType,

        DocumentContent content);

}
